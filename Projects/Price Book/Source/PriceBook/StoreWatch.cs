using System;
using System.Collections.Generic;
using HarmonyLib;
using Sandbox.Game.Entities.Blocks;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace PriceBook;

/// <summary>
/// Saves a store's offers and orders when the server answers this client's request for them, which the game only
/// makes when you open the store's screen. One Harmony prefix on MyStoreBlock.OnGetStoreItemsResult (the
/// game's client event for that answer); it reads the list and changes nothing. Nothing is sent to the server.
/// Store lists the game receives in other ways (when a grid streams in, or someone else opens a store) are
/// deliberately not read: that would show stores you never looked at.
/// </summary>
internal static class StoreWatch
{
	private const string HarmonyId = "PriceBook";

	private static Harmony s_harmony;

	/// <summary>A store was saved: the new record and the one it replaced (null for a store new to the book). For the chat lines.</summary>
	public static event Action<StoreRecord, StoreRecord> Saved;

	public static void Apply()
	{
		try
		{
			s_harmony = new Harmony(HarmonyId);
			s_harmony.Patch(AccessTools.Method(typeof(MyStoreBlock), "OnGetStoreItemsResult"), prefix: new HarmonyMethod(typeof(StoreWatch), nameof(ResultPrefix)));
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Could not watch store screens, the price book won't fill: {ex}");
		}
	}

	public static void Remove()
	{
		s_harmony?.UnpatchAll(HarmonyId);
		s_harmony = null;
	}

	// Parameter names match the game method's (storeItems, isNpc), which is how Harmony passes them.
	private static void ResultPrefix(MyStoreBlock __instance, List<MyStoreItem> storeItems, bool isNpc)
	{
		try
		{
			if (__instance == null || storeItems == null || PriceBookSession.Instance == null)
			{
				return;
			}
			StoreRecord record = Read(__instance, storeItems, isNpc);
			StoreRecord old = Book.Stores.Find(s => s.BlockId == record.BlockId);
			if (Book.Put(record))
			{
				Book.Commit();
				Saved?.Invoke(record, old);
			}
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] Reading a store: {ex.Message}");
		}
	}

	private static StoreRecord Read(MyStoreBlock block, List<MyStoreItem> items, bool isNpc)
	{
		IMyTerminalBlock terminal = block;
		IMyFaction faction = MyAPIGateway.Session?.Factions?.TryGetPlayerFaction(block.OwnerId);
		var position = block.PositionComp.GetPosition();
		StoreRecord record = new StoreRecord
		{
			BlockId = block.EntityId,
			StoreName = terminal.CustomName ?? block.DisplayNameText ?? "",
			GridName = block.CubeGrid?.DisplayName ?? "",
			FactionTag = faction?.Tag ?? "",
			X = position.X,
			Y = position.Y,
			Z = position.Z,
			SeenUtcTicks = DateTime.UtcNow.Ticks,
			Npc = isNpc,
			Source = Source.Seen
		};
		foreach (MyStoreItem item in items)
		{
			if (item == null || !item.IsActive || item.Amount <= 0)
			{
				continue;
			}
			Listing listing = new Listing
			{
				Sells = item.StoreItemType.ToString() == "Offer",
				Price = item.PricePerUnit,
				Amount = item.Amount
			};
			if (item.Item.HasValue)
			{
				listing.TypeId = Strip(item.Item.Value.TypeIdString);
				listing.SubtypeId = item.Item.Value.SubtypeName ?? "";
			}
			else if (!string.IsNullOrEmpty(item.PrefabName))
			{
				listing.TypeId = "Prefab";
				listing.SubtypeId = item.PrefabName;
			}
			else
			{
				listing.TypeId = "Gas";
				listing.SubtypeId = item.ItemType.ToString();
			}
			record.Listings.Add(listing);
		}
		return record;
	}

	private static string Strip(string typeId)
	{
		const string prefix = "MyObjectBuilder_";
		return typeId != null && typeId.StartsWith(prefix, StringComparison.Ordinal) ? typeId.Substring(prefix.Length) : typeId ?? "";
	}
}
