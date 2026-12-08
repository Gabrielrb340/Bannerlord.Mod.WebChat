# Statecraft — what the mod does

*Mount & Blade II: Bannerlord v1.5.7 · status as of December 2026 · [Versão em português](FEATURES.pt-BR.md)*

The player and NPC lords invest gold (and/or influence) in projects that change village life: mills, markets, wells, palisades, festivals and more. Each project has a cost, a build time, a main gain, side effects, upkeep and an estimated payback time. Villages also face risks (cold, bandits, catastrophes) and have a welfare index that affects production, growth and loyalty.

## Contents
1. [Requirements and installation](#1-requirements-and-installation)
2. [How to play](#2-how-to-play)
3. [Projects](#3-projects)
4. [Economy: cost, return and payback](#4-economy-cost-return-and-payback)
5. [Calendar](#5-calendar)
6. [Risks and events](#6-risks-and-events)
7. [Welfare (quality of life)](#7-welfare-quality-of-life)
8. [Lord AI](#8-lord-ai)
9. [Village history](#9-village-history)
10. [ChatAi integration](#10-chatai-integration)
11. [Tools: console and panel](#11-tools-console-and-panel)
12. [Extensibility](#12-extensibility)
13. [Saving, removing the mod and security](#13-saving-removing-the-mod-and-security)
14. [Not implemented yet](#14-not-implemented-yet)
15. [All settings](#15-all-settings)

## 1. Requirements and installation

| Item | Required? | What for |
|---|---|---|
| Native, SandBoxCore, Sandbox | Yes | Base game. |
| BLSE | Recommended | Loader used during development. |
| MCM v5 | No | Settings screens. Without it, settings live in `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.settings.json`. |
| Bannerlord.Harmony | No | Only for welfare's effect on village production. Without it, only that effect is off. |
| ChatAi | No | Integration with the conversation NPCs (section 10). |
| Microsoft Edge WebView2 Runtime | No | Only for the development panel (ships with Windows 10/11). |

**Settings precedence:** `mod XML < JSON file (only without MCM) / MCM global < MCM per save`. "Per save" settings only apply per save when **"Use this save's own settings"** is on in MCM's *Statecraft – This save* screen. Invalid values are ignored with a warning in the log.

## 2. How to play

1. Enter a village. Its menu shows **"Village projects"**.
2. The screen lists projects with cost, gain, estimated payback, bonuses, drawbacks and the rule the lord AI uses to pick that project. The header shows the village's state, including **welfare** and its components.
3. Click a project, check the summary (cost, payback) and confirm.

An investment is refused, with the reason on screen, when:
- the village is not your clan's (unless *Invest in other clans' villages* is on);
- the village reached its active project limit;
- the project is already running, already built, or is repeatable and still in its interval;
- gold or influence is short;
- the village is being raided or recovering from a raid;
- the village is not on the required terrain (e.g. fishing port only near the sea);
- the project's own condition is not met.

Corner notifications report income, completions, unpaid upkeep and events of your villages (configurable).

## 3. Projects

Costs are base values, **before** the MCM multipliers. "Build" and durations are in days of an 84-day year (see section 5). "/week" effects are also reference values, converted by the calendar. Project names are shown here in English; in game they currently appear in Portuguese.

| Project | Cost | Build | Main gain | Side bonuses | Drawbacks / upkeep | Welfare | Notes |
|---|---|---|---|---|---|---|---|
| **Reinforced granary** `granary` | 6,000 | 21d | +6 town food/week | -15% cold damage | -40 gold/week | 15 | — |
| **Mill** `mill` | 9,000 | 21d | +680 gold/week | +3 town food/week | -0.5 Hearth/week | 5 | — |
| **Well and aqueduct** `well_aqueduct` | 15,000 | 42d | +4 Hearth/week | -50% drought damage | — | 20 | high upfront cost |
| **Firewood and heating** `firewood_heating` | 4,000 | 7d | -50% cold damage | — | -30 gold/week | 10 | — |
| **Palisade** `palisade` | 8,000 | 21d | +15 security | -30% bandit damage | -25 gold/week | 10 | — |
| **Watchtower** `watchtower` | 5,000 | 14d | -20% bandit damage | +5 security | -35 gold/week | 5 | — |
| **Local militia** `militia` | 6,000 + 20 inf | 14d | +10 security | +0.5 militia/week | -50 gold/week; -0.5 influence/week | 5 | — |
| **Weekly market** `weekly_market` | 10,000 | 14d | +750 gold/week (starts after 7 days) | +1 Hearth/week | +0.4% bandit chance/day | 5 | — |
| **Paved road** `paved_road` | 14,000 | 42d | +1050 gold/week (starts after 21 days) | +1 town prosperity/week | -40 gold/week | 5 | — |
| **Smithy** `smithy` | 9,000 | 21d | +600 gold/week | +0.5 town prosperity/week | -0.4 Hearth/week | 0 | — |
| **Pastures and livestock** `pastures` | 7,000 | 21d | +2.5 Hearth/week | +3 town food/week | +0.05% disease chance/day | 10 | — |
| **Irrigation** `irrigation` | 11,000 | 42d | +6 town food/week | +1.5 Hearth/week | +0.05% drought chance/day | 10 | — |
| **Chapel** `chapel` | 8,000 | 42d | +0.5 town loyalty/week | +3 security | -30 gold/week | 15 | — |
| **Inn** `inn` | 9,000 | 21d | +650 gold/week | — | +0.3% bandit chance/day | 5 | — |
| **Healer** `healer` | 6,000 | 14d | -50% disease damage | +0.5 Hearth/week | -40 gold/week | 20 | — |
| **Flood dikes** `dikes` | 20,000 | 84d | -70% flood damage | +2 town food/week | — | 10 | very high cost |
| **Reforestation** `reforestation` | 7,000 | 21d | +1.5 Hearth/week (starts after 84 days) | -20% cold damage | — | 10 | slow return |
| **Local mine** `mine` | 18,000 | 42d | +1500 gold/week (starts after 21 days) | +0.5 town prosperity/week | +0.1% accident chance/day | -5 | — |
| **Fishing port** `river_port` | 12,000 | 42d | +850 gold/week | +3 town food/week; +0.5 town prosperity/week | +0.05% storm chance/day | 5 | coastal villages only |
| **Annual festival** `festival` | 10,000 | 7d | +6 Hearth/week (for 21 days) | +1 town loyalty/week (for 21 days); +10 renown on completion | — | 15 | repeatable every 84 days, costly, short-lived |

**Effect legend:**
- **Hearth**: the village's population. More Hearth means more production and taxes in the base game.
- **Security**: the village's "effective security" (0–100), used by the bandit risk. It is the bound town's security plus the projects'.
- **Town prosperity / loyalty / food / militia**: applied to the town or castle the village is bound to.
- **Welfare**: infrastructure points the project gives to the welfare index while operating (section 7).

**Upkeep:** negative gold or influence effects are charged each period to the investor clan (its leader). Without money, the benefits stop until upkeep is paid (configurable), and it is recorded in the village history.

## 4. Economy: cost, return and payback

- **Cost:** base value × *Global cost multiplier*, in the chosen currency (gold, influence or both, with configurable conversion).
- **Gold return:** income projects pay weekly (or daily, divided by 7). Payment starts after construction + *Base delay* + the project's own delay.
- **Return decay:** income drops by *Return decay per year* (default 30%) each year. When the weekly payment falls below *Minimum payout*, the return ends and the project goes to history.
- **Who gets paid:** the village owner at payment time (default) or the investor.
- **Estimated payback:** the screen shows how long the project takes to pay for itself, simulating cost, upkeep, delay and decay. With default values, income projects pay back in about 1.7 to 2.3 years and return 2 to 2.8 times their cost over their life.
- **Timed effects:** some gains last a fixed time (e.g. festival, 21 days). Repeatable projects have a minimum interval between starts.

## 5. Calendar

Bannerlord's default year has **84 days** (4 seasons of 21). All of the mod's numbers (durations, yearly gains, daily chances and intervals) are written for this reference year. If you change *Days per year*, the mod converts everything proportionally, keeping the same fraction of the year:
- durations and intervals are multiplied by `days per year / 84`;
- daily chances are adjusted to keep the same chance per year;
- weekly values are adjusted to keep the same total per year.

Projects already started keep the dates computed when they started.

## 6. Risks and events

Every day, each village can suffer events. Risks hit all villages or only those that have had a project (configurable). Each risk has a daily chance, severity (Hearth loss), intensity and a minimum interval per village.

| Risk | How the chance works |
|---|---|
| **Cold** | Only in the checked seasons (default: winter). |
| **Bandits** | Grows when effective security is below the threshold and for each nearby bandit party; projects that "attract bandits" add chance. |
| **Catastrophes** | Rare. First it rolls whether one happens; then the type, by weight. Some types only happen in certain seasons. |

| Event | Type | Seasons | Health loss | Notes |
|---|---|---|---|---|
| **Intense cold** `cold` | risk: cold | per Risk settings | 2 | — |
| **Bandit attack** `bandits` | risk: bandits | any | 5 | — |
| **Flood** `flood` | catastrophe | spring, autumn | 10 | — |
| **Drought** `drought` | catastrophe | summer | 8 | severity ×0.8 |
| **Fire** `fire` | catastrophe | any | 5 | severity ×1.2 |
| **Disease** `disease` | catastrophe | any | 25 | severity ×0.7 |
| **Storm** `storm` | catastrophe | any | 5 | severity ×0.9 |
| **Work accident** `accident` | catastrophe | any | 5 | only via projects that add this risk (mine), severity ×0.5 |
| **Good harvest** `good_harvest` | opportunity | summer, autumn | +5 | +5 Hearth, 1%/day, cooldown 30 days |

**Mitigation:** projects reduce damage from specific types (e.g. dikes −70% flood, healer −50% disease, firewood −50% cold). Others add risks (e.g. the mine adds work accidents, pastures add livestock disease).

**Village health:** each event removes health (0–100). Health recovers a little each day. With low health, the village loses Hearth daily, in proportion to the missing health.

Events show up in notifications, in the village history and (optionally) for ChatAi NPCs.

## 7. Welfare (quality of life)

Each village has an index from **0 to 100**, recomputed daily from five components with configurable weights:

| Component | Comes from |
|---|---|
| Health | Village health (events, recovery). |
| Security | Effective security (town + palisade, militia...). |
| Food | Bound town's food stocks (*Plentiful food* = 100). |
| Infrastructure | Sum of the welfare points of operating projects. |
| Trauma | Recent raids and catastrophes. Raids weigh more; the weight fades over *Trauma duration*. |

Above the *Neutral index* (default 50) there are bonuses; below it, penalties, proportional to the distance from neutral:
- **Production** of village goods and food: up to +25% / −15%. Requires Harmony; applied on top of the game's active production model, which preserves other mods that replace that model.
- **Growth:** extra (or lost) Hearth as a fraction of the game's natural daily change: up to +50% / −30%.
- **Loyalty** of the bound town: up to +0.3/week at welfare 100, negative below neutral.
- **Notables:** every *Relation interval*, village notables gain relation with the owner when welfare is high, or lose it when it is low.

Welfare is also available to lord AI conditions (metric `welfare`).

## 8. Lord AI

NPC clans invest in their **own villages**. Each clan re-evaluates every *Decision interval* (default 7 days), with clans spread across the days of the week.

**When a clan invests:**
- it must keep the *Minimum gold reserve* and influence reserve;
- it spends at most a fraction of the gold above the reserve per week;
- it starts at most *Projects per decision* projects;
- it ignores projects scoring below *Minimum score*.

**How each project's score is computed:**
1. It starts at the project's weight.
2. If the project's condition matches the village (e.g. `security < 40` → palisade), it is multiplied by `1 + Condition bonus`.
3. **Leader's traits:** each trait favors project tags (calculating → income and trade; generous → growth, food and loyalty; valorous → defense and military; merciful → health and climate; honorable → loyalty, long term and prestige). Each trait level changes the score.
4. **Return:** for income projects, the estimated payback is compared with the **lord's desired payback** (`Desired payback + sum of trait level × trait patience`). Calculating lords demand fast returns; generous, honorable and merciful ones accept waiting longer. Projects that take longer than *target × Payback limit*, or never pay back, are discarded.
5. A random variation (default ±20%) keeps lords from all deciding the same.

**Metrics available to conditions:** `hearth`, `security`, `loyalty`, `prosperity`, `food`, `health`, `welfare`, `bandits_nearby`, `clan_gold`, `clan_influence`, `active_projects`, `season`.

Investments by clans of your kingdom can trigger a notification.

## 9. Village history

Each village keeps its **last 20 happenings** (configurable): who invested and how much, finished works, who raided the village, who stopped paying upkeep, and events. The village's **benefactors** and **wrongdoers** are derived from this. When an entry falls out of the window, the village "forgets" the deed.

Raids come from the game itself (the village becomes "looted"), with the responsible lord and clan, or the band's name.

## 10. ChatAi integration

Optional. Only active if the [ChatAi](https://www.nexusmods.com/mountandblade2bannerlord/mods/7540) mod is installed. It uses only ChatAi's public members, through reflection, with no patches and no reference to its DLL; if ChatAi changes, the integration switches itself off and says so in the log.

**News (World Events).** Investments, finished works and village events become "recent events" of the NPCs involved: the investor, the village owner and (optionally) the notables. Expensive investments become a public rumor. Requires *World Events* on in ChatAi; each NPC only sees their last 5 events.

**Village dossier.** Once a day, the NPC's ChatAi character sheet (`StaticStats`) gets the entry **"Village records (Statecraft)"**, which ChatAi includes in every prompt of that NPC:
- owning lords: a summary of their villages (welfare, Hearth, working and in-progress projects, benefactors, wrongdoers, recent happenings);
- notables: the village they live in;
- any NPC: how other villages see them ("Sagora remembers you as a benefactor...").

Only NPCs you have already talked to get a dossier; the mod never creates new ChatAi files. Its size is capped (default 1,500 characters), because the text goes into every prompt.

**Chat deals (experimental, off by default).** A lord convinced in a conversation can fund a project in one of his villages:
1. Clan leaders' sheets get **"Village deals (Statecraft)"**: the projects he would accept now (by the same rule as the lord AI), with cost, payback and a ready-to-copy line.
2. With ChatAi's *NPC Planning Step* on, the AI writes an internal thought the player never sees. If the lord commits, he copies the line `Statecraft: invest village=<id> project=<id>` at the end of that thought.
3. The mod reads new conversations (`thoughts.json`, read-only) every game hour.
4. **The AI only suggests:** the mod checks owner, gold, limits, the interval between deals and, optionally, whether the project pays back within what the lord's traits accept. Then it asks for your confirmation (optional).
5. On success, the project starts and the lord learns he kept his word. Otherwise, you and the lord get the reason.

Only conversations from the current session are read, so an older save never executes deals from an abandoned "timeline".

**Remove before uninstalling:** `statecraft.chatai clean` removes both entries from ChatAi's memory and from every `context.json` of the campaign. Turning the dossier and deals off in MCM does the same.

## 11. Tools: console and panel

Open the game console (Alt + ~) and use:

| Command | What it does |
|---|---|
| `statecraft.config [prefix]` | Current value and source layer of each setting (secrets masked). |
| `statecraft.projects` | Registered projects, source, state, effective price and payback. |
| `statecraft.state` | Summary of the campaign's saved state. |
| `statecraft.village [name]` | Village sheet: health, Hearth, detailed welfare, projects. No name = current village. |
| `statecraft.invest <project> [village]` | Invests as your clan, with all the normal checks. |
| `statecraft.terrain [village]` | Terrain types around the village. |
| `statecraft.terrain <project> all` | How many villages meet a project's required terrain. |
| `statecraft.event <event> [village]` | Forces an event now (ignores chance and interval; applies mitigation). |
| `statecraft.lordai <clan>` | Preview of a clan's AI decision: eligibility and best options with score and payback. |
| `statecraft.lordai run <clan>` | Runs one real decision now. |
| `statecraft.chatai` | Status of the bridge, dossier and deals. |
| `statecraft.chatai dossier <hero>` | Shows the dossier that NPC receives. |
| `statecraft.chatai refresh` | Writes the dossiers now. |
| `statecraft.chatai deals` | Reads new conversations and processes deals now. |
| `statecraft.chatai clean` | Removes the mod's entries from every ChatAi NPC. |
| `statecraft.activity [days]` | What the mod did per day in this session. |
| `statecraft.panel` | Opens/closes the development panel. |

**Development panel:** side panel (default Ctrl+F10) with the live log and the mod's activity (villages, projects, welfare). Does not work in exclusive fullscreen.

**Log:** `Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.log`.

## 12. Extensibility

Other mods can add projects and events, through XML (`village_projects.xml` / `village_events.xml` in their own module) or C#. Their parameters show up in MCM. The mod also exposes C# events (`StatecraftEvents.ProjectStarted`, `ProjectCompleted`, `EventFired`) for integrations. Details in [API.md](API.md) and the example in `examples/Statecraft.ExampleAddon`.

Project XML attributes include cost, gain, bonuses, drawbacks, AI rule (weight, tags, condition), `welfare`, `repeatable`/`repeatCooldownDays` and `requiresTerrain`/`requiresTerrainText`.

## 13. Saving, removing the mod and security

- **Save:** all of the mod's state is one JSON inside the save (key `Statecraft.State.json`). Nothing is stored in custom game types.
- **Removing the mod from a save:** possible. Projects and history disappear; what was already applied to the game (Hearth, prosperity, relations, gold paid) stays. First run `statecraft.chatai clean` if you use ChatAi. News already delivered to ChatAi stays in its history, because ChatAi offers no way to remove it.
- **Disabling without removing:** *Enable mod* off freezes investments; nothing is lost.
- **API key:** lives in MCM global settings, stored **in plain text** at `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Statecraft\Statecraft_Global.json`. Never written to the log. (External AI is not implemented yet.)
- **Harmony:** two patches (village goods and food production), only on the game's production model. No patches on ChatAi.

## 14. Not implemented yet

- **External AI (NanoGPT)**: settings group 7 and "External AI" mode exist but have no effect yet; lords always use the local rules.
- Ideas under study: lords investing in other clans' villages (political motives, relation gains), "kingdom fund" proposals voted by the clans, player loans to lords, and clan members investing with their own gold.

## 15. All settings

Generated from `ModuleData/statecraft_settings.xml`. "Per save" = can have its own value in each save (MCM). Days are in the 84-day reference year. In game, names and descriptions are currently shown in Portuguese.


#### 1. General

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `General.Enabled` | Enable mod | on | — | global | Turns all of the mod's gameplay on/off. When off, existing investments are frozen (nothing is lost). |
| `General.Mode` | Lord decision mode | Offline (rules) | — | global | Offline: local rules only, no network. AI: uses the external provider (group 7), falling back to the rules if it fails. *External AI is not implemented yet (step 5): today the rules are always used.* Options: Offline (rules), External AI. |
| `General.CostCurrency` | Cost currency | Gold | — | per save | Gold: everything in gold. Influence: everything in influence. Both: gold + influence (converted from gold when the project has no influence cost of its own). Options: Gold, Influence, Both. |
| `General.InfluencePerThousandGold` | Influence per 1000 gold | 2 | 0.1 – 50 | per save | Conversion rate used when the currency requires influence and the project only has a gold cost (and vice versa). |
| `General.CostMultiplier` | Global cost multiplier | 1 | 0.1 – 10 | per save | Multiplies the cost of every project. |
| `General.GainMultiplier` | Global gain multiplier | 1 | 0.1 – 10 | per save | Multiplies the BENEFICIAL effects of projects (upkeep and risks are not affected). Applies to projects started after the change. |
| `General.DaysPerYear` | Days per year | 84 | 12 – 1000 | per save | How many campaign days make one year for the mod (Bannerlord default: 84 = 4 seasons of 21 days). Every duration, yearly gain, chance and interval is written for an 84-day year and converted by this ratio, keeping the same fraction of the year. Projects already started keep the dates computed when they started. |
| `General.DelayMultiplier` | Global delay multiplier | 1 | 0.1 – 10 | per save | Multiplies construction days and return delays (after the days-per-year conversion). |
| `General.ShowNotifications` | Show notifications | on | — | global | Corner messages for events and income of your villages. |
| `General.DebugLog` | Debug log | off | — | global | Forces Debug level in Statecraft.log (overrides the Extensibility group's level). |

#### 2. Prosperity

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Prosperity.HearthMin` | Minimum Hearth | 10 | 0 – 5000 | per save | The mod never lowers a village's Hearth below this value. |
| `Prosperity.HearthMax` | Maximum Hearth | 2000 | 10 – 20000 | per save | The mod never raises a village's Hearth above this value (the game's natural growth is not capped). |
| `Prosperity.TownBonusEnabled` | Direct bonus to town/castle | off | — | per save | Besides the natural effect of Hearth, adds directly to the Prosperity of the settlement the village is bound to. |
| `Prosperity.TownBonusFactor` | Town bonus factor | 0.25 | 0 – 5 | per save | Fraction of each Hearth change also applied to the bound town/castle's Prosperity. |
| `Prosperity.HealthRecoveryPerDay` | Health recovery per day | 0.5 | 0 – 20 | per save | Health points (0-100) a village recovers per day after risks and catastrophes. |
| `Prosperity.LowHealthHearthPenalty` | Low health penalty | 1 | 0 – 20 | per save | Hearth lost per day at health 0; proportional to the missing health (health 50 = half). |

#### 2.1 Welfare

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Welfare.Enabled` | Enable welfare | on | — | per save | Well cared-for villages produce more, grow more and are more loyal; neglected villages, the opposite. |
| `Welfare.Neutral` | Neutral index | 50 | 10 – 90 | per save | Welfare with no effect. Above it there are bonuses; below it, penalties. |
| `Welfare.WeightHealth` | Weight: health | 1 | 0 – 5 | per save | Weight of the village's health (diseases, disasters) in the index. |
| `Welfare.WeightSecurity` | Weight: security | 1 | 0 – 5 | per save | Weight of the effective security (town + palisade, militia...) in the index. |
| `Welfare.WeightFood` | Weight: food | 1 | 0 – 5 | per save | Weight of the bound town's food stocks in the index. |
| `Welfare.WeightInfrastructure` | Weight: infrastructure | 1.5 | 0 – 5 | per save | Weight of the projects operating in the village in the index. |
| `Welfare.WeightTrauma` | Weight: recent trauma | 1 | 0 – 5 | per save | Weight of recent raids and catastrophes in the index. |
| `Welfare.FoodGoodStock` | Plentiful food | 60 | 1 – 1000 | per save | Bound town food stock that counts as 100 in the food factor. |
| `Welfare.DefaultProjectPoints` | Points per project (default) | 5 | -50 – 100 | per save | Infrastructure points of an operating project with no welfare value of its own in the XML. |
| `Welfare.TraumaDays` | Trauma duration (days) | 42 | 1 – 840 | per save | Days (84-day year) until a raid or catastrophe stops weighing on welfare. |
| `Welfare.DisasterTraumaFactor` | Catastrophe vs. raid weight | 0.6 | 0 – 1 | per save | How much a catastrophe traumatizes compared to a raid (1 = the same). |
| `Welfare.ProductionEnabled` | Affect production (Harmony) | on | — | per save | Welfare changes the village's goods and food production. Requires Bannerlord.Harmony; without it, only this effect is off. |
| `Welfare.MaxProductionBonus` | Max production bonus | 25% | 0 – 2 | per save | Extra production at welfare 100. |
| `Welfare.MaxProductionPenalty` | Max production penalty | 15% | 0 – 0.9 | per save | Production lost at welfare 0. |
| `Welfare.MaxHearthBonus` | Max growth bonus | 50% | 0 – 5 | per save | Extra Hearth, as a fraction of the game's natural daily change, at welfare 100. |
| `Welfare.MaxHearthPenalty` | Max growth penalty | 30% | 0 – 5 | per save | Hearth lost, as a fraction of the game's natural daily change, at welfare 0. |
| `Welfare.LoyaltyPerWeekAtMax` | Loyalty per week (max) | 0.3 | 0 – 5 | per save | Loyalty of the bound town per week at welfare 100 (negative below neutral). |
| `Welfare.RelationIntervalDays` | Relation interval (days) | 21 | 0 – 840 | per save | Every how many days (84-day year) the village notables adjust their relation with the owner. 0 = off. |
| `Welfare.RelationChange` | Relation change | 1 | 0 – 10 | per save | Relation points gained/lost by the notables each interval. |
| `Welfare.RelationHigh` | Welfare to gain relation | 70 | 0 – 100 | per save | From this index up, notables like the owner more. |
| `Welfare.RelationLow` | Welfare to lose relation | 30 | 0 – 100 | per save | Up to this index, notables start to resent the owner. |

#### 3. Investment return

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Return.DelayDays` | Base delay (days) | 7 | 0 – 720 | per save | Days (84-day year) after construction before the gold return starts. Added to the project's own delay. Default: 1 week. |
| `Return.DecayPerYear` | Return decay per year | 30% | 0 – 0.95 | per save | How much a project's income drops each year (0.3 = -30%/year). With the default, income projects pay for themselves in ~1.7 to 2.3 years and return ~2 to 2.8x their cost over their life. 0 = constant income. |
| `Return.Frequency` | Payment frequency | Weekly | — | per save | Daily: weekly amount divided by 7, every day. Weekly: full amount once a week. Options: Daily, Weekly. |
| `Return.MinPayout` | Minimum payout | 5 | 0 – 10000 | per save | When the (weekly) payment falls below this, the project's return ends. |
| `Return.Recipient` | Who receives the return | Village owner | — | per save | Owner: the clan that owns the village at payment time. Investor: the clan that paid for the project. Options: Village owner, Investor. |

#### 4. Risks

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Risk.AffectAllVillages` | Risks in all villages | on | — | per save | When off, risks only hit villages that have had some project. |

#### Cold

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Risk.Cold.Enabled` | Enabled | on | — | per save | Cold reduces Hearth in the seasons checked below. |
| `Risk.Cold.DailyChance` | Daily chance | 0.04 | 0 – 1 | per save | Base chance, per village, per day. |
| `Risk.Cold.Severity` | Severity | 4 | 0 – 200 | per save | Base Hearth loss per occurrence. |
| `Risk.Cold.Intensity` | Intensity | 1 | 0 – 5 | per save | Multiplies chance and severity. |
| `Risk.Cold.CooldownDays` | Minimum interval (days) | 3 | 0 – 365 | per save | Minimum days between two occurrences in the same village. |
| `Risk.Cold.Season.Spring` | Spring | off | — | per save | Cold can happen in this season. |
| `Risk.Cold.Season.Summer` | Summer | off | — | per save | Cold can happen in this season. |
| `Risk.Cold.Season.Autumn` | Autumn | off | — | per save | Cold can happen in this season. |
| `Risk.Cold.Season.Winter` | Winter | on | — | per save | Cold can happen in this season. |

#### Bandits

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Risk.Bandits.Enabled` | Enabled | on | — | per save | Bandit attacks reduce Hearth and health. |
| `Risk.Bandits.DailyChance` | Daily chance | 0.01 | 0 – 1 | per save | Base chance, per village, per day. |
| `Risk.Bandits.Severity` | Severity | 6 | 0 – 200 | per save | Base Hearth loss per occurrence. |
| `Risk.Bandits.Intensity` | Intensity | 1 | 0 – 5 | per save | Multiplies chance and severity. |
| `Risk.Bandits.CooldownDays` | Minimum interval (days) | 7 | 0 – 365 | per save | Minimum days between two occurrences in the same village. |
| `Risk.Bandits.SecurityThreshold` | Security threshold | 50 | 0 – 100 | per save | Below this effective security the risk grows proportionally; above it, it drops. |
| `Risk.Bandits.NearbyRadius` | Nearby parties radius | 20 | 1 – 200 | per save | Map distance within which bandit parties count as nearby. |
| `Risk.Bandits.ChancePerParty` | Extra chance per party | 0.01 | 0 – 0.5 | per save | Added to the daily chance for each nearby bandit party. |
| `Risk.Bandits.MinSecurityFactor` | Min security factor | 0.25 | 0 – 1 | per save | With high security the risk is multiplied by at least this value. |
| `Risk.Bandits.MaxSecurityFactor` | Max security factor | 2 | 1 – 10 | per save | With low security the risk is multiplied by at most this value. |

#### Natural catastrophes

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Risk.Disaster.Enabled` | Enabled | on | — | per save | Floods, droughts, fires, diseases and storms. Rare. |
| `Risk.Disaster.DailyChance` | Daily chance | 0.0015 | 0 – 0.1 | per save | Base chance of SOME catastrophe per village/day; the type is drawn by the weights (Projects and events screen). |
| `Risk.Disaster.Severity` | Severity | 20 | 0 – 500 | per save | Base Hearth loss per occurrence. |
| `Risk.Disaster.Intensity` | Intensity | 1 | 0 – 5 | per save | Multiplies chance and severity. |
| `Risk.Disaster.CooldownDays` | Minimum interval (days) | 84 | 0 – 720 | per save | Minimum days between two occurrences in the same village. |

#### 5. Lord AI

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `LordAi.Enabled` | NPC lords invest | on | — | per save | When off, only the player invests. |
| `LordAi.MinGoldReserve` | Minimum gold reserve | 25000 | 0 – 1000000 | per save | A clan never invests if its leader's gold would fall below this. |
| `LordAi.MaxWeeklySpendFraction` | Max weekly spend | 15% | 0 – 1 | per save | Fraction of the gold ABOVE the reserve a clan may spend per week. |
| `LordAi.DecisionIntervalDays` | Decision interval (days) | 7 | 1 – 60 | per save | Every how many days lords re-evaluate investments. |
| `LordAi.MaxProjectsPerDecision` | Projects per decision | 1 | 0 – 10 | per save | Maximum projects a clan starts in each decision. |
| `LordAi.MinInfluenceReserve` | Minimum influence reserve | 100 | 0 – 5000 | per save | A clan never spends influence if it would fall below this. |
| `LordAi.MinScore` | Minimum score to invest | 1.3 | 0 – 10 | per save | Projects scoring below this are ignored. Base weight ~1; a met condition doubles it. Higher = pickier lords. |
| `LordAi.ConditionBonus` | Condition bonus | 1 | 0 – 10 | per save | When the village matches the project's condition (e.g. low security → palisade), the score is multiplied by 1 + this value. |
| `LordAi.TraitInfluence` | Trait influence | 0.25 | 0 – 2 | per save | How much each trait level (-2 to +2) changes the score of projects with the tags that trait prefers. |
| `LordAi.TargetPaybackYears` | Desired payback (years) | 1.5 | 0.1 – 20 | per save | Payback time a "neutral" lord accepts. Income projects that pay back faster score higher; slower, lower. Traits change this target (below). |
| `LordAi.PaybackHardLimit` | Payback limit (x target) | 2.5 | 1 – 10 | per save | A lord never invests in an income project that takes longer than (lord's target × this value) to pay back, nor in one that never does. |
| `LordAi.ReturnWeight` | Financial return weight | 0.5 | 0 – 5 | per save | Importance of payback time in the score of income projects. 0 = ignored. |
| `LordAi.Randomness` | Randomness | 0.2 | 0 – 1 | per save | Random score variation (0.2 = ±20%), so lords don't all decide the same. |
| `LordAi.IncludeMinorFactions` | Minor factions invest | off | — | per save | Lets minor-faction clans (mercenaries etc.) that own villages invest too. |
| `LordAi.NotifyPlayerKingdom` | Notify kingdom investments | on | — | per save | Shows a message when a clan of your kingdom starts a project. |

#### Trait weights

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `LordAi.TraitWeight.Calculating` | Calculating | 1 | 0 – 5 | per save | Calculating lords prefer return per cost (income). |
| `LordAi.TraitWeight.Generosity` | Generosity | 1 | 0 – 5 | per save | Generous lords prefer Hearth, food and loyalty. |
| `LordAi.TraitWeight.Valor` | Valor | 1 | 0 – 5 | per save | Valorous lords prefer defense and militia. |
| `LordAi.TraitWeight.Mercy` | Mercy | 1 | 0 – 5 | per save | Merciful lords prefer health and climate. |
| `LordAi.TraitWeight.Honor` | Honor | 1 | 0 – 5 | per save | Honorable lords prefer loyalty and long-term projects. |

#### Payback patience per trait

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `LordAi.TraitPayback.Calculating` | Calculating | -0.25 | -2 – 2 | per save | Years added to the desired payback per trait level (-2 to +2). Negative = wants to recover faster; positive = willing to wait longer. |
| `LordAi.TraitPayback.Generosity` | Generosity | 0.25 | -2 – 2 | per save | Years added to the desired payback per trait level (-2 to +2). Negative = wants to recover faster; positive = willing to wait longer. |
| `LordAi.TraitPayback.Valor` | Valor | 0 | -2 – 2 | per save | Years added to the desired payback per trait level (-2 to +2). Negative = wants to recover faster; positive = willing to wait longer. |
| `LordAi.TraitPayback.Mercy` | Mercy | 0.1 | -2 – 2 | per save | Years added to the desired payback per trait level (-2 to +2). Negative = wants to recover faster; positive = willing to wait longer. |
| `LordAi.TraitPayback.Honor` | Honor | 0.25 | -2 – 2 | per save | Years added to the desired payback per trait level (-2 to +2). Negative = wants to recover faster; positive = willing to wait longer. |

#### Preferred tags per trait

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `LordAi.TraitTags.Calculating` | Calculating | `income,trade` | — | per save | Project tags (comma-separated) this trait favors. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Generosity` | Generosity | `growth,food,loyalty` | — | per save | Project tags (comma-separated) this trait favors. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Valor` | Valor | `defense,military` | — | per save | Project tags (comma-separated) this trait favors. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Mercy` | Mercy | `health,climate` | — | per save | Project tags (comma-separated) this trait favors. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |
| `LordAi.TraitTags.Honor` | Honor | `loyalty,long_term,prestige` | — | per save | Project tags (comma-separated) this trait favors. Tags: income, trade, growth, food, climate, defense, military, loyalty, health, long_term, prestige. |

#### 6. Projects

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Projects.MaxActivePerVillage` | Active projects per village | 3 | 1 – 20 | per save | Maximum projects under construction/operating at the same time in one village. |
| `Projects.AllowForeignVillages` | Invest in other clans' villages | off | — | per save | Allows investing in villages that are not your clan's (the return follows "Who receives the return"). |
| `Projects.PauseWhenRaided` | Pause effects in raided village | on | — | per save | While the village is being raided or recovering from it, the projects' daily effects stop. |
| `Projects.UnpaidUpkeepSuspends` | Unpaid upkeep suspends | on | — | per save | If the payer lacks gold/influence for upkeep, the project's benefits stop until it is paid. |
| `Projects.HistoryPerVillage` | History per village | 20 | 0 – 200 | per save | How many finished/cancelled projects are kept per village in the save. |

#### 7. External AI

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Ai.Enabled` | Enable external AI | off | — | global | Turns on the connection to the provider (needs a key). Each AI feature (clan profiles, etc.) has its own switch; AI-driven lord decisions also need "External AI" mode (group 1), *not implemented yet (step 5)*. |
| `Ai.Provider` | Provider | NanoGPT | — | global | AI provider. Options: NanoGPT. |
| `Ai.BaseUrl` | Base URL | `https://nano-gpt.com/api/v1` | — | global | OpenAI-compatible API address. |
| `Ai.Model` | Model | (empty) | — | global | Model identifier at the provider. |
| `Ai.ApiKey` | API key | (empty) | — | global | Never written to the log. **Stored in plain text** by MCM (see "Security"). |
| `Ai.TimeoutSeconds` | Timeout (s) | 60 | 3 – 120 | global | Maximum time of a call before falling back to the rules. |
| `Ai.BatchSize` | Batch size | 20 | 1 – 100 | global | How many clans go in a single call. |
| `Ai.CacheEnabled` | Use cache | on | — | global | Reuses answers for similar states. |
| `Ai.CacheTtlDays` | Cache lifetime (game days) | 7 | 0 – 60 | global | 0 = no cache. |
| `Ai.FrequencyDays` | Frequency (days) | 7 | 1 – 60 | global | Every how many game days the batch call is made. |
| `Ai.UseNarrative` | Use narrative | on | — | global | Asks the AI for narrative texts for events and reports. |
| `Ai.AutoFallback` | Automatic fallback | on | — | global | If the AI fails, uses the rules silently (log only). |
| `Ai.MaxCallsPerDay` | Max calls per day | 10 | 0 – 500 | global | AI call limit per game day, across all features. 0 = no limit. |
| `Ai.MaxParallelRequests` | Parallel calls | 2 | 1 – 10 | global | How many calls may be in flight at the same time. |
| `Ai.UseCustomPrompts` | Use custom prompts | on | — | global | Uses the files in Configs/Statecraft/prompts when they exist (console: statecraft.ai prompts export). Otherwise, the mod defaults. |
| `Ai.LogTraffic` | Log AI conversations | off | — | global | Writes full prompts and answers to Configs/Statecraft/ai_traffic.log, for tuning prompts. The key is never written. |
| `Ai.JsonMode` | JSON mode | off | — | global | Asks the provider for JSON-only answers (response_format). Fewer unreadable answers, but not every model accepts it: if calls start failing with HTTP 400, turn it off. |

#### 7.1 AI - Clan profiles

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `AiProfiles.Enabled` | Generate clan profiles | on | — | per save | Political profile of each clan (greed, mercy, honor, loyalty to the ruler, daring, allies and enemies), used by kingdom votes. Without AI it is computed from traits. |
| `AiProfiles.UseAi` | Use the external AI | on | — | per save | Asks the AI for the profile (needs the external AI on, with a key). Off or no AI: rules profile. |
| `AiProfiles.AiOnlyPlayerKingdom` | AI only in the player kingdom | on | — | per save | Full profile (all members, AI) only for clans of the player kingdom. The others get a rules profile, with no tokens spent. If the player joins another kingdom, profiles are remade. |
| `AiProfiles.OthersLeaderOnly` | Other kingdoms: leader only | on | — | per save | For clans outside the full profile, only the leader personality counts. |
| `AiProfiles.IntervalDays` | Interval (days) | 100 | 10 – 1000 | per save | Every how many days (84-day year) a clan profile is remade. |
| `AiProfiles.RegenerateOnLeaderChange` | Remake on new leader | on | — | per save | When the clan leader changes, the profile is remade without waiting for the interval. |
| `AiProfiles.LeaderWeight` | Leader weight | 3 | 0 – 10 | per save | Weight of the leader in the clan blend. |
| `AiProfiles.MemberWeight` | Member weight | 1 | 0 – 10 | per save | Weight of each other adult member. 0 = only the leader counts. |
| `AiProfiles.MaxMembers` | Members per clan | 6 | 1 – 20 | global | How many members (leader first, then the oldest) enter the profile. |
| `AiProfiles.BioMaxChars` | Biography length | 600 | 0 – 4000 | global | Characters of each member's biography sent to the AI. 0 = traits only. |
| `AiProfiles.UseChatAiBio` | ChatAi biography | on | — | global | Uses the biography generated by ChatAi (biography.txt, read-only) when there is one. |
| `AiProfiles.UseEncyclopedia` | Encyclopedia text | on | — | global | Without a ChatAi biography, uses the game encyclopedia text. |
| `AiProfiles.HistoryEntries` | Recent deeds | 5 | 0 – 20 | global | How many recent village records (investments, raids, unpaid upkeep) of the clan enter the profile. |
| `AiProfiles.RelationCandidates` | Clans for allies/enemies | 6 | 0 – 20 | global | How many clans of the kingdom (strongest relations, for or against) the AI considers for allies and enemies. |
| `AiProfiles.RelationThreshold` | Relation for ally/enemy | 30 | 1 – 100 | per save | Without AI: relation from which a clan is an ally (or, negative, an enemy). Also the scale of loyalty to the ruler. |
| `AiProfiles.IncludeMinorFactions` | Include minor factions | off | — | per save | Also profiles minor factions without a kingdom. |
| `AiProfiles.RequestsPerDay` | Calls per day | 2 | 1 – 50 | global | Maximum profile batches asked of the AI per game day (the general AI limit also applies). |
| `AiProfiles.Model` | Model | (empty) | — | global | Model for profiles only. Empty = the external AI model. |
| `AiProfiles.Temperature` | Temperature | 0.4 | 0 – 2 | global | Creativity of the answer. Low = closer to the traits. |
| `AiProfiles.MaxTokens` | Answer tokens | 8000 | 200 – 16000 | global | Maximum tokens of the answer for one batch. |
| `AiProfiles.SummaryMaxWords` | Summary words | 50 | 10 – 200 | global | Requested length of each clan summary. |
| `AiProfiles.SummaryMaxChars` | Summary limit | 500 | 50 – 2000 | global | Characters kept from the summary (the rest is cut). |
| `AiProfiles.Language` | Language | `English` | — | global | Language of the summary and values. English uses fewer tokens. |

#### 7.2 AI - Court

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Court.Enabled` | Court active | on | — | per save | Kingdom court sessions (trials). Only works with the external AI connected. |
| `Court.JurySize` | Houses in the jury | 5 | 1 – 15 | per save | How many houses the ruler draws to give their opinion (not counting accuser, defendant and the ruler's clan). |
| `Court.AutoScope` | AI lords accusations | All trials | — | per save | Where AI lords open trials by themselves. Each kingdom holds a session every interval; there is a case only if the rules find a strong motive (no motive, no AI call). Kingdoms without the player resolve by themselves. Options: All trials, Player kingdom only, Off. |
| `Court.SessionIntervalDays` | Session interval (days) | 21 | 3 – 336 | per save | Every how many days (84-day year) the court of each kingdom meets. At most one case per session. |
| `Court.MinMotive` | Minimum motive | 4 | 0.5 – 20 | per save | Minimum strength of a grievance for a lord to accuse. Sum of the facts (execution, lost fief, rebellion, misrule, raid, unpaid upkeep, rumor), adjusted by the accuser role, traits and relation. Higher = fewer trials. |
| `Court.MotiveUnpaid` | Weight: unpaid upkeep | 2 | 0 – 10 | per save | How much each recent unpaid-upkeep record adds to the motive against the clan. |
| `Court.MotiveRaid` | Weight: raid on own kingdom | 3 | 0 – 10 | per save | How much each recent raid on a village of its own kingdom adds to the motive against the clan. |
| `Court.FactDays` | Grievance memory (days) | 84 | 7 – 336 | per save | For how many days (84-day year) a fact (execution, lost fief, rebellion, rumor) can still become an accusation. |
| `Court.GrudgeOnly` | Grudge is enough | off | — | per save | On: a bad relation alone is a motive (old behavior). Off: a fact is needed; relation only raises or lowers the will to accuse. |
| `Court.RelationFactor` | Relation weight | 0.3 | 0 – 1 | per save | How much relation changes the motive: relation -50 or worse multiplies by (1 + this value); +50 or better by (1 - this value). |
| `Court.TraitWeight` | Trait weight | 0.2 | 0 – 0.5 | per save | Each level of the trait tied to the fact (mercy for executions, honor for rebellions and rumors...) multiplies the accuser motive by (1 + this value). |
| `Court.RoleVictim` | Role: victim | 1.5 | 0 – 3 | per save | Multiplier when the accuser is the offended house (raided village, executed member of its own house). |
| `Court.RoleKin` | Role: kin | 1.25 | 0 – 3 | per save | Multiplier when the accuser is a relative of the victim (parent, spouse, child, sibling) in another house. |
| `Court.RoleRuler` | Role: ruler | 1 | 0 – 3 | per save | Multiplier when the accuser is the ruler (offenses against the realm: lost fief, rebellion, misrule). |
| `Court.RoleThird` | Role: third party | 0.6 | 0 – 3 | per save | Multiplier when the accuser is a house with no link to the fact, moved by its traits. |
| `Court.MotiveExecution` | Weight: execution | 6 | 0 – 20 | per save | Base motive when a lord executes someone. |
| `Court.MotiveFiefLost` | Weight: lost fief | 3 | 0 – 20 | per save | Base motive when a lord loses a town or castle to a siege. |
| `Court.MotiveRebellion` | Weight: rebellion | 5 | 0 – 20 | per save | Base motive when a fief rebels against its lord. |
| `Court.MotiveMisrule` | Weight: misrule | 4 | 0 – 20 | per save | Base motive when a fief spends many days with low loyalty or security, or without food. |
| `Court.MotiveRumor` | Weight: rumor | 1.5 | 0 – 20 | per save | Base motive of a ChatAi tavern rumor that names the lord. Alone it rarely suffices; it becomes evidence quoted in the charge. |
| `Court.MotiveHoard` | Weight: fief hoarding | 1.5 | 0 – 20 | per save | Base motive against a lord with many fiefs, for houses with none. |
| `Court.MisruleLoyalty` | Misrule: loyalty | 25 | 0 – 100 | per save | Below this loyalty the day counts as misrule. |
| `Court.MisruleSecurity` | Misrule: security | 20 | 0 – 100 | per save | Below this security the day counts as misrule. Empty food stocks also count (outside sieges). |
| `Court.MisruleDays` | Misrule: days in a row | 14 | 1 – 84 | per save | How many days in a row (84-day year) of misrule become a grievance. |
| `Court.HoardMinFiefs` | Hoarding: minimum fiefs | 4 | 1 – 30 | per save | From how many fiefs a clan is seen as a hoarder. |
| `Court.WorldEvents` | Read ChatAi world events | on | — | per save | Reads ChatAi world_events.json (read only, no AI) for tavern rumors. |
| `Court.RumorCount` | Rumors read | 15 | 0 – 50 | per save | How many of the latest ChatAi rumors are considered. 0 = none. |
| `Court.RumorMaxPerCase` | Rumors per case | 2 | 0 – 10 | per save | At most how many rumors add to the motive of one case. |
| `Court.PlayerCanBeAccused` | Player can be accused | on | — | per save | AI lords may accuse you. You write your defense on the court screen. |
| `Court.PlayerMaxChars` | Your speech length | 400 | 50 – 500 | global | Maximum characters of each of your speeches in the court. |
| `Court.ViewHotkey` | Court key | F9 | — | global | On the map: opens the case you take part in, or the latest trial of your kingdom, to read. Also: statecraft.court view. Options: None, F9, F10, F11, F12. |
| `Court.ViewHotkeyCtrl` | Require Ctrl | on | — | global | The court key only works with Ctrl held. |
| `Court.ExcludePlayerFromJury` | Player out of the jury | off | — | per save | The player clan is never drawn for the jury. Off: when drawn, you speak last in the jury, on the court screen (the AI never votes for you). |
| `Court.AccuseInfluenceCost` | Influence to accuse | 50 | 0 – 1000 | per save | Cost paid by the accuser clan to open the case. |
| `Court.OverruleInfluenceCost` | Influence to overrule the jury | 100 | 0 – 2000 | per save | Cost paid by the ruler to give a verdict different from the jury. Without enough influence, the jury decides. |
| `Court.ImmunityDays` | Immunity after a trial (days) | 21 | 0 – 336 | per save | Days (84-day year) during which the defendant cannot be tried again. |
| `Court.FineMax` | Maximum fine | 50000 | 0 – 1000000 | per save | Absolute cap of a fine. It also never exceeds what the clan can pay without touching the reserve. |
| `Court.FineDestination` | Fine destination | All houses | — | per save | Where fine gold goes. Default: split equally among all houses of the kingdom (except the defendant's). 'AI choice' lets the ruler decide in the trial. Options: All houses, Ruler, Accuser (compensation), AI choice. |
| `Court.AllowCompensation` | Compensation to one house | on | — | per save | With the 'All houses' destination: in rare cases of a personal offense against one house (adultery, harm to a relative, robbing the clan), the ruler may give the whole fine to the injured house, stating why. |
| `Court.LordReserve` | Reserve of each lord | 10000 | 0 – 500000 | per save | Gold each lord always keeps: fines and contributions only come out of what is above it. |
| `Court.MaxSpareFraction` | Max share of the surplus | 0.5 | 0.05 – 1 | per save | Of the gold above the reserve, how much can be taken at once. |
| `Court.KingdomButton` | Kingdom screen button | on | — | global | Shows the "Kingdom court" button on the kingdom screen (K key): accuse a lord, make a petition or read the last case. |
| `Court.ButtonMarginLeft` | Button: distance from the left | 600 | 0 – 3000 | global | Position of the "Kingdom court" button on the kingdom screen, in pixels from the bottom-left corner. |
| `Court.ButtonMarginBottom` | Button: distance from the bottom | 110 | 0 – 2000 | global | Vertical position of the "Kingdom court" button, in pixels from the bottom. |
| `Court.PetitionEnabled` | Support petitions | on | — | per save | Lords (and the player) can ask the court for gold for a village or project. If approved, the houses of the kingdom contribute in equal shares, never close to bankruptcy. |
| `Court.PetitionInfluenceCost` | Petition influence cost | 20 | 0 – 500 | per save | Influence the petitioner pays to bring the petition to court (refunded if the case is archived). |
| `Court.PetitionMin` | Minimum petition | 1000 | 100 – 100000 | per save | Smallest amount that can be asked. |
| `Court.PetitionMax` | Maximum petition | 100000 | 1000 – 2000000 | per save | Largest amount that can be asked (and granted). |
| `Court.PetitionCooldownDays` | Days between petitions | 42 | 0 – 336 | per save | Days (84-day year) until the same clan can ask again, approved or not. |
| `Court.PetitionPlayerPays` | Your clan contributes | on | — | per save | When another clan's petition is approved, your clan pays its share too (with a notice). Off: your clan is left out of the split. |
| `Court.PetitionSpendDays` | Deadline to spend (days) | 14 | 1 – 168 | per save | Days (84-day year) for the petitioner to spend the gold on works in the village. AI lords try to start the work at once. |
| `Court.EmbezzleTolerance` | Embezzlement tolerance | 0.2 | 0 – 1 | per save | Share of the granted gold that may be left unspent without counting as embezzlement. E.g. 0.2 = spend at least 80%. Asking more than the work costs and pocketing the rest counts as embezzlement. |
| `Court.EmbezzleDetectChance` | Chance to detect embezzlement | 0.6 | 0 – 1 | per save | At the deadline, chance that someone notices the embezzlement. If detected, the house that paid the most opens an embezzlement trial (the player can be the defendant too). |
| `Court.AutoPetitions` | AI lords petitions | on | — | per save | At automatic sessions, AI lords without gold for a work they want may petition the court. |
| `Court.PetitionChance` | Petition chance per session | 0.5 | 0 – 1 | per save | At each automatic session, chance that the agenda is a petition (if some lord has one) instead of an accusation. |
| `Court.PetitionGreedMarkup` | Greedy markup | 0.5 | 0 – 3 | per save | Greedy or devious lords (clan profile) ask up to this share above what the work costs. |
| `Court.RelationPenaltyMax` | Maximum relation penalty | 20 | 0 – 100 | per save | Largest relation loss between the defendant and the ruler. |
| `Court.RenownPenaltyMax` | Maximum renown penalty | 50 | 0 – 1000 | per save | Largest renown loss of the defendant clan (the clan tier does not drop). |
| `Court.FiefPenalty` | Penalty: lose a fief | on | — | per save | For grave faults in governing a fief (neglect, starving people). If convicted, the fief goes to the game's own vote on who receives it; the defendant's clan is left out. |
| `Court.FiefPenaltyKeepLast` | Protect the last fief | on | — | per save | A clan with a single fief cannot lose it through the court. |
| `Court.ExpelMode` | Penalty: expulsion from the kingdom | Kingdom vote | — | per save | For treason or very grave faults. Vote: the conviction opens the game's own expulsion vote, and the clan leaves if it passes. Direct: the court expels at once. Options: Kingdom vote, Direct (court decision), Off. |
| `Court.ConvictRelation` | Defendant-accuser relation on conviction | -10 | -50 – 0 | per save | Relation change between defendant and accuser on conviction. |
| `Court.AcquitRelation` | Defendant-accuser relation on acquittal | -5 | -50 – 0 | per save | Relation change between defendant and accuser on acquittal. |
| `Court.JurorVoteRelation` | Relation from the vote (defendant/petitioner) | 2 | 0 – 20 | per save | Whoever defends the defendant (acquit) gains this relation with him, and whoever asks for conviction loses it. In petitions, supporters gain it with the petitioner. Your own vote counts too. |
| `Court.JurorVoteRelationAccuser` | Relation from the vote (accuser) | 1 | 0 – 20 | per save | Whoever votes with the accuser gains this relation with him, and whoever votes against loses it. In petitions, those who reject lose it with the petitioner. |
| `Court.SpeechRelationMax` | Relation from words (max) | 3 | 0 – 20 | per save | The AI points out speeches that offend or please someone (a jab at the ruler, praise for the defendant). Each effect changes the relation between the two by at most this much. 0 = off. |
| `Court.MaxStoredCases` | Stored cases | 30 | 5 – 200 | per save | How many trials stay in the save for reading (statecraft.court). |
| `Court.NotifyChatAi` | Tell ChatAi | on | — | global | Sends the outcome as a World Event to the participants (needs the ChatAi integration). |
| `Court.PublicNews` | Public news in ChatAi | All trials | — | global | The outcome becomes news every ChatAi NPC knows (ChatAi puts the 5 most recent public news in each NPC's prompt). Participants get the event either way. Options: All trials, Convictions only, Off. |
| `Court.ShowResult` | Result window | Player kingdom only | — | global | When the court decides, shows a window with the verdict and the penalty, with a button to read the session. Cases you take part in always show (except with Off). It appears when the map is free. Options: Player kingdom only, All trials, Off. |
| `Court.HistoryEntries` | Deeds in the dossier | 6 | 0 – 20 | global | How many recent village records of the defendant clan go to the AI as facts. |
| `Court.BioMaxChars` | Biography in the dossier | 400 | 0 – 3000 | global | Characters of the defendant and accuser biography (ChatAi or encyclopedia). 0 = traits only. |
| `Court.SpeechMaxWords` | Words per speech | 40 | 10 – 150 | global | Length of each speech in the session. |
| `Court.Language` | Speech language | `Portuguese (Brazil)` | — | global | Language the AI writes the session in. |
| `Court.Model` | Model | (empty) | — | global | Model for the court only. Empty = the external AI model. |
| `Court.Temperature` | Temperature | 0.8 | 0 – 2 | global | Creativity of the speeches. |
| `Court.MaxTokens` | Answer tokens | 6000 | 300 – 16000 | global | Maximum tokens of the answer for one session. |

#### 8. Interface

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Ui.ShowCost` | Show cost | on | — | global | Column in the project list. |
| `Ui.ShowGain` | Show gain | on | — | global | Column in the project list. |
| `Ui.ShowAiRule` | Show AI rule | on | — | global | Column in the project list. |
| `Ui.ShowPositive` | Show positive bonuses | on | — | global | Column in the project list. |
| `Ui.ShowNegative` | Show negative bonuses | on | — | global | Column in the project list. |
| `Ui.SortBy` | Sort by | Name | — | global | Order of the project list. Options: Name, Cost, Gain. |
| `Ui.SortDescending` | Descending order | off | — | global | Reverses the sorting. |
| `Ui.MaxRows` | Max list size | 100 | 5 – 500 | global | Rows shown on the projects screen. |

#### 9. Extensibility

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Ext.AllowThirdPartyProjects` | Allow third-party projects | on | — | global | Projects from other mods (C# or village_projects.xml). MCM entries refresh when a campaign loads. |
| `Ext.AllowThirdPartyEvents` | Allow third-party events | on | — | global | Events from other mods. MCM entries refresh when a campaign loads. |
| `Ext.StrictValidation` | Strict validation | off | — | global | On: any warning rejects the project/event. Off: only errors reject. *(requires restart)* |
| `Ext.LogLevel` | Log level | Info | — | global | Detail of Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.log. Options: Debug, Info, Warning, Error. |

#### 9.1 ChatAi integration

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `ChatAi.Enabled` | Tell ChatAi NPCs | on | — | per save | If ChatAi is installed, the lords and notables involved learn about the village's investments and events (shown in their recent events; requires World Events on in ChatAi). |
| `ChatAi.NotifyLordInvestments` | Include lords' investments | on | — | per save | Also report investments made by the lord AI, not only yours. |
| `ChatAi.NotifyCompletion` | Report finished works | on | — | per save | Report when a project is ready. |
| `ChatAi.NotifyVillageEvents` | Report village events | on | — | per save | Tell the owner and notables about cold, bandits, catastrophes and good harvests. |
| `ChatAi.IncludeNotables` | Include village notables | on | — | per save | Besides the investor and the owner, the village notables (headman etc.) also learn about it. |
| `ChatAi.PublicNewsMinCost` | Cost to become public news | 15000 | 0 – 1000000 | per save | Investments from this value up become a rumor every NPC hears. 0 = never. |
| `ChatAi.Dossier` | Village dossier on NPCs | on | — | per save | Once a day, each owning lord, notable, benefactor or wrongdoer gets in their ChatAi sheet a summary of the villages that concern them. Only NPCs you have already talked to. Turning it off removes the summary. |
| `ChatAi.DossierMaxVillages` | Villages per dossier | 4 | 1 – 20 | per save | Maximum villages detailed in a lord's summary (those with the most recent happenings first). |
| `ChatAi.DossierMaxRelations` | Memories from other villages | 5 | 0 – 20 | per save | Maximum lines about how other villages see the NPC (benefactor or wrongdoer). |
| `ChatAi.DossierMaxChars` | Max dossier size | 1500 | 200 – 6000 | per save | Maximum characters (goes into every prompt of the NPC: more text = more cost). |
| `ChatAi.Deals` | Chat deals (experimental) | off | — | per save | A lord convinced in a ChatAi conversation can fund a project in one of his villages. Requires ChatAi's Planning Step on. The AI only suggests: the mod checks owner, gold, limits and (optionally) the lord's traits. |
| `ChatAi.DealsConfirm` | Confirm deals | on | — | per save | Asks before executing a deal detected in the conversation (protects against AI misreads). |
| `ChatAi.DealsRespectTraits` | Deals respect traits | on | — | per save | Refuses projects the lord would find too slow to pay back (same rule as the lord AI). |
| `ChatAi.DealsMaxOptions` | Options in the lord's sheet | 6 | 1 – 20 | per save | How many possible projects (with cost and payback) the lord's sheet lists so he can negotiate. |
| `ChatAi.DealsCooldownDays` | Interval between deals (days) | 14 | 0 – 336 | per save | Days (84-day reference year) before the same lord accepts another deal. 0 = no limit. |
| `ChatAi.DealsScanIntervalHours` | Check deals every (hours) | 1 | 1 – 24 | per save | Every how many game hours the mod reads ChatAi's new conversations. |

#### 9.2 Village history

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Dossier.MaxEntries` | Entries per village | 20 | 1 – 200 | per save | How many happenings (investments, raids, unpaid upkeep, events) each village keeps; the oldest are forgotten. |

#### 10. Development

| ID | Name | Default | Range | Scope | Description |
|---|---|---|---|---|---|
| `Dev.PanelEnabled` | Development panel | on | — | global | Side panel (WebView2) with the mod's logs and activity. Requires Microsoft Edge WebView2 Runtime (ships with Windows 10/11). Does not work in exclusive fullscreen: use windowed or borderless. |
| `Dev.PanelHotkey` | Panel key | F10 | — | global | Opens and closes the panel. Also: console command statecraft.panel. Options: None, F9, F10, F11, F12. |
| `Dev.PanelHotkeyCtrl` | Require Ctrl | on | — | global | The panel key only works with Ctrl held (avoids conflicts with game and mod shortcuts). |
| `Dev.PanelWidthPercent` | Panel width (%) | 35 | 20 – 70 | global | Panel width as a percentage of the game window; it sticks to the right edge. |
| `Dev.LogBufferSize` | Log lines in panel | 3000 | 100 – 20000 | global | How many recent lines the panel keeps in memory (includes Debug, even if the log file is at Info). |
| `Dev.RefreshMs` | Refresh (ms) | 1000 | 250 – 10000 | global | How often the panel fetches new lines and activity. |
