using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using TimShared;
using VRage.Game;
using VRage.ObjectBuilders;
using VRage.Utils;

namespace PriceBook;

/// <summary>
/// The price book for the current world: one record per store block, replaced whenever newer data for it comes in.
/// Saved in the plugin's own storage folder, PriceBook_Stores_&lt;world&gt;.xml. Call on the game thread.
/// </summary>
internal static class Book
{
	private static BookFile s_file;

	private static string s_fileName;

	private static readonly Dictionary<string, string> s_names = new Dictionary<string, string>();

	/// <summary>Raised after the book changes, so an open window can refresh.</summary>
	public static event Action Changed;

	public static List<StoreRecord> Stores
	{
		get
		{
			EnsureLoaded();
			return s_file.Stores;
		}
	}

	/// <summary>A safe file-name part for the current world.</summary>
	public static string WorldPart()
	{
		string world = MyAPIGateway.Session?.Name ?? "Unknown";
		return new string(world.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
	}

	/// <summary>
	/// Keeps <paramref name="record"/> unless the book already has newer data for the same store. Returns true if
	/// it was kept. Imports and boards never replace what you saw yourself at the same time or later.
	/// </summary>
	public static bool Put(StoreRecord record)
	{
		EnsureLoaded();
		int index = s_file.Stores.FindIndex(s => s.BlockId == record.BlockId);
		if (index >= 0)
		{
			if (s_file.Stores[index].SeenUtcTicks > record.SeenUtcTicks)
			{
				return false;
			}
			s_file.Stores[index] = record;
		}
		else
		{
			s_file.Stores.Add(record);
		}
		return true;
	}

	/// <summary>Saves and tells the window. Call once after one or more Put calls.</summary>
	public static void Commit()
	{
		Save();
		Changed?.Invoke();
	}

	public static int Forget(IEnumerable<StoreRecord> stores)
	{
		EnsureLoaded();
		HashSet<long> ids = new HashSet<long>(stores.Select(s => s.BlockId));
		int removed = s_file.Stores.RemoveAll(s => ids.Contains(s.BlockId));
		if (removed > 0)
		{
			Commit();
		}
		return removed;
	}

	/// <summary>The item's name as the game shows it (modded items too), or its subtype if no definition is loaded.</summary>
	public static string ItemName(Listing listing)
	{
		string key = listing.Key;
		if (s_names.TryGetValue(key, out string name))
		{
			return name;
		}
		name = listing.SubtypeId;
		try
		{
			if (listing.TypeId != "Prefab" && listing.TypeId != "Gas"
				&& MyObjectBuilderType.TryParse("MyObjectBuilder_" + listing.TypeId, out MyObjectBuilderType type)
				&& MyDefinitionManager.Static.TryGetDefinition(new MyDefinitionId(type, listing.SubtypeId), out MyDefinitionBase definition))
			{
				name = definition.DisplayNameText ?? name;
			}
			// Ores and ingots share names ("Iron"), so say which.
			if (listing.TypeId == "Ore" && !name.EndsWith(" Ore", StringComparison.OrdinalIgnoreCase) && name != "Ice" && name != "Stone")
			{
				name += " Ore";
			}
			else if (listing.TypeId == "Ingot" && !name.EndsWith(" Ingot", StringComparison.OrdinalIgnoreCase) && name != "Gravel")
			{
				name += " Ingot";
			}
			else if (listing.TypeId == "Prefab")
			{
				name = "Ship: " + name;
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Item name for {key}: {ex.Message}");
		}
		s_names[key] = name;
		return name;
	}

	private static void EnsureLoaded()
	{
		string fileName = $"PriceBook_Stores_{WorldPart()}.xml";
		if (s_file != null && s_fileName == fileName)
		{
			return;
		}
		s_fileName = fileName;
		s_file = new BookFile();
		try
		{
			if (PluginStorage.FileExists(fileName, typeof(Book)))
			{
				s_file = PluginStorage.ReadXml<BookFile>(fileName, typeof(Book)) ?? new BookFile();
				s_file.Stores ??= new List<StoreRecord>();
				foreach (StoreRecord store in s_file.Stores)
				{
					store.Listings ??= new List<Listing>();
				}
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Could not read {fileName}, starting empty (the old file is kept): {ex.Message}");
		}
	}

	private static void Save()
	{
		if (s_file == null)
		{
			return;
		}
		try
		{
			using TextWriter writer = PluginStorage.Write(s_fileName, typeof(Book));
			writer.Write(MyAPIGateway.Utilities.SerializeToXML(s_file));
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Save failed: {ex.Message}");
		}
	}

	/// <summary>Forgets the loaded book so the next world starts fresh.</summary>
	public static void Unload()
	{
		s_file = null;
		s_fileName = null;
		s_names.Clear();
		Changed = null;
	}
}
