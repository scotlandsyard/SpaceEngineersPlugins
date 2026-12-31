using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace DamageReport;

/// <summary>
/// The HUD overlay: up to three short lines with the report for the grid you're piloting (or the one picked last in
/// the window). Turned on and off with the hotkey (Ctrl+Alt+D by default, HudKey in the settings file), /dr hud or the
/// HUD button in the window; moved with Move HUD or /dr hud move. Rechecked every ten seconds, spread over frames like
/// the window's survey.
/// </summary>
internal static class Hud
{
	private const int RefreshTicks = 600;

	private const int MaxParts = 4;

	private static HudScreen s_screen;

	private static Survey s_survey;

	private static int s_tick = RefreshTicks - 1;

	private static string s_keyText;

	private static bool s_moveRequested;

	private static MyKeys s_key;

	private static bool s_ctrl;

	private static bool s_alt;

	private static bool s_shift;

	public static string KeyName => Settings.HudKey;

	public static void Toggle()
	{
		Settings.Hud = !Settings.Hud;
		Settings.Save();
		s_tick = RefreshTicks - 1;
		MyAPIGateway.Utilities.ShowNotification($"Damage Report HUD {(Settings.Hud ? "on" : "off")} ({KeyName})", 2000);
	}

	/// <summary>
	/// Starts placing the HUD with the mouse. The placing screen opens once the Damage Report window has closed:
	/// opening a screen in the same click that closes another leaves it without proper focus.
	/// </summary>
	public static void RequestMove()
	{
		if (!Settings.Hud)
		{
			Settings.Hud = true;
			Settings.Save();
			s_tick = RefreshTicks - 1;
		}
		s_moveRequested = true;
	}

	/// <summary>Called every tick from the session.</summary>
	public static void Update()
	{
		CheckHotkey();
		if (!Settings.Hud && !Settings.Highlight)
		{
			Close();
			Highlight.Clear();
			return;
		}
		if (!Settings.Hud)
		{
			CloseScreen();
		}
		else
		{
			if (s_screen == null || s_screen.State == MyGuiScreenState.CLOSED)
			{
				s_screen = new HudScreen();
				// Straight to the screen manager: MyGuiSandbox.AddScreen raises the mod API's GuiControlCreated, and WeaponCore
				// (and other mods) treat that as "a menu is open" until the screen closes, which blocked WeaponCore target selection.
				MyScreenManager.AddScreen(s_screen);
			}
			if (s_moveRequested && !DamageReportScreen.IsOpen)
			{
				s_moveRequested = false;
				MyGuiSandbox.AddScreen(new MoveScreen(s_screen));
			}
			// The game's own HUD hidden (Tab) hides this too.
			s_screen.Hidden = MyAPIGateway.Session?.Config?.HudState == 0;
		}
		// The same survey feeds the HUD and the in-world highlight.
		if (s_survey != null)
		{
			if (s_survey.Step())
			{
				Highlight.Set(s_survey);
				Show(s_survey);
				s_survey = null;
			}
			return;
		}
		if (++s_tick < RefreshTicks)
		{
			return;
		}
		s_tick = 0;
		Start();
	}

	/// <summary>Checks again on the next tick (after the highlight is turned on, say).</summary>
	public static void RefreshSoon()
	{
		s_tick = RefreshTicks - 1;
	}

	public static void Close()
	{
		s_survey = null;
		CloseScreen();
	}

	private static void CloseScreen()
	{
		if (s_screen != null)
		{
			s_screen.CloseScreen();
			s_screen = null;
		}
	}

	public static void Unload()
	{
		Close();
		s_moveRequested = false;
		s_tick = RefreshTicks - 1;
	}

	/// <summary>The grid you're piloting if it has a plan, else the one picked last in the window.</summary>
	private static MyCubeGrid PickGrid()
	{
		MyCubeGrid piloted = Grids.Controlled();
		if (piloted != null && (PlanStore.Has(piloted.EntityId) || DamageReportScreen.LastGridId == 0))
		{
			return piloted;
		}
		if (DamageReportScreen.LastGridId != 0 && MyEntities.TryGetEntityById(DamageReportScreen.LastGridId, out MyCubeGrid picked))
		{
			return picked;
		}
		return piloted;
	}

	private static void Start()
	{
		MyCubeGrid grid = PickGrid();
		if (grid == null)
		{
			Highlight.Clear();
			Lines(("Damage Report: pilot a grid, or pick one in the window (/dr)", MutedColor));
			return;
		}
		string name = grid.DisplayName ?? "grid";
		if (!Grids.CanRead(grid, out string why))
		{
			Highlight.Clear();
			Lines(($"Damage Report: {name}", Color.White), (why, MutedColor));
			return;
		}
		Plan plan = PlanStore.Get(grid.EntityId);
		if (plan == null)
		{
			Highlight.Clear();
			Lines(($"Damage Report: {name} has no plan. Line it up in the window (/dr)", MutedColor));
			return;
		}
		s_survey = new Survey(plan, grid);
	}

	private static void Show(Survey survey)
	{
		string name = survey.Grid.DisplayName ?? "grid";
		if (survey.Lost)
		{
			Lines(($"Damage Report: {name}", Color.White), ("Alignment lost: line it up again in the window (/dr)", WarnColor));
			return;
		}
		if (survey.Failed != null)
		{
			Lines(($"Damage Report: {name}", Color.White), (survey.Failed, MutedColor));
			return;
		}
		int missing = survey.Count(RowKind.Missing);
		int damaged = survey.Count(RowKind.Damaged);
		int changed = Settings.ShowChanged ? survey.Count(RowKind.Changed) : 0;
		List<(string, Color)> lines = new List<(string, Color)>();
		if (missing + damaged + changed == 0)
		{
			lines.Add(($"Damage Report: {name} - all clear", GoodColor));
		}
		else
		{
			List<string> counts = new List<string>();
			if (missing > 0)
			{
				counts.Add($"{missing} missing");
			}
			if (damaged > 0)
			{
				counts.Add($"{damaged} damaged");
			}
			if (changed > 0)
			{
				counts.Add($"{changed} changed");
			}
			lines.Add(($"Damage Report: {name} - {string.Join(", ", counts)}", missing > 0 ? BadColor : WarnColor));
			List<KeyValuePair<string, int>> parts = survey.Parts.OrderByDescending(p => p.Value).ThenBy(p => p.Key).ToList();
			if (parts.Count > 0)
			{
				string needs = string.Join(", ", parts.Take(MaxParts).Select(p => $"{Survey.ComponentName(p.Key)} {p.Value}"));
				string more = parts.Count > MaxParts ? $" (+{parts.Count - MaxParts} more)" : "";
				lines.Add(($"Repair: {needs}{more}", Color.White));
			}
		}
		if (!string.IsNullOrEmpty(survey.Plan.Warning))
		{
			lines.Add((survey.Plan.Warning, WarnColor));
		}
		Lines(lines.ToArray());
	}

	private static void Lines(params (string Text, Color Color)[] lines)
	{
		s_screen?.SetLines(lines);
	}

	private static Color MutedColor => new Color(150, 160, 170);

	private static Color GoodColor => new Color(140, 230, 140);

	private static Color WarnColor => new Color(255, 220, 110);

	private static Color BadColor => new Color(255, 120, 110);

	/// <summary>The hotkey from the settings ("Ctrl+Alt+D"); ignored while chat or a menu with a cursor is open.</summary>
	private static void CheckHotkey()
	{
		VRage.ModAPI.IMyInput input = MyAPIGateway.Input;
		if (input == null || MyAPIGateway.Gui == null || MyAPIGateway.Gui.ChatEntryVisible || MyAPIGateway.Gui.IsCursorVisible)
		{
			return;
		}
		if (s_keyText != Settings.HudKey)
		{
			ParseKey(Settings.HudKey);
		}
		if (s_key == MyKeys.None || !input.IsNewKeyPressed(s_key))
		{
			return;
		}
		if (s_ctrl == input.IsAnyCtrlKeyPressed() && s_alt == input.IsAnyAltKeyPressed() && s_shift == input.IsAnyShiftKeyPressed())
		{
			Toggle();
		}
	}

	private static void ParseKey(string text)
	{
		s_keyText = text;
		s_key = MyKeys.None;
		s_ctrl = s_alt = s_shift = false;
		foreach (string part in (text ?? "").Split('+').Select(p => p.Trim()).Where(p => p.Length > 0))
		{
			switch (part.ToLowerInvariant())
			{
			case "ctrl":
			case "control":
				s_ctrl = true;
				break;
			case "alt":
				s_alt = true;
				break;
			case "shift":
				s_shift = true;
				break;
			default:
				if (Enum.TryParse(part, ignoreCase: true, out MyKeys key))
				{
					s_key = key;
				}
				else
				{
					MyLog.Default.WriteLineAndConsole($"[DamageReport] HUD key '{text}': unknown key '{part}'");
				}
				break;
			}
		}
	}

	/// <summary>
	/// A screen that only draws: set up like the game's own HUD screen (MyGuiScreenHudBase), so it never takes focus
	/// or input and stays under menus.
	/// </summary>
	private class HudScreen : MyGuiScreenBase
	{
		private const float LineHeight = 0.03f;

		private readonly MyGuiControlLabel[] _lines = new MyGuiControlLabel[3];

		private bool _hidden;

		/// <summary>Controls sit relative to the screen's centre (0.5, 0.5); the settings hold the top-left in screen coordinates.</summary>
		private static Vector2 LinePosition(float x, float y, int line)
		{
			return new Vector2(x - 0.5f, y - 0.5f + line * LineHeight);
		}

		public HudScreen()
			: base(new Vector2(0.5f, 0.5f))
		{
			CanBeHidden = true;
			CanHideOthers = false;
			CanHaveFocus = false;
			m_drawEvenWithoutFocus = true;
			m_closeOnEsc = false;
			RecreateControls(constructor: true);
		}

		public override string GetFriendlyName()
		{
			return "DamageReportHud";
		}

		public override void RecreateControls(bool constructor)
		{
			base.RecreateControls(constructor);
			for (int i = 0; i < _lines.Length; i++)
			{
				_lines[i] = new MyGuiControlLabel(LinePosition(Settings.HudX, Settings.HudY, i), null, "", null, 0.75f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
				Controls.Add(_lines[i]);
			}
			SetLines(("Damage Report: checking...", MutedColor));
		}

		/// <summary>Width of the widest line and height down to the last line with text.</summary>
		public Vector2 TextSize
		{
			get
			{
				Vector2 size = Vector2.Zero;
				for (int i = 0; i < _lines.Length; i++)
				{
					if (string.IsNullOrEmpty(_lines[i].Text))
					{
						continue;
					}
					Vector2 line = _lines[i].GetTextSize();
					size.X = Math.Max(size.X, line.X);
					size.Y = i * LineHeight + line.Y;
				}
				return size;
			}
		}

		public void MoveTo(Vector2 topLeft)
		{
			for (int i = 0; i < _lines.Length; i++)
			{
				_lines[i].Position = LinePosition(topLeft.X, topLeft.Y, i);
			}
		}

		public bool Hidden
		{
			set
			{
				if (_hidden == value)
				{
					return;
				}
				_hidden = value;
				foreach (MyGuiControlLabel line in _lines)
				{
					line.Visible = !value;
				}
			}
		}

		public void SetLines(params (string Text, Color Color)[] lines)
		{
			for (int i = 0; i < _lines.Length; i++)
			{
				_lines[i].Text = i < lines.Length ? lines[i].Text : "";
				_lines[i].ColorMask = (i < lines.Length ? lines[i].Color : Color.White).ToVector4();
				_lines[i].Visible = !_hidden;
			}
		}
	}

	/// <summary>
	/// Placing the HUD: the HUD follows the mouse; a left click puts it there and saves the spot, Esc or a right click
	/// puts it back where it was.
	/// </summary>
	private class MoveScreen : MyGuiScreenBase
	{
		private readonly HudScreen _hud;

		private readonly Vector2 _start;

		private bool _placed;

		public MoveScreen(HudScreen hud)
			: base(new Vector2(0.5f, 0.5f), null, new Vector2(1f, 1f))
		{
			_hud = hud;
			_start = new Vector2(Settings.HudX, Settings.HudY);
			CanHideOthers = false;
			EnabledBackgroundFade = false;
			m_closeOnEsc = true;
			RecreateControls(constructor: true);
		}

		public override string GetFriendlyName()
		{
			return "DamageReportHudMove";
		}

		public override void RecreateControls(bool constructor)
		{
			base.RecreateControls(constructor);
			Controls.Add(new MyGuiControlLabel(new Vector2(0f, -0.4f), null, "Damage Report HUD: move the mouse to place it, left click to keep it there. Esc or right click puts it back.", null, 0.9f, "White", MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER));
		}

		public override void HandleInput(bool receivedFocusInThisUpdate)
		{
			base.HandleInput(receivedFocusInThisUpdate);
			Vector2 mouse = MyGuiManager.MouseCursorPosition;
			// GUI coordinates run 0-1 over a 4:3 area in the middle of the screen; on a wide screen the edges are past 0 and 1.
			Rectangle full = MyGuiManager.GetFullscreenRectangle();
			Vector2 min = MyGuiManager.GetNormalizedCoordinateFromScreenCoordinate(new Vector2(full.Left, full.Top));
			Vector2 max = MyGuiManager.GetNormalizedCoordinateFromScreenCoordinate(new Vector2(full.Right, full.Bottom));
			Vector2 size = _hud?.TextSize ?? Vector2.Zero;
			Vector2 topLeft = new Vector2(MathHelper.Clamp(mouse.X, min.X, Math.Max(min.X, max.X - size.X)), MathHelper.Clamp(mouse.Y, min.Y, Math.Max(min.Y, max.Y - size.Y)));
			_hud?.MoveTo(topLeft);
			if (receivedFocusInThisUpdate)
			{
				return;
			}
			if (MyInput.Static.IsNewLeftMousePressed())
			{
				_placed = true;
				Settings.HudX = topLeft.X;
				Settings.HudY = topLeft.Y;
				Settings.Save();
				CloseScreen();
			}
			else if (MyInput.Static.IsNewRightMousePressed())
			{
				CloseScreen();
			}
		}

		protected override void OnClosed()
		{
			if (!_placed)
			{
				_hud?.MoveTo(_start);
			}
			base.OnClosed();
		}
	}
}
