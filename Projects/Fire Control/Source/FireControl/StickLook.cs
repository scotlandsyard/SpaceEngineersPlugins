using System;
using System.Reflection;
using HarmonyLib;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Input;
using VRage.Utils;

namespace FireControl;

/// <summary>
/// "Stick as mouse": the flight stick's main axes are added to the mouse movement the game reads for looking
/// around (MyVRageInput.GetMouseXForGamePlayF / GetMouseYForGamePlayF, which the game's look rotation is built from).
/// On foot it turns your view; seated (if allowed) it does what the mouse does there: turns the ship, or the view
/// with free look. Twisting the stick is added to the roll the game reads (MyInputExtensions.GetRoll, what Q and E
/// give), so it rolls the ship or the jetpack. Never while a window or chat is open. Nothing beyond what moving the
/// mouse or pressing Q/E would do.
/// </summary>
internal static class StickLook
{
	private const string HarmonyId = "FireControl.StickLook";

	private const float DeadZone = 0.12f;

	/// <summary>Twist sits less precisely in the middle than the main axes.</summary>
	private const float TwistDeadZone = 0.2f;

	private static Harmony s_harmony;

	private static float s_x;

	private static float s_y;

	private static float s_roll;

	public static void Apply()
	{
		try
		{
			s_harmony = new Harmony(HarmonyId);
			MethodInfo x = AccessTools.Method(typeof(MyVRageInput), nameof(MyVRageInput.GetMouseXForGamePlayF));
			MethodInfo y = AccessTools.Method(typeof(MyVRageInput), nameof(MyVRageInput.GetMouseYForGamePlayF));
			if (x == null || y == null)
			{
				MyLog.Default.WriteLineAndConsole("[FireControl] Stick look: the game's mouse methods weren't found; stick look is off.");
				return;
			}
			s_harmony.Patch(x, postfix: new HarmonyMethod(typeof(StickLook), nameof(AddX)));
			s_harmony.Patch(y, postfix: new HarmonyMethod(typeof(StickLook), nameof(AddY)));
			MethodInfo roll = AccessTools.Method(typeof(MyInputExtensions), nameof(MyInputExtensions.GetRoll), new[] { typeof(VRage.Input.IMyInput) });
			if (roll == null)
			{
				MyLog.Default.WriteLineAndConsole("[FireControl] Stick look: the game's roll method wasn't found; twist won't roll.");
				return;
			}
			s_harmony.Patch(roll, postfix: new HarmonyMethod(typeof(StickLook), nameof(AddRoll)));
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole("[FireControl] Stick look patch failed: " + ex);
		}
	}

	public static void Remove()
	{
		try
		{
			s_harmony?.UnpatchAll(HarmonyId);
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole("[FireControl] Stick look unpatch: " + ex.Message);
		}
		s_harmony = null;
		Stop();
	}

	public static void Stop()
	{
		s_x = 0f;
		s_y = 0f;
		s_roll = 0f;
	}

	/// <summary>Called every tick from the session: works out how far the stick turns the view this tick.</summary>
	public static void Update()
	{
		object controlled = MyAPIGateway.Session?.ControlledObject;
		bool place = controlled is IMyCharacter || Settings.LookSeated && controlled is Sandbox.ModAPI.IMyShipController;
		if (!Settings.StickLook || !place
			|| MyAPIGateway.Gui.IsCursorVisible || MyAPIGateway.Gui.ChatEntryVisible
			|| !StickInput.LookAxes(out float x, out float y, out float twist))
		{
			Stop();
			return;
		}
		// Swapped: tilting left/right rolls and twisting turns.
		bool swap = Settings.LookRoll && Settings.LookSwapRoll;
		float turn = swap ? Curve(twist, TwistDeadZone) : Curve(x);
		float rollAxis = swap ? Curve(x) : Curve(twist, TwistDeadZone);
		s_x = turn * Settings.LookSpeed;
		// Mouse down looks down. By default pushing the stick forward looks down too, as when flying.
		s_y = -Curve(y) * Settings.LookSpeed * (Settings.LookInvert ? -1f : 1f);
		// Right rolls right (E), at most as hard as holding the key.
		s_roll = Settings.LookRoll ? rollAxis : 0f;
	}

	/// <summary>Dead zone in the middle, then a gentle curve so small moves aim finely.</summary>
	private static float Curve(float v, float deadZone = DeadZone)
	{
		float a = Math.Abs(v);
		if (a <= deadZone)
		{
			return 0f;
		}
		float t = Math.Min(1f, (a - deadZone) / (1f - deadZone));
		return Math.Sign(v) * t * t;
	}

	private static void AddX(ref float __result)
	{
		__result += s_x;
	}

	private static void AddY(ref float __result)
	{
		__result += s_y;
	}

	private static void AddRoll(ref float __result)
	{
		__result = Math.Max(-1f, Math.Min(1f, __result + s_roll));
	}
}
