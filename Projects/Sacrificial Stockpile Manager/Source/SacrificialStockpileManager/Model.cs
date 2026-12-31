using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using VRageMath;

namespace SacrificialStockpileManager;

/// <summary>What the player chose for a block. Auto picks by block type (see <see cref="Effective"/>).</summary>
public enum BlockRole
{
	Auto,
	Storage,
	Intake,
	Stock,
	Manual
}

/// <summary>How the stock engine treats a block once Auto is resolved.</summary>
public enum Effective
{
	/// <summary>General or sorted storage: a source and a destination.</summary>
	Storage,
	/// <summary>Only emptied into storage (connectors, collectors).</summary>
	Intake,
	/// <summary>Holds only its limited items, kept between min and max; everything else is moved out.</summary>
	Stock,
	/// <summary>Machines, cockpits, turrets and so on: left alone except for their own limits (and output draining).</summary>
	Machine,
	/// <summary>Player only: never touched.</summary>
	Manual
}

public enum BlockKind
{
	Cargo,
	Connector,
	Collector,
	Assembler,
	SurvivalKit,
	Refinery,
	Reactor,
	GasGenerator,
	GasTank,
	Cockpit,
	Tool,
	Weapon,
	Display,
	Other
}

/// <summary>
/// One item of a bill of materials added to a block's minimums. Added on top of the player's own minimum, never lowering it.
/// Fill once: when the block holds it, the line is Done: no longer refilled, but what's there stays protected until it's
/// taken out, then the line goes. Keep stocked: it stays a minimum until removed.
/// </summary>
public class BillLine
{
	public string Item;

	public double Amount;

	/// <summary>Keep stocked; false is Fill once.</summary>
	public bool Keep;

	/// <summary>Fill once only: the block held it once, so it isn't refilled.</summary>
	public bool Done;

	/// <summary>What it was for, e.g. "3 x Prototech Drill, 1 x Small Reactor" or "Tally: hangar bill".</summary>
	public string Source;
}

/// <summary>A minimum and/or maximum for one item. -1 means not set. For grid quotas only Min is used.</summary>
public class ItemLimit
{
	public string Item;

	public double Min = -1.0;

	public double Max = -1.0;

	public bool HasMin => Min >= 0.0;

	public bool HasMax => Max >= 0.0;

	/// <summary>
	/// Quotas only: magazines per weapon (Weapons view). When set, <see cref="Min"/> and <see cref="Max"/> are worked out
	/// from the unit's weapon count after every refresh (<see cref="WeaponAmmo"/>); -1 = not set.
	/// </summary>
	[System.ComponentModel.DefaultValue(-1.0)]
	public double PerWeaponMin = -1.0;

	[System.ComponentModel.DefaultValue(-1.0)]
	public double PerWeaponMax = -1.0;

	public bool PerWeapon => PerWeaponMin >= 0.0 || PerWeaponMax >= 0.0;
}

/// <summary>The player's settings for one block, keyed by its entity id.</summary>
public class BlockRules
{
	public long BlockId;

	public BlockRole Role;

	/// <summary>Categories (e.g. "Ingot") and item keys (e.g. "Ingot/Iron") this block is a sort target for.</summary>
	public List<string> Accept = new List<string>();

	public List<ItemLimit> Limits = new List<ItemLimit>();

	/// <summary>Minimums added with Add block materials (or a bill from another plugin), kept apart from <see cref="Limits"/> so they can be removed as a set.</summary>
	public List<BillLine> Bill = new List<BillLine>();

	/// <summary>Fill priority for storage: among blocks that accept an item equally well, a higher number fills first.</summary>
	public int Priority;

	/// <summary>Where the block was when last seen, so the rules find it again after the grid is pasted back with new ids.</summary>
	public BlockPlace Place;

	public bool IsEmpty => Role == BlockRole.Auto && Accept.Count == 0 && Limits.Count == 0 && Priority == 0 && (Bill == null || Bill.Count == 0);

	public ItemLimit Limit(string item)
	{
		return Limits.FirstOrDefault(l => l.Item == item);
	}
}

/// <summary>Limits that apply to every block of one type on a grid.</summary>
public class TypeLimits
{
	public BlockKind Kind;

	public List<ItemLimit> Limits = new List<ItemLimit>();

	public ItemLimit Limit(string item)
	{
		return Limits.FirstOrDefault(l => l.Item == item);
	}
}

/// <summary>An LCD surface that shows one of the plugin's pages.</summary>
public class DisplayRule
{
	public long BlockId;

	public int Surface;

	public string Page;

	/// <summary>Key of the grid whose data is shown; 0 = the grid the display is on.</summary>
	public long SourceGrid;

	/// <summary>Where the block was when last seen (see <see cref="BlockRules.Place"/>).</summary>
	public BlockPlace Place;
}

/// <summary>Settings for a whole ship or station, keyed by the entity id of one of its grids.</summary>
public class GridRules
{
	public long GridId;

	/// <summary>Master switch for moving items. Off by default: nothing moves until the player switches it on.</summary>
	public bool Automation;

	public bool Autocraft;

	/// <summary>
	/// Keep production blocks clear: empty refinery and assembler output into storage, and take anything out of an
	/// assembler's input that its queue doesn't need. On by default (it still needs Automation).
	/// </summary>
	public bool DrainOutputs = true;

	public bool UseSurvivalKits;

	/// <summary>Disassemble what's above a quota's maximum, using one idle assembler at a time.</summary>
	public bool Disassemble;

	/// <summary>Take bottles that aren't full to a gas tank with Auto-Refill on, and put them back once full.</summary>
	public bool FillBottles;

	/// <summary>
	/// On the grid ships dock to: a few seconds after one of the player's ships locks a connector to it, run Unload
	/// docked ships for that ship, once per docking (see <see cref="DockUnload"/>). Off by default.
	/// </summary>
	public bool UnloadOnDock;

	/// <summary>On a ship: never unload it on dock, even where Unload on dock is on.</summary>
	public bool NeverUnloadOnDock;

	/// <summary>
	/// As a docked ship: only these leave it when it's unloaded (categories like "Ore" and item keys like "Ore/Ice", as in
	/// <see cref="BlockRules.Accept"/>). Empty: everything. Used by Unload on dock and Unload docked ships alike.
	/// </summary>
	public List<string> UnloadOnly = new List<string>();

	/// <summary>As the grid ships dock to: only these are taken from a docked ship when it's unloaded. Empty: everything.</summary>
	public List<string> TakeOnly = new List<string>();

	/// <summary>Whether an unload filter list lets the item through: an empty list lets everything through.</summary>
	public static bool Allows(List<string> list, string key)
	{
		return list == null || list.Count == 0 || list.Contains(key) || list.Contains(Items.Category(key).ToString());
	}

	/// <summary>Ore keys refineries work on first, highest priority first.</summary>
	public List<string> OrePriority = new List<string>();

	/// <summary>
	/// Also manage blocks that someone else owns (or nobody owns) but that are shared with this player. Off by
	/// default, so the plugin never takes from or fills a faction-mate's block on a shared grid.
	/// </summary>
	public bool IncludeShared;

	/// <summary>Limits for every block of a type on the grid (all reactors, all turrets...). A block's own limit for an item wins.</summary>
	public List<TypeLimits> TypeLimits = new List<TypeLimits>();

	public TypeLimits Type(BlockKind kind)
	{
		return TypeLimits.FirstOrDefault(t => t.Kind == kind);
	}

	public List<ItemLimit> Quotas = new List<ItemLimit>();

	/// <summary>
	/// Jobs (<see cref="ShepherdJob"/> names) the player keeps for Stockpile Manager while a SHEPHERD script runs on
	/// the grid. Every other job it does is left to it.
	/// </summary>
	public List<string> ShepherdMine = new List<string>();

	public ItemLimit Quota(string item)
	{
		return Quotas.FirstOrDefault(q => q.Item == item);
	}
}

public class SettingsFile
{
	/// <summary>Format version; see Store.Load for what changed. 0 in files written before it existed.</summary>
	public int Version;

	public List<BlockRules> Blocks = new List<BlockRules>();

	public List<GridRules> Grids = new List<GridRules>();

	public List<DisplayRule> Displays = new List<DisplayRule>();

	/// <summary>Assemblers the plugin switched to disassembly, so it can switch them back (and only those) when done.</summary>
	public List<long> Disassemblers = new List<long>();

	/// <summary>The day (yyyy-MM-dd) the last daily backup of this file was made; see Store.Backup.</summary>
	public string BackupDay;
}

/// <summary>
/// What a block looked like when the grid was last loaded. Never changed once built, so saving can serialise it
/// on a background thread.
/// </summary>
public class BlockSnapshot
{
	public long Id;

	public string Name;

	public string Type;

	public BlockKind Kind;

	public bool Enabled = true;

	public bool Functional = true;

	/// <summary>Litres used and available, over all of the block's inventories.</summary>
	public double Volume;

	public double MaxVolume;

	/// <summary>Contents of the main (input) inventory, <see cref="Items.Encode"/> format.</summary>
	public string Items;

	/// <summary>Contents of a machine's output inventory, if it has one.</summary>
	public string Output;

	/// <summary>Short live state, e.g. "Iron Ore" for a refinery or "Steel Plate x40, Motor x8" for an assembler queue.</summary>
	public string Status;

	public int Surfaces;

	/// <summary>On a grid docked by connector rather than part of the ship or station itself.</summary>
	public bool Docked;

	/// <summary>Owned by someone else (or nobody) and the grid doesn't include shared blocks: the plugin leaves it alone.</summary>
	public bool NotYours;

	/// <summary>
	/// Which mechanical group (the grid itself, or one docked ship) the block is on: the lowest entity id among that
	/// group's grids. Quotas and assemblers are worked out per group, so a docked ship keeps its own.
	/// </summary>
	public long Unit;

	/// <summary>For assemblers: the shared assembler mode (Main, Coop, Manual), or null when not set.</summary>
	public string AssemblerMode;

	private Dictionary<string, double> _items;

	private Dictionary<string, double> _output;

	// Worked out from Items and Output; the XML keeps only those strings (XmlSerializer can't write dictionaries).
	[XmlIgnore]
	public Dictionary<string, double> ItemAmounts => _items ??= SacrificialStockpileManager.Items.Decode(Items);

	[XmlIgnore]
	public Dictionary<string, double> OutputAmounts => _output ??= SacrificialStockpileManager.Items.Decode(Output);

	public bool HasInventory => MaxVolume > 0.0 || !string.IsNullOrEmpty(Items) || !string.IsNullOrEmpty(Output);

	public double Fill => MaxVolume > 0.0 ? Volume / MaxVolume : 0.0;
}

/// <summary>A ship or station (grids sharing one terminal system), as last seen.</summary>
public class GridSnapshot
{
	public long Key;

	public string Name;

	public List<long> GridIds = new List<long>();

	/// <summary>
	/// The grids of the ship or station itself (its mechanical group), without ships docked to it. Its settings are
	/// looked up only among these, so a docked ship's settings are never applied to the station, or the other way.
	/// </summary>
	public List<long> CoreGridIds = new List<long>();

	public bool IsStation;

	public double X;

	public double Y;

	public double Z;

	public DateTime LastSeenUtc;

	public int BlockCount;

	public List<BlockSnapshot> Blocks = new List<BlockSnapshot>();

	/// <summary>Ships docked to it by connector when it was last seen. Their blocks are in <see cref="Blocks"/> too.</summary>
	public List<DockedShip> DockedShips = new List<DockedShip>();

	/// <summary>
	/// Set on the view of one docked ship (see <see cref="ForDockedShip"/>): the snapshot of the grid it's docked to.
	/// Such a view isn't stored; it's made from that snapshot whenever it's needed.
	/// </summary>
	[XmlIgnore]
	public GridSnapshot DockedTo;

	/// <summary>For the view of a docked ship: its unit (see <see cref="BlockSnapshot.Unit"/>).</summary>
	[XmlIgnore]
	public long Unit;

	private Dictionary<string, double> _totals;

	public Vector3D Position => new Vector3D(X, Y, Z);

	/// <summary>A view of one docked ship: only its own blocks, keyed by its main grid like the ship is when undocked.</summary>
	public GridSnapshot ForDockedShip(DockedShip ship)
	{
		return new GridSnapshot
		{
			Key = ship.Key,
			Name = ship.Name,
			GridIds = ship.GridIds.ToList(),
			CoreGridIds = ship.GridIds.ToList(),
			IsStation = false,
			X = X,
			Y = Y,
			Z = Z,
			LastSeenUtc = LastSeenUtc,
			BlockCount = ship.BlockCount,
			Blocks = Blocks.Where(b => b.Unit == ship.Unit).ToList(),
			DockedTo = this,
			Unit = ship.Unit
		};
	}

	/// <summary>Every item on the grid, all inventories included.</summary>
	[XmlIgnore]
	public Dictionary<string, double> Totals
	{
		get
		{
			if (_totals == null)
			{
				_totals = new Dictionary<string, double>();
				foreach (BlockSnapshot block in Blocks)
				{
					Add(_totals, block.ItemAmounts);
					Add(_totals, block.OutputAmounts);
				}
			}
			return _totals;
		}
	}

	public BlockSnapshot Block(long id)
	{
		return Blocks.FirstOrDefault(b => b.Id == id);
	}

	private static void Add(Dictionary<string, double> totals, Dictionary<string, double> amounts)
	{
		foreach (KeyValuePair<string, double> entry in amounts)
		{
			totals.TryGetValue(entry.Key, out double existing);
			totals[entry.Key] = existing + entry.Value;
		}
	}
}

/// <summary>A ship docked by connector to a grid, as part of that grid's snapshot.</summary>
public class DockedShip
{
	/// <summary>The ship's main grid: the key its own snapshot has once it undocks.</summary>
	public long Key;

	/// <summary>Its unit (see <see cref="BlockSnapshot.Unit"/>).</summary>
	public long Unit;

	public string Name;

	public List<long> GridIds = new List<long>();

	public int BlockCount;
}

/// <summary>Settings for the plugin itself, the same in every world.</summary>
public class PreferencesFile
{
	/// <summary>How much Stockpile Manager says in chat: Off, Quiet, Normal or Chatty.</summary>
	public string Personality = "Normal";

	/// <summary>The name its chat lines show under; blank for its own name, Stockpile Manager.</summary>
	public string DisplayName = "";
}

public class GridsFile
{
	public List<GridSnapshot> Grids = new List<GridSnapshot>();
}

/// <summary>
/// Where a block with settings was: its grid (id and name), its position in the grid and its block type. A grid
/// pasted back (an admin's !fixship, a blueprint) gets new ids but keeps its name and block positions, so this lets
/// the settings find their blocks again (see Store.Reattach).
/// </summary>
public class BlockPlace
{
	public long GridId;

	public string GridName;

	public int X;

	public int Y;

	public int Z;

	/// <summary>The block's definition id, e.g. MyObjectBuilder_CargoContainer/LargeBlockLargeContainer.</summary>
	public string Type;

	public bool Same(BlockPlace other) => other != null && other.GridId == GridId && other.GridName == GridName && other.X == X && other.Y == Y && other.Z == Z && other.Type == Type;
}

/// <summary>One grid's settings copied with Copy settings, to put on the same or another grid with Paste settings.</summary>
public class SettingsCopy
{
	public string GridName;

	public DateTime SavedUtc;

	public GridRules Grid;

	public List<BlockRules> Blocks = new List<BlockRules>();

	public List<DisplayRule> Displays = new List<DisplayRule>();
}
