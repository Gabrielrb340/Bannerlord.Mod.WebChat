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

{{PROJECTS}}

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

{{EVENTS}}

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

{{SETTINGS}}
