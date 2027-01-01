using System;
using System.Collections.Generic;
using HarmonyLib;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using VRage.Game.Entity;
using VRage.Utils;

namespace Hush;

/// <summary>
/// Mutes the cockpit's false "ship/station power low" warnings on grids that run on hydrogen engines (modded
/// hydrogen-engine blocks too, whatever gas they burn).
/// Why they're false: the game's remaining-power time leaves hydrogen engines out on purpose
/// (MyFueledPowerProducer.Init sets CountTowardsRemainingEnergyTime = false for them). It adds up only batteries and
/// reactors and divides by the whole grid's load, so a grid powered by engines reads minutes left while the engines
/// have hours of fuel. The cockpit warnings (MyHudWarnings.EnergyLow/Crit/NoWarningMethod: 7.5 min, 3 min and none
/// left) fire on that time, and only when the grid group has a reactor block.
/// What this does: while the setting is on and you sit in a cockpit whose grid group has a working hydrogen engine
/// with fuel, those three warnings are skipped. Everything else stays: suit energy warnings, health, oxygen, and the
/// cockpit warnings on grids with no running engine (real power trouble). Only this PC's HUD and voice change.
/// </summary>
internal static class PowerWarnings
{
	public static bool Enabled = true;

	private static readonly string[] Methods = { "EnergyLowWarningMethod", "EnergyCritWarningMethod", "EnergyNoWarningMethod" };

	private static readonly List<MyCubeGrid> s_grids = new List<MyCubeGrid>();

	private static bool s_loggedError;

	private static MyCubeGrid s_lastGrid;

	private static int s_lastCheck = int.MinValue;

	private static bool s_lastResult;

	/// <summary>Patches the three cockpit warning checks. Fails open: if the game changed, the warnings just stay as they are.</summary>
	public static void Apply(Harmony harmony)
	{
		try
		{
			Type warnings = AccessTools.TypeByName("Sandbox.Game.Gui.MyHudWarnings");
			if (warnings == null)
			{
				MyLog.Default.WriteLineAndConsole("[Hush] HUD warnings class not found, the power warning mute is off.");
				return;
			}
			HarmonyMethod prefix = new HarmonyMethod(typeof(PowerWarnings), nameof(Prefix));
			foreach (string name in Methods)
			{
				var method = AccessTools.Method(warnings, name);
				if (method == null)
				{
					MyLog.Default.WriteLineAndConsole($"[Hush] {name} not found, that power warning won't be muted.");
					continue;
				}
				harmony.Patch(method, prefix: prefix);
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Hush] Could not patch the power warnings, they won't be muted: {ex}");
		}
	}

	/// <summary>False (skip the game's check, no warning) while seated on a grid that runs on hydrogen engines.</summary>
	private static bool Prefix(ref bool __result)
	{
		try
		{
			if (!Enabled || !(MySession.Static?.ControlledEntity?.Entity is MyCockpit cockpit) || !EnginesRunning(cockpit.CubeGrid))
			{
				return true;
			}
			__result = false;
			return false;
		}
		catch (Exception ex)
		{
			if (!s_loggedError)
			{
				s_loggedError = true;
				MyLog.Default.WriteLineAndConsole($"[Hush] Power warning check failed: {ex}");
			}
			return true;
		}
	}

	/// <summary>True when the grid or anything docked to it has a working hydrogen engine with fuel. Checked at most once a second.</summary>
	private static bool EnginesRunning(MyCubeGrid grid)
	{
		if (grid == null)
		{
			return false;
		}
		int now = Environment.TickCount;
		if (grid == s_lastGrid && unchecked(now - s_lastCheck) < 1000)
		{
			return s_lastResult;
		}
		bool running = false;
		s_grids.Clear();
		MyCubeGridGroups.Static.Logical.GetGroupNodes(grid, s_grids);
		foreach (MyCubeGrid member in s_grids)
		{
			foreach (MyCubeBlock block in member.GetFatBlocks())
			{
				if (block is MyFueledPowerProducer engine && engine.BlockDefinition is MyHydrogenEngineDefinition && engine.IsWorking && engine.Enabled && engine.Capacity > 0f)
				{
					running = true;
					break;
				}
			}
			if (running)
			{
				break;
			}
		}
		s_grids.Clear();
		s_lastGrid = grid;
		s_lastCheck = now;
		s_lastResult = running;
		return running;
	}

	/// <summary>Drops the cached grid (world unload).</summary>
	public static void Reset()
	{
		s_lastGrid = null;
		s_lastCheck = int.MinValue;
		s_grids.Clear();
	}
}
