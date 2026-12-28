# WaystoneMods

ExileCore2 plugin for Path of Exile 2: shows waystone values at a glance and flags good buys.

- Modifier count on every waystone (inventory, stash, your shop, other players' shops); large **"8 MODS - MATCH"** in the screen centre while hovering.
- Selectable values (Pack Size, Item Rarity, Monster Rarity, Monster Effectiveness, Waystone Drop Chance), each with its own red/green thresholds. Values include mods with more than 4 stats (e.g. "Ignited Ground" adds Monster Effectiveness).
- Match = target modifier count **and** every shown value green: green square in the corner (the game's own item frame stays visible).
- Shop prices: price on each waystone; anything above the max price (chaos, divine/exalted converted with NinjaPricer rates) is crossed out in red. Next to another player's shop: all matches sorted cheapest first.
- Nothing is drawn over the game's item tooltip.

Install: add this repository in the ExileCore2 plugin updater, or clone it into `Plugins/Source/WaystoneMods`.
