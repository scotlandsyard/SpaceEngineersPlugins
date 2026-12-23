# Price Book

A Space Engineers client plugin (Pulsar) that remembers what store blocks sell and buy. Every time you open a store's screen, its offers and orders are saved: item, price, amount, store name, grid, owner faction, position and when you saw it. Built for servers where the stores are placed by hand and the game's own trade info has nothing to show. Modded items show under their in-game names.

**Status: in development, not tested in game yet.**

## The window (`/pricebook`)

| View | Shows |
|---|---|
| By item | Each item once: cheapest seller, best buyer, the spread between them, age of the newest data |
| By store | Every store in the book: grid, faction, how many items it sells and buys, distance, when seen |
| Listings | Every line of every store; double-click an item or store row (or press Listings) to see only its lines |

- **Age** hides stores whose data is older than an hour, a day, a week or a month. **Find** narrows any view as you type.
- **GPS to Store** adds a GPS marker for the selected store (for an item: its cheapest seller).
- **Forget Store** removes a store from the book, after asking.
- **Export CSV / Import CSV**: files in `%AppData%\SpaceEngineers\Storage\PriceBook` (`PriceBook_Export_<world>.csv` out, `PriceBook_Import.csv` in). An import never replaces newer data you saw yourself. No clipboard.

## Commands

| Command | Does |
|---|---|
| `/pricebook` | Opens the window |
| `/pricebook chat off\|quiet\|normal\|chatty` | How much it talks in chat |
| `/pricebook name <name>` | The name its chat lines show under; on its own puts it back |

## What it sends to the server

Nothing. Saving a store reads the answer the game already received when you opened the store's screen (one Harmony prefix on the game's store-result event, read only). Store lists the game receives in other ways, for stores you never opened, are deliberately ignored. GPS to Store adds an ordinary GPS marker, the same as adding one by hand.

## Files

Per world: `PriceBook_Stores_<world>.xml`. Settings: `PriceBook_Settings.xml`. Both in `%AppData%\SpaceEngineers\Storage\PriceBook`.

## Licence

GPL-3.0, like the rest of this repository.
