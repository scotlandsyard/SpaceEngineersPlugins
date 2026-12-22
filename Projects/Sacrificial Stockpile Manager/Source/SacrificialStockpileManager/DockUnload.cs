using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI;
using VRage.Utils;

namespace SacrificialStockpileManager;

/// <summary>
/// Unload on dock: on a grid with it switched on, a ship of the player's that locks a connector to it is unloaded
/// once, <see cref="SettleSeconds"/> after the lock, by the same Unload docked ships (its quotas stay on board, Stock
/// and Manual blocks keep theirs, SHEPHERD's unloadShip while SHEPHERD sorts). A lock is seen by polling: after each
/// refresh of a construct, its docked units (mechanical groups joined by a locked connector) are compared with the
/// last refresh, so no game event is hooked. Ships already docked when a grid is first seen (a world load, coming
/// into sync range) or when the setting is switched on aren't unloaded; a ship is unloaded again only after it
/// undocks and docks again. Nothing is sent out of reach: then it's skipped and the log says why.
/// </summary>
internal static class DockUnload
{
	/// <summary>Seconds between the lock and the unload, so a bump against a connector can be undone first.</summary>
	public const double SettleSeconds = 5.0;

	private sealed class Watch
	{
		/// <summary>Docked units waiting for the settle delay, with the time they were first seen docked.</summary>
		public readonly Dictionary<long, double> Pending = new Dictionary<long, double>();

		/// <summary>Docked units already handled (or docked before it was watched): not unloaded again while docked.</summary>
		public readonly HashSet<long> Done = new HashSet<long>();
	}

	/// <summary>Per construct key (the grid ships dock to).</summary>
	private static readonly Dictionary<long, Watch> s_watch = new Dictionary<long, Watch>();

	/// <summary>Forgets every watch, when the world loads or unloads.</summary>
	public static void Reset()
	{
		s_watch.Clear();
	}

	/// <summary>Called after every refresh of a construct.</summary>
	public static void Check(SsmSession session, Construct construct, double now)
	{
		if (construct.Snapshot == null || construct.Units == null)
		{
			return;
		}
		bool first = !s_watch.TryGetValue(construct.Key, out Watch watch);
		if (first)
		{
			watch = new Watch();
			s_watch[construct.Key] = watch;
		}
		HashSet<long> docked = new HashSet<long>(construct.Units.Keys.Where(u => u != construct.CoreUnit));
		foreach (long gone in watch.Pending.Keys.Where(u => !docked.Contains(u)).ToList())
		{
			watch.Pending.Remove(gone);
		}
		watch.Done.RemoveWhere(u => !docked.Contains(u));
		GridRules rules = Store.GridRules(construct.Snapshot);
		bool on = rules != null && rules.UnloadOnDock;
		foreach (long unit in docked.Where(u => !watch.Done.Contains(u) && !watch.Pending.ContainsKey(u)))
		{
			if (first || !on)
			{
				// Docked before it was watched, or while the setting was off: left as it is.
				watch.Done.Add(unit);
			}
			else
			{
				watch.Pending[unit] = now;
			}
		}
		if (!on)
		{
			watch.Done.UnionWith(watch.Pending.Keys);
			watch.Pending.Clear();
			return;
		}
		foreach (KeyValuePair<long, double> due in watch.Pending.Where(p => now - p.Value >= SettleSeconds).ToList())
		{
			// The unload runs the engine straight away, which refreshes and checks again: a unit handled there is skipped here.
			if (!watch.Pending.Remove(due.Key))
			{
				continue;
			}
			watch.Done.Add(due.Key);
			try
			{
				Unload(session, construct, rules, due.Key, docked, now);
			}
			catch (Exception ex)
			{
				MyLog.Default.WriteLineAndConsole($"[SSM] Unload on dock: {ex}");
			}
		}
	}

	private static void Unload(SsmSession session, Construct construct, GridRules rules, long unit, HashSet<long> docked, double now)
	{
		string ship = construct.Snapshot.DockedShips?.FirstOrDefault(d => d.Unit == unit)?.Name ?? "a docked ship";
		long me = MyAPIGateway.Session?.Player?.IdentityId ?? 0;
		if (!Mine(construct, unit, me))
		{
			// Someone else's ship: not the player's to unload, and its name isn't logged.
			return;
		}
		GridRules shipRules = construct.Units.TryGetValue(unit, out List<long> ids) ? Store.GridRules(unit, ids) : null;
		if (shipRules != null && shipRules.NeverUnloadOnDock)
		{
			Note(construct, $"{ship} docked; not unloaded (its Never unload on dock is on)");
			return;
		}
		if (!Reach.Check(construct, now))
		{
			Note(construct, $"{ship} docked; not unloaded, {construct.ReachNote ?? "out of reach"}");
			return;
		}
		ShepherdLink shepherd = construct.Shepherd;
		bool toShepherd = shepherd != null && shepherd.Active && shepherd.Handles(ShepherdJob.Sort, rules) && ShepherdLink.ScriptsAllowed;
		if (toShepherd && shepherd.Config.AutoUnloadShip)
		{
			Note(construct, $"{ship} docked; left to SHEPHERD, which unloads it by itself (autoUnloadShip)");
			return;
		}
		toShepherd = shepherd != null && shepherd.TakesUnload(rules);
		if (toShepherd && Filtered(construct, rules, new[] { unit }))
		{
			Note(construct, $"{ship} docked; not unloaded, because an unload filter is set and SHEPHERD's unloadShip can't filter (it would empty the whole ship). Use SHEPHERD's own reserves and categories here");
			return;
		}
		if (toShepherd && docked.Any(u => u != unit && Mine(construct, u, me)))
		{
			// SHEPHERD's unloadShip empties every docked ship, not just this one.
			Note(construct, $"{ship} docked; not unloaded, because SHEPHERD's unloadShip would also empty your other docked ships. Press Unload docked ships to unload them all");
			return;
		}
		string notice = null;
		string handed = shepherd?.RunUnloadShip(construct, rules, now, out notice);
		if (handed != null)
		{
			bool failed = handed.StartsWith("Not", StringComparison.Ordinal);
			Notices.Show(notice ?? Notices.ShepherdUnloading(), failed ? 6000 : 3000, failed ? VRage.Game.MyFontEnum.Red : VRage.Game.MyFontEnum.White);
			Note(construct, $"{ship} docked; {(failed ? handed : "SHEPHERD ran unloadShip")}");
			return;
		}
		session.UnloadDocked(construct, unit, ship);
		Notices.Show(Notices.Unloading(construct.MainGrid?.CustomName ?? "grid"), 3000);
		construct.DockUnloadNote = $"{ship} unloaded at {DateTime.Now:HH:mm}";
	}

	/// <summary>Whether an unload filter applies: this grid's Take only, or one of the ships' Unload only.</summary>
	public static bool Filtered(Construct construct, GridRules rules, IEnumerable<long> units)
	{
		return rules?.TakeOnly?.Count > 0
			|| units.Any(u => construct.Units.TryGetValue(u, out List<long> ids) && Store.GridRules(u, ids)?.UnloadOnly?.Count > 0);
	}

	/// <summary>A unit is the player's when they own most of one of its grids.</summary>
	private static bool Mine(Construct construct, long unit, long me)
	{
		return construct.Units.TryGetValue(unit, out List<long> ids)
			&& construct.Grids.Any(g => ids.Contains(g.EntityId) && g.BigOwners != null && g.BigOwners.Contains(me));
	}

	private static void Note(Construct construct, string text)
	{
		construct.AddLog("Unload on dock: " + text);
		construct.DockUnloadNote = $"{text} ({DateTime.Now:HH:mm})";
	}
}
