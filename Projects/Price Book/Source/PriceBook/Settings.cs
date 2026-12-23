using System;
using System.IO;
using Sandbox.ModAPI;
using TimShared;
using VRage.Utils;

namespace PriceBook;

/// <summary>Window choices and chat settings, kept in the plugin's own storage (PriceBook_Settings.xml), same in every world.</summary>
public class Settings
{
	private const string FileName = "PriceBook_Settings.xml";

	public static Settings Current { get; private set; } = new Settings();

	/// <summary>Personality.Chattiness as a number (that type is internal, and the XML serializer needs public types).</summary>
	public int ChatLevel = (int)Personality.Chattiness.Normal;

	[System.Xml.Serialization.XmlIgnore]
	internal Personality.Chattiness Chattiness
	{
		get => (Personality.Chattiness)ChatLevel;
		set => ChatLevel = (int)value;
	}

	/// <summary>The name the chat lines show under; empty means the character's own name.</summary>
	public string DisplayName = "";

	/// <summary>0 = by item, 1 = by store, 2 = every listing.</summary>
	public int View;

	/// <summary>Index into the window's age filter.</summary>
	public int MaxAge;

	public static void Load()
	{
		try
		{
			Current = PluginStorage.FileExists(FileName, typeof(Settings)) ? PluginStorage.ReadXml<Settings>(FileName, typeof(Settings)) ?? new Settings() : new Settings();
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Settings unreadable, using defaults: {ex.Message}");
			Current = new Settings();
		}
	}

	public static void Save()
	{
		try
		{
			using TextWriter writer = PluginStorage.Write(FileName, typeof(Settings));
			writer.Write(MyAPIGateway.Utilities.SerializeToXML(Current));
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Settings save failed: {ex.Message}");
		}
	}
}
