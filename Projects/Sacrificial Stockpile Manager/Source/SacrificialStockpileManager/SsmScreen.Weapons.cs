using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace SacrificialStockpileManager;

// Weapons: the grid's weapons grouped by the ammo they take, and quotas set as magazines per weapon (WeaponAmmo.cs).
public partial class SsmScreen
{
	private static string s_perWeaponMin = "";

	private static string s_perWeaponMax = "";

	private static string s_ammoKey;

	private MyGuiControlTextbox _perWeaponMinBox;

	private MyGuiControlTextbox _perWeaponMaxBox;

	private void CreateWeaponEditor()
	{
		AddLabel(Left, EditorY, "Per weapon: quota");
		_perWeaponMinBox = new MyGuiControlTextbox(new Vector2(-0.27f, EditorY + BoxNudge), s_perWeaponMin, 8)
		{
			Size = new Vector2(0.09f, BoxHeight),
			OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER
		};
		_perWeaponMinBox.TextChanged += box => s_perWeaponMin = box.Text;
		Controls.Add(_perWeaponMinBox);
		AddLabel(-0.16f, EditorY, "maximum");
		_perWeaponMaxBox = new MyGuiControlTextbox(new Vector2(-0.07f, EditorY + BoxNudge), s_perWeaponMax, 8)
		{
			Size = new Vector2(0.09f, BoxHeight),
			OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER
		};
		_perWeaponMaxBox.TextChanged += box => s_perWeaponMax = box.Text;
		Controls.Add(_perWeaponMaxBox);
		AddLabel(0.04f, EditorY, "magazines (maximum may be blank)");
	}

	private List<AmmoGroup> AmmoGroups(GridSnapshot grid, out long unit)
	{
		Construct live = Live;
		unit = live?.UnitFor(grid.Key) ?? 0;
		return live?.Ammo != null && live.Ammo.TryGetValue(unit, out List<AmmoGroup> groups) ? groups : null;
	}

	private List<RowData> WeaponRows(GridSnapshot grid)
	{
		List<RowData> rows = new List<RowData>();
		if (Live == null)
		{
			return rows;
		}
		List<AmmoGroup> groups = AmmoGroups(grid, out long unit) ?? new List<AmmoGroup>();
		GridRules rules = Store.GridRules(grid);
		IList<Sandbox.Game.Entities.Cube.MyProductionBlock> assemblers = QuotaAssemblers(grid);
		// Ammo with a per-weapon quota but no weapons left still shows, so it can be cleared.
		IEnumerable<string> keys = groups.Select(g => g.Key).Union(rules?.Quotas.Where(q => q.PerWeapon).Select(q => q.Item) ?? Enumerable.Empty<string>());
		foreach (string key in keys.OrderBy(k => Items.Name(k), StringComparer.OrdinalIgnoreCase))
		{
			AmmoGroup group = groups.FirstOrDefault(g => g.Key == key) ?? new AmmoGroup { Key = key };
			ItemLimit quota = rules?.Quota(key);
			grid.Totals.TryGetValue(key, out double amount);
			string weapons = group.Weapons == 0 ? "none left" : string.Join(", ", group.Types.OrderByDescending(t => t.Value).Select(t => $"{t.Value} x {t.Key}"));
			string perWeapon = quota == null || !quota.PerWeapon ? "" : Amount(quota.PerWeaponMin) + " / " + Amount(quota.PerWeaponMax);
			string quotaText = quota == null || (!quota.HasMin && !quota.HasMax) ? "" : Amount(quota.Min) + " / " + Amount(quota.Max);
			List<string> notes = new List<string>();
			if (group.Empty > 0)
			{
				notes.Add($"{group.Empty} empty");
			}
			if (group.NotConnected > 0)
			{
				notes.Add($"{group.NotConnected} not connected to storage");
			}
			if (assemblers != null && Items.BuildableBlueprint(key, assemblers) == null)
			{
				notes.Add("can't be built here");
			}
			if (quota != null && !quota.PerWeapon && (quota.HasMin || quota.HasMax))
			{
				notes.Add("quota typed by hand");
			}
			if (quota != null && quota.PerWeapon && WeaponAmmo.AppliedCount(unit, key) != group.Weapons)
			{
				notes.Add($"for {WeaponAmmo.AppliedCount(unit, key)} weapons until the count holds {WeaponAmmo.LowerAfterSeconds:0} s");
			}
			Color? color = notes.Count > 0 && !(notes.Count == 1 && notes[0] == "quota typed by hand") ? WarningColor
				: quota != null && quota.HasMin && amount < quota.Min ? WarningColor
				: quota != null && quota.PerWeapon ? GoodColor : (Color?)null;
			rows.Add(new RowData
			{
				Key = "wp:" + key,
				Texts = new[] { Items.Name(key), weapons, Items.Amount(amount), perWeapon, quotaText, string.Join("; ", notes) },
				SortValues = new object[] { null, (double)group.Weapons, amount, quota?.PerWeaponMin ?? -1.0, quota?.Min ?? -1.0, null },
				Color = color
			});
		}
		return rows;
	}

	private static string Amount(double value) => value < 0.0 ? "-" : Items.Amount(value);

	private void OnWeaponRowSelected(string key)
	{
		s_ammoKey = key.Substring(3);
		ItemLimit quota = Store.GridRules(Grid)?.Quota(s_ammoKey);
		if (quota != null && quota.PerWeapon)
		{
			s_perWeaponMin = quota.PerWeaponMin >= 0.0 ? Items.Amount(quota.PerWeaponMin) : "";
			s_perWeaponMax = quota.PerWeaponMax >= 0.0 ? Items.Amount(quota.PerWeaponMax) : "";
			_perWeaponMinBox?.SetText(new System.Text.StringBuilder(s_perWeaponMin));
			_perWeaponMaxBox?.SetText(new System.Text.StringBuilder(s_perWeaponMax));
		}
	}

	private string SelectedAmmo()
	{
		string key = SelectedKey;
		if (key != null && key.StartsWith("wp:", StringComparison.Ordinal))
		{
			s_ammoKey = key.Substring(3);
		}
		return s_ammoKey;
	}

	private static bool TryPerWeapon(string text, out double value)
	{
		value = -1.0;
		return text.Trim().Length == 0 || (Items.TryParseAmount(text, out value) && value >= 0.0);
	}

	private void SetPerWeapon()
	{
		GridSnapshot grid = Grid;
		string key = SelectedAmmo();
		if (grid == null || Live == null || key == null)
		{
			ShowMessage(grid == null || Live == null ? "The grid has to be loaded to see its weapons." : "Select an ammo row first.", WarningColor);
			return;
		}
		if (!TryPerWeapon(s_perWeaponMin, out double min) || !TryPerWeapon(s_perWeaponMax, out double max) || (min < 0.0 && max < 0.0))
		{
			ShowMessage("Type magazines per weapon, like 10 for the quota and 15 for the maximum (the maximum can be blank).", WarningColor);
			return;
		}
		if (min >= 0.0 && max >= 0.0 && max < min)
		{
			ShowMessage("The maximum per weapon can't be below the quota per weapon.", WarningColor);
			return;
		}
		GridRules rules = Store.EditGridRules(grid);
		ItemLimit quota = rules.Quota(key);
		if (quota == null)
		{
			quota = new ItemLimit { Item = key };
			rules.Quotas.Add(quota);
		}
		quota.PerWeaponMin = min;
		quota.PerWeaponMax = max;
		List<AmmoGroup> groups = AmmoGroups(grid, out long unit);
		int count = groups?.FirstOrDefault(g => g.Key == key)?.Weapons ?? 0;
		WeaponAmmo.Apply(unit, quota, count, SsmSession.Now, force: true);
		Store.SaveSettings();
		Live?.AddLog($"Weapons: {Items.Name(key)} per weapon {Amount(min)} / {Amount(max)} = {Amount(quota.Min)} / {Amount(quota.Max)} for {count} weapon(s)");
		Session?.RunNow(Live);
		string off = rules.Autocraft ? "" : " Autocraft is off; switch it on to queue it.";
		string disassemble = max >= 0.0 && !rules.Disassemble ? " Disassembly is off, so the maximum only stops autocraft." : "";
		ShowMessage($"{Items.Name(key)}: {Amount(min)} per weapon, maximum {Amount(max)}: {Amount(quota.Min)} / {Amount(quota.Max)} for {count} weapon(s).{off}{disassemble}", rules.Autocraft ? GoodColor : WarningColor);
		_rowsSignature = null;
		RefreshAll();
	}

	private void ClearPerWeapon()
	{
		GridSnapshot grid = Grid;
		string key = SelectedAmmo();
		ItemLimit quota = grid == null || key == null ? null : Store.GridRules(grid)?.Quota(key);
		if (quota == null)
		{
			ShowMessage(key == null ? "Select an ammo row first." : $"{Items.Name(key)} has no quota.", null);
			return;
		}
		Store.GridRules(grid).Quotas.Remove(quota);
		Store.SaveSettings();
		Live?.AddLog($"Weapons: quota for {Items.Name(key)} cleared");
		ShowMessage($"Cleared the quota and maximum for {Items.Name(key)}. Anything already queued stays queued.", null);
		_rowsSignature = null;
		RefreshAll();
	}
}
