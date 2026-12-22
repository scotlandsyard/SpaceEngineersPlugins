using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace SacrificialStockpileManager;

// Unload filter: what leaves this grid when it's unloaded as a docked ship (Unload only), and what this grid takes
// from ships docked to it (Take only). Both apply to Unload on dock and Unload docked ships.
public partial class SsmScreen
{
	/// <summary>The list being edited: false for Unload only, true for Take only.</summary>
	private static bool s_takeList;

	private static List<string> UnloadList(GridRules rules, bool take)
	{
		return rules == null ? null : take ? rules.TakeOnly : rules.UnloadOnly;
	}

	private static string UnloadListName(bool take) => take ? "Take only" : "Unload only";

	private void CreateUnloadControls()
	{
		GridSnapshot grid = Grid;
		GridRules rules = grid == null ? null : Store.GridRules(grid);
		AddLabel(Left, Row2Y, "List");
		_blockCombo = AddCombo(-0.36f, Row2Y, 0.6f, 2);
		_blockCombo.AddItem(0, "Unload only: what leaves this grid when it's unloaded as a docked ship", 0, null, sort: false);
		_blockCombo.AddItem(1, "Take only: what this grid takes from ships docked to it", 1, null, sort: false);
		_blockCombo.SelectItemByKey(s_takeList ? 1 : 0, sendEvent: false);
		_blockCombo.ItemSelected += () =>
		{
			if (!_suppressEvents)
			{
				s_takeList = _blockCombo.GetSelectedKey() == 1;
				RecreateControls(constructor: false);
			}
		};

		List<string> list = UnloadList(rules, s_takeList);
		AddLabel(Left, Row3Y, "Categories");
		for (int i = 0; i < Items.Categories.Length; i++)
		{
			float x = -0.31f + i * 0.093f;
			ItemCategory category = Items.Categories[i];
			string tip = $"{UnloadListName(s_takeList)}: {Items.CategoryNames[i].ToLowerInvariant()}";
			MyGuiControlCheckbox box = new MyGuiControlCheckbox(new Vector2(x, Row3Y), null, tip, list != null && list.Contains(category.ToString()));
			box.IsCheckedChanged = checkbox => SetUnloadEntry(category.ToString(), checkbox.IsChecked);
			box.Enabled = grid != null;
			Controls.Add(box);
			_acceptBoxes.Add(box);
			Controls.Add(new MyGuiControlLabel(new Vector2(x + 0.016f, Row3Y), null, Items.CategoryShort[i], null, 0.7f, "Blue", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
		}
	}

	private List<RowData> UnloadRows(GridSnapshot grid)
	{
		List<RowData> rows = new List<RowData>();
		GridRules rules = Store.GridRules(grid);
		foreach (bool take in new[] { false, true })
		{
			List<string> list = UnloadList(rules, take) ?? new List<string>();
			string what = take ? "Taken from docked ships" : "Leaves this grid when unloaded";
			if (list.Count == 0)
			{
				rows.Add(Row("uf:" + (take ? "t" : "s"), MutedColor, UnloadListName(take), "Everything", $"{what}: no filter"));
				continue;
			}
			foreach (string token in list.OrderBy(t => Enum.TryParse(t, out ItemCategory _) ? 0 : 1).ThenBy(AcceptName, StringComparer.OrdinalIgnoreCase))
			{
				bool category = Enum.TryParse(token, out ItemCategory _);
				rows.Add(Row($"uf:{(take ? "t" : "s")}:{token}", GoodColor, UnloadListName(take), category ? Items.CategoryNames[(int)Enum.Parse(typeof(ItemCategory), token)] : Items.Name(token), category ? $"{what}: the whole category" : what));
			}
		}
		return rows;
	}

	/// <summary>Adds or removes a category or item on the list being edited.</summary>
	private void SetUnloadEntry(string token, bool add)
	{
		if (_suppressEvents)
		{
			return;
		}
		GridSnapshot grid = Grid;
		if (grid == null)
		{
			ShowMessage("No grid selected.", WarningColor);
			return;
		}
		GridRules rules = Store.EditGridRules(grid);
		List<string> list = UnloadList(rules, s_takeList);
		list.Remove(token);
		if (add)
		{
			list.Add(token);
		}
		Store.SaveSettings();
		Live?.AddLog($"{UnloadListName(s_takeList)}: {AcceptName(token)} {(add ? "added" : "removed")}");
		string name = Enum.TryParse(token, out ItemCategory category) ? Items.CategoryNames[(int)category].ToLowerInvariant() : Items.Name(token);
		ShowMessage(list.Count == 0
			? $"{UnloadListName(s_takeList)} on {grid.Name} is empty again: everything goes."
			: $"{UnloadListName(s_takeList)} on {grid.Name}: {(add ? "added" : "removed")} {name}.", GoodColor);
		_rowsSignature = null;
		RefreshAll();
	}

	private void ToggleUnloadItem()
	{
		string key = SelectedItem(out string problem);
		if (key == null)
		{
			ShowMessage(problem, WarningColor);
			return;
		}
		List<string> list = UnloadList(Store.GridRules(Grid), s_takeList);
		SetUnloadEntry(key, list == null || !list.Contains(key));
	}

	private void RemoveUnloadRow()
	{
		string key = SelectedKey;
		if (key == null || !key.StartsWith("uf:", StringComparison.Ordinal) || key.Length < 6)
		{
			ShowMessage("Select an item or category in the list first.", WarningColor);
			return;
		}
		bool take = key[3] == 't';
		bool was = s_takeList;
		s_takeList = take;
		SetUnloadEntry(key.Substring(5), add: false);
		s_takeList = was;
		if (_acceptBoxes.Count > 0)
		{
			RecreateControls(constructor: false);
		}
	}

	private void ClearUnloadList()
	{
		GridSnapshot grid = Grid;
		if (grid == null)
		{
			ShowMessage("No grid selected.", WarningColor);
			return;
		}
		List<string> list = UnloadList(Store.EditGridRules(grid), s_takeList);
		list.Clear();
		Store.SaveSettings();
		Live?.AddLog($"{UnloadListName(s_takeList)} cleared");
		ShowMessage($"{UnloadListName(s_takeList)} on {grid.Name} cleared: everything goes.", null);
		RecreateControls(constructor: false);
	}
}
