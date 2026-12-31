using System;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using TimShared;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Input;
using VRage.Utils;

namespace FireControl;

/// <summary>
/// Reads the bound joystick buttons every tick while you're seated in a cockpit or control seat, and acts on them:
/// select the next/previous weapon group or gun, hold to fire, switch between the whole group and one gun. Also
/// keeps the HUD line up to date. Client only; firing goes through the weapons' own toolbar actions.
/// </summary>
[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
public class FireControlSession : MySessionComponentBase
{
	private const int RefreshTicks = 120;

	private const int HudTicks = 10;

	private static readonly string[] ChatCommands = { "/fc" };

	private bool _started;

	private int _tick;

	private string _flash;

	private int _flashUntil;

	/// <summary>Set by the window while it waits for a button to bind; input then goes to the window only.</summary>
	public static bool Capturing;

	/// <summary>The window's handler for the next stick press while <see cref="Capturing"/> is on.</summary>
	internal static Action<StickButton> Captured;

	public override void BeforeStart()
	{
		try
		{
			if (MyAPIGateway.Utilities.IsDedicated)
			{
				return;
			}
			Settings.Load();
			Turrets.LoadWorld();
			Trigger.LoadWorld();
			StickInput.Start();
			MyAPIGateway.Utilities.MessageEntered += OnMessageEntered;
			PluginSwitcher.Register(Plugin.Name, OpenMenu, ToolboxStatus);
			_started = true;
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[FireControl] BeforeStart failed: {ex}");
		}
	}

	protected override void UnloadData()
	{
		try
		{
			Armory.Clear();
			Trigger.UnloadWorld();
			Turrets.UnloadWorld();
			StickInput.Stop();
			global::FireControl.StickLook.Stop();
			Scroll.Stop();
			MyAPIGateway.Utilities.MessageEntered -= OnMessageEntered;
			PluginSwitcher.Unregister();
			Hud.Close();
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[FireControl] Unload: {ex}");
		}
		_started = false;
		Capturing = false;
	}

	public override void UpdateAfterSimulation()
	{
		if (!_started)
		{
			return;
		}
		try
		{
			Update();
		}
		catch (Exception ex)
		{
			// One bad tick must not take the game down; stop firing so nothing is left shooting.
			MyLog.Default.WriteLineAndConsole($"[FireControl] Update: {ex}");
			Armory.StopFire();
		}
	}

	private void Update()
	{
		_tick++;
		StickInput.Update();
		StickLook.Update();
		Turrets.Update();
		if (Capturing && StickInput.AnyNewPress(out StickButton pressed))
		{
			Captured?.Invoke(pressed);
		}
		// The wheel works seated and on foot (toolbar slots, WeaponCore target cycling).
		Scroll.Update(Capturing || MyAPIGateway.Gui.IsCursorVisible || MyAPIGateway.Gui.ChatEntryVisible,
			Pressed(StickAction.ScrollUp), Held(StickAction.ScrollUp), Pressed(StickAction.ScrollDown), Held(StickAction.ScrollDown));
		// Only seats that fly the ship (cockpits, control seats, remote controls): not cryo chambers or passenger seats.
		IMyShipController seat = MyAPIGateway.Session?.ControlledObject as IMyShipController;
		if (seat != null && (seat is IMyCryoChamber || !seat.CanControlShip))
		{
			seat = null;
		}
		if (seat != Armory.Seat)
		{
			Armory.StopFire();
			Armory.Refresh(seat);
		}
		else if (seat != null && _tick % RefreshTicks == 0)
		{
			Armory.Refresh(seat);
		}
		Hud.Update(FireControlScreen.IsOpen);
		if (seat == null)
		{
			if (!Hud.Moving)
			{
				Hud.Hide();
			}
			return;
		}

		// While a window or chat is open, or the window is waiting for a button, the stick does nothing here, and
		// held fire stops.
		bool blocked = Capturing || MyAPIGateway.Gui.IsCursorVisible || MyAPIGateway.Gui.ChatEntryVisible;
		if (blocked)
		{
			Armory.StopFire();
		}
		else
		{
			if (Pressed(StickAction.NextGroup))
			{
				Armory.NextGroup(1);
				Flash();
			}
			if (Pressed(StickAction.PreviousGroup))
			{
				Armory.NextGroup(-1);
				Flash();
			}
			if (Pressed(StickAction.NextGun))
			{
				Armory.NextGun(1);
				Flash();
			}
			if (Pressed(StickAction.PreviousGun))
			{
				Armory.NextGun(-1);
				Flash();
			}
			if (Pressed(StickAction.GroupOrSingle))
			{
				Armory.ToggleSingle();
				Flash();
			}
			if (Pressed(StickAction.TurretMode))
			{
				if (Turrets.Cycle(seat, Armory.Group))
				{
					Flash();
				}
				else
				{
					MyAPIGateway.Utilities.ShowNotification("Fire Control: no turrets in this group", 1500);
				}
			}
			Armory.SetFire(Held(StickAction.Fire));
		}

		if (_tick % HudTicks == 0)
		{
			UpdateHud();
		}
	}

	private static bool Pressed(StickAction action)
	{
		return StickInput.IsNewPress(Settings.Get(action));
	}

	private static bool Held(StickAction action)
	{
		return StickInput.IsDown(Settings.Get(action));
	}

	/// <summary>With the HUD line off, a change of selection still shows for a moment.</summary>
	private void Flash()
	{
		_flash = Armory.Status();
		_flashUntil = _tick + 120;
		UpdateHud();
	}

	private void UpdateHud()
	{
		bool show = Hud.Moving || Armory.Groups.Count > 0 && (Settings.Hud || _tick < _flashUntil);
		if (!show)
		{
			Hud.Hide();
			return;
		}
		Hud.Show(Settings.Hud || Hud.Moving ? Armory.Status() : _flash, Armory.Firing);
	}

	private static string ToolboxStatus()
	{
		int bound = 0;
		foreach (StickAction action in Settings.Actions)
		{
			if (Settings.Get(action).IsSet)
			{
				bound++;
			}
		}
		return bound == 0 ? "No buttons bound" : $"{bound} of {Settings.Actions.Length} buttons bound";
	}

	private void OnMessageEntered(string messageText, ref bool sendToOthers)
	{
		string[] words = (messageText ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0 || Array.FindIndex(ChatCommands, c => c.Equals(words[0], StringComparison.OrdinalIgnoreCase)) < 0)
		{
			return;
		}
		sendToOthers = false;
		string word = words.Length > 1 ? words[1].ToLowerInvariant() : "";
		switch (word)
		{
		case "":
			OpenMenu();
			break;
		case "check":
			Armory.Check();
			break;
		case "hud":
			Settings.Hud = !Settings.Hud;
			Settings.Save();
			MyAPIGateway.Utilities.ShowMessage(Plugin.Name, "HUD line " + (Settings.Hud ? "on." : "off."));
			break;
		default:
			MyAPIGateway.Utilities.ShowMessage(Plugin.Name, "Commands: /fc (window), /fc hud (HUD line on/off), /fc check (how the selected group's guns are set up).");
			break;
		}
	}

	private static void OpenMenu()
	{
		if (MyAPIGateway.Session?.Player == null)
		{
			return;
		}
		try
		{
			MyGuiSandbox.AddScreen(new FireControlScreen());
		}
		catch (Exception ex)
		{
			MyAPIGateway.Utilities.ShowMessage(Plugin.Name, "Could not open the window: " + ex.Message);
			MyLog.Default.WriteLineAndConsole($"[FireControl] {ex}");
		}
	}
}
