using System;
using System.Collections.Generic;
using System.IO;
using Sandbox.ModAPI;
using TimShared;
using VRage.Utils;

namespace FireControl;

/// <summary>What a joystick button can be bound to.</summary>
internal enum StickAction
{
	NextGroup,
	PreviousGroup,
	NextGun,
	PreviousGun,
	Fire,
	GroupOrSingle,
	TurretMode,
	ScrollUp,
	ScrollDown
}

/// <summary>
/// The button bindings and the HUD switch, the same in every world. Stored as name=value lines in
/// FireControl_Settings.txt in the plugin's local storage.
/// </summary>
internal static class Settings
{
	private const string FileName = "FireControl_Settings.txt";

	public static readonly StickAction[] Actions = (StickAction[])Enum.GetValues(typeof(StickAction));

	private static readonly StickButton[] s_binds = new StickButton[Actions.Length];

	public static bool Hud = true;

	/// <summary>On foot, the flight stick looks around like the mouse.</summary>
	public static bool StickLook;

	public static float LookSpeed = 12f;

	public static bool LookInvert;

	/// <summary>Stick look also while seated: the stick then turns the ship (or the view, with free look) as the mouse does.</summary>
	public static bool LookSeated = true;

	/// <summary>Stick look: twisting the stick rolls, as Q and E do.</summary>
	public static bool LookRoll = true;

	/// <summary>Stick look: tilting left/right rolls and twisting turns, instead of the other way round.</summary>
	public static bool LookSwapRoll;

	/// <summary>Top-left corner of the HUD line in GUI coordinates (0-1 is the 4:3 middle of the screen; wide screens reach past it). Default: bottom left, above the game's status panel.</summary>
	public static float HudX = 0.02f;

	public static float HudY = 0.76f;

	public static StickButton Get(StickAction action)
	{
		return s_binds[(int)action];
	}

	/// <summary>Binds a button to an action. A button can only do one thing, so any other action that had it loses it.</summary>
	public static void Set(StickAction action, StickButton button)
	{
		if (button.IsSet)
		{
			for (int i = 0; i < s_binds.Length; i++)
			{
				if (s_binds[i].Same(button))
				{
					s_binds[i] = default;
				}
			}
		}
		s_binds[(int)action] = button;
		Save();
	}

	public static string Label(StickAction action)
	{
		switch (action)
		{
		case StickAction.NextGroup:
			return "Next group";
		case StickAction.PreviousGroup:
			return "Previous group";
		case StickAction.NextGun:
			return "Next gun";
		case StickAction.PreviousGun:
			return "Previous gun";
		case StickAction.Fire:
			return "Fire (hold)";
		case StickAction.GroupOrSingle:
			return "Group / single gun";
		case StickAction.ScrollUp:
			return "Mouse wheel up";
		case StickAction.ScrollDown:
			return "Mouse wheel down";
		default:
			return "Turret mode";
		}
	}

	public static void Load()
	{
		try
		{
			if (!PluginStorage.FileExists(FileName, typeof(Settings)))
			{
				return;
			}
			Dictionary<string, string> values = new Dictionary<string, string>();
			using (TextReader reader = PluginStorage.Read(FileName, typeof(Settings)))
			{
				string line;
				while ((line = reader.ReadLine()) != null)
				{
					int equals = line.IndexOf('=');
					if (equals > 0)
					{
						values[line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
					}
				}
			}
			foreach (StickAction action in Actions)
			{
				if (values.TryGetValue(action.ToString(), out string text) && StickButton.TryParse(text, out StickButton button))
				{
					s_binds[(int)action] = button;
				}
			}
			if (values.TryGetValue("Hud", out string hud) && bool.TryParse(hud, out bool on))
			{
				Hud = on;
			}
			if (values.TryGetValue("StickLook", out string sl) && bool.TryParse(sl, out bool look))
			{
				StickLook = look;
			}
			if (values.TryGetValue("LookSeated", out string lse) && bool.TryParse(lse, out bool seated))
			{
				LookSeated = seated;
			}
			if (values.TryGetValue("LookRoll", out string lr) && bool.TryParse(lr, out bool roll))
			{
				LookRoll = roll;
			}
			if (values.TryGetValue("LookSwapRoll", out string lsw) && bool.TryParse(lsw, out bool swap))
			{
				LookSwapRoll = swap;
			}
			if (values.TryGetValue("LookInvert", out string li) && bool.TryParse(li, out bool inv))
			{
				LookInvert = inv;
			}
			if (values.TryGetValue("LookSpeed", out string ls) && float.TryParse(ls, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float speed) && speed >= 1f && speed <= 60f)
			{
				LookSpeed = speed;
			}
			if (values.TryGetValue("HudX", out string hx) && float.TryParse(hx, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) && x >= -0.5f && x <= 1.5f)
			{
				HudX = x;
			}
			if (values.TryGetValue("HudY", out string hy) && float.TryParse(hy, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) && y >= -0.5f && y <= 1.5f)
			{
				HudY = y;
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[FireControl] Could not read the settings: {ex.Message}");
		}
	}

	public static void Save()
	{
		try
		{
			using (TextWriter writer = PluginStorage.Write(FileName, typeof(Settings)))
			{
				foreach (StickAction action in Actions)
				{
					writer.WriteLine(action + "=" + s_binds[(int)action]);
				}
				writer.WriteLine("Hud=" + Hud);
				writer.WriteLine("StickLook=" + StickLook);
				writer.WriteLine("LookSpeed=" + LookSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture));
				writer.WriteLine("LookInvert=" + LookInvert);
				writer.WriteLine("LookSeated=" + LookSeated);
				writer.WriteLine("LookRoll=" + LookRoll);
				writer.WriteLine("LookSwapRoll=" + LookSwapRoll);
				writer.WriteLine("HudX=" + HudX.ToString(System.Globalization.CultureInfo.InvariantCulture));
				writer.WriteLine("HudY=" + HudY.ToString(System.Globalization.CultureInfo.InvariantCulture));
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[FireControl] Could not save the settings: {ex.Message}");
			MyAPIGateway.Utilities?.ShowMessage(Plugin.Name, "Could not save the settings: " + ex.Message);
		}
	}
}
