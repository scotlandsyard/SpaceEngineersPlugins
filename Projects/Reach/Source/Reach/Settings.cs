using System;
using System.Globalization;
using System.IO;
using TimShared;
using VRage.Utils;

namespace Reach;

/// <summary>Reach's settings, kept in the plugin's own local storage file.</summary>
internal static class Settings
{
	private const string FileName = "Reach_Settings.txt";

	public const float MinRange = 5f;
	public const float MaxRange = 150f;

	public static bool Enabled = true;
	public static float Range = 50f;
	public static bool Drills = true;
	public static bool Welders = true;
	public static bool Grinders = true;

	/// <summary>Also draw the drill's sensor sphere (what it detects), not only the cut-out (what it digs).</summary>
	public static bool DrillSensor;

	public static bool Solid;

	public static void Load()
	{
		try
		{
			if (!PluginStorage.FileExists(FileName, typeof(Settings)))
				return;
			using TextReader reader = PluginStorage.Read(FileName, typeof(Settings));
			string line;
			while ((line = reader.ReadLine()) != null)
			{
				int eq = line.IndexOf('=');
				if (eq <= 0)
					continue;
				string key = line.Substring(0, eq).Trim();
				string value = line.Substring(eq + 1).Trim();
				bool on = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
				switch (key)
				{
					case "Enabled": Enabled = on; break;
					case "Drills": Drills = on; break;
					case "Welders": Welders = on; break;
					case "Grinders": Grinders = on; break;
					case "DrillSensor": DrillSensor = on; break;
					case "Solid": Solid = on; break;
					case "Range":
						if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float r))
							Range = Clamp(r);
						break;
				}
			}
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLine("Reach: could not load settings: " + e.Message);
		}
	}

	public static void Save()
	{
		try
		{
			using TextWriter writer = PluginStorage.Write(FileName, typeof(Settings));
			writer.WriteLine("Enabled=" + Enabled);
			writer.WriteLine("Range=" + Range.ToString(CultureInfo.InvariantCulture));
			writer.WriteLine("Drills=" + Drills);
			writer.WriteLine("Welders=" + Welders);
			writer.WriteLine("Grinders=" + Grinders);
			writer.WriteLine("DrillSensor=" + DrillSensor);
			writer.WriteLine("Solid=" + Solid);
		}
		catch (Exception e)
		{
			MyLog.Default.WriteLine("Reach: could not save settings: " + e.Message);
		}
	}

	public static float Clamp(float range) => Math.Max(MinRange, Math.Min(MaxRange, range));
}
