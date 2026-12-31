using System;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace FireControl;

/// <summary>
/// The HUD line: one label at a fixed spot on screen (bottom left by default, above the game's own status panel),
/// drawn by an invisible screen that never takes focus. The player can move it with the mouse from the window.
/// Hidden while the game's own HUD is hidden. Adapted from Fat Albert's HUD.
/// </summary>
internal static class Hud
{
	private static LineScreen s_screen;

	private static bool s_moveRequested;

	/// <summary>True while the line is being placed with the mouse.</summary>
	public static bool Moving { get; private set; }

	public static void Show(string text, bool firing)
	{
		if (s_screen == null || s_screen.State == MyGuiScreenState.CLOSED)
		{
			s_screen = new LineScreen();
			// Straight to the screen manager: MyGuiSandbox.AddScreen raises the mod API's GuiControlCreated, and WeaponCore
			// (and other mods) treat that as "a menu is open" until the screen closes, which blocked WeaponCore target selection.
			MyScreenManager.AddScreen(s_screen);
		}
		s_screen.Set(text, firing ? new Color(255, 110, 100) : Color.White, MyAPIGateway.Session?.Config?.HudState == 0);
	}

	public static void Hide()
	{
		s_screen?.Set("", Color.White, true);
	}

	public static void Close()
	{
		s_screen?.CloseScreen();
		s_screen = null;
		s_moveRequested = false;
	}

	/// <summary>Starts placing the line with the mouse, once the Fire Control window has closed (a screen opened in the same click as another closes gets no focus).</summary>
	public static void RequestMove()
	{
		s_moveRequested = true;
	}

	/// <summary>Called every tick from the session.</summary>
	public static void Update(bool windowOpen)
	{
		if (!s_moveRequested || windowOpen)
		{
			return;
		}
		s_moveRequested = false;
		Show(Armory.Seat == null ? "Fire Control: HUD line" : Armory.Status(), false);
		MyGuiSandbox.AddScreen(new MoveScreen(s_screen));
	}

	private static Vector2 Position(float x, float y)
	{
		return new Vector2(x - 0.5f, y - 0.5f);
	}

	private sealed class LineScreen : MyGuiScreenBase
	{
		private MyGuiControlLabel _label;

		public LineScreen()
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
			return "FireControlHud";
		}

		public override void RecreateControls(bool constructor)
		{
			base.RecreateControls(constructor);
			_label = new MyGuiControlLabel(Position(Settings.HudX, Settings.HudY), null, "", null, 0.75f, "White", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
			Controls.Add(_label);
		}

		public Vector2 TextSize => _label.GetTextSize();

		public void MoveTo(Vector2 topLeft)
		{
			_label.Position = Position(topLeft.X, topLeft.Y);
		}

		public void Set(string text, Color color, bool hidden)
		{
			_label.Text = text;
			_label.ColorMask = color.ToVector4();
			_label.Visible = !hidden && !string.IsNullOrEmpty(text);
		}
	}

	private sealed class MoveScreen : MyGuiScreenBase
	{
		private readonly LineScreen _line;

		private readonly Vector2 _start;

		private bool _placed;

		public MoveScreen(LineScreen line)
			: base(new Vector2(0.5f, 0.5f), null, new Vector2(1f, 1f))
		{
			_line = line;
			_start = new Vector2(Settings.HudX, Settings.HudY);
			Moving = true;
			CanHideOthers = false;
			EnabledBackgroundFade = false;
			m_closeOnEsc = true;
			RecreateControls(constructor: true);
		}

		public override string GetFriendlyName()
		{
			return "FireControlHudMove";
		}

		public override void RecreateControls(bool constructor)
		{
			base.RecreateControls(constructor);
			Controls.Add(new MyGuiControlLabel(new Vector2(0f, -0.4f), null, "Fire Control HUD line: move the mouse to place it, left click to keep it there. Esc or right click puts it back.", null, 0.9f, "White", MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER));
		}

		public override void HandleInput(bool receivedFocusInThisUpdate)
		{
			base.HandleInput(receivedFocusInThisUpdate);
			Vector2 mouse = MyGuiManager.MouseCursorPosition;
			// GUI coordinates run 0-1 over a 4:3 area in the middle of the screen; on a wide screen the edges are past 0 and 1.
			Rectangle full = MyGuiManager.GetFullscreenRectangle();
			Vector2 min = MyGuiManager.GetNormalizedCoordinateFromScreenCoordinate(new Vector2(full.Left, full.Top));
			Vector2 max = MyGuiManager.GetNormalizedCoordinateFromScreenCoordinate(new Vector2(full.Right, full.Bottom));
			Vector2 size = _line?.TextSize ?? Vector2.Zero;
			Vector2 topLeft = new Vector2(MathHelper.Clamp(mouse.X, min.X, Math.Max(min.X, max.X - size.X)), MathHelper.Clamp(mouse.Y, min.Y, Math.Max(min.Y, max.Y - size.Y)));
			_line?.MoveTo(topLeft);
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
				_line?.MoveTo(_start);
			}
			Moving = false;
			base.OnClosed();
		}
	}
}
