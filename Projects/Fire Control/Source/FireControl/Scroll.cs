using System;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using VRage.Input;
using VRage.Utils;

namespace FireControl;

/// <summary>
/// Mouse wheel from stick buttons: each step is added to the game's own mouse state right after the game reads the
/// mouse (postfix on MyVRageInput.UpdateStates), as if the wheel had turned one notch. Everything that reads the wheel
/// (toolbar slots, WeaponCore's target cycling, mods) then sees it for exactly that frame. A press gives one step;
/// held, it repeats after a short pause. Never while a window or chat is open. Nothing beyond what turning the wheel
/// would do.
/// </summary>
internal static class Scroll
{
	private const string HarmonyId = "FireControl.Scroll";

	/// <summary>One wheel notch, as Windows reports it.</summary>
	private const int Notch = 120;

	private const int RepeatDelayTicks = 21;

	private const int RepeatTicks = 8;

	private static Harmony s_harmony;

	private static AccessTools.FieldRef<MyVRageInput, MyMouseState> s_mouseState;

	private static int s_pending;

	private static int s_heldTicks;

	public static void Apply()
	{
		try
		{
			MethodInfo update = AccessTools.Method(typeof(MyVRageInput), nameof(MyVRageInput.UpdateStates), Type.EmptyTypes);
			if (update == null || AccessTools.Field(typeof(MyVRageInput), "m_actualMouseState") == null)
			{
				MyLog.Default.WriteLineAndConsole("[FireControl] Scroll: the game's mouse state wasn't found; stick scrolling is off.");
				return;
			}
			s_mouseState = AccessTools.FieldRefAccess<MyVRageInput, MyMouseState>("m_actualMouseState");
			s_harmony = new Harmony(HarmonyId);
			s_harmony.Patch(update, postfix: new HarmonyMethod(typeof(Scroll), nameof(AddSteps)));
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole("[FireControl] Scroll patch failed: " + ex);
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
			MyLog.Default.WriteLineAndConsole("[FireControl] Scroll unpatch: " + ex.Message);
		}
		s_harmony = null;
		Stop();
	}

	public static void Stop()
	{
		s_pending = 0;
		s_heldTicks = 0;
	}

	/// <summary>Called every tick from the session with the state of the two scroll buttons.</summary>
	public static void Update(bool blocked, bool upPressed, bool upHeld, bool downPressed, bool downHeld)
	{
		if (blocked)
		{
			Stop();
			return;
		}
		if (upHeld == downHeld)
		{
			// A step from a quick press may still be waiting for the next frame: keep it.
			s_heldTicks = 0;
			return;
		}
		int dir = upHeld ? 1 : -1;
		if (upPressed || downPressed)
		{
			s_heldTicks = 0;
			Interlocked.Add(ref s_pending, dir);
			return;
		}
		s_heldTicks++;
		if (s_heldTicks >= RepeatDelayTicks && (s_heldTicks - RepeatDelayTicks) % RepeatTicks == 0)
		{
			Interlocked.Add(ref s_pending, dir);
		}
	}

	private static void AddSteps(MyVRageInput __instance)
	{
		if (s_pending == 0 || s_mouseState == null)
		{
			return;
		}
		int steps = Interlocked.Exchange(ref s_pending, 0);
		try
		{
			// The game keeps a running total; last frame's total becomes "previous", so the step shows for one frame.
			s_mouseState(__instance).ScrollWheelValue += steps * Notch;
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole("[FireControl] Scroll: " + ex.Message);
			s_mouseState = null;
		}
	}
}
