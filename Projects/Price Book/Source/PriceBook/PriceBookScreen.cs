using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using TimShared;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace PriceBook;

/// <summary>
/// The price book window. Three views of the same data: By item (cheapest seller and best buyer of each item),
/// By store (every store in the book) and Listings (every line of every store). Age and Find narrow all three;
/// Listings on a row drills down to that item or store.
/// </summary>
public class PriceBookScreen : MyGuiScreenBase
{
	private const int ViewItems = 0;

	private const int ViewStores = 1;

	private const int ViewListings = 2;

	private static readonly string[] ViewNames = { "By item", "By store", "Listings" };

	private static readonly string[] AgeNames = { "Any age", "Last hour", "Last 24 hours", "Last 7 days", "Last 30 days" };

	private static readonly TimeSpan[] AgeLimits = { TimeSpan.MaxValue, TimeSpan.FromHours(1), TimeSpan.FromDays(1), TimeSpan.FromDays(7), TimeSpan.FromDays(30) };

	/// <summary>What one table row stands for. Item rows have Key set; store and listing rows have Store set.</summary>
	private class RowData
	{
		public string Key;

		public string Name;

		public StoreRecord Store;

		public Listing Listing;

		public StoreRecord CheapestStore;

		public long CheapestPrice = -1;

		public StoreRecord BestBuyStore;

		public long BestBuyPrice = -1;

		public long Newest;
	}

	private MyGuiControlTable _table;

	private MyGuiControlCombobox _viewBox;

	private MyGuiControlCombobox _ageBox;

	private MyGuiControlLabel _status;

	private string _statusText = "";

	private string _find = "";

	private int _view;

	/// <summary>Listings view narrowed to one item (by key) or one store, from the Listings button.</summary>
	private string _focusKey;

	private StoreRecord _focusStore;

	private Vector3D _player;

	private int _sortedView = -1;

	private readonly List<MyGuiControlBase> _bookControls = new List<MyGuiControlBase>();

	private readonly List<MyGuiControlBase> _helpControls = new List<MyGuiControlBase>();

	public PriceBookScreen()
		: base(new Vector2(0.5f, 0.5f), MyGuiConstants.SCREEN_BACKGROUND_COLOR, new Vector2(0.9f, 0.86f))
	{
		EnabledBackgroundFade = true;
		m_closeOnEsc = true;
		CanHideOthers = true;
		_view = Math.Max(0, Math.Min(Settings.Current.View, ViewNames.Length - 1));
		Book.Changed += OnBookChanged;
		RecreateControls(constructor: true);
	}

	public override string GetFriendlyName()
	{
		return "PriceBookScreen";
	}

	protected override void OnClosed()
	{
		Book.Changed -= OnBookChanged;
		base.OnClosed();
	}

	private void OnBookChanged()
	{
		RefreshRows(Selected());
	}

	public override void RecreateControls(bool constructor)
	{
		base.RecreateControls(constructor);
		MyGuiControlLabel caption = AddCaption("Price Book");
		PluginSwitcher.AddSwitcher(this, caption);
		Personality.AddChatSetting(this, caption);
		_bookControls.Clear();
		_helpControls.Clear();

		AddLabel(-0.115f, -0.34f, "View:");
		_viewBox = AddBox(-0.105f, 0.23f, "By item: cheapest seller and best buyer of each item. By store: every store in the book. Listings: every line of every store.");
		for (int i = 0; i < ViewNames.Length; i++)
		{
			_viewBox.AddItem(i, ViewNames[i], sort: false);
		}
		_viewBox.SelectItemByKey(_view, sendEvent: false);
		_viewBox.ItemSelected += () =>
		{
			_view = (int)_viewBox.GetSelectedKey();
			_focusKey = null;
			_focusStore = null;
			Settings.Current.View = _view;
			Settings.Save();
			RefreshRows(null);
		};
		AddLabel(0.185f, -0.34f, "Age:");
		_ageBox = AddBox(0.195f, 0.225f, "Hide stores whose data is older than this.");
		for (int i = 0; i < AgeNames.Length; i++)
		{
			_ageBox.AddItem(i, AgeNames[i], sort: false);
		}
		_ageBox.SelectItemByKey(Math.Max(0, Math.Min(Settings.Current.MaxAge, AgeNames.Length - 1)), sendEvent: false);
		_ageBox.ItemSelected += () =>
		{
			Settings.Current.MaxAge = (int)_ageBox.GetSelectedKey();
			Settings.Save();
			RefreshRows(Selected());
		};

		_table = new MyGuiControlTable
		{
			Position = new Vector2(0f, -0.315f),
			Size = new Vector2(0.84f, 0.48f),
			OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP,
			ColumnsCount = 7,
			VisibleRowsCount = 12
		};
		_table.ItemDoubleClicked += (MyGuiControlTable table, MyGuiControlTable.EventArgs args) => ShowListings();
		Controls.Add(_table);
		_bookControls.Add(_table);

		_status = new MyGuiControlLabel(new Vector2(-0.42f, 0.2f), null, "", null, 0.8f, "Blue", MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		Controls.Add(_status);
		_bookControls.Add(_status);

		AddButton(-0.315f, 0.255f, "Listings", ShowListings).SetToolTip("Shows every listing of the selected item or store. Double-clicking a row does the same.");
		AddButton(-0.105f, 0.255f, "GPS to Store", AddGps).SetToolTip("Adds a GPS marker for the selected store (for an item: its cheapest seller).");
		AddButton(0.105f, 0.255f, "Forget Store", ForgetSelected).SetToolTip("Removes the selected store from the book, after asking.");
		AddButton(0.315f, 0.255f, "Show All", ShowAll).SetToolTip("Clears the Listings drill-down and the Find box.");
		AddButton(-0.315f, 0.315f, "Export CSV", Export).SetToolTip("Writes every store the Age filter keeps to a CSV file in the Price Book folder.");
		AddButton(-0.105f, 0.315f, "Import CSV", Import).SetToolTip($"Reads {Csv.ImportFile} from the Price Book folder. Stores you have newer data for are kept.");
		AddButton(0.315f, 0.375f, "Help", () => SetHelp(true));

		AddLabel(-0.42f, 0.375f, ListSearch.Label, left: true);
		MyGuiControlTextbox find = new MyGuiControlTextbox(new Vector2(-0.37f, 0.375f), _find, ListSearch.MaxLength)
		{
			Size = new Vector2(0.37f, 0.04f),
			OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER
		};
		find.SetToolTip(ListSearch.ToolTip);
		find.TextChanged += box =>
		{
			_find = box.Text ?? "";
			RefreshRows(Selected());
		};
		Controls.Add(find);
		_bookControls.Add(find);

		MyGuiControlMultilineText help = new MyGuiControlMultilineText(new Vector2(0f, -0.315f), new Vector2(0.84f, 0.55f), null, "Blue", 0.8f, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, null, drawScrollbarV: true, drawScrollbarH: false, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP)
		{
			OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP,
			Visible = false
		};
		help.AppendText(HelpText);
		Controls.Add(help);
		_helpControls.Add(help);
		AddButton(0.315f, 0.375f, "Back", () => SetHelp(false), inHelp: true);

		RefreshRows(null);
	}

	private void AddLabel(float x, float y, string text, bool left = false)
	{
		MyGuiControlLabel label = new MyGuiControlLabel(new Vector2(x, y), null, text, null, 0.8f, "Blue", left ? MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER : MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER);
		Controls.Add(label);
		_bookControls.Add(label);
	}

	private MyGuiControlCombobox AddBox(float x, float width, string toolTip)
	{
		MyGuiControlCombobox box = new MyGuiControlCombobox(new Vector2(x, -0.34f), new Vector2(width, 0.04f), originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER, openAreaItemsCount: 8);
		box.SetToolTip(toolTip);
		Controls.Add(box);
		_bookControls.Add(box);
		return box;
	}

	private MyGuiControlButton AddButton(float x, float y, string text, Action onClick, bool inHelp = false)
	{
		MyGuiControlButton button = new MyGuiControlButton(new Vector2(x, y), MyGuiControlButtonStyleEnum.Default, null, null, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, null, new StringBuilder(text), 0.8f, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, MyGuiControlHighlightType.WHEN_CURSOR_OVER, (MyGuiControlButton _) => onClick());
		button.Visible = !inHelp;
		Controls.Add(button);
		(inHelp ? _helpControls : _bookControls).Add(button);
		return button;
	}

	private void SetHelp(bool show)
	{
		foreach (MyGuiControlBase control in _bookControls)
		{
			control.Visible = !show;
		}
		foreach (MyGuiControlBase control in _helpControls)
		{
			control.Visible = show;
		}
	}

	private List<StoreRecord> KeptStores()
	{
		TimeSpan limit = AgeLimits[Math.Max(0, Math.Min(Settings.Current.MaxAge, AgeLimits.Length - 1))];
		DateTime now = DateTime.UtcNow;
		return Book.Stores.Where(s => limit == TimeSpan.MaxValue || now - s.SeenUtc <= limit).ToList();
	}

	private void RefreshRows(RowData keep)
	{
		if (_table == null)
		{
			return;
		}
		_player = MyAPIGateway.Session?.Player?.GetPosition() ?? Vector3D.Zero;
		List<StoreRecord> stores = KeptStores();
		List<RowData> rows = _view == ViewItems ? ItemRows(stores) : _view == ViewStores ? StoreRows(stores) : ListingRows(stores);
		SetColumns();
		_table.Clear();
		foreach (RowData data in rows.Where(r => !ListSearch.IsActive(_find) || ListSearch.Matches(_find, Cells(r))))
		{
			MyGuiControlTable.Row row = new MyGuiControlTable.Row(data);
			foreach (string text in Cells(data))
			{
				row.AddCell(new MyGuiControlTable.Cell(text, data));
			}
			_table.Add(row);
		}
		if (_sortedView == _view)
		{
			_table.Sort(switchSort: false);
		}
		else
		{
			_table.SortByColumn(0);
			_sortedView = _view;
		}
		if (keep != null)
		{
			int index = _table.FindIndex(r => Same(r.UserData as RowData, keep));
			if (index >= 0)
			{
				_table.SetSelectedRow(index);
				_table.ScrollToSelection();
			}
		}
		string focus = _focusKey != null ? $"Listings of {Book.ItemName(new Listing { TypeId = _focusKey.Split('/')[0], SubtypeId = _focusKey.Substring(_focusKey.IndexOf('/') + 1) })}. " : _focusStore != null ? $"Listings of {_focusStore.StoreName}. " : "";
		string status = _statusText.Length > 0 ? _statusText : $"{focus}{_table.RowsCount} row(s) from {stores.Count} store(s). Click a header to sort; double-click a row for its listings.";
		_statusText = "";
		_status.Text = status;
	}

	private static bool Same(RowData a, RowData b)
	{
		return a != null && b != null && a.Key == b.Key && a.Store?.BlockId == b.Store?.BlockId && a.Listing?.Key == b.Listing?.Key && a.Listing?.Sells == b.Listing?.Sells;
	}

	private void SetColumns()
	{
		string[] names;
		float[] widths;
		switch (_view)
		{
		case ViewItems:
			names = new[] { "Item", "Cheapest", "Sold at", "Best buy", "Bought at", "Spread", "Newest" };
			widths = new[] { 0.21f, 0.11f, 0.17f, 0.11f, 0.17f, 0.11f, 0.12f };
			break;
		case ViewStores:
			names = new[] { "Store", "Grid", "Faction", "Sells", "Buys", "From you", "Seen" };
			widths = new[] { 0.22f, 0.2f, 0.1f, 0.1f, 0.1f, 0.14f, 0.14f };
			break;
		default:
			names = new[] { "Item", "Store", "Kind", "Price", "Amount", "From you", "Seen" };
			widths = new[] { 0.22f, 0.22f, 0.08f, 0.12f, 0.12f, 0.12f, 0.12f };
			break;
		}
		_table.SetCustomColumnWidths(widths);
		for (int i = 0; i < names.Length; i++)
		{
			_table.SetColumnName(i, new StringBuilder(names[i]));
			int column = i;
			_table.SetColumnComparison(i, (a, b) => Compare(column, (RowData)a.UserData, (RowData)b.UserData));
			bool number = _view == ViewItems ? i == 1 || i == 3 || i == 5 : _view == ViewStores ? i >= 3 : i >= 3;
			_table.SetColumnAlign(i, number ? MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER : MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
		}
	}

	private string[] Cells(RowData r)
	{
		switch (_view)
		{
		case ViewItems:
			return new[]
			{
				r.Name, Price(r.CheapestPrice), r.CheapestStore?.StoreName ?? "", Price(r.BestBuyPrice), r.BestBuyStore?.StoreName ?? "",
				r.CheapestPrice >= 0 && r.BestBuyPrice >= 0 ? (r.BestBuyPrice - r.CheapestPrice).ToString("N0") : "", Age(r.Newest)
			};
		case ViewStores:
			return new[]
			{
				r.Store.StoreName, r.Store.GridName, r.Store.FactionTag, r.Store.Listings.Count(l => l.Sells).ToString(), r.Store.Listings.Count(l => !l.Sells).ToString(),
				Distance(r.Store), Age(r.Store.SeenUtcTicks) + SourceMark(r.Store)
			};
		default:
			return new[]
			{
				r.Name, r.Store.StoreName, r.Listing.Sells ? "Sells" : "Buys", r.Listing.Price.ToString("N0"), r.Listing.Amount.ToString("N0"), Distance(r.Store), Age(r.Store.SeenUtcTicks) + SourceMark(r.Store)
			};
		}
	}

	private int Compare(int column, RowData a, RowData b)
	{
		int result;
		switch (_view)
		{
		case ViewItems:
			result = column switch
			{
				1 => NoneLast(a.CheapestPrice, b.CheapestPrice),
				3 => NoneLast(b.BestBuyPrice, a.BestBuyPrice),
				5 => Spread(b).CompareTo(Spread(a)),
				6 => b.Newest.CompareTo(a.Newest),
				_ => string.Compare(Cells(a)[column], Cells(b)[column], StringComparison.OrdinalIgnoreCase)
			};
			break;
		case ViewStores:
			result = column switch
			{
				3 or 4 => int.Parse(Cells(b)[column]).CompareTo(int.Parse(Cells(a)[column])),
				5 => DistanceTo(a.Store).CompareTo(DistanceTo(b.Store)),
				6 => b.Store.SeenUtcTicks.CompareTo(a.Store.SeenUtcTicks),
				_ => string.Compare(Cells(a)[column], Cells(b)[column], StringComparison.OrdinalIgnoreCase)
			};
			break;
		default:
			result = column switch
			{
				3 => a.Listing.Price.CompareTo(b.Listing.Price),
				4 => b.Listing.Amount.CompareTo(a.Listing.Amount),
				5 => DistanceTo(a.Store).CompareTo(DistanceTo(b.Store)),
				6 => b.Store.SeenUtcTicks.CompareTo(a.Store.SeenUtcTicks),
				_ => string.Compare(Cells(a)[column], Cells(b)[column], StringComparison.OrdinalIgnoreCase)
			};
			break;
		}
		return result != 0 ? result : string.Compare(a.Name ?? a.Store?.StoreName, b.Name ?? b.Store?.StoreName, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Ascending, with "none" (-1) after every price.</summary>
	private static int NoneLast(long a, long b)
	{
		if (a < 0 || b < 0)
		{
			return (a < 0).CompareTo(b < 0);
		}
		return a.CompareTo(b);
	}

	private static long Spread(RowData r)
	{
		return r.CheapestPrice >= 0 && r.BestBuyPrice >= 0 ? r.BestBuyPrice - r.CheapestPrice : long.MinValue;
	}

	private static List<RowData> ItemRows(List<StoreRecord> stores)
	{
		Dictionary<string, RowData> items = new Dictionary<string, RowData>();
		foreach (StoreRecord store in stores)
		{
			foreach (Listing listing in store.Listings)
			{
				if (!items.TryGetValue(listing.Key, out RowData row))
				{
					row = new RowData { Key = listing.Key, Name = Book.ItemName(listing) };
					items[listing.Key] = row;
				}
				row.Newest = Math.Max(row.Newest, store.SeenUtcTicks);
				if (listing.Sells && (row.CheapestPrice < 0 || listing.Price < row.CheapestPrice))
				{
					row.CheapestPrice = listing.Price;
					row.CheapestStore = store;
				}
				else if (!listing.Sells && listing.Price > row.BestBuyPrice)
				{
					row.BestBuyPrice = listing.Price;
					row.BestBuyStore = store;
				}
			}
		}
		return items.Values.ToList();
	}

	private List<RowData> StoreRows(List<StoreRecord> stores)
	{
		return stores.Select(s => new RowData { Store = s }).ToList();
	}

	private List<RowData> ListingRows(List<StoreRecord> stores)
	{
		List<RowData> rows = new List<RowData>();
		foreach (StoreRecord store in stores)
		{
			if (_focusStore != null && store.BlockId != _focusStore.BlockId)
			{
				continue;
			}
			foreach (Listing listing in store.Listings)
			{
				if (_focusKey == null || listing.Key == _focusKey)
				{
					rows.Add(new RowData { Store = store, Listing = listing, Name = Book.ItemName(listing) });
				}
			}
		}
		return rows;
	}

	private static string Price(long price)
	{
		return price < 0 ? "-" : price.ToString("N0");
	}

	private static string Age(long utcTicks)
	{
		TimeSpan age = DateTime.UtcNow - new DateTime(utcTicks, DateTimeKind.Utc);
		if (age.TotalMinutes < 1)
		{
			return "now";
		}
		if (age.TotalHours < 1)
		{
			return $"{(int)age.TotalMinutes} min";
		}
		return age.TotalDays < 1 ? $"{(int)age.TotalHours} h" : $"{(int)age.TotalDays} d";
	}

	private static string SourceMark(StoreRecord store)
	{
		return store.Source == Source.Import ? " (imp)" : store.Source == Source.Board ? " (board)" : "";
	}

	private double DistanceTo(StoreRecord store)
	{
		return Vector3D.Distance(_player, store.Position);
	}

	private string Distance(StoreRecord store)
	{
		double metres = DistanceTo(store);
		return metres < 1000 ? $"{metres:N0} m" : $"{metres / 1000:N1} km";
	}

	private RowData Selected()
	{
		return _table?.SelectedRow?.UserData as RowData;
	}

	/// <summary>The store a row points at: the store itself, or an item's cheapest seller (else its best buyer).</summary>
	private static StoreRecord StoreOf(RowData row)
	{
		return row?.Store ?? row?.CheapestStore ?? row?.BestBuyStore;
	}

	private void SetStatus(string text)
	{
		_statusText = "";
		_status.Text = text;
	}

	private void ShowListings()
	{
		RowData row = Selected();
		if (row == null)
		{
			SetStatus("Select an item or a store first.");
			return;
		}
		if (_view == ViewListings)
		{
			return;
		}
		_focusKey = row.Key;
		_focusStore = row.Key == null ? row.Store : null;
		_view = ViewListings;
		_viewBox.SelectItemByKey(_view, sendEvent: false);
		RefreshRows(null);
	}

	private void ShowAll()
	{
		_focusKey = null;
		_focusStore = null;
		_find = "";
		RecreateControls(constructor: false);
	}

	private void AddGps()
	{
		StoreRecord store = StoreOf(Selected());
		IMyPlayer player = MyAPIGateway.Session?.Player;
		if (store == null || player == null)
		{
			SetStatus("Select a store, a listing or an item first.");
			return;
		}
		try
		{
			string name = $"Store: {store.StoreName}";
			IMyGpsCollection gpsList = MyAPIGateway.Session.GPS;
			if (gpsList.GetGpsList(player.IdentityId).Any(g => g.Name == name && Vector3D.DistanceSquared(g.Coords, store.Position) < 1.0))
			{
				SetStatus($"{name} is already in your GPS list.");
				return;
			}
			string description = $"Price Book: {store.GridName} {store.FactionTag}".Trim();
			IMyGps gps = gpsList.Create(name, description, store.Position, showOnHud: true);
			gps.GPSColor = new Color(120, 200, 120);
			gpsList.AddGps(player.IdentityId, gps);
			SetStatus($"Added GPS marker {name}.");
			Personality.Say("gps_added", "store", store.StoreName);
		}
		catch (Exception ex)
		{
			SetStatus("Could not add the GPS marker: " + ex.Message);
			MyLog.Default.WriteLineAndConsole($"[Price Book] GPS: {ex}");
		}
	}

	private void ForgetSelected()
	{
		RowData row = Selected();
		StoreRecord store = row?.Store;
		if (store == null)
		{
			SetStatus(row == null ? "Select a store first." : "Forget works on a store or listing row; switch to By store or Listings.");
			return;
		}
		MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(MyMessageBoxStyleEnum.Info, MyMessageBoxButtonsType.YES_NO, messageCaption: new StringBuilder("Forget store"), messageText: new StringBuilder($"Remove {store.StoreName} ({store.GridName}) and its {store.Listings.Count} listing(s) from the price book?"), callback: answer =>
		{
			if (answer == MyGuiScreenMessageBox.ResultEnum.YES)
			{
				if (_focusStore?.BlockId == store.BlockId)
				{
					_focusStore = null;
				}
				Book.Forget(new[] { store });
				SetStatus($"Forgot {store.StoreName}.");
			}
		}));
	}

	private void Export()
	{
		try
		{
			List<StoreRecord> stores = KeptStores();
			int rows = Csv.Export(stores);
			SetStatus($"Exported {stores.Count} store(s), {rows} row(s), to {Csv.ExportFile} in the Price Book folder.");
			Personality.Say("exported");
		}
		catch (Exception ex)
		{
			SetStatus("Export failed: " + ex.Message);
			MyLog.Default.WriteLineAndConsole($"[Price Book] Export: {ex}");
		}
	}

	private void Import()
	{
		try
		{
			_statusText = Csv.Import();
			Personality.Say("imported");
			RefreshRows(Selected());
		}
		catch (Exception ex)
		{
			SetStatus("Import failed: " + ex.Message);
			MyLog.Default.WriteLineAndConsole($"[Price Book] Import: {ex}");
		}
	}

	private const string HelpText =
		"WHAT IT DOES\n" +
		"Price Book remembers what store blocks sell and buy. Every time you open a store's screen, its offers and orders are saved with the price, the amount, the store's name, grid, owner faction and position, and the time you saw them. Only stores you open yourself are saved, and only what the store screen showed you. Nothing is sent to the server. Modded items show under their in-game names.\n\n" +
		"VIEWS\n" +
		"By item lists every item once: the cheapest store selling it, the store paying most for it, and the spread (best buy minus cheapest sell; positive means you can buy at one and sell at the other for a profit). Newest is the age of the freshest data for that item. By store lists every store in the book with how many items it sells and buys, its distance from you and when you saw it. Listings shows every line of every store. Double-click a row, or press Listings, to see only that item's or that store's listings; Show All clears that and the Find box. Click a column header to sort, click again to reverse.\n\n" +
		"FILTERS\n" +
		"Age hides stores whose data is older than the chosen time. Find narrows the list to rows that contain what you type. Data marked (imp) came from an imported file.\n\n" +
		"BUTTONS\n" +
		"GPS to Store adds a GPS marker for the selected store; on an item row it marks the cheapest seller (or the best buyer if nobody sells it). Forget Store removes a store from the book after asking. Export CSV writes every store the Age filter keeps to PriceBook_Export_<world>.csv. Import CSV reads PriceBook_Import.csv: rename a file someone exported to that name and put it in the folder. A store you have newer data for keeps yours. Both files are in %AppData%\\SpaceEngineers\\Storage\\PriceBook, next to the price book itself (PriceBook_Stores_<world>.xml). There is no clipboard copy on purpose.\n\n" +
		"WHAT IT SENDS\n" +
		"Nothing. Saving a store only reads the answer the game already received when you opened the store's screen. GPS to Store adds an ordinary GPS marker to your own list, the same as adding one by hand. Esc closes the window.\n\n" +
		"COMMANDS\n" +
		"/pricebook opens this window. /pricebook chat off, quiet, normal or chatty sets how much it talks. /pricebook name and a name changes what its chat lines show under; /pricebook name on its own puts it back. /tim opens whichever of our plugin windows you used last, and the list at the top left of this window switches to another of our plugins.\n\n" +
		"CHAT\n" +
		"The Chat dropdown at the top right sets how much Price Book talks: Off, Quiet, Normal or Chatty. It comments when you open the window, when you open a store that is new to the book, sells something cheaper than any other store in it, or changed a price since your last visit, and when you add a GPS marker, export or import. Only you see the lines.";
}
