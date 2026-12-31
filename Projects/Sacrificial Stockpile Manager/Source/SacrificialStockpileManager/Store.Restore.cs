using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sandbox.ModAPI;
using TimShared;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace SacrificialStockpileManager;

/// <summary>
/// Keeping settings when a grid is pasted back with new ids (an admin's !fixship, a blueprint), daily backups of the
/// settings file, and Copy / Paste settings.
/// </summary>
internal static partial class Store
{
	/// <summary>Share of an earlier copy's settings that must find their block before any are restored.</summary>
	public const double ReattachShare = 0.8;

	/// <summary>Daily backups kept per world.</summary>
	public const int BackupCount = 5;

	private const string CopyFileName = FilePrefix + "Copied_settings.xml";

	/// <summary>Whether grid settings are stored against this exact grid id.</summary>
	public static bool HasOwnGridRules(long gridId) => s_gridRules.ContainsKey(gridId);

	// ---- Where blocks are ----

	private static BlockPlace PlaceOf(IMyTerminalBlock block)
	{
		Vector3I position = block.Position;
		return new BlockPlace { GridId = block.CubeGrid.EntityId, GridName = block.CubeGrid.CustomName, X = position.X, Y = position.Y, Z = position.Z, Type = block.BlockDefinition.ToString() };
	}

	private static bool IsAt(BlockPlace place, IMyTerminalBlock block)
	{
		Vector3I position = block.Position;
		return place != null && place.GridId == block.CubeGrid.EntityId && place.X == position.X && place.Y == position.Y && place.Z == position.Z && place.GridName == block.CubeGrid.CustomName && place.Type == block.BlockDefinition.ToString();
	}

	/// <summary>
	/// Records where a block with settings (its own, or a display's) is. Returns true when something changed, so the
	/// caller saves once for all its blocks.
	/// </summary>
	public static bool NotePlace(IMyTerminalBlock block, BlockRules rules, bool hasSurfaces)
	{
		bool changed = false;
		if (rules != null && !IsAt(rules.Place, block))
		{
			rules.Place = PlaceOf(block);
			changed = true;
		}
		if (hasSurfaces)
		{
			foreach (DisplayRule display in s_settings.Displays)
			{
				if (display.BlockId == block.EntityId && !IsAt(display.Place, block))
				{
					display.Place = PlaceOf(block);
					changed = true;
				}
			}
		}
		return changed;
	}

	private static bool Loaded(long entityId) => MyAPIGateway.Entities.TryGetEntityById(entityId, out IMyEntity entity) && !entity.Closed;

	private static T Clone<T>(T value) => MyAPIGateway.Utilities.SerializeFromXML<T>(MyAPIGateway.Utilities.SerializeToXML(value));

	// ---- Settings left by an earlier copy of a grid ----

	/// <summary>
	/// Finds settings left on blocks of an earlier copy of the construct's grids, a copy that isn't loaded now, and
	/// copies them onto the blocks at the same place: same grid name, same position in the grid, same block type. A
	/// grid pasted back by an admin (!fixship) or from a blueprint keeps all three but gets new ids. Settings are only
	/// restored when most of them find their block, never onto a block that already has its own, and the earlier
	/// copy's settings are kept, so nothing is lost if that copy still exists somewhere out of range. Settings saved
	/// before blocks' places were recorded are matched by block name and type against the earlier copy's snapshot.
	/// Returns how many blocks got settings back.
	/// </summary>
	public static int Reattach(Construct construct, List<IMyTerminalBlock> found)
	{
		try
		{
			return ReattachInner(construct, found);
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] Could not look for earlier settings: {e}");
			return 0;
		}
	}

	private static int ReattachInner(Construct construct, List<IMyTerminalBlock> found)
	{
		HashSet<long> liveIds = new HashSet<long>(found.Select(b => b.EntityId));
		HashSet<string> names = new HashSet<string>(construct.Grids.Select(g => g.CustomName));
		// Grids that already have block settings of their own were set up again by hand (or never lost them): left alone.
		HashSet<long> configured = new HashSet<long>(found.Where(b => s_blockRules.ContainsKey(b.EntityId) || s_settings.Displays.Any(d => d.BlockId == b.EntityId)).Select(b => b.CubeGrid.EntityId));
		// Block id on the earlier copy > block now. Grid id on the earlier copy > grid now.
		Dictionary<long, IMyTerminalBlock> blockMap = new Dictionary<long, IMyTerminalBlock>();
		Dictionary<long, long> gridMap = new Dictionary<long, long>();

		// Settings with a recorded place, grouped by the grid they were on.
		Dictionary<long, List<BlockPlace>> orphans = new Dictionary<long, List<BlockPlace>>();
		Dictionary<BlockPlace, long> placeBlock = new Dictionary<BlockPlace, long>();
		void AddOrphan(long blockId, BlockPlace place)
		{
			if (place == null || liveIds.Contains(blockId) || !names.Contains(place.GridName) || placeBlock.ContainsKey(place))
			{
				return;
			}
			if (!orphans.TryGetValue(place.GridId, out List<BlockPlace> list))
			{
				list = new List<BlockPlace>();
				orphans[place.GridId] = list;
			}
			list.Add(place);
			placeBlock[place] = blockId;
		}
		foreach (BlockRules rules in s_settings.Blocks)
		{
			AddOrphan(rules.BlockId, rules.Place);
		}
		foreach (DisplayRule display in s_settings.Displays)
		{
			AddOrphan(display.BlockId, display.Place);
		}
		foreach (KeyValuePair<long, List<BlockPlace>> group in orphans)
		{
			if (Loaded(group.Key))
			{
				// The earlier copy is still here: its settings are its own.
				continue;
			}
			IMyCubeGrid best = null;
			int bestMatched = 0;
			bool tie = false;
			foreach (IMyCubeGrid grid in construct.Grids.Where(g => g.CustomName == group.Value[0].GridName && !configured.Contains(g.EntityId)))
			{
				int matched = group.Value.Count(p => BlockAt(grid, p) != null);
				if (matched > bestMatched)
				{
					best = grid;
					bestMatched = matched;
					tie = false;
				}
				else if (matched == bestMatched && matched > 0)
				{
					tie = true;
				}
			}
			if (best == null || tie || bestMatched < ReattachShare * group.Value.Count)
			{
				continue;
			}
			gridMap[group.Key] = best.EntityId;
			foreach (BlockPlace place in group.Value)
			{
				IMyTerminalBlock block = BlockAt(best, place);
				if (block != null)
				{
					blockMap[placeBlock[place]] = block;
				}
			}
		}

		// Older settings without a place: an earlier snapshot of this grid, under its name, whose blocks mostly match.
		List<GridSnapshot> earlier = new List<GridSnapshot>();
		bool coreConfigured = configured.Contains(construct.MainGrid.EntityId) || GridRules(construct.Key, construct.Units.TryGetValue(construct.CoreUnit, out List<long> coreGrids) ? coreGrids : new List<long>()) != null;
		foreach (GridSnapshot snapshot in s_grids.Values.Where(s => !coreConfigured && gridMap.Count == 0 && s.Key != construct.Key && s.Name == construct.MainGrid.CustomName && s.Blocks.Count > 0).ToList())
		{
			if (snapshot.GridIds.Any(Loaded) || Loaded(snapshot.Key))
			{
				continue;
			}
			bool hasLegacy = snapshot.Blocks.Any(b => s_blockRules.TryGetValue(b.Id, out BlockRules r) && r.Place == null && !blockMap.ContainsKey(b.Id))
				|| s_settings.Displays.Any(d => d.Place == null && snapshot.Blocks.Any(b => b.Id == d.BlockId))
				|| GridRules(snapshot) != null;
			if (!hasLegacy || Similarity(snapshot.Blocks, found) < ReattachShare)
			{
				continue;
			}
			earlier.Add(snapshot);
		}
		if (earlier.Count == 1)
		{
			GridSnapshot snapshot = earlier[0];
			if (!gridMap.ContainsKey(snapshot.Key))
			{
				gridMap[snapshot.Key] = construct.Key;
			}
			Dictionary<string, IMyTerminalBlock> liveByName = Unique(found, b => b.CustomName + "|" + b.DefinitionDisplayNameText);
			Dictionary<string, BlockSnapshot> oldByName = Unique(snapshot.Blocks, b => b.Name + "|" + b.Type);
			foreach (KeyValuePair<string, BlockSnapshot> old in oldByName)
			{
				if (!blockMap.ContainsKey(old.Value.Id) && liveByName.TryGetValue(old.Key, out IMyTerminalBlock block))
				{
					blockMap[old.Value.Id] = block;
				}
			}
		}

		// Copy what was found. A block or grid that already has its own settings keeps them.
		int restored = 0;
		foreach (BlockRules rules in s_settings.Blocks.ToList())
		{
			if (blockMap.TryGetValue(rules.BlockId, out IMyTerminalBlock block) && !liveIds.Contains(rules.BlockId) && !s_blockRules.ContainsKey(block.EntityId))
			{
				BlockRules copy = Clone(rules);
				copy.BlockId = block.EntityId;
				copy.Place = PlaceOf(block);
				s_settings.Blocks.Add(copy);
				s_blockRules[copy.BlockId] = copy;
				restored++;
			}
		}
		HashSet<long> displayBlocks = new HashSet<long>();
		foreach (DisplayRule display in s_settings.Displays.ToList())
		{
			if (blockMap.TryGetValue(display.BlockId, out IMyTerminalBlock block) && !liveIds.Contains(display.BlockId) && Display(block.EntityId, display.Surface) == null)
			{
				DisplayRule copy = Clone(display);
				copy.BlockId = block.EntityId;
				copy.Place = PlaceOf(block);
				if (gridMap.TryGetValue(copy.SourceGrid, out long source))
				{
					copy.SourceGrid = source;
				}
				s_settings.Displays.Add(copy);
				if (!s_blockRules.ContainsKey(block.EntityId))
				{
					displayBlocks.Add(block.EntityId);
				}
			}
		}
		restored += displayBlocks.Count;
		foreach (long old in s_settings.Disassemblers.ToList())
		{
			if (blockMap.TryGetValue(old, out IMyTerminalBlock block) && !s_settings.Disassemblers.Contains(block.EntityId))
			{
				s_settings.Disassemblers.Add(block.EntityId);
			}
		}
		bool gridRestored = false;
		List<long> core = construct.Units.TryGetValue(construct.CoreUnit, out List<long> coreIds) ? coreIds : new List<long>();
		foreach (GridRules rules in s_settings.Grids.ToList())
		{
			if (!gridMap.TryGetValue(rules.GridId, out long target) || Loaded(rules.GridId))
			{
				continue;
			}
			bool isCore = target == construct.Key || core.Contains(target);
			if (isCore && GridRules(construct.Key, core) != null || s_gridRules.ContainsKey(target))
			{
				continue;
			}
			GridRules copy = Clone(rules);
			copy.GridId = isCore ? construct.Key : target;
			s_settings.Grids.Add(copy);
			s_gridRules[copy.GridId] = copy;
			gridRestored = true;
		}
		if (restored == 0 && !gridRestored)
		{
			return 0;
		}
		// The earlier copy's snapshot would show as a second grid of the same name in All grids.
		foreach (long old in gridMap.Keys)
		{
			if (s_grids.TryGetValue(old, out GridSnapshot snapshot) && old != construct.Key)
			{
				s_grids.Remove(old);
				s_gridsDirty = true;
			}
		}
		SaveSettings();
		string text = $"Restored settings for {restored} block(s){(gridRestored ? " and the grid settings" : "")} on {construct.MainGrid.CustomName}: it was pasted back with new ids (an admin's !fixship, a blueprint)";
		construct.AddLog(text);
		MyLog.Default.WriteLineAndConsole("[SSM] " + text);
		Notices.Show(Notices.Restored(construct.MainGrid.CustomName), 8000);
		return restored;
	}

	private static IMyTerminalBlock BlockAt(IMyCubeGrid grid, BlockPlace place)
	{
		IMyTerminalBlock block = grid.GetCubeBlock(new Vector3I(place.X, place.Y, place.Z))?.FatBlock as IMyTerminalBlock;
		return block != null && block.Position == new Vector3I(place.X, place.Y, place.Z) && block.BlockDefinition.ToString() == place.Type ? block : null;
	}

	/// <summary>Share of the earlier snapshot's blocks (by name and type) found among the blocks now, counting repeats.</summary>
	private static double Similarity(List<BlockSnapshot> old, List<IMyTerminalBlock> now)
	{
		if (old.Count == 0 || now.Count == 0 || Math.Min(old.Count, now.Count) < ReattachShare * Math.Max(old.Count, now.Count))
		{
			return 0.0;
		}
		Dictionary<string, int> counts = new Dictionary<string, int>();
		foreach (IMyTerminalBlock block in now)
		{
			string key = block.CustomName + "|" + block.DefinitionDisplayNameText;
			counts.TryGetValue(key, out int count);
			counts[key] = count + 1;
		}
		int matched = 0;
		foreach (BlockSnapshot block in old)
		{
			string key = block.Name + "|" + block.Type;
			if (counts.TryGetValue(key, out int count) && count > 0)
			{
				counts[key] = count - 1;
				matched++;
			}
		}
		return (double)matched / old.Count;
	}

	private static Dictionary<string, T> Unique<T>(IEnumerable<T> items, Func<T, string> key)
	{
		Dictionary<string, T> result = new Dictionary<string, T>();
		HashSet<string> repeated = new HashSet<string>();
		foreach (T item in items)
		{
			string k = key(item);
			if (repeated.Contains(k))
			{
				continue;
			}
			if (result.ContainsKey(k))
			{
				result.Remove(k);
				repeated.Add(k);
				continue;
			}
			result[k] = item;
		}
		return result;
	}

	// ---- Daily backups ----

	private static string BackupFileName(int slot) => $"{FilePrefix}{s_world}_Settings.backup{slot}.xml";

	/// <summary>
	/// Once a day, on loading a world whose settings file loaded, keeps a copy of it: backup1 is the newest, up to
	/// <see cref="BackupCount"/>. The copies are written in the background.
	/// </summary>
	private static void Backup()
	{
		string today = DateTime.Now.ToString("yyyy-MM-dd");
		if (s_settings.BackupDay == today)
		{
			return;
		}
		string xml;
		try
		{
			xml = MyAPIGateway.Utilities.SerializeToXML(s_settings);
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] Could not back up settings: {e}");
			return;
		}
		string[] names = Enumerable.Range(1, BackupCount).Select(BackupFileName).ToArray();
		long sequence = ++s_saveSequence;
		MyAPIGateway.Parallel.StartBackground(() =>
		{
			try
			{
				for (int i = names.Length - 1; i > 0; i--)
				{
					if (PluginStorage.FileExists(names[i - 1], typeof(Store)))
					{
						string text;
						using (TextReader reader = PluginStorage.Read(names[i - 1], typeof(Store)))
						{
							text = reader.ReadToEnd();
						}
						Write(names[i], text, sequence);
					}
				}
				Write(names[0], xml, sequence);
			}
			catch (Exception e)
			{
				MyLog.Default.WriteLineAndConsole($"[SSM] Could not back up settings: {e}");
			}
		});
		s_settings.BackupDay = today;
		SaveSettings();
	}

	// ---- Copy and paste settings ----

	/// <summary>
	/// Saves the loaded grid's own settings (its blocks, its displays and its grid settings, not docked ships') to
	/// one file shared by all worlds. Returns how many blocks were copied, or -1 when it couldn't be saved.
	/// </summary>
	public static int CopySettings(Construct construct)
	{
		SettingsCopy copy = new SettingsCopy { GridName = construct.MainGrid.CustomName, SavedUtc = DateTime.UtcNow };
		List<long> core = construct.Units.TryGetValue(construct.CoreUnit, out List<long> ids) ? ids : new List<long>();
		GridRules rules = GridRules(construct.Key, core);
		copy.Grid = rules == null ? null : Clone(rules);
		HashSet<long> blocks = new HashSet<long>();
		foreach (LiveBlock live in construct.Blocks.Where(b => !b.Docked))
		{
			BlockRules own = BlockRules(live.Block.EntityId);
			if (own != null && !own.IsEmpty)
			{
				BlockRules c = Clone(own);
				c.Place = PlaceOf(live.Block);
				copy.Blocks.Add(c);
				blocks.Add(live.Block.EntityId);
			}
			foreach (DisplayRule display in s_settings.Displays.Where(d => d.BlockId == live.Block.EntityId))
			{
				DisplayRule c = Clone(display);
				c.Place = PlaceOf(live.Block);
				if (c.SourceGrid == construct.Key)
				{
					c.SourceGrid = 0;
				}
				copy.Displays.Add(c);
				blocks.Add(live.Block.EntityId);
			}
		}
		try
		{
			string xml = MyAPIGateway.Utilities.SerializeToXML(copy);
			long sequence = ++s_saveSequence;
			Write(CopyFileName, xml, sequence);
			return blocks.Count;
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] Could not save copied settings: {e}");
			return -1;
		}
	}

	/// <summary>The settings saved with Copy settings, or null.</summary>
	public static SettingsCopy CopiedSettings() => Read<SettingsCopy>(CopyFileName);

	/// <summary>
	/// Puts copied settings on the loaded grid: each block's onto the block at the same place (grid name, position,
	/// type; the copied main grid's onto this main grid whatever its name), replacing that block's own, and the grid
	/// settings over this grid's. Returns how many of the copied blocks found their place.
	/// </summary>
	public static int PasteSettings(Construct construct, SettingsCopy copy, out int total)
	{
		HashSet<string> placesCopied = new HashSet<string>(copy.Blocks.Select(b => b.Place).Concat(copy.Displays.Select(d => d.Place)).Where(p => p != null).Select(p => $"{p.GridName}|{p.X},{p.Y},{p.Z}"));
		total = placesCopied.Count;
		Dictionary<string, IMyTerminalBlock> placed = new Dictionary<string, IMyTerminalBlock>();
		IMyTerminalBlock Find(BlockPlace place)
		{
			if (place == null)
			{
				return null;
			}
			string key = $"{place.GridName}|{place.X},{place.Y},{place.Z}";
			if (placed.TryGetValue(key, out IMyTerminalBlock done))
			{
				return done;
			}
			IMyCubeGrid grid = place.GridName == copy.GridName ? construct.MainGrid : null;
			if (grid == null)
			{
				List<IMyCubeGrid> named = construct.Grids.Where(g => g.CustomName == place.GridName && construct.Units.TryGetValue(construct.CoreUnit, out List<long> ids) && ids.Contains(g.EntityId)).ToList();
				grid = named.Count == 1 ? named[0] : null;
			}
			IMyTerminalBlock block = grid == null ? null : BlockAt(grid, place);
			placed[key] = block;
			return block;
		}
		HashSet<long> pasted = new HashSet<long>();
		foreach (BlockRules rules in copy.Blocks)
		{
			IMyTerminalBlock block = Find(rules.Place);
			if (block == null)
			{
				continue;
			}
			if (s_blockRules.TryGetValue(block.EntityId, out BlockRules old))
			{
				s_settings.Blocks.Remove(old);
			}
			BlockRules c = Clone(rules);
			c.BlockId = block.EntityId;
			c.Place = PlaceOf(block);
			s_settings.Blocks.Add(c);
			s_blockRules[c.BlockId] = c;
			pasted.Add(block.EntityId);
		}
		foreach (DisplayRule display in copy.Displays)
		{
			IMyTerminalBlock block = Find(display.Place);
			if (block == null)
			{
				continue;
			}
			s_settings.Displays.RemoveAll(d => d.BlockId == block.EntityId && d.Surface == display.Surface);
			DisplayRule c = Clone(display);
			c.BlockId = block.EntityId;
			c.Place = PlaceOf(block);
			s_settings.Displays.Add(c);
			pasted.Add(block.EntityId);
		}
		if (copy.Grid != null)
		{
			List<long> core = construct.Units.TryGetValue(construct.CoreUnit, out List<long> ids) ? ids : new List<long>();
			HashSet<long> mine = new HashSet<long>(core) { construct.Key };
			s_settings.Grids.RemoveAll(r => mine.Contains(r.GridId));
			foreach (long id in mine)
			{
				s_gridRules.Remove(id);
			}
			GridRules c = Clone(copy.Grid);
			c.GridId = construct.Key;
			s_settings.Grids.Add(c);
			s_gridRules[c.GridId] = c;
		}
		SaveSettings();
		return pasted.Count;
	}
}
