using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Gui;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using TimShared;
using VRageMath;
using IngameSurfaceProvider = Sandbox.ModAPI.Ingame.IMyTextSurfaceProvider;

namespace SacrificialStockpileManager;

/// <summary>
/// Finds the player's ships and stations, keeps their snapshots fresh while they're loaded, and runs the stock
/// engine and autocraft on them. Runs on the client only; every change goes through the same server requests
/// the terminal uses.
/// </summary>
[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
public class SsmSession : MySessionComponentBase
{
	public const string ChatSender = "SSM";

	private const string ChatCommand = "/ssm";

	private const string MenuActionId = "SacrificialStockpileManager_OpenMenu";

	/// <summary>Ticks between the starts of two passes looking for the player's grids.</summary>
	private const int DiscoveryIntervalTicks = 300;

	/// <summary>Grids checked per tick during a pass, so big worlds don't stall a frame.</summary>
	private const int GridsPerTick = 25;

	/// <summary>Ticks between steps; each step handles at most one construct.</summary>
	private const int StepTicks = 10;

	private const double RefreshSeconds = 3.0;

	/// <summary>The construct open in the menu refreshes faster so the tables feel live.</summary>
	private const double ViewedRefreshSeconds = 1.0;

	private const double EngineSeconds = 3.0;

	private const double CraftSeconds = 5.0;

	private const int DisplayTicks = 30;

	private const int SaveTicks = 60 * 120;

	/// <summary>Name shown in chat for the plugin's in-character lines (Shared/Personality.cs).</summary>
	private const string CharacterName = "Stockpile Manager";

	/// <summary>The guest voice for a SHEPHERD script found on a grid ([Shepherd (SSM):key] lines in Personality.txt).</summary>
	internal const string ShepherdGuest = "Shepherd (SSM)";

	/// <summary>Storage at least this full counts as full, for the containers_full line.</summary>
	private const double FullFill = 0.98;

	/// <summary>An automatic pass has to move at least this many items to be worth a sorted line (Sort now always is).</summary>
	private const double SortedWorthSaying = 100.0;

	internal static SsmSession Instance { get; private set; }

	internal static double Now => MyAPIGateway.Session?.ElapsedPlayTime.TotalSeconds ?? 0.0;

	/// <summary>Key of the grid shown in the menu, if it's open.</summary>
	internal long ViewedKey;

	/// <summary>Goes up when the set of loaded constructs changes.</summary>
	internal int ConstructsVersion { get; private set; }

	private readonly Dictionary<IMyGridTerminalSystem, Construct> _constructs = new Dictionary<IMyGridTerminalSystem, Construct>();

	private readonly List<Construct> _list = new List<Construct>();

	private readonly List<IMyCubeGrid> _pendingGrids = new List<IMyCubeGrid>();

	private readonly Dictionary<IMyGridTerminalSystem, List<IMyCubeGrid>> _found = new Dictionary<IMyGridTerminalSystem, List<IMyCubeGrid>>();

	private int _pendingIndex = -1;

	private int _tick;

	private int _nextDiscoveryTick;

	private int _stepCursor;

	private IMyTerminalAction _menuAction;

	private const string SortActionId = "SacrificialStockpileManager_SortNow";

	private const string UnloadActionId = "SacrificialStockpileManager_UnloadDocked";

	private IMyTerminalAction _sortAction;

	private IMyTerminalAction _unloadAction;

	private bool _started;

	internal IReadOnlyList<Construct> Constructs => _list;

	public override void BeforeStart()
	{
		try
		{
			if (MyAPIGateway.Utilities.IsDedicated)
			{
				return;
			}
			Instance = this;
			Store.Load();
			ShepherdLink.Reset();
			DockUnload.Reset();
			WeaponAmmo.Load();
			_menuAction = new MyTerminalAction<MyTerminalBlock>(MenuActionId, new StringBuilder("Stockpile Manager"), block => OpenMenu(block), "Textures\\GUI\\Icons\\Actions\\Start.dds")
			{
				ValidForGroups = false
			};
			_sortAction = new MyTerminalAction<MyTerminalBlock>(SortActionId, new StringBuilder("Stockpile Manager: Sort now"), block => SortFromToolbar(block, unload: false), "Textures\\GUI\\Icons\\Actions\\Start.dds")
			{
				ValidForGroups = false
			};
			_unloadAction = new MyTerminalAction<MyTerminalBlock>(UnloadActionId, new StringBuilder("Stockpile Manager: Unload docked ships"), block => SortFromToolbar(block, unload: true), "Textures\\GUI\\Icons\\Actions\\Start.dds")
			{
				ValidForGroups = false
			};
			MyAPIGateway.TerminalControls.CustomActionGetter += CustomActionGetter;
			MyAPIGateway.Utilities.MessageEntered += OnMessageEntered;
			PluginSwitcher.Register("Stockpile Manager", () => OpenMenu(null));
			BillApi.Register();
			Personality.Level = Store.Chattiness;
			// The name the player chose for the character; it can also be changed from Wilson's window.
			Personality.DisplayName = Store.DisplayName;
			Personality.Changed += OnPersonalityChanged;
			Personality.Register(CharacterName);
			// Slate gray, Shepherd's colour in chat (listed in Shared/README.md).
			Personality.SetGuestColor(ShepherdGuest, new Color(112, 128, 144));
			_started = true;
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] BeforeStart failed: {ex}");
		}
	}

	protected override void UnloadData()
	{
		// Every handler is removed whether or not BeforeStart got to the end: a start that failed halfway can leave
		// some subscribed, and unsubscribing something that was never added does nothing.
		Detach(() => MyAPIGateway.TerminalControls.CustomActionGetter -= CustomActionGetter);
		Detach(() => MyAPIGateway.Utilities.MessageEntered -= OnMessageEntered);
		Detach(() => Personality.Changed -= OnPersonalityChanged);
		Detach(PluginSwitcher.Unregister);
		Detach(Personality.Unregister);
		Detach(BillApi.Unregister);
		Detach(ShepherdExport.Reset);
		Detach(SsmScreen.ForgetOpen);
		Detach(Items.ResetCaches);
		Detach(BlockBill.ResetCaches);
		Detach(DockUnload.Reset);
		Detach(WeaponAmmo.Unload);
		if (_started)
		{
			// Only saved after a complete start, so a failed load can't overwrite the stored settings.
			Detach(Store.Unload);
		}
		_started = false;
		Instance = null;
	}

	private static void Detach(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] Unload: {ex.Message}");
		}
	}

	public override void UpdateAfterSimulation()
	{
		if (!_started || MyAPIGateway.Session?.Player == null)
		{
			return;
		}
		_tick++;
		try
		{
			StepDiscovery();
			if (_tick % StepTicks == 0)
			{
				StepConstruct();
			}
			if (_tick % DisplayTicks == 5)
			{
				Displays.Update(this);
			}
			if (_tick % SaveTicks == 0)
			{
				Store.SaveGridsIfDirty();
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] Update: {ex}");
		}
	}

	// ---- Menu, toolbar action and chat command ----

	private void CustomActionGetter(IMyTerminalBlock block, List<IMyTerminalAction> actions)
	{
		try
		{
			if ((block.HasInventory || (block is IngameSurfaceProvider provider && provider.SurfaceCount > 0)) && block.HasLocalPlayerAccess() && !actions.Contains(_menuAction))
			{
				actions.Add(_menuAction);
				actions.Add(_sortAction);
				actions.Add(_unloadAction);
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[SSM] CustomActionGetter: {ex}");
		}
	}

	private void OnMessageEntered(string messageText, ref bool sendToOthers)
	{
		string[] words = (messageText ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0 || !words[0].Equals(ChatCommand, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		sendToOthers = false;
		string command = words.Length > 1 ? words[1].ToLowerInvariant() : "";
		switch (command)
		{
		case "":
			OpenMenu(null);
			break;
		case "name":
			// Everything after "/ssm name", spaces and capitals kept; blank goes back to the character's own name.
			string rest = (messageText ?? "").Trim();
			int at = rest.IndexOf(words[1], ChatCommand.Length, StringComparison.OrdinalIgnoreCase) + words[1].Length;
			SetDisplayName(rest.Substring(Math.Min(at, rest.Length)));
			MyAPIGateway.Utilities.ShowMessage(ChatSender, $"Chat name: {Personality.DisplayName}.");
			break;
		case "sort":
		case "unload":
			RefreshNow();
			Construct construct = CurrentConstruct();
			if (construct == null)
			{
				MyAPIGateway.Utilities.ShowMessage(ChatSender, "None of your grids is loaded near you.");
				break;
			}
			StartOneShot(construct, command == "unload");
			break;
		default:
			MyAPIGateway.Utilities.ShowMessage(ChatSender, "/ssm opens the menu. /ssm sort sorts the grid you're on now. /ssm unload empties ships docked to it into its storage. /ssm name <name> renames Stockpile Manager in chat (blank resets).");
			break;
		}
	}

	private void SortFromToolbar(IMyTerminalBlock block, bool unload)
	{
		if (MyAPIGateway.Session?.Player == null)
		{
			return;
		}
		Construct construct = ConstructOf(block);
		if (construct == null)
		{
			RefreshNow();
			construct = ConstructOf(block);
		}
		if (construct == null)
		{
			Notices.Show(Notices.NotYourGrid(), 3000, MyFontEnum.Red);
			return;
		}
		StartOneShot(construct, unload);
	}

	/// <summary>Starts a Sort now or Unload docked ships. When the unload goes to SHEPHERD's unloadShip, returns what to tell the player, else null.</summary>
	internal string StartOneShot(Construct construct, bool unload)
	{
		string name = construct.MainGrid?.CustomName ?? "grid";
		if (unload)
		{
			if (!construct.Blocks.Any(b => b.Docked && !b.NotYours))
			{
				Notices.Show(Notices.NoShipDocked(), 3000, MyFontEnum.Red);
				return null;
			}
			string notice = null;
			GridRules gridRules = Store.GridRules(construct.Snapshot);
			if (construct.Shepherd?.TakesUnload(gridRules) == true && DockUnload.Filtered(construct, gridRules, construct.Units.Keys.Where(u => u != construct.CoreUnit)))
			{
				// SHEPHERD's unloadShip empties every docked ship whole: it can't keep to an unload filter.
				construct.AddLog("Unload docked ships: not run, an unload filter is set and SHEPHERD's unloadShip can't filter");
				Notices.Show(Notices.ShepherdNotRun(), 6000, MyFontEnum.Red);
				return "Not unloaded: an unload filter is set (Unload filter view), and SHEPHERD's unloadShip can't filter. Clear the filter, or use SHEPHERD's reserves and categories.";
			}
			string shepherd = construct.Shepherd?.RunUnloadShip(construct, Store.GridRules(construct.Snapshot), Now, out notice);
			if (shepherd != null)
			{
				bool failed = shepherd.StartsWith("Not", StringComparison.Ordinal);
				notice ??= Notices.ShepherdUnloading();
				Notices.Show(notice, failed ? 6000 : 3000, failed ? MyFontEnum.Red : MyFontEnum.White);
				// The full sentence goes to the Log view; the window's one-line status gets the short notice.
				if (!failed)
				{
					// (A failure has already logged its reason.)
					construct.AddLog("Unload docked ships: " + shepherd);
				}
				// No [SHEPHERD] panel: every SHEPHERD block was run. A second short notice suggests the panel.
				if (Notices.IsRanAll(notice))
				{
					Notices.Show(Notices.ShepherdPanelHint(), 6000);
					return Notices.ForWindow(notice) + " Name an LCD [SHEPHERD] so it runs only the leader.";
				}
				return Notices.ForWindow(notice);
			}
			UnloadDocked(construct);
			Notices.Show(Notices.Unloading(name), 3000);
		}
		else
		{
			SortNow(construct);
			Notices.Show(Notices.Sorting(name), 3000);
		}
		return null;
	}

	/// <summary>
	/// Opens the window on a block's Add block materials view with a bill in the preview (from <see cref="BillApi"/>).
	/// Returns why it couldn't, or null.
	/// </summary>
	internal string OpenBill(IMyTerminalBlock block, Dictionary<string, double> items, bool keep, string source)
	{
		RefreshNow();
		Construct construct = ConstructOf(block);
		LiveBlock live = construct?.Find(block.EntityId);
		if (live == null)
		{
			return $"{block.CustomName} isn't on one of your loaded grids.";
		}
		if (live.NotYours)
		{
			return $"{block.CustomName} isn't yours, so Stockpile Manager won't stock it.";
		}
		// A block on a docked ship opens on the ship's own view.
		long gridKey = live.Unit == construct.CoreUnit ? construct.Key : construct.Snapshot?.DockedShips?.FirstOrDefault(d => d.Unit == live.Unit)?.Key ?? construct.Key;
		SsmScreen.PrepareBill(gridKey, block.EntityId, items, keep, source);
		MyGuiSandbox.AddScreen(new SsmScreen(gridKey, null));
		return null;
	}

	internal void OpenMenu(IMyTerminalBlock fromBlock)
	{
		if (MyAPIGateway.Session?.Player == null)
		{
			return;
		}
		try
		{
			RefreshNow();
			long gridKey = PickGrid(fromBlock);
			MyGuiSandbox.AddScreen(new SsmScreen(gridKey, fromBlock));
			Personality.Say("menu_opened");
		}
		catch (Exception ex)
		{
			MyAPIGateway.Utilities.ShowMessage(ChatSender, "Could not open the menu: " + ex.Message);
			MyLog.Default.WriteLineAndConsole($"[SSM] {ex}");
		}
	}

	/// <summary>The grid to show first: the block's, else the one the player controls, else the nearest loaded one.</summary>
	private long PickGrid(IMyTerminalBlock fromBlock)
	{
		Construct construct = fromBlock != null ? ConstructOf(fromBlock) : null;
		if (construct == null && MyAPIGateway.Session.Player.Controller?.ControlledEntity?.Entity is IMyCubeBlock controlled)
		{
			construct = ConstructOf(controlled);
		}
		if (construct == null)
		{
			Vector3D position = MyAPIGateway.Session.Player.GetPosition();
			construct = _list.Where(c => c.Snapshot != null).OrderBy(c => Vector3D.DistanceSquared(position, c.Snapshot.Position)).FirstOrDefault();
		}
		return construct?.Key ?? 0;
	}

	// ---- Lookups ----

	internal Construct ConstructOf(IMyCubeBlock block)
	{
		if (block?.CubeGrid == null)
		{
			return null;
		}
		IMyGridTerminalSystem terminal = MyAPIGateway.TerminalActionsHelper.GetTerminalSystemForGrid(block.CubeGrid);
		return terminal != null && _constructs.TryGetValue(terminal, out Construct construct) ? construct : null;
	}

	/// <summary>The loaded construct with this key, or the one a ship with this key is docked to.</summary>
	internal Construct FindConstruct(long key)
	{
		return key == 0 ? null : _list.FirstOrDefault(c => c.Key == key) ?? _list.FirstOrDefault(c => c.Snapshot?.DockedShips?.Any(d => d.Key == key) == true);
	}

	// ---- Discovery ----

	/// <summary>Finds grids and refreshes every construct at once (used when the menu opens or on Rescan).</summary>
	internal void RefreshNow()
	{
		StartPass();
		foreach (IMyCubeGrid grid in _pendingGrids)
		{
			ScanGrid(grid);
		}
		FinishPass();
		foreach (Construct construct in _list)
		{
			RefreshConstruct(construct, Now);
		}
	}

	private void StepDiscovery()
	{
		if (_pendingIndex < 0)
		{
			if (_tick < _nextDiscoveryTick)
			{
				return;
			}
			StartPass();
		}
		int end = Math.Min(_pendingIndex + GridsPerTick, _pendingGrids.Count);
		for (int i = _pendingIndex; i < end; i++)
		{
			ScanGrid(_pendingGrids[i]);
		}
		_pendingIndex = end;
		if (_pendingIndex >= _pendingGrids.Count)
		{
			FinishPass();
		}
	}

	private void StartPass()
	{
		_pendingGrids.Clear();
		_found.Clear();
		MyAPIGateway.Entities.GetEntities(null, delegate (IMyEntity e)
		{
			if (e is IMyCubeGrid grid)
			{
				_pendingGrids.Add(grid);
			}
			return false;
		});
		_pendingIndex = 0;
	}

	private void ScanGrid(IMyCubeGrid grid)
	{
		// Skip closed grids, projections and build previews, and anything the player owns no part of.
		if (grid.Closed || !(grid is MyCubeGrid cubeGrid) || cubeGrid.Projector != null || cubeGrid.IsPreview)
		{
			return;
		}
		long identity = MyAPIGateway.Session.Player.IdentityId;
		if (!grid.SmallOwners.Contains(identity))
		{
			return;
		}
		IMyGridTerminalSystem terminal = MyAPIGateway.TerminalActionsHelper.GetTerminalSystemForGrid(grid);
		if (terminal == null)
		{
			return;
		}
		if (!_found.TryGetValue(terminal, out List<IMyCubeGrid> grids))
		{
			grids = new List<IMyCubeGrid>();
			_found[terminal] = grids;
		}
		grids.Add(grid);
	}

	private void FinishPass()
	{
		_pendingIndex = -1;
		_nextDiscoveryTick = _tick + DiscoveryIntervalTicks;
		bool changed = false;
		foreach (KeyValuePair<IMyGridTerminalSystem, List<IMyCubeGrid>> entry in _found)
		{
			List<IMyCubeGrid> grids = entry.Value.Where(g => !g.Closed).ToList();
			if (grids.Count == 0)
			{
				continue;
			}
			// Named after and keyed by a station if there is one (so a ship docked to a station is the docked one, and
			// "unload docked ships" always goes ship to station), else the biggest grid. Among stations, one that
			// already has settings leads, so connecting a bigger station doesn't hide them. Stable from pass to pass.
			IMyCubeGrid main = grids.OrderByDescending(g => g.IsStatic).ThenByDescending(g => g.IsStatic && Store.HasOwnGridRules(g.EntityId)).ThenByDescending(g => ((MyCubeGrid)g).BlocksCount).ThenBy(g => g.EntityId).First();
			if (!_constructs.TryGetValue(entry.Key, out Construct construct))
			{
				construct = new Construct { Terminal = entry.Key };
				_constructs[entry.Key] = construct;
				changed = true;
			}
			if (construct.Key != main.EntityId)
			{
				// A different ship or station now leads this terminal system (the game can reuse the object, and
				// docking switches the main grid): start fresh, so the old grid's snapshot, log, notes and quota
				// state don't carry over to it.
				if (construct.Key != 0)
				{
					construct = new Construct { Terminal = entry.Key };
					_constructs[entry.Key] = construct;
				}
				changed = true;
			}
			construct.Key = main.EntityId;
			construct.MainGrid = main;
			construct.Grids = grids;
			// Docking, undocking and merging change which grids share a terminal system: conveyor results from before
			// no longer apply, and the reach has to be looked at again.
			string signature = string.Join(",", grids.Select(g => g.EntityId).OrderBy(id => id));
			if (construct.GridSignature != signature)
			{
				if (construct.GridSignature != null)
				{
					StockEngine.ForgetConnections();
				}
				construct.GridSignature = signature;
				construct.ReattachPending = true;
				construct.ReachChecked = double.MinValue;
			}
		}
		string outOfRange = null;
		foreach (IMyGridTerminalSystem gone in _constructs.Keys.Where(t => !_found.ContainsKey(t)).ToList())
		{
			// A grid that left the sync range is closed on this client. One that docked or merged isn't, and one
			// closed close by was more likely ground down or deleted.
			Construct construct = _constructs[gone];
			if (outOfRange == null && construct.MainGrid != null && construct.MainGrid.Closed && construct.Snapshot != null && FarAway(construct.Snapshot.Position))
			{
				outOfRange = construct.Snapshot.Name;
			}
			_constructs.Remove(gone);
			changed = true;
		}
		if (changed)
		{
			// A construct appeared, left or was renamed after a merge: forget the conveyor checks of the old layout.
			StockEngine.ForgetConnections();
		}
		if (outOfRange != null)
		{
			Personality.Say("grid_out_of_range", "grid", outOfRange);
		}
		if (changed)
		{
			_list.Clear();
			_list.AddRange(_constructs.Values.OrderBy(c => c.MainGrid.CustomName, StringComparer.OrdinalIgnoreCase));
			ConstructsVersion++;
		}
	}

	/// <summary>Renames the character in chat; null or blank goes back to "Stockpile Manager". Saved from <see cref="OnPersonalityChanged"/>.</summary>
	internal static void SetDisplayName(string name)
	{
		Personality.DisplayName = name;
	}

	/// <summary>Saves the chat name and level whenever either changes: from the chat dropdown, /ssm name or Wilson's window.</summary>
	private static void OnPersonalityChanged()
	{
		string name = Personality.DisplayName;
		Store.DisplayName = name == CharacterName ? "" : name;
		Store.Chattiness = Personality.Level;
		Store.SavePreferences();
	}

	/// <summary>True when a position is far enough from the player for a grid there to have left the sync range.</summary>
	private static bool FarAway(Vector3D position)
	{
		double sync = MyAPIGateway.Session?.SessionSettings?.SyncDistance ?? 3000;
		Vector3D player = MyAPIGateway.Session?.Player?.GetPosition() ?? Vector3D.Zero;
		return Vector3D.Distance(player, position) > sync * 0.5;
	}

	// ---- Work ----

	/// <summary>Handles the next construct that is due: refresh its snapshot, then run the engine and autocraft when their turn comes.</summary>
	private void StepConstruct()
	{
		if (_list.Count == 0)
		{
			return;
		}
		double now = Now;
		for (int i = 0; i < _list.Count; i++)
		{
			Construct construct = _list[(_stepCursor + i) % _list.Count];
			if (now < construct.NextRefresh)
			{
				continue;
			}
			_stepCursor = (_stepCursor + i + 1) % _list.Count;
			RefreshConstruct(construct, now);
			GridRules rules = Store.GridRules(construct.Snapshot);
			if (now >= construct.NextEngine)
			{
				RunEngine(construct, rules, now);
			}
			if (now >= construct.NextCraft)
			{
				construct.NextCraft = now + CraftSeconds;
				AutoCraft.Run(construct, now);
			}
			return;
		}
	}

	private void RefreshConstruct(Construct construct, double now)
	{
		if (construct.MainGrid == null || construct.MainGrid.Closed)
		{
			return;
		}
		construct.Refresh();
		CheckShepherd(construct);
		DockUnload.Check(this, construct, now);
		WeaponAmmo.Update(construct, now);
		bool viewed = construct.Key == ViewedKey || construct.Snapshot?.DockedShips?.Any(d => d.Key == ViewedKey) == true;
		construct.NextRefresh = now + (viewed ? ViewedRefreshSeconds : RefreshSeconds);
	}

	/// <summary>
	/// Chat lines about a SHEPHERD script on the grid: it speaks when it's found running (or starts again), and when
	/// its status screen shows something new that needs the player; Stockpile Manager speaks when it stops and the
	/// jobs come back to it.
	/// </summary>
	private static void CheckShepherd(Construct construct)
	{
		ShepherdLink shepherd = construct.Shepherd;
		bool active = shepherd?.Active == true;
		string grid = construct.Snapshot?.Name ?? "";
		ShepherdExport.CheckPending(construct, Now);
		// In learn mode its panel previews what it will save, a line per item as the player moves things: no chat then.
		if (shepherd?.Health == ShepherdPanel.Learning)
		{
			construct.ShepherdWasActive = active;
			return;
		}
		if (active && construct.ShepherdWasActive != true)
		{
			Personality.SayAs(ShepherdGuest, "found", "grid", grid);
		}
		else if (!active && construct.ShepherdWasActive == true)
		{
			Personality.Say("shepherd_stopped", "grid", grid);
		}
		bool firstLook = construct.ShepherdWasActive == null;
		construct.ShepherdWasActive = active;
		if (!active)
		{
			construct.ShepherdSeen.Clear();
			return;
		}
		// A standing-by panel only names the block that leads.
		if (shepherd.Health == ShepherdPanel.StandingBy)
		{
			return;
		}
		// Lines saying what it's doing right now aren't news; the rest are problems that need the player.
		foreach (string line in shepherd.Problems)
		{
			if (line.StartsWith("crafting ", StringComparison.Ordinal) || line.StartsWith("disassembling ", StringComparison.Ordinal) || line.StartsWith("refining ", StringComparison.Ordinal))
			{
				continue;
			}
			if (construct.ShepherdSeen.Add(line) && !firstLook)
			{
				Personality.SayAs(ShepherdGuest, "problem", "problem", line, "grid", grid);
			}
		}
		construct.ShepherdSeen.IntersectWith(shepherd.Problems);
	}

	/// <summary>Runs the engine on a construct straight away (after a settings change in the menu).</summary>
	internal void RunNow(Construct construct)
	{
		if (construct == null)
		{
			return;
		}
		double now = Now;
		RefreshConstruct(construct, now);
		GridRules rules = Store.GridRules(construct.Snapshot);
		RunEngine(construct, rules, now);
		construct.NextCraft = now + CraftSeconds;
		AutoCraft.Run(construct, now);
	}

	/// <summary>One stock engine pass, then at most one chat line about it.</summary>
	private static void RunEngine(Construct construct, GridRules rules, double now)
	{
		construct.NextEngine = now + EngineSeconds;
		bool oneShot = construct.RunOnceUntil > 0.0 || construct.UnloadUntil > 0.0;
		if (oneShot && !Reach.Check(construct, now))
		{
			// A Sort now or unload can't do anything out of reach: end it instead of reporting it finished.
			construct.AddLog("Sort now / unload stopped: " + construct.ReachNote);
			construct.RunOnceUntil = 0.0;
			construct.UnloadUntil = 0.0;
			construct.UnloadUnits = null;
			construct.OneShotSorted = 0.0;
			oneShot = false;
		}
		StockEngine engine = StockEngine.Run(construct, rules, now);
		// Fill-once block materials: done when the block holds them, dropped when they're taken out.
		BlockBill.Update(construct);
		construct.Warnings = engine.Warnings;
		construct.OneShotSorted += oneShot ? engine.Sorted : 0.0;
		double oneShotSorted = construct.OneShotSorted;
		FinishOneShots(construct, engine, now);
		bool oneShotDone = oneShot && construct.RunOnceUntil <= 0.0 && construct.UnloadUntil <= 0.0;
		if (oneShotDone)
		{
			construct.OneShotSorted = 0.0;
		}
		// Sort now and unloads are commented on when they finish; ordinary passes only when they moved a lot.
		if (oneShotDone && oneShotSorted >= 1.0)
		{
			Personality.Say("sorted", "count", Items.Amount(oneShotSorted));
		}
		else if (!oneShot && engine.Sorted >= SortedWorthSaying)
		{
			Personality.Say("sorted", "count", Items.Amount(engine.Sorted));
		}
		else if (engine.Restocked != null)
		{
			Personality.Say("restocked", "block", engine.Restocked);
		}
		CheckFull(construct);
	}

	/// <summary>Says containers_full when the grid's storage becomes full. The first look after load only sets the baseline.</summary>
	private static void CheckFull(Construct construct)
	{
		if (construct.Snapshot == null)
		{
			return;
		}
		Construct.StorageVolume(construct.Snapshot, out double used, out double max);
		// Once full, it counts as full until it's clearly emptier, so hovering at the limit isn't news every pass.
		bool full = max > 0.0 && used / max >= (construct.WasFull == true ? FullFill - 0.08 : FullFill);
		if (construct.WasFull == false && full)
		{
			Personality.Say("containers_full", "grid", construct.Snapshot.Name);
		}
		construct.WasFull = full;
	}

	// ---- Sort now / Unload docked ships ----

	/// <summary>How long a Sort now or an unload may keep going before it's stopped.</summary>
	private const double OneShotSeconds = 120.0;

	/// <summary>Runs everything Automation would do on this grid until there's nothing left to move, even with Automation off.</summary>
	internal void SortNow(Construct construct)
	{
		if (construct == null)
		{
			return;
		}
		construct.RunOnceUntil = Now + OneShotSeconds;
		construct.AddLog("Sort now: started");
		RunNow(construct);
	}

	/// <summary>Moves the cargo of ships docked to this grid into its storage, until there's nothing left to move.</summary>
	internal void UnloadDocked(Construct construct)
	{
		UnloadDocked(construct, null, null);
	}

	/// <summary>The same for one docked ship (<paramref name="unit"/>), from Unload on dock; null unloads them all.</summary>
	internal void UnloadDocked(Construct construct, long? unit, string ship)
	{
		if (construct == null)
		{
			return;
		}
		if (unit == null)
		{
			construct.UnloadUnits = null;
		}
		else if (construct.UnloadUntil <= 0.0 || construct.UnloadUnits != null)
		{
			// An unload of every docked ship that's still running already covers this one.
			construct.UnloadUnits ??= new HashSet<long>();
			construct.UnloadUnits.Add(unit.Value);
		}
		construct.UnloadUntil = Now + OneShotSeconds;
		construct.AddLog(unit == null ? "Unload docked ships: started" : $"Unload on dock: unloading {ship}");
		RunNow(construct);
	}

	/// <summary>Ends a Sort now or an unload once a pass had nothing to move, or when its time is up.</summary>
	private static void FinishOneShots(Construct construct, StockEngine engine, double now)
	{
		if (construct.RunOnceUntil > 0.0 && (now >= construct.RunOnceUntil || engine.Transfers == 0))
		{
			construct.AddLog(now >= construct.RunOnceUntil ? "Sort now: stopped after 2 minutes; run it again to continue" : "Sort now: finished, nothing left to move");
			construct.RunOnceUntil = 0.0;
		}
		// Unload on dock ends after its first full pass, so cargo loaded right after it stays on the ship.
		if (construct.UnloadUntil > 0.0 && (now >= construct.UnloadUntil || engine.UnloadTransfers == 0 || (construct.UnloadUnits != null && !engine.UnloadCut)))
		{
			construct.AddLog(now >= construct.UnloadUntil ? "Unload docked ships: stopped after 2 minutes; run it again to continue" : "Unload docked ships: finished");
			construct.UnloadUntil = 0.0;
			construct.UnloadUnits = null;
		}
	}

	/// <summary>The loaded grid the player is controlling or standing nearest to.</summary>
	internal Construct CurrentConstruct()
	{
		return MyAPIGateway.Session?.Player == null ? null : FindConstruct(PickGrid(null));
	}
}
