using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace SacrificialStockpileManager;

/// <summary>One ammo item and the weapons of one unit that take it (the Weapons view).</summary>
internal sealed class AmmoGroup
{
	public string Key;

	/// <summary>Weapon type name to how many of them take this ammo.</summary>
	public readonly Dictionary<string, int> Types = new Dictionary<string, int>();

	public int Weapons;

	/// <summary>Of this ammo, in the weapons themselves.</summary>
	public double InWeapons;

	/// <summary>Weapons holding no ammo of any kind they take.</summary>
	public int Empty;

	/// <summary>Weapons with no conveyor path from storage for this ammo.</summary>
	public int NotConnected;
}

/// <summary>
/// Which magazines each weapon takes, and the quotas set as "magazines per weapon". Vanilla weapons: the weapon
/// definition's AmmoMagazines. WeaponCore weapons: WeaponCore's own published mod API (a local mod message on this PC,
/// nothing sent to the server), endpoint GetAllWeaponMagazines. Our own small client: none of WeaponCore's files are
/// copied (it's CC BY-NC-SA). A quota with a per-weapon amount is worked out again after every refresh from the
/// unit's weapon count; a lower count only takes effect once it has held for <see cref="LowerAfterSeconds"/>, so a
/// grid still streaming in (or a turret briefly out of the terminal system) doesn't drop the maximum and send ammo to
/// disassembly.
/// </summary>
internal static class WeaponAmmo
{
	private const long WeaponCoreChannel = 67549756549;

	public const double LowerAfterSeconds = 20.0;

	private const double ConnectedSeconds = 30.0;

	private const int ChecksPerUpdate = 8;

	private static Action<IDictionary<MyDefinitionId, List<MyTuple<int, MyTuple<MyDefinitionId, string, string, bool>>>>> s_wcMagazines;

	/// <summary>WeaponCore weapon block types to the ammo item keys they take; null until WeaponCore answered.</summary>
	private static Dictionary<MyDefinitionId, List<string>> s_wcMap;

	private static double s_wcRetry;

	private static readonly Dictionary<MyDefinitionId, List<string>> s_vanilla = new Dictionary<MyDefinitionId, List<string>>(MyDefinitionId.Comparer);

	private static readonly Dictionary<long, KeyValuePair<bool, double>> s_connected = new Dictionary<long, KeyValuePair<bool, double>>();

	/// <summary>Per unit and ammo key: the weapon count in effect, and a lower count waiting with the time first seen.</summary>
	private static readonly Dictionary<string, int> s_applied = new Dictionary<string, int>();

	private static readonly Dictionary<string, KeyValuePair<int, double>> s_lower = new Dictionary<string, KeyValuePair<int, double>>();

	private static bool s_registered;

	/// <summary>Whether WeaponCore's API answered (for Help and the view).</summary>
	public static bool WeaponCore => s_wcMagazines != null;

	public static void Load()
	{
		Unload();
		MyAPIGateway.Utilities.RegisterMessageHandler(WeaponCoreChannel, OnWeaponCore);
		s_registered = true;
		// WeaponCore sends its endpoints when it loads, and again when asked.
		MyAPIGateway.Utilities.SendModMessage(WeaponCoreChannel, "ApiEndpointRequest");
	}

	public static void Unload()
	{
		if (s_registered)
		{
			s_registered = false;
			MyAPIGateway.Utilities?.UnregisterMessageHandler(WeaponCoreChannel, OnWeaponCore);
		}
		s_wcMagazines = null;
		s_wcMap = null;
		s_vanilla.Clear();
		s_connected.Clear();
		s_applied.Clear();
		s_lower.Clear();
	}

	private static void OnWeaponCore(object message)
	{
		try
		{
			if (!(message is IReadOnlyDictionary<string, Delegate> endpoints))
			{
				return;
			}
			// An empty dictionary means WeaponCore unloaded.
			s_wcMagazines = endpoints.TryGetValue("GetAllWeaponMagazines", out Delegate d) ? d as Action<IDictionary<MyDefinitionId, List<MyTuple<int, MyTuple<MyDefinitionId, string, string, bool>>>>> : null;
			s_wcMap = null;
			s_wcRetry = 0.0;
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] WeaponCore API: {ex.Message}");
		}
	}

	/// <summary>Asks WeaponCore for its weapon map once (again a minute later if it was still empty).</summary>
	private static void EnsureWeaponCore(double now)
	{
		if (s_wcMagazines == null || (s_wcMap != null && (s_wcMap.Count > 0 || now < s_wcRetry)))
		{
			return;
		}
		Dictionary<MyDefinitionId, List<MyTuple<int, MyTuple<MyDefinitionId, string, string, bool>>>> raw = new Dictionary<MyDefinitionId, List<MyTuple<int, MyTuple<MyDefinitionId, string, string, bool>>>>(MyDefinitionId.Comparer);
		try
		{
			s_wcMagazines(raw);
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] WeaponCore GetAllWeaponMagazines: {ex.Message}");
			s_wcMagazines = null;
			return;
		}
		Dictionary<string, MyAmmoMagazineDefinition> magazines = MyDefinitionManager.Static.GetAllDefinitions().OfType<MyAmmoMagazineDefinition>()
			.GroupBy(m => m.Id.SubtypeName).ToDictionary(g => g.Key, g => g.First());
		Dictionary<MyDefinitionId, List<string>> map = new Dictionary<MyDefinitionId, List<string>>(MyDefinitionId.Comparer);
		foreach (KeyValuePair<MyDefinitionId, List<MyTuple<int, MyTuple<MyDefinitionId, string, string, bool>>>> weapon in raw)
		{
			List<string> keys = new List<string>();
			foreach (MyTuple<int, MyTuple<MyDefinitionId, string, string, bool>> ammo in weapon.Value)
			{
				// Energy weapons take no item. WeaponCore matches a magazine by subtype only, so look it up the same way
				// but keep only real magazine items.
				string name = ammo.Item2.Item2;
				if (string.IsNullOrEmpty(name) || name == "Energy")
				{
					continue;
				}
				MyAmmoMagazineDefinition magazine = MyDefinitionManager.Static.GetDefinition(ammo.Item2.Item1) as MyAmmoMagazineDefinition;
				if (magazine == null)
				{
					magazines.TryGetValue(name, out magazine);
				}
				string key = magazine == null ? null : Items.Key(magazine.Id);
				if (key != null && !keys.Contains(key))
				{
					keys.Add(key);
				}
			}
			map[weapon.Key] = keys;
		}
		s_wcMap = map;
		s_wcRetry = now + 60.0;
	}

	/// <summary>Whether WeaponCore runs this block (some of its weapons are conveyor sorters, not guns).</summary>
	public static bool IsCoreWeapon(IMyTerminalBlock block)
	{
		return s_wcMap != null && s_wcMap.ContainsKey(block.BlockDefinition);
	}

	/// <summary>The ammo item keys a weapon takes, or null if it isn't a weapon.</summary>
	public static List<string> Magazines(IMyTerminalBlock block)
	{
		MyDefinitionId id = block.BlockDefinition;
		if (s_wcMap != null && s_wcMap.TryGetValue(id, out List<string> wc))
		{
			return wc;
		}
		if (!s_vanilla.TryGetValue(id, out List<string> keys))
		{
			keys = null;
			if (MyDefinitionManager.Static.GetCubeBlockDefinition(id) is MyWeaponBlockDefinition weaponBlock
				&& MyDefinitionManager.Static.TryGetWeaponDefinition(weaponBlock.WeaponDefinitionId, out MyWeaponDefinition weapon)
				&& weapon.AmmoMagazinesId != null)
			{
				keys = weapon.AmmoMagazinesId.Select(Items.Key).Distinct().ToList();
			}
			s_vanilla[id] = keys;
		}
		return keys;
	}

	/// <summary>Called after every refresh of a construct: lists its weapons per unit and works out per-weapon quotas.</summary>
	public static void Update(Construct construct, double now)
	{
		try
		{
			EnsureWeaponCore(now);
			Dictionary<long, Dictionary<string, AmmoGroup>> byUnit = new Dictionary<long, Dictionary<string, AmmoGroup>>();
			int checks = 0;
			foreach (LiveBlock weapon in construct.Blocks)
			{
				if (weapon.NotYours || weapon.Input == null || weapon.Block.Closed)
				{
					continue;
				}
				List<string> keys = Magazines(weapon.Block);
				if (keys == null || keys.Count == 0)
				{
					continue;
				}
				if (!byUnit.TryGetValue(weapon.Unit, out Dictionary<string, AmmoGroup> groups))
				{
					groups = new Dictionary<string, AmmoGroup>();
					byUnit[weapon.Unit] = groups;
				}
				bool empty = keys.All(k => Have(weapon, k) <= 0.0);
				string type = weapon.Block.DefinitionDisplayNameText ?? weapon.Block.BlockDefinition.SubtypeName;
				foreach (string key in keys)
				{
					if (!groups.TryGetValue(key, out AmmoGroup group))
					{
						group = new AmmoGroup { Key = key };
						groups[key] = group;
					}
					group.Weapons++;
					group.Types[type] = group.Types.TryGetValue(type, out int n) ? n + 1 : 1;
					group.InWeapons += Have(weapon, key);
					if (empty)
					{
						group.Empty++;
					}
				}
				if (Connected(construct, weapon, keys[0], now, ref checks) == false)
				{
					foreach (string key in keys)
					{
						groups[key].NotConnected++;
					}
				}
			}
			construct.Ammo = byUnit.ToDictionary(u => u.Key, u => u.Value.Values.ToList());
			foreach (KeyValuePair<long, List<long>> unit in construct.Units)
			{
				GridRules rules = unit.Key == construct.CoreUnit ? Store.GridRules(construct.Key, unit.Value) : Store.GridRules(unit.Key, unit.Value);
				if (rules == null)
				{
					continue;
				}
				byUnit.TryGetValue(unit.Key, out Dictionary<string, AmmoGroup> groups);
				foreach (ItemLimit quota in rules.Quotas.Where(q => q.PerWeapon))
				{
					int count = groups != null && groups.TryGetValue(quota.Item, out AmmoGroup group) ? group.Weapons : 0;
					Apply(unit.Key, quota, count, now);
				}
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] Weapons: {ex}");
		}
	}

	/// <summary>Sets a per-weapon quota's minimum and maximum from the weapon count (none while there are no weapons).</summary>
	public static void Apply(long unit, ItemLimit quota, int count, double now, bool force = false)
	{
		string id = unit + ":" + quota.Item;
		if (!s_applied.TryGetValue(id, out int applied))
		{
			// After a load: the count the saved amounts were worked out for, so a grid still streaming in doesn't lower them.
			applied = quota.PerWeaponMin > 0.0 && quota.HasMin ? (int)Math.Round(quota.Min / quota.PerWeaponMin)
				: quota.PerWeaponMax > 0.0 && quota.HasMax ? (int)Math.Round(quota.Max / quota.PerWeaponMax) : 0;
		}
		if (count < applied && !force)
		{
			if (!s_lower.TryGetValue(id, out KeyValuePair<int, double> waiting) || waiting.Key != count)
			{
				s_lower[id] = new KeyValuePair<int, double>(count, now);
				count = applied;
			}
			else if (now - waiting.Value < LowerAfterSeconds)
			{
				count = applied;
			}
			else
			{
				s_lower.Remove(id);
			}
		}
		else
		{
			s_lower.Remove(id);
		}
		s_applied[id] = count;
		bool integral = Items.IsIntegral(quota.Item);
		quota.Min = count > 0 && quota.PerWeaponMin >= 0.0 ? Round(quota.PerWeaponMin * count, integral, up: true) : -1.0;
		quota.Max = count > 0 && quota.PerWeaponMax >= 0.0 ? Round(quota.PerWeaponMax * count, integral, up: false) : -1.0;
		if (quota.HasMin && quota.HasMax && quota.Max < quota.Min)
		{
			quota.Max = quota.Min;
		}
	}

	/// <summary>The weapon count a per-weapon quota is worked out for right now.</summary>
	public static int AppliedCount(long unit, string key)
	{
		return s_applied.TryGetValue(unit + ":" + key, out int count) ? count : 0;
	}

	private static double Round(double value, bool integral, bool up) => integral ? (up ? Math.Ceiling(value) : Math.Floor(value)) : value;

	private static double Have(LiveBlock block, string key)
	{
		return Items.TryParse(key, out MyDefinitionId id) ? (double)block.Input.GetItemAmount(id) : 0.0;
	}

	/// <summary>Whether storage can send the ammo to the weapon by conveyor; null when not checked yet (a few per refresh).</summary>
	private static bool? Connected(Construct construct, LiveBlock weapon, string key, double now, ref int checks)
	{
		long blockId = weapon.Block.EntityId;
		if (s_connected.TryGetValue(blockId, out KeyValuePair<bool, double> known) && known.Value > now)
		{
			return known.Key;
		}
		if (checks >= ChecksPerUpdate || !Items.TryParse(key, out MyDefinitionId id))
		{
			return known.Value > 0.0 ? known.Key : (bool?)null;
		}
		LiveBlock storage = construct.Blocks.FirstOrDefault(b => b.Role == Effective.Storage && b.Input != null && !b.Block.Closed);
		if (storage == null)
		{
			return null;
		}
		checks++;
		bool connected = ((IMyInventory)storage.Input).CanTransferItemTo(weapon.Input, id);
		s_connected[blockId] = new KeyValuePair<bool, double>(connected, now + ConnectedSeconds);
		return connected;
	}
}
