using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using TimShared;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace FireControl;

/// <summary>
/// The Fire Control window: one row per stick action with its button and Bind / Clear, the HUD line switch, the
/// joysticks the game is using, and what's selected on the ship you're in. Help explains it all.
/// </summary>
public class FireControlScreen : MyGuiScreenBase
{
	private readonly List<MyGuiControlBase> _mainControls = new List<MyGuiControlBase>();

	private readonly List<MyGuiControlBase> _helpControls = new List<MyGuiControlBase>();

	private readonly MyGuiControlLabel[] _bindLabels = new MyGuiControlLabel[Settings.Actions.Length];

	private MyGuiControlLabel _status;

	private MyGuiControlLabel _selection;

	private StickAction? _capturing;

	/// <summary>True while the window is open; the HUD line waits for it to close before it can be moved.</summary>
	public static bool IsOpen { get; private set; }

	public FireControlScreen()
		: base(new Vector2(0.5f, 0.5f), MyGuiConstants.SCREEN_BACKGROUND_COLOR, new Vector2(0.7f, 0.95f))
	{
		EnabledBackgroundFade = true;
		m_closeOnEsc = true;
		CanHideOthers = true;
		IsOpen = true;
		// Picks up a stick plugged in since the last look.
		StickInput.Rescan();
		RecreateControls(constructor: true);
	}

	public override string GetFriendlyName()
	{
		return "FireControlScreen";
	}

	public override void RecreateControls(bool constructor)
	{
		base.RecreateControls(constructor);
		PluginSwitcher.AddSwitcher(this, AddCaption("Fire Control"));
		_mainControls.Clear();
		_helpControls.Clear();

		float top = -0.33f;
		const float rowHeight = 0.05f;
		AddMain(new MyGuiControlLabel(new Vector2(-0.31f, top - 0.04f), null, "Stick action", null, 0.8f, "Blue", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
		AddMain(new MyGuiControlLabel(new Vector2(-0.07f, top - 0.04f), null, "Button", null, 0.8f, "Blue", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
		for (int i = 0; i < Settings.Actions.Length; i++)
		{
			StickAction action = Settings.Actions[i];
			float y = top + 0.01f + i * rowHeight;
			AddMain(new MyGuiControlLabel(new Vector2(-0.31f, y), null, Settings.Label(action), null, 0.8f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
			_bindLabels[i] = new MyGuiControlLabel(new Vector2(-0.07f, y), null, "", null, 0.8f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
			AddMain(_bindLabels[i]);
			AddButton(0.17f, y, 0.1f, "Bind", () => StartCapture(action)).SetToolTip("Click, then press the stick button or hat direction for this action. Click Bind again to cancel.");
			AddButton(0.27f, y, 0.08f, "Clear", () =>
			{
				Settings.Set(action, default);
				StopCapture();
			});
		}

		float below = top + Settings.Actions.Length * rowHeight + 0.02f;
		MyGuiControlCheckbox hud = new MyGuiControlCheckbox(new Vector2(-0.31f, below), null, null, Settings.Hud, MyGuiControlCheckboxStyleEnum.Default, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		hud.IsCheckedChanged = box =>
		{
			Settings.Hud = box.IsChecked;
			Settings.Save();
		};
		hud.SetToolTip("Shows a line at the bottom left of the screen while seated: the selected group or gun and whether it's firing. Also /fc hud.");
		AddMain(hud);
		AddMain(new MyGuiControlLabel(new Vector2(-0.27f, below), null, "Show the HUD line while seated", null, 0.8f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
		AddButton(0.2f, below, 0.2f, "Move HUD line", () =>
		{
			Hud.RequestMove();
			CloseScreen();
		}).SetToolTip("Closes this window; then move the mouse to place the line and left click to keep it there. Esc or right click puts it back.");

		float lookRow = below + 0.05f;
		MyGuiControlCheckbox look = new MyGuiControlCheckbox(new Vector2(-0.31f, lookRow), null, null, Settings.StickLook, MyGuiControlCheckboxStyleEnum.Default, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		look.IsCheckedChanged = box =>
		{
			Settings.StickLook = box.IsChecked;
			Settings.Save();
		};
		look.SetToolTip("The flight stick does what moving the mouse does: on foot it turns your view, seated it turns the ship (or the view with free look).");
		AddMain(look);
		AddMain(new MyGuiControlLabel(new Vector2(-0.27f, lookRow), null, "Stick looks around like the mouse", null, 0.8f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
		MyGuiControlSlider speed = new MyGuiControlSlider(new Vector2(0.0f, lookRow), 2f, 40f, 0.14f, Settings.LookSpeed, null, null, 0, 0.8f, 0f, "White", "How fast the stick turns your view at full tilt.", MyGuiControlSliderStyleEnum.Default, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		speed.ValueChanged = s =>
		{
			Settings.LookSpeed = s.Value;
			Settings.Save();
		};
		AddMain(speed);
		MyGuiControlCheckbox invert = new MyGuiControlCheckbox(new Vector2(0.17f, lookRow), null, null, Settings.LookInvert, MyGuiControlCheckboxStyleEnum.Default, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		invert.IsCheckedChanged = box =>
		{
			Settings.LookInvert = box.IsChecked;
			Settings.Save();
		};
		invert.SetToolTip("Off: push the stick forward to look down, as when flying. On: push forward to look up.");
		AddMain(invert);
		AddMain(new MyGuiControlLabel(new Vector2(0.21f, lookRow), null, "Invert up/down", null, 0.8f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
		MyGuiControlCheckbox seated = new MyGuiControlCheckbox(new Vector2(-0.31f, lookRow + 0.05f), null, null, Settings.LookSeated, MyGuiControlCheckboxStyleEnum.Default, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		seated.IsCheckedChanged = box =>
		{
			Settings.LookSeated = box.IsChecked;
			Settings.Save();
		};
		seated.SetToolTip("Seated in a cockpit or control seat, the stick turns the ship like the mouse (hold free look to turn the view instead). If the game's own joystick setup also turns the ship with the stick, both add up: switch one off.");
		AddMain(seated);
		AddMain(new MyGuiControlLabel(new Vector2(-0.27f, lookRow + 0.05f), null, "Also while seated (turns the ship)", null, 0.8f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));

		MyGuiControlCombobox roll = new MyGuiControlCombobox(new Vector2(0.17f, lookRow + 0.05f), new Vector2(0.2f, 0.04f), originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		roll.AddItem(0, "Roll: off", sort: false);
		roll.AddItem(1, "Roll: twist", sort: false);
		roll.AddItem(2, "Roll: left/right", sort: false);
		roll.SelectItemByKey(!Settings.LookRoll ? 0 : Settings.LookSwapRoll ? 2 : 1, sendEvent: false);
		roll.SetToolTip("Which stick move rolls the ship (or your jetpack), as Q and E do. Twist: twisting rolls, left/right turns. Left/right: tilting left/right rolls, twisting turns. Works wherever stick look does.");
		roll.ItemSelected += () =>
		{
			long key = roll.GetSelectedKey();
			Settings.LookRoll = key != 0;
			Settings.LookSwapRoll = key == 2;
			Settings.Save();
		};
		AddMain(roll);
		_status = new MyGuiControlLabel(new Vector2(-0.31f, below + 0.15f), null, "", null, 0.75f, "Blue", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		AddMain(_status);
		_selection = new MyGuiControlLabel(new Vector2(-0.31f, below + 0.19f), null, "", null, 0.75f, "Blue", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		AddMain(_selection);
		float row = below + 0.24f;
		AddButton(-0.25f, row, 0.12f, "< Group", () => { Armory.NextGroup(-1); RefreshTexts(); }).SetToolTip("Previous weapon group, the same as the stick action.");
		AddButton(-0.12f, row, 0.12f, "Group >", () => { Armory.NextGroup(1); RefreshTexts(); }).SetToolTip("Next weapon group, the same as the stick action.");
		AddButton(0.06f, row, 0.2f, "Turret mode", CycleTurrets).SetToolTip("Switches the selected group's turrets: turret AI (they track and shoot on their own), crosshair (they aim where your crosshair points) or fixed (targeting off, they sit at rest and fire straight along it). The same as the stick action.");

		// Help / Back share the bottom-right spot, like the other plugins. Esc closes the window.
		AddButton(0.24f, 0.42f, 0.14f, "Help", () => SetHelp(true));
		MyGuiControlMultilineText help = new MyGuiControlMultilineText(new Vector2(0f, -0.37f), new Vector2(0.62f, 0.74f), null, "Blue", 0.8f, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, null, drawScrollbarV: true, drawScrollbarH: false, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP)
		{
			OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP,
			Visible = false
		};
		help.AppendText(HelpText);
		Controls.Add(help);
		_helpControls.Add(help);
		MyGuiControlButton back = AddButton(0.24f, 0.42f, 0.14f, "Back", () => SetHelp(false));
		back.Visible = false;
		_mainControls.Remove(back);
		_helpControls.Add(back);

		RefreshTexts();
	}

	private void AddMain(MyGuiControlBase control)
	{
		Controls.Add(control);
		_mainControls.Add(control);
	}

	private MyGuiControlButton AddButton(float x, float y, float width, string text, Action onClick)
	{
		MyGuiControlButton button = new MyGuiControlButton(new Vector2(x, y), MyGuiControlButtonStyleEnum.Small, new Vector2(width, 0.04f), null, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, null, new StringBuilder(text), 0.8f, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, MyGuiControlHighlightType.WHEN_CURSOR_OVER, (MyGuiControlButton _) => onClick());
		AddMain(button);
		return button;
	}

	private void SetHelp(bool show)
	{
		StopCapture();
		foreach (MyGuiControlBase control in _mainControls)
		{
			control.Visible = !show;
		}
		foreach (MyGuiControlBase control in _helpControls)
		{
			control.Visible = show;
		}
	}

	private void StartCapture(StickAction action)
	{
		if (_capturing == action)
		{
			StopCapture();
			return;
		}
		_capturing = action;
		FireControlSession.Captured = OnCaptured;
		FireControlSession.Capturing = true;
		RefreshTexts();
	}

	private void StopCapture()
	{
		_capturing = null;
		FireControlSession.Capturing = false;
		FireControlSession.Captured = null;
		RefreshTexts();
	}

	private void OnCaptured(StickButton button)
	{
		if (_capturing.HasValue)
		{
			Settings.Set(_capturing.Value, button);
		}
		StopCapture();
	}

	private void CycleTurrets()
	{
		if (!Turrets.Cycle(Armory.Seat, Armory.Group))
		{
			MyAPIGateway.Utilities.ShowNotification(Armory.Seat == null ? "Fire Control: sit in the ship first" : "Fire Control: no turrets in this group", 1500);
		}
		RefreshTexts();
	}

	public override bool Update(bool hasFocus)
	{
		if (!_capturing.HasValue && _status != null && MyAPIGateway.Session != null && MyAPIGateway.Session.GameplayFrameCounter % 30 == 0)
		{
			RefreshTexts();
		}
		return base.Update(hasFocus);
	}

	protected override void OnClosed()
	{
		IsOpen = false;
		FireControlSession.Capturing = false;
		FireControlSession.Captured = null;
		base.OnClosed();
	}

	private void RefreshTexts()
	{
		for (int i = 0; i < Settings.Actions.Length; i++)
		{
			StickAction action = Settings.Actions[i];
			bool waiting = _capturing == action;
			_bindLabels[i].Text = waiting ? "Press a stick button..." : Settings.Get(action).Text;
			_bindLabels[i].ColorMask = waiting ? new Vector4(1f, 0.85f, 0.3f, 1f) : Vector4.One;
		}
		_status.Text = Sticks();
		_selection.Text = Armory.Seat == null ? "Sit in a cockpit, control seat or remote control to see its weapon groups (not a cryo chamber or passenger seat)." : $"{Armory.Groups.Count} weapon group(s). {Armory.Status()}";
	}

	/// <summary>The joysticks Fire Control can read, or why it falls back to the game's two.</summary>
	private static string Sticks()
	{
		string names = string.Join("; ", StickInput.DeviceNames);
		string text = names.Length == 0 ? "No joystick found. Plug it in; Fire Control looks again every 10 seconds." : "Joysticks: " + names;
		return StickInput.Problem == null ? text : text + "  " + StickInput.Problem;
	}

	private const string HelpText =
		"Fire Control lets you pick and fire your ship's weapon groups from joystick or HOTAS buttons while you fly. It works with the toolbar you already have and changes nothing on it.\n\n" +
		"WEAPON GROUPS\n" +
		"Make block groups in the terminal (K), as usual, for example \"Railguns\" or \"Missiles\". Every group on the ship you're flying (from a cockpit, control seat or remote control; not a cryo chamber or passenger seat) that holds at least one weapon you can use shows up, in name order. Only the weapons in it count; other blocks in the group are skipped. WeaponCore weapons and vanilla guns both work.\n\n" +
		"BUTTONS\n" +
		"Click Bind on a row, then press the stick button or hat direction for it. Click Bind again to cancel, Clear to unbind. One button does one thing: binding it again moves it.\n" +
		"- Next / Previous group: cycle through the weapon groups.\n" +
		"- Next / Previous gun: pick one gun of the group. In group mode the first press switches to single-gun mode on the gun shown; then it cycles.\n" +
		"- Fire (hold): fires the whole group, or the single gun, while held, and stops when you let go. Changing the selection while holding moves the fire to the new pick.\n" +
		"  WeaponCore only keeps a gun firing from a button when its Shoot Mode is Key Toggle or Key Fire. Guns on Mouse Control or AI Shoot are switched to Key Toggle while you hold Fire and back to their own mode when you let go, so your mouse keeps working as before. The first shot waits for the server to confirm the switch (about your ping).\n" +
		"- Group / single gun: switches between firing the whole group and the one gun.\n" +
		"- Turret mode: switches the selected group's turrets between turret AI, crosshair and fixed (see TURRETS).\n" +
		"- Mouse wheel up / down: one wheel notch per press, repeating while held, seated or on foot. Anything that uses the wheel sees it: toolbar slots, WeaponCore's target cycling. A hat direction works well here.\n\n" +
		"JOYSTICKS\n" +
		"Fire Control reads every attached joystick itself, sharing it with the game: all buttons and hats of a HOTAS stick and throttle can be bound, also the ones the game can't use (it stops at button 16 and one hat). The window lists the joysticks it found. Plugged one in? Reopen the window. Where it can't read them itself (Linux), it uses the game's two joysticks from Options > Controls, buttons 1 to 16 and one hat each. A button that is also bound in the game's own Controls does both things, so use free buttons.\n\n" +
		"TURRETS\n" +
		"Turrets in a group can work three ways, set per group with the Turret mode button or stick action:\n" +
		"- Turret AI: as you set them up in the terminal. They track and shoot on their own; Fire Control changes nothing.\n" +
		"- Crosshair: WeaponCore's Manual control mode. They aim where your crosshair points, so from the cockpit they act like forward guns, and Fire fires them. Free look moves them too. Weapons that don't allow Manual stay as they are. Turrets WeaponCore doesn't run have no crosshair mode and stay on their own AI.\n" +
		"- Fixed: their targeting (grids, projectiles, characters, meteors) is switched off, so after a few seconds they rest at their home position and Fire fires them along it. Home is relative to how the turret is mounted; turrets WeaponCore doesn't run have their target switches and idle rotation turned off and are turned straight out from their mount. WeaponCore weapons that need a target to fire won't fire in this mode unless you turn on their own Override switch in the terminal; Fire Control leaves that switch alone.\n" +
		"Switching sends the same setting changes you would make by hand in the terminal, a few per tick. Fire Control remembers what each turret had and puts it back when the group goes back to Turret AI, so change turret settings by hand only in Turret AI mode. The HUD line shows the mode.\n\n" +
		"STICK LOOK\n" +
		"Tick Stick looks around like the mouse and the flight stick does what moving the mouse does: on foot it turns your view; with Also while seated it turns the ship from a cockpit (hold free look to turn the view instead). The Roll list picks what rolls the ship or your jetpack as Q and E do: twisting the stick (left/right turns), or tilting it left/right (twisting turns), or nothing. The slider sets the speed; Invert up/down makes pushing forward look up. If the game's own joystick setup also uses the stick, both add up: switch one off.\n\n" +
		"HUD LINE\n" +
		"While seated, a line at the bottom left of the screen (above the game's status panel) shows the group or gun selected and whether it's firing (red while firing). Turn it off here or with /fc hud; changes of selection still show for a moment. Move HUD line closes this window and lets you place it with the mouse; it hides with the game's HUD.\n\n" +
		"WHAT IT DOES AND DOESN'T DO\n" +
		"Fire uses each weapon's own Shoot On / Shoot Off action, the same one a toolbar slot runs, so the server sees ordinary player fire. Fire Control never aims, picks targets or fires on its own, and fires no faster than the weapons allow. Turrets aim the way WeaponCore aims them: at targets of their own in Turret AI mode, at your crosshair in Crosshair mode. The stick does nothing while a window or chat is open, and held fire stops then. WeaponCore's own Shoot Mode on each weapon still applies.\n\n" +
		"PATCHES\n" +
		"Fire Control changes three game methods while it's loaded (Harmony), and only adds to what they return: the mouse movement and roll the game reads (for stick look) and the mouse state after the game reads the mouse (for the wheel buttons). If a patch can't be applied, that feature just stays off; all are removed when the plugin unloads.\n\n" +
		"CHAT\n" +
		"/fc opens this window. /fc hud turns the HUD line on or off. /fc check says what the selected group holds and each gun's WeaponCore Shoot Mode (details in the game log).\n\n" +
		"FILES\n" +
		"FireControl_Settings.txt in the plugin's local storage holds the bindings and the HUD switch, the same in every world. FireControl_<world>_Turrets.txt holds each group's turret mode and the turret settings to put back.";
}
