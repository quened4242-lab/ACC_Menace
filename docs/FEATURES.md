# ACC feature list

What Advanced Campaign Customization (ACC) 1.0.0 can change, and when each change takes effect. This list was written from the source code on 2026-12-31. For how it works internally, see [ARCHITECTURE.md](ARCHITECTURE.md).

## Status at a glance

| Question | Answer |
| --- | --- |
| Can ACC set up a **new campaign**? | Yes. Every feature in this list is configured on the New Game screen. |
| Do its rules **keep working after save and load**? | They are designed to. Rules are stored in the save and restored on load. |
| Can ACC **edit an existing save**? | **No, not yet.** A running campaign's stored rules can be viewed, but not changed. |
| Does ACC affect saves **started without it**? | No. It finds no stored rules, so it changes nothing. |
| Has everything been **tested in game**? | **No.** "Implemented" below means the code exists. There is no per-feature in-game test record. See [Open questions](#open-questions). |

## How to read the "When" column

| Label | Meaning |
| --- | --- |
| **Once** | Applied while the campaign is created. The game then owns the value. |
| **Ongoing** | Stored in the save as a rule and applied whenever the game asks for that value. |
| **Generation** | An ongoing rule that matters when the game creates something, such as an operation. Anything already created keeps its values. |
| **Battle** | An ongoing rule, read when a battle starts and fixed for that battle. |
| **Template** | Stored in the save. ACC patches the shared game template while that campaign is loaded and restores it afterwards. Values the game has already copied may not change. |

Most numeric settings offer **Keep**, **Set** (replace) and **Add** (offset). Many ongoing and template rules also offer **Scale** (percent).

## Implemented: new campaign setup

| Feature | Details | When |
| --- | --- | --- |
| Starting resources | Authority, intelligence, promotion points, OCI components | Once |
| Authority limit | Base maximum authority | Once |
| Authority lost per hire | Replaces the maximum authority lost for each hired leader | Ongoing |
| Squaddies | Starting count and roster capacity | Once |
| Leader selection | Vanilla picker, expanded candidate pool, a chosen fixed team, or everyone | Once |
| Leader pick count | Number of leaders to pick (picker modes only) | Once |
| Hiring costs | Optionally charge a fixed team's hiring costs to starting authority | Once |
| Later hiring pool | Optionally add all eligible leaders to the pool after the starting picks | Once |
| Starting items and vehicles | By category or item, as a target amount or as extra copies, with exclusions and a rarity filter | Once |
| OCI blueprints | Unlock chosen faction blueprints from the start, without consuming the faction's trust reward | Ongoing |

The game's own custom difficulty controls remain available. ACC moves them into its tabs, and the ones it knows are saved in presets.

## Implemented: campaign and economy

| Feature | Details | When |
| --- | --- | --- |
| Player supply | Base supplies and supply percentage | Once |
| Final mission supplies | Adjusts the finished deployment budget | Ongoing |
| Deployment cost by slot | A percentage for each equipment slot | Once |
| Operation factors | Deployment costs, enemy points, operation rating, promotion points, OCI and player rank points | Ongoing |
| Operation expiry allowance | Extra time before operations expire | Once |
| Victory points | Points required per operation, points available per mission | Ongoing |
| Timed secondary objectives | Deadlines for finishing the mission or its primary objectives | Ongoing; applied to unfinished objectives |
| Refunds | Demotion refund and OCI refund percentages | Once |
| Promotion | Promotion costs, rewards for primary and secondary objectives | Ongoing |
| Reward rarity | Draw weights, with separate rarity bands | Ongoing |
| Loot | Drop chance bonus, minimum loot percentage | Once |
| Lootable enemy limit | Set, offset or scale the limit | Ongoing |
| Resale value | Black market resale percentage | Once |
| Purchase prices | Merchant price factor | Ongoing; applied when the market opens |
| Restock price | One general rule, or one per restock stage | Ongoing |
| Market stock rarity | Draw weights, with separate rarity bands | Generation |
| Market stock counts and duration | Regular items, post-gate items, special offers, item duration | Template |

## Implemented: enemies, combat and AI

| Feature | Details | When |
| --- | --- | --- |
| Enemy army points | Base points, percentage and soft cap range | Once |
| Mission enemy budget and expected peak strength | Adjusts the game's calculated result | Ongoing |
| Enemy activities per operation | Set, add, scale or a custom range | Generation |
| Squaddie rescue | Number of downed squaddies rescued per squad | Ongoing |
| Skill capacities | Magazine size, charges and heat. No faction filter, so enemy skills may be affected | Ongoing |
| 17 combat stats | Listed below | Battle |
| 22 AI action scores | For example damage, suppression, move, deploy, reload and buff | Battle |

**Combat stats:** action points, skill AP cost, accuracy, damage, armor penetration, armor durability damage, suppression, vision, discipline, concealment, damage sustained, armor durability per element, enter AP cost, leave AP cost, detection, hitpoints per element, armor.

Combat stats and AI scores can target an individual faction, a tactical side or everyone. The most specific match wins.

## Implemented: advanced data editor

The Advanced data tab edits 284 whitelisted fields across 30 template types. All of these use the **Template** timing.

| Area | Examples |
| --- | --- |
| Leaders and ranks | Hiring cost, fixed supply cost, squaddie tax, growth potential, promotion cost |
| Items | Weapon damage, range and accuracy; armor stats; trade value; rarity |
| Skills | AP cost, range, uses, scatter, line-of-fire requirement |
| Campaign | Campaign progress per operation, starting faction trust, OCI upgrade costs and choices, emotional state conditions |
| Missions and enemies | Army points, reinforcements, supply multipliers, activity countdowns |
| AI | 97 global AI weights |

- Records are read from the running game, so records added by other mods can appear.
- One field can be changed across every matching record at once.
- Only whole numbers, decimals, on/off values and the two ends of an integer range are supported. Arrays, lists, text and references to other objects are not.

## Implemented: editor and presets

- Settings are built into the vanilla New Game window, with search, a change summary and a pre-launch check.
- Presets can be saved, loaded, deleted, exported and imported as JSON files.
- The last draft and the last started settings are kept automatically.
- Reset works for one tab or for all tabs.
- The interface has 13 languages. The 11 besides Korean and English have not been reviewed by native speakers.

## Existing saves

### What works today

| Situation | Behavior |
| --- | --- |
| Loading a campaign started **with ACC** | Stored rules are restored. Starting grants are not repeated. |
| Viewing the rules of the running campaign | Read-only list in the Presets & summary tab. One-time grants are not listed. |
| Editing or loading a preset | Affects the next new campaign only. |
| Loading a campaign started **without ACC** | Nothing is changed or added. |

### What could be made editable

None of this is implemented. The grouping is an estimate based on how each feature works in the code.

| Group | Features | What it would take |
| --- | --- | --- |
| **More direct** | Ongoing rules: rewards, costs, prices, supplies, victory points, capacities, authority lost per hire | Replace the stored rule safely and clear the cached copy. New results follow the new rule. |
| **More direct, outside battle** | Combat stats and AI scores | Same as above. The change would apply from the next battle. |
| **Needs care** | Template edits, activity counts, market stock, objective deadlines | Reapply cleanly, and accept that existing operations, stock and objectives may keep their old values. |
| **Needs separate code** | Granting items, changing resources, expanding the hiring pool | These are one-time actions. Each needs its own confirmation, backup and protection against running twice. |
| **Highest risk** | Removing items or leaders, rewriting active operations | Other saved data may still refer to the removed object. |

## Not implemented

| Feature | Notes |
| --- | --- |
| Any editing of a running campaign or existing save | See above |
| Save backup, save export or save import | ACC does not touch save files directly |
| Per-leader attributes (agility, weapon skill and so on) | Stored as an array, which the data editor does not support |
| Choosing exactly which leaders appear as candidates | Only the vanilla pool, the full pool or a fixed team |
| Minimum and maximum squaddies per squad | Only roster totals and the default initial squad size |
| Orbital and air support delays | |
| Visibility modes such as full vision or a revealed map | Only numeric vision and detection rules |
| Hiding backpacks and other cosmetic options | |
| Adding new items, leaders, factions or missions | ACC only adjusts existing content |
| A public API for other mods | Classes are internal to the mod |

## Open questions

These are implemented but specifically unconfirmed in game:

- Whether hitpoint and armor rules affect units that already exist when the rule is applied.
- Whether magazine and skill capacity rules also apply to enemies.
- Whether the `IsBlockingLineOfSight` template field has a visible effect.
- Whether very large item or squaddie grants are practical. The code allows up to 60,902, which is a limit and not a recommendation.
- Whether each hook still matches after a game update. Missing hooks are detected, but changed behavior is not.

One known report is unresolved: an exception during a drone's self-destruct in battle. ACC does not patch that code directly, but an indirect effect has not been ruled out.
