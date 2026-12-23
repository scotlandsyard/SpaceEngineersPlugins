using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TimShared;

namespace PriceBook;

/// <summary>
/// CSV files in the plugin's storage folder (no clipboard): Export writes PriceBook_Export_&lt;world&gt;.csv, Import reads
/// PriceBook_Import.csv. One row per listing; the store columns repeat on each row. Import only replaces a
/// store if its data is newer than what the book has.
/// </summary>
internal static class Csv
{
	public const string ImportFile = "PriceBook_Import.csv";

	private static readonly string[] Header = { "StoreId", "Store", "Grid", "Faction", "X", "Y", "Z", "SeenUtc", "Npc", "Kind", "TypeId", "SubtypeId", "Item", "Price", "Amount" };

	/// <summary>Largest import read, so a wrong file can't stall the game.</summary>
	private const int MaxImportRows = 50000;

	public static string ExportFile => $"PriceBook_Export_{Book.WorldPart()}.csv";

	/// <summary>Writes the given stores. Returns the number of rows written.</summary>
	public static int Export(IEnumerable<StoreRecord> stores)
	{
		StringBuilder text = new StringBuilder();
		text.AppendLine(string.Join(",", Header));
		int rows = 0;
		foreach (StoreRecord store in stores)
		{
			foreach (Listing listing in store.Listings)
			{
				string[] cells =
				{
					store.BlockId.ToString(CultureInfo.InvariantCulture), store.StoreName, store.GridName, store.FactionTag,
					store.X.ToString("F1", CultureInfo.InvariantCulture), store.Y.ToString("F1", CultureInfo.InvariantCulture), store.Z.ToString("F1", CultureInfo.InvariantCulture),
					store.SeenUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), store.Npc ? "1" : "0",
					listing.Sells ? "Sells" : "Buys", listing.TypeId, listing.SubtypeId, Book.ItemName(listing),
					listing.Price.ToString(CultureInfo.InvariantCulture), listing.Amount.ToString(CultureInfo.InvariantCulture)
				};
				text.AppendLine(string.Join(",", cells.Select(Quote)));
				rows++;
			}
		}
		using (TextWriter writer = PluginStorage.Write(ExportFile, typeof(Csv)))
		{
			writer.Write(text.ToString());
		}
		return rows;
	}

	/// <summary>Reads PriceBook_Import.csv into the book. Returns a line for the status bar.</summary>
	public static string Import()
	{
		if (!PluginStorage.FileExists(ImportFile, typeof(Csv)))
		{
			return $"No {ImportFile} in the Price Book folder. Put an exported file there under that name.";
		}
		Dictionary<long, StoreRecord> stores = new Dictionary<long, StoreRecord>();
		int bad = 0;
		int rows = 0;
		using (TextReader reader = PluginStorage.Read(ImportFile, typeof(Csv)))
		{
			string line = reader.ReadLine();
			if (line == null || !line.StartsWith("StoreId,", StringComparison.Ordinal))
			{
				return $"{ImportFile} is not a Price Book export (its first line should start with StoreId).";
			}
			while ((line = reader.ReadLine()) != null && rows < MaxImportRows)
			{
				rows++;
				List<string> cells = Split(line);
				if (cells.Count < Header.Length || !TryRow(cells, stores))
				{
					bad++;
				}
			}
		}
		int kept = stores.Values.Count(Book.Put);
		if (kept > 0)
		{
			Book.Commit();
		}
		int older = stores.Count - kept;
		string badText = bad > 0 ? $" {bad} row(s) could not be read." : "";
		return $"Imported {kept} store(s); {older} skipped because your data for them is newer.{badText}";
	}

	private static bool TryRow(List<string> c, Dictionary<long, StoreRecord> stores)
	{
		CultureInfo inv = CultureInfo.InvariantCulture;
		if (!long.TryParse(c[0], NumberStyles.Integer, inv, out long id)
			|| !double.TryParse(c[4], NumberStyles.Float, inv, out double x)
			|| !double.TryParse(c[5], NumberStyles.Float, inv, out double y)
			|| !double.TryParse(c[6], NumberStyles.Float, inv, out double z)
			|| !DateTime.TryParse(c[7], inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime seen)
			|| !long.TryParse(c[13], NumberStyles.Integer, inv, out long price)
			|| !int.TryParse(c[14], NumberStyles.Integer, inv, out int amount)
			|| price < 0 || amount < 0)
		{
			return false;
		}
		if (!stores.TryGetValue(id, out StoreRecord store))
		{
			store = new StoreRecord
			{
				BlockId = id,
				StoreName = Clip(c[1]),
				GridName = Clip(c[2]),
				FactionTag = Clip(c[3]),
				X = x,
				Y = y,
				Z = z,
				// Never in the future, so a wrong clock can't pin a store forever.
				SeenUtcTicks = Math.Min(seen.Ticks, DateTime.UtcNow.Ticks),
				Npc = c[8] == "1",
				Source = Source.Import
			};
			stores[id] = store;
		}
		store.Listings.Add(new Listing
		{
			Sells = c[9].Equals("Sells", StringComparison.OrdinalIgnoreCase),
			TypeId = Clip(c[10]),
			SubtypeId = Clip(c[11]),
			Price = price,
			Amount = amount
		});
		return true;
	}

	private static string Clip(string text)
	{
		text ??= "";
		return text.Length > 100 ? text.Substring(0, 100) : text;
	}

	private static string Quote(string cell)
	{
		cell ??= "";
		// A leading = + - @ would run as a formula in a spreadsheet, so those cells get a quote mark first.
		if (cell.Length > 0 && "=+-@".IndexOf(cell[0]) >= 0 && !double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
		{
			cell = "'" + cell;
		}
		return cell.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;
	}

	private static List<string> Split(string line)
	{
		List<string> cells = new List<string>();
		StringBuilder cell = new StringBuilder();
		bool quoted = false;
		for (int i = 0; i < line.Length; i++)
		{
			char ch = line[i];
			if (quoted)
			{
				if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
				{
					cell.Append('"');
					i++;
				}
				else if (ch == '"')
				{
					quoted = false;
				}
				else
				{
					cell.Append(ch);
				}
			}
			else if (ch == '"')
			{
				quoted = true;
			}
			else if (ch == ',')
			{
				cells.Add(Unescape(cell.ToString()));
				cell.Clear();
			}
			else
			{
				cell.Append(ch);
			}
		}
		cells.Add(Unescape(cell.ToString()));
		return cells;
	}

	private static string Unescape(string cell)
	{
		return cell.Length > 1 && cell[0] == '\'' && "=+-@".IndexOf(cell[1]) >= 0 ? cell.Substring(1) : cell;
	}
}
