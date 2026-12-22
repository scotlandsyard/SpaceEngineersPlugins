using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Weapons;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace Reach;

/// <summary>
/// While the local character holds a hand drill, draws the working spheres of nearby ship drills, welders and
/// grinders. Client-side drawing only: it reads block definitions and positions and sends nothing anywhere.
/// </summary>
[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
public class ReachSession : MySessionComponentBase
{
	private const string ChatSender = "Reach";
	private const int RefreshTicks = 60;
	private const int MaxSpheres = 150;
	private const int WireDivideRatio = 16;

	// PostPP draws after tone mapping and bloom, so the colours show as given (Standard blend let bright lines bloom to white).
	private const MyBillboard.BlendTypeEnum Blend = MyBillboard.BlendTypeEnum.PostPP;

	private static readonly MyStringId LineMaterial = MyStringId.GetOrCompute("WeaponLaser");
	private static readonly MyStringId FaceMaterial = MyStringId.GetOrCompute("Square");

	private static readonly Color DrillColor = new Color(255, 140, 0);
	private static readonly Color SensorColor = new Color(255, 230, 80);
	private static readonly Color WelderColor = new Color(0, 200, 255);
	private static readonly Color GrinderColor = new Color(255, 60, 40);

	private readonly List<MyCubeBlock> m_tools = new List<MyCubeBlock>();
	private readonly List<MyEntity> m_entities = new List<MyEntity>();
	private readonly List<KeyValuePair<double, MyCubeBlock>> m_sortBuffer = new List<KeyValuePair<double, MyCubeBlock>>();
	private bool m_active;
	private int m_tick;
	private bool m_loaded;

	public override void BeforeStart()
	{
		if (MyAPIGateway.Utilities == null || MyAPIGateway.Utilities.IsDedicated)
			return;
		Settings.Load();
		MyAPIGateway.Utilities.MessageEntered += OnMessageEntered;
		m_loaded = true;
	}

	protected override void UnloadData()
	{
		if (m_loaded)
			MyAPIGateway.Utilities.MessageEntered -= OnMessageEntered;
		m_loaded = false;
		m_tools.Clear();
	}

	public override void UpdateAfterSimulation()
	{
		if (!m_loaded)
			return;
		try
		{
			m_active = Settings.Enabled && HoldsHandDrill();
			if (!m_active)
			{
				m_tools.Clear();
				m_tick = RefreshTicks; // refresh at once when the drill comes out
				return;
			}
			if (++m_tick >= RefreshTicks)
			{
				m_tick = 0;
				Refresh();
			}
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLine("Reach: update failed: " + e);
			m_active = false;
			m_tools.Clear();
		}
	}

	private static bool HoldsHandDrill()
	{
		IMyCharacter character = MyAPIGateway.Session?.Player?.Character;
		return character != null && !character.IsDead && character.EquippedTool is MyHandDrill;
	}

	/// <summary>Collects the tool blocks within range, nearest first, at most MaxSpheres of them.</summary>
	private void Refresh()
	{
		m_tools.Clear();
		Vector3D center = MyAPIGateway.Session.Camera?.Position ?? MyAPIGateway.Session.Player.Character.WorldMatrix.Translation;
		double range = Settings.Range;
		double rangeSq = range * range;
		BoundingSphereD sphere = new BoundingSphereD(center, range);
		m_entities.Clear();
		MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, m_entities);
		m_sortBuffer.Clear();
		foreach (MyEntity entity in m_entities)
		{
			if (!(entity is MyCubeGrid grid) || grid.MarkedForClose)
				continue;
			foreach (MyCubeBlock block in grid.GetFatBlocks())
			{
				if (!Wanted(block))
					continue;
				double distSq = Vector3D.DistanceSquared(block.PositionComp.WorldMatrixRef.Translation, center);
				if (distSq <= rangeSq)
					m_sortBuffer.Add(new KeyValuePair<double, MyCubeBlock>(distSq, block));
			}
		}
		m_entities.Clear();
		m_sortBuffer.Sort((a, b) => a.Key.CompareTo(b.Key));
		int count = Math.Min(MaxSpheres, m_sortBuffer.Count);
		for (int i = 0; i < count; i++)
			m_tools.Add(m_sortBuffer[i].Value);
		m_sortBuffer.Clear();
	}

	private static bool Wanted(MyCubeBlock block)
	{
		if (block is MyShipDrill)
			return Settings.Drills;
		if (block is Sandbox.ModAPI.IMyShipWelder)
			return Settings.Welders;
		if (block is MyShipGrinder)
			return Settings.Grinders;
		return false;
	}

	public override void Draw()
	{
		if (!m_loaded || !m_active || m_tools.Count == 0)
			return;
		try
		{
			var camera = MyAPIGateway.Session.Camera;
			if (camera == null)
				return;
			Vector3D camPos = camera.Position;
			Vector3D camFwd = camera.WorldMatrix.Forward;
			foreach (MyCubeBlock block in m_tools)
			{
				if (block.MarkedForClose || block.CubeGrid == null)
					continue;
				bool working = block.IsFunctional && (!(block is MyFunctionalBlock fb) || fb.Enabled);
				if (block is MyShipDrill drill)
				{
					if (!(drill.BlockDefinition is MyShipDrillDefinition def))
						continue;
					MatrixD wm = drill.PositionComp.WorldMatrixRef;
					DrawSphere(wm.Translation + wm.Forward * def.CutOutOffset, def.CutOutRadius, DrillColor, working, camPos, camFwd);
					if (Settings.DrillSensor)
						DrawSphere(wm.Translation + wm.Forward * def.SensorOffset, def.SensorRadius, SensorColor * 0.6f, working, camPos, camFwd);
				}
				else if (block is MyShipToolBase tool)
				{
					// The game keeps this sphere in grid coordinates: the model's detector_shiptool dummy,
					// moved along the dummy's own Forward by SensorOffset (MyShipToolBase.LoadDummies).
					BoundingSphere local = tool.DetectorSphere;
					Vector3D center;
					float radius;
					if (local.Radius > 0f)
					{
						center = Vector3D.Transform(local.Center, tool.CubeGrid.WorldMatrix);
						radius = local.Radius;
					}
					else if (tool.BlockDefinition is MyShipToolDefinition toolDef)
					{
						// Model without the dummy: fall back to the block's own forward.
						MatrixD wm = tool.PositionComp.WorldMatrixRef;
						center = wm.Translation + wm.Forward * toolDef.SensorOffset;
						radius = toolDef.SensorRadius;
					}
					else
					{
						continue;
					}
					DrawSphere(center, radius, block is Sandbox.ModAPI.IMyShipWelder ? WelderColor : GrinderColor, working, camPos, camFwd);
				}
			}
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLine("Reach: draw failed: " + e);
			m_active = false;
		}
	}

	private static void DrawSphere(Vector3D center, float radius, Color color, bool working, Vector3D camPos, Vector3D camFwd)
	{
		if (radius <= 0f)
			return;
		// Skip spheres wholly behind the camera.
		if (Vector3D.Dot(center - camPos, camFwd) < -radius)
			return;
		if (!working)
			color *= 0.35f;
		MatrixD matrix = MatrixD.CreateTranslation(center);
		float thickness = MathHelper.Clamp(radius * 0.012f, 0.008f, 0.05f);
		if (Settings.Solid)
		{
			Color face = color * 0.15f;
			MySimpleObjectDraw.DrawTransparentSphere(ref matrix, radius, ref face, MySimpleObjectRasterizer.Solid, WireDivideRatio,
				FaceMaterial, null, -1f, -1, null, Blend, 1f);
		}
		MySimpleObjectDraw.DrawTransparentSphere(ref matrix, radius, ref color, MySimpleObjectRasterizer.Wireframe, WireDivideRatio,
			null, LineMaterial, thickness, -1, null, Blend, 1f);
	}

	private void OnMessageEntered(string messageText, ref bool sendToOthers)
	{
		string[] words = (messageText ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0 || !words[0].Equals("/reach", StringComparison.OrdinalIgnoreCase))
			return;
		sendToOthers = false;
		string arg = words.Length > 1 ? words[1].ToLowerInvariant() : "";
		switch (arg)
		{
			case "":
				Settings.Enabled = !Settings.Enabled;
				break;
			case "on":
				Settings.Enabled = true;
				break;
			case "off":
				Settings.Enabled = false;
				break;
			case "range":
				if (words.Length > 2 && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float r))
				{
					Settings.Range = Settings.Clamp(r);
					m_tick = RefreshTicks;
				}
				else
				{
					Say($"Usage: /reach range <{Settings.MinRange:0}-{Settings.MaxRange:0} m>");
					return;
				}
				break;
			case "drill":
			case "drills":
				Settings.Drills = !Settings.Drills;
				m_tick = RefreshTicks;
				break;
			case "welder":
			case "welders":
				Settings.Welders = !Settings.Welders;
				m_tick = RefreshTicks;
				break;
			case "grinder":
			case "grinders":
				Settings.Grinders = !Settings.Grinders;
				m_tick = RefreshTicks;
				break;
			case "sensor":
				Settings.DrillSensor = !Settings.DrillSensor;
				break;
			case "solid":
				Settings.Solid = !Settings.Solid;
				break;
			case "help":
				Say("Hold a hand drill to see ship drill, welder and grinder ranges. /reach [on|off], /reach range <m>, /reach drill|welder|grinder|sensor|solid (toggle), /reach status");
				return;
			case "status":
				break;
			default:
				Say("Unknown option. Try /reach help");
				return;
		}
		Settings.Save();
		Say(Status());
	}

	private static string Status()
	{
		string Flag(bool b) => b ? "on" : "off";
		return $"{Flag(Settings.Enabled)}, range {Settings.Range:0} m. Drills {Flag(Settings.Drills)} (sensor {Flag(Settings.DrillSensor)}), welders {Flag(Settings.Welders)}, grinders {Flag(Settings.Grinders)}, solid {Flag(Settings.Solid)}.";
	}

	private static void Say(string text)
	{
		MyAPIGateway.Utilities.ShowMessage(ChatSender, text);
	}
}
