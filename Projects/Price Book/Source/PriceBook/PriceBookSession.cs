using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using TimShared;
using VRage.Game.Components;
using VRage.Utils;

namespace PriceBook;

/// <summary>
/// Wires up the window: the /pricebook chat command, the plugin switcher and the chat character. Client only; the
/// price book fills from store screens you open (StoreWatch) and nothing is sent to the server.
/// </summary>
[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
public class PriceBookSession : MySessionComponentBase
{
	public const string ChatSender = "Price Book";

	public const string Command = "/pricebook";

	internal static PriceBookSession Instance { get; private set; }

	private bool _started;

	public override void BeforeStart()
	{
		try
		{
			if (MyAPIGateway.Utilities.IsDedicated)
			{
				return;
			}
			Instance = this;
			Settings.Load();
			MyAPIGateway.Utilities.MessageEntered += OnMessageEntered;
			StoreWatch.Saved += OnSaved;
			PluginSwitcher.Register(Plugin.Name, OpenMenu, () => $"{Book.Stores.Count} store(s) in the book");
			Personality.Level = Settings.Current.Chattiness;
			Personality.DisplayName = Settings.Current.DisplayName;
			Personality.Changed += SaveChat;
			Personality.Register(ChatSender);
			_started = true;
		}
		catch (Exception ex)
		{
			MyLog.Default.WriteLineAndConsole($"[Price Book] BeforeStart failed: {ex}");
		}
	}

	protected override void UnloadData()
	{
		if (_started)
		{
			try
			{
				MyAPIGateway.Utilities.MessageEntered -= OnMessageEntered;
				StoreWatch.Saved -= OnSaved;
				PluginSwitcher.Unregister();
				Personality.Unregister();
				Personality.Changed -= SaveChat;
				Settings.Save();
			}
			catch (Exception ex)
			{
				MyLog.Default.WriteLineAndConsole($"[Price Book] Unload: {ex}");
			}
		}
		Book.Unload();
		_started = false;
		Instance = null;
	}

	/// <summary>
	/// One comment per store opened, most interesting first: a bargain (it sells something cheaper than any other
	/// store in the book), then a price change since last time, then a store new to the book.
	/// </summary>
	private static void OnSaved(StoreRecord store, StoreRecord old)
	{
		foreach (Listing listing in store.Listings.Where(l => l.Sells).OrderBy(l => l.Price))
		{
			List<long> others = Book.Stores.Where(s => s.BlockId != store.BlockId).SelectMany(s => s.Listings).Where(l => l.Sells && l.Key == listing.Key).Select(l => l.Price).ToList();
			if (others.Count > 0 && listing.Price < others.Min())
			{
				Personality.Say("bargain", "item", Book.ItemName(listing), "store", store.StoreName);
				return;
			}
		}
		if (old == null)
		{
			Personality.Say("store_saved", "store", store.StoreName);
			return;
		}
		foreach (Listing listing in store.Listings)
		{
			Listing before = old.Listings.Find(l => l.Key == listing.Key && l.Sells == listing.Sells);
			if (before != null && before.Price != listing.Price)
			{
				Personality.Say(listing.Price > before.Price ? "price_up" : "price_down", "item", Book.ItemName(listing), "store", store.StoreName);
				return;
			}
		}
	}

	private static void SaveChat()
	{
		string name = Personality.DisplayName;
		Settings.Current.DisplayName = name == null || name == ChatSender ? "" : name;
		Settings.Current.Chattiness = Personality.Level;
		Settings.Save();
	}

	private void OnMessageEntered(string messageText, ref bool sendToOthers)
	{
		string[] words = (messageText ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0 || !words[0].Equals(Command, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		sendToOthers = false;
		if (words.Length > 1 && words[1].Equals("chat", StringComparison.OrdinalIgnoreCase))
		{
			if (words.Length < 3 || !Enum.TryParse(words[2], true, out Personality.Chattiness level) || !Enum.IsDefined(typeof(Personality.Chattiness), level))
			{
				MyAPIGateway.Utilities.ShowMessage(ChatSender, $"Chat is {Personality.Level}. Change it with {Command} chat off, quiet, normal or chatty.");
				return;
			}
			Personality.Level = level;
			SaveChat();
			MyAPIGateway.Utilities.ShowMessage(ChatSender, $"Chat: {level}.");
			return;
		}
		if (words.Length > 1 && words[1].Equals("name", StringComparison.OrdinalIgnoreCase))
		{
			int start = messageText.IndexOf(words[1], StringComparison.OrdinalIgnoreCase) + words[1].Length;
			Personality.DisplayName = messageText.Substring(start);
			SaveChat();
			MyAPIGateway.Utilities.ShowMessage(ChatSender, $"Chat name: {Personality.DisplayName}. {Command} name on its own puts it back.");
			return;
		}
		OpenMenu();
	}

	internal void OpenMenu()
	{
		if (MyAPIGateway.Session?.Player == null)
		{
			return;
		}
		try
		{
			MyGuiSandbox.AddScreen(new PriceBookScreen());
			Personality.Say("menu_opened");
		}
		catch (Exception ex)
		{
			MyAPIGateway.Utilities.ShowMessage(ChatSender, "Could not open the window: " + ex.Message);
			MyLog.Default.WriteLineAndConsole($"[Price Book] {ex}");
		}
	}
}
