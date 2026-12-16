# ADR-0017 — How the visor is obtained: advanced military gear, as the game sells its own

- **Status:** Accepted (2026-12-16). Amends ADR-0014 (the headset was sold at every store kind for 1200 marks).
- **Context:** The visor gives night vision, threat tracking, a tactical map, the aimlock and enhanced vision. Sold at
  every store for 1200 marks (14% of a campaign's starting money), a crew bought it on the first day. The owner wants it
  to be advanced military gear that a crew earns, findable from the start but rare there, and obtained only through
  mechanisms the game already has, so it reads as the game's own. What the game does (1.15.40.0):
  - **Stores.** An item's price lists the stores selling it (`PriceInfo`); each entry can set:
    - its own multiplier, its stock (`minavailable`, `maxavailable`) and a minimum level difficulty;
    - a minimum reputation per faction (`<Reputation>`);
    - a stock for the whole campaign (`lifetimeavailable`), which the game counts per location and store and keeps in
      the save (a location's `lifetimestock`). Selling one back returns it to that stock.
  - **Restocking.** Every world step, each discovered location's stores add one of every item they sell, up to its
    maximum (`Location.UpdateStores`). So a stock of 0 to 1 is 1 a day later, and the game has no chance of an item
    appearing.
  - **Reputation.** A store stocks an item with a reputation requirement only where the location's own or secondary
    faction is named (`StoreInfo.MeetsPurchaseRequirements`). Below the requirement it shows the item locked, with
    "Requires [amount] reputation with [faction]" (`campaignstore.reputationrequired`). A station's owner is the
    Coalition or the Separatists (`factions.xml`: `controlledoutpostpercentage`). The Coalition starts at 5 and the
    Separatists at 0. A mission mostly gives 2, some give 5 or 10. Military blueprints ask 40 to 80 (the rifle's 40).
  - **Merchants.** The military merchant is at military outposts. The armory merchant is at military outposts and
    colonies (`OutpostGenerationParameters.xml`). The Cold Caverns have one colony, and military outposts weigh 0.6
    there against 1.5 for habitation outposts.
  - **Level difficulty.** The Cold Caverns run from 0 and the Europan Ridge from 15. The game's rifle is sold from 15,
    the combat diving suit from 35.
  - **Loot.** An item's preferred container with a spawn probability fills wrecks, pirate submarines and abandoned
    outposts in every mode (`AutoItemPlacer`). The game's weapon blueprints spawn at 0.03.
  - **Outside the campaign there are no stores.** In mission and PvP rounds the host spends disembark points (7 by
    default) on perks (`DisembarkPerkPrefab`; a package lists them as `DisembarkPerk`). `SpawnItemPerk` puts
    `max(MinAmount, ceil(perplayer × team))` of an item aboard. The host's extra cargo lists every item that can be
    bought.
- **Decision:**
  1. **Two stores, both asking the station owner's trust.** Each names the Coalition and the Separatists at the same
     minimum, so the requirement holds whoever owns the station. Base price 2500.
     | Store | Where | From | Reputation | Price | Stock |
     |---|---|---|---|---|---|
     | Armory | Colonies, military outposts | the start | 25 | ×1.2 = 3000 | one for the whole campaign |
     | Military merchant | Military outposts | Europan Ridge (15) | 40 | ×0.9 = 2250 | 1 to 2, restocked |

     Early on, the visor is at few stores, one at each, dear. From the Europan Ridge on, military outposts are the
     regular supply, at the rifle blueprint's trust.
  2. **Rare loot:** one in the security cabinets of wrecks, pirate submarines and abandoned outposts, at 0.03, as
     likely as the game's weapon blueprints. It asks no reputation.
  3. **A disembark perk** (`content/visor/perks.xml`, texts in the 13 languages): "Barohaka Visors", in the armory,
     costing 3 points as the game's Long Range, puts one visor aboard for each player.
  4. **Unchanged:** no fabrication recipe; it deconstructs to silicon and copper; the special edition has no visor;
     visors already in a save stay.
- **Alternatives:**
  - Sold at every store for more (2000, from the Europan Ridge): simpler, but not gear a crew earns.
  - A blueprint sold at high reputation, teaching its fabrication: the most earned, but a new item with its art and
    texts.
  - A chance of the visor appearing early, through the game's plugin hooks (`PluginCampaignItemModifyAvailability`
    and, after each day's restock, `PluginOnProgressWorldDelegate`): restocking does not go through the first hook,
    so the draw would have to be redone each day, working against the game's stores, and the visor would vanish from
    a store from one day to the next.
- **Consequences:**
  - (+) Everything is the game's own: its stores, save and multiplayer carry it.
  - (+) The locked entry shows a crew what to earn.
  - (+) Mission and PvP rounds get the visor through the host, as other gear.
  - (−) In a short first biome, the reputation may keep the visor out of reach until the Europan Ridge.
  - (−) In a multiplayer campaign every player pays for their own (four players, about 9000 marks).
  - (−) The new prices change the package's hash, so servers and players need the new version.
