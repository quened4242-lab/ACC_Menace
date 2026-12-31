# ACC technical design

How Advanced Campaign Customization (ACC) 1.0.0 integrates with the vanilla UI, applies settings and stores them. Written for mod developers, from the source code as of 2026-12-31. For the feature list, see [FEATURES.md](FEATURES.md).

This describes what the code does. It is not a test report: parts of it have not been confirmed in game.

## The short version

1. ACC adds its editor **inside the vanilla New Game window** and reuses the game's own controls.
2. Pressing Start validates a **frozen copy** of the settings and ties it to that one launch.
3. One-time values go into that launch's difficulty object. Items and leaders are granted once, after the starting leaders are picked.
4. Lasting rules are stored **inside the save**, as integers in the campaign's conversation variables.
5. On load, ACC reads those rules back. It adjusts results through method hooks and patches shared templates only while that campaign is loaded.

ACC runs on the Jiangyu loader and SDK (1.4.10 or later) and calls the game through its IL2CPP proxy assemblies.

## Source layout

All code is under [`code/src`](../code/src). Most comments are in English and Korean.

| Folder | Responsibility |
| --- | --- |
| [`UI`](../code/src/UI) | The New Game editor, vanilla control handling, launch checks |
| [`Loadouts`](../code/src/Loadouts) | Settings model, presets, rule tables, catalogs, validation, template access |
| [`Campaign`](../code/src/Campaign) | Launch and load lifecycle, hooks, saved rules, template patching, battle rules |
| [`Loadouts/Data`](../code/src/Loadouts/Data) | Embedded JSON: catalogs, editable fields, help text, translations |
| [`Diagnostics`](../code/src/Diagnostics) | Development builds only |

### Main classes

| Class | Role |
| --- | --- |
| [`NativeCampaignSettings`](../code/src/UI/NativeCampaignSettings.cs) | Entry point. A `JiangyuSystem` that registers hooks and owns the editor for one New Game window |
| [`NativeOptionPages`](../code/src/UI/NativeOptionPages.cs) | Moves vanilla controls into ACC's pages and puts them back |
| [`NativeDifficultyPreset`](../code/src/UI/NativeDifficultyPreset.cs) | Reads, writes and tracks vanilla control values against the selected difficulty |
| [`LoadoutEditor`](../code/src/UI/LoadoutEditor.cs), [`EditorForm`](../code/src/UI/EditorForm.cs) | Page navigation, the draft, inputs and error display |
| [`LaunchPreparation`](../code/src/UI/LaunchPreparation.cs) | Resolves and checks the launch copy |
| [`StartConfig`](../code/src/Loadouts/Configuration.cs) | The preset model (schema 8) |
| [`NumericRules`, `NumericEdit`](../code/src/Loadouts/NumericRules.cs) | The rule table, and one Set, Add, Scale or Range edit |
| [`CampaignRuleLaunch`](../code/src/Campaign/CampaignRuleLaunch.cs) | Follows one approved launch until its campaign exists |
| [`CampaignLifecycle`](../code/src/Campaign/CampaignLifecycle.cs) | State machine for launching, creating, loading and active campaigns |
| [`CampaignRules`](../code/src/Campaign/CampaignRules.cs) | Coordinates start, load, restore and teardown |
| [`CampaignNumbers`](../code/src/Campaign/CampaignNumbers.cs) | Saves and reads rules, and hooks campaign calculations |
| [`TemplateSession`](../code/src/Campaign/TemplateSession.cs) | Applies and reverts template edits for one campaign |
| [`BattleRules`](../code/src/Campaign/BattleRules.cs) | Applies combat stat and AI rules during a battle |
| [`StartingLeaders`](../code/src/Campaign/StartingLeaders.cs), [`ItemGrant`](../code/src/Loadouts/ItemGrant.cs) | One-time leader, hiring cost and inventory actions |
| [`CampaignHooks`](../code/src/Campaign/CampaignHooks.cs) | Checks each hook target before registering it and records failures |

## Vanilla UI integration

The game's New Game window uses Unity UI Toolkit. ACC adds elements to its existing visual tree instead of opening an overlay or a separate tool.

### Attaching the editor

`NativeCampaignSettings.OnInit` registers postfixes on `NewGameWindow`:

- `ApplySelectedDifficultyTemplateToElements` runs when a difficulty is applied to the controls.
- `__ctor_b__36_8` is the compiler-generated callback for the customize difficulty toggle. The vanilla refresh only runs when the toggle is switched on, so this second hook is needed to see it switched off.

Both call `Sync`. When customization is on, `Sync` builds the editor and inserts its root right after `m_CustomizeDifficultyToggle`. When it is off, the root is detached.

### Reusing vanilla controls

`NativeOptionPages` **moves the original control instances** into ACC's tabs instead of copying them. The window still holds the same references, so vanilla code for difficulty changes and game creation continues to work with them.

- It records each control's parent, index and display style. `Dispose` restores them in the original order.
- Controls that an ACC input replaces are hidden and shown again when the setting returns to **Keep**.
- A custom difficulty control that ACC does not recognize goes to the Enemy tab instead of disappearing. It is not saved in presets until it is bound in `NativeDifficultyPreset`.
- New inputs are built from the game's `LabeledDropdown`, its button style classes and its tooltip system, so they follow the vanilla look.

### Details that mattered

| Problem | Approach |
| --- | --- |
| A slider detached from the panel may not send its change event | Refresh its label directly (`RefreshSliderLabels`) |
| Converting the same C# delegate twice creates two IL2CPP wrappers, so unregistering fails | Keep the converted delegate and reuse it (`SettingsStyle.AttachHelp`) |
| A new window can be built before the old one closes | Compare native pointers and clean up only the window that actually closed |
| Redrawing a page loses its inputs | Inputs register a commit action that writes to the draft before the page changes |

## When settings are applied

```mermaid
sequenceDiagram
    participant P as Player
    participant W as NewGameWindow
    participant A as ACC
    participant S as StrategyState
    P->>W: Press Start
    W->>A: PickSaveGameNameWhenRequired (prefix)
    A->>A: Freeze a copy and validate it
    Note over A: On error, the start is cancelled and the reason shown
    W->>A: ExecNewGame (postfix)
    Note over A: Launch is now in progress
    W->>A: CreateGlobalDifficultyObject (postfix)
    A->>W: Write one-time values to this difficulty object
    S->>A: CreateNewGame (prefix)
    A->>A: Apply template edits
    S->>A: OwnedItems.Init (postfix)
    A->>S: Store rules in the save
    P->>S: Pick starting leaders
    S->>A: CompletePickingInitialLeaders (postfix)
    A->>S: Charge hiring costs, grant items, expand pool
```

For ironman campaigns, the approval happens when the save name is confirmed, through another compiler-generated callback.

`CampaignRuleLaunch` matches the native pointers of the window, difficulty object, strategy state and inventory between these steps. If something does not match, ACC skips the remaining work and shows a warning instead of applying settings to the wrong campaign.

### Loading a save

Operations are read **before** the conversation variables that hold ACC's rules, so rules are not yet available while the save is being read.

1. A prefix on `StrategyState.ProcessSaveState` clears the old campaign and marks a load as started.
2. Hooks on the save reader's `MoveNext` detect when reading begins and ends. Rule lookups return nothing in between.
3. `RestoreCampaign` waits until the loaded state is active. It then restores templates, objective deadlines, battle rules and market prices.

Only rules are restored. One-time grants belong to the launch path and never run on load.

### Returning to the title screen

The title screen can open over a running campaign. `TemplateSession` temporarily puts the original template values back so the New Game editor shows correct defaults, then reapplies the campaign's values when the menu closes.

## How data is changed

ACC uses four methods, chosen by how long the value has to last.

| Method | Used for | Lifetime |
| --- | --- | --- |
| **Difficulty object** ([`DifficultySettings`](../code/src/Campaign/DifficultySettings.cs)) | Starting resources, supply percentages, refunds, enemy points | One launch. The game keeps it with the campaign |
| **State actions** (`StartingLeaders`, `ItemGrant`) | Hiring costs, items, vehicles, hiring pool | Once |
| **Result hooks** (`CampaignNumbers`, `BattleRules`) | Rewards, prices, capacities, combat stats, AI scores | While the campaign is loaded |
| **Template patches** (`TemplateSession`) | Advanced data fields | While the campaign is loaded |

### Difficulty object

Arrays such as `InitialStrategyVars` and `ItemsDeployCostMult` are copied before they are changed, so the shared difficulty template is not modified.

### Result hooks

Most campaign rules are postfixes that adjust what a game method returns. The game's formula still runs, so Add and Scale respect its other modifiers.

Some rules need more than a return value:

- **Enemy activity count** temporarily changes the range during `Operation.GenerateMissions`, so the game makes its own random roll. The original range is restored afterwards, with a recovery step on the next frame in case the call fails.
- **Objective deadlines** clone the objective's config and change the clone, leaving the shared config alone.
- **Combat stats** hook the `EntityProperties` getters, or `Skill` for AP cost. Those objects do not name their owner, so ACC records which unit each one belongs to.
- **AI scores** adjust the final `m_Score` after `Behavior.Evaluate`.

### Template patches

Templates are shared by the whole game, so an edit must not leak into another campaign.

- All edits are resolved and checked before the first write.
- Each edit remembers the value before and after. It is reverted only if the field still holds ACC's value, so a later change by another mod is kept.
- Records are found by type and ID. Pointers and indexes are not stored.
- Only fields listed in [`gameplay-fields.json`](../code/src/Loadouts/Data/gameplay-fields.json) can be edited.

### Order of precedence

1. Template patches apply first, so the game calculates with the edited values.
2. Result hooks then adjust the calculated result.
3. Combat and AI rules use the first match: individual faction, then tactical side, then all factions.
4. A restock rule for one stage overrides the general restock rule.

## How data is stored

### In the save

ACC does not add a file or change the save format. It uses the game's conversation variables, which are named integers that are already saved with the campaign.

| Key | Content |
| --- | --- |
| `mod.campaign_customization.v2.numeric.length` | Byte length of the rule record |
| `mod.campaign_customization.v2.numeric.<offset>` | The record, 4 bytes per integer |
| `mod.campaign_customization.v1.authorityReduction` | Authority lost per hire |
| `mod.campaign_customization.v1.launchStatus` | 1 started, 2 completed, 3 failed, 4 partial |
| `mod.campaign_customization.v1.startingHiringCost`, `startingEquipment`, `startingHiringPool` | Marker for each one-time action |

The rule record is compact UTF-8 JSON, packed as little-endian integers. It maps a rule key to an edit:

```json
{
  "Campaign.PromotionCost": { "Mode": "Percent", "Value": 50 },
  "All.Accuracy": { "Mode": "Add", "Value": 10 },
  "Template|StrategyConfig|<record id>|PlanetOperationCooldown": { "Mode": "Set", "Value": 1 }
}
```

- The **length is written last**, so an interrupted write is never treated as a valid record.
- `Store` refuses to run if a record already exists. This protects running campaigns, and is also why rules cannot be edited later.
- On load, each rule is checked separately. A rule whose record or hook no longer exists is skipped with a warning, and the stored data is left unchanged.
- One-time actions write a "started" marker **before** changing anything. A partly completed action is reported and never retried, which avoids duplicate items.
- The record costs one variable per 4 bytes. Large bulk edits therefore add many variables to the save.

Older saves may also hold `v1.missionSupplies` and `v1.combat.*`. ACC still reads these but no longer writes them.

### Presets

[`PresetStore`](../code/src/Loadouts/Presets.cs) keeps JSON files under the user's local application data folder, in `MENACE/AdvancedCampaignCustomization/campaign-profiles`.

- `presets/` holds named presets and `exports/` holds files to share.
- `last-draft.json` and `last-started.json` are saved automatically.
- Files are written to a temporary file first and then moved into place.
- Import rejects unknown keys, duplicate keys and other schema versions, so nothing is silently dropped.
- Content missing from the current game is skipped with a notice, and the original file is kept.

Presets keep what the player typed, such as "Add 10". The launch copy holds the resolved number. This lets one preset work with different base difficulties.

## Handling game updates

`CampaignHooks` looks up each target by type, name and parameter count before registering it. It also checks types where a silent mismatch would be harmful.

- If an **essential** hook is missing, ACC disables its settings and shows a notice.
- If a **feature** hook is missing, only that feature is unavailable. The editor lists it, and starting with that setting is blocked.

The most fragile targets are compiler-generated names, which can change with any game build:

- `NewGameWindow.__ctor_b__36_8`
- `NewGameWindow._ShowPickIronManSaveGameDialog_b__46_0`
- `StrategyState+_ProcessSaveState_d__113.MoveNext`

A method that keeps its signature but changes its meaning will not be detected.

## Extending ACC

There is no public API, so these are changes inside the project.

| Goal | Where to start |
| --- | --- |
| Expose another template field | Add it to `gameplay-fields.json`, if it is a supported type |
| Expose another template type | Also add it to `TemplateAccess.For` |
| Adjust another campaign method result | Add an ID to `RuleId` and a row to `NumericRules.Strategy`. Rows with a type and method that return a whole number or decimal are hooked automatically. They also appear in the editor automatically, except in the Supply and Combat groups, which list their rules by hand |
| Add another combat stat | Add a row to `CombatModifiers.All` with a getter that takes no arguments |
| Add another vanilla control | Bind it in `NativeDifficultyPreset`, place it in `NativeOptionPages`, and add it to the search and reset lists |
| Add a language | Add `locale-<code>.json` and an entry in `ModLanguage.Supported` |

Rule IDs and enum names are part of the save and preset formats, so existing ones must not be renamed. New editor text also needs entries in the translation files. Missing entries fall back to English.

Array fields, such as per-leader attributes, need new work in three places: the key format, `TemplateAccess` and `TemplateSession`.

## Editing existing saves: a possible approach

**Not implemented.** This is a proposal based on the current design. An in-game editor could change the loaded campaign and let the game save it, with no separate export and import step.

### Changing stored rules

1. Allow it only outside battle and when no launch or load is running.
2. Have the player make a backup save first.
3. Write the new record under a **second set of keys**, then switch one pointer variable to it. Overwriting the current record in place could leave it half-written.
4. Clear the cache with `CampaignNumbers.Clear`.
5. Revert and reapply templates with `TemplateSession.Clear` and `Use`.
6. Let combat rules take effect at the next battle.

Objective deadlines need extra work. The restore code only updates objectives that still use the original config, so it would not change a deadline that ACC has already replaced.

A campaign started without ACC has no rule record, so the first write could use the same path as a new campaign.

### Changing campaign state

Granting items is the closest to existing code. `ItemGrant.Plan` already works on the live inventory, checks the amounts and then calls `OwnedItems.AddItem`. The one-time markers would need a separate scheme so that repeated grants are intentional.

Resources can be set through `StrategyState.SetVar`, which ACC already uses to charge hiring costs. Setting other resources this way in the middle of a campaign is untested.

Removing items or leaders and rewriting active operations are much riskier, because other saved objects may still refer to them.

## Known limits

- No per-feature in-game test record exists. [FEATURES.md](FEATURES.md#open-questions) lists specific open questions.
- Template edits do not reach values that the game has already copied into operations, items or units.
- Two mods that edit the same template field, or hook the same method, can still affect each other's results.
- Removing ACC stops its hooks and template edits. One-time changes should remain because the game owns them, but removing ACC in the middle of a campaign has not been tested.
- `jiangyu.json` declares a conflict with `AbundantStartingAssets`.
