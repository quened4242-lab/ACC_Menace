using System.Globalization;
using CampaignCustomization.Loadouts;
using UnityEngine.UIElements;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Search and summarize the same captured settings that are saved as a profile.
    // 프리셋으로 저장할 설정을 바탕으로 검색 결과와 변경 요약을 구성합니다.
    private sealed class SummaryPage(LoadoutEditor editor, SettingLabels labels, NativeDifficultyPreset native,
        PresetStore store, Campaign.CampaignHooks hooks) : EditorPart(editor.form)
    {
        private string ruleLookup = "";

        private static readonly (Page Page, string[] Keys)[] SearchGroups =
        {
            (Page.Resources, new[] { "PromotionPoints", "OciComponents", "Intelligence", "InitialSquaddiesSlider", "InitialMaxSquaddiesSlider" }),
            (Page.Authority, new[] { "Authority", "BaseMaxAuthoritySlider", "HireReduction" }),
            (Page.Leaders, new[] { "LeaderCount", "NoExhaustionToggle" }),
            (Page.Supply, new[] { "PlayerBaseSupplies", "PlayerSupplyPointsSlider", "CheaperArmorsToggle" }),
            (Page.Strategy, new[] { "OperationTimeoutBonus" }),
            (Page.Enemy, new[] { "HardcoreEnemiesToggle", "EnemyBasePoints", "EnemySupplyPointsSlider", "EnemySoftStart", "EnemySoftEnd", "EnemyActivityAmountDropdown" }),
            (Page.Combat, new[] { "LargerMagazinesToggle", "SquaddieRescueDropdown" }),
            (Page.Economy, new[] { "BlackMarketResaleSlider", "BlackMarketHeadstartToggle", "RestockBlackMarketAfterMissionsToggle", "CheapBlackMarketRestockToggle" }),
            (Page.Growth, new[] { "GuaranteedLeaderGrowthToggle", "DemotionRefundSlider", "OciRefundSlider", "LootDropChanceBonusSlider", "MinLootPctSlider", "UnlimitedLootableEnemiesToggle" })
        };

        private string SearchValue(StartConfig config, string key)
        {
            if (config == null) return "";
            if (key == "LeaderCount" && config.Leaders.FixedTeam) return labels.LeaderModeName(config.Leaders.Mode);
            if (config.Inputs.TryGetValue(key, out var edit)) return labels.DescribeEdit(edit, key);
            // A rule that replaces a game control decides the value, so show the rule.
            // 게임 조작부를 대체하는 규칙이 있으면 그 규칙의 값을 표시합니다.
            foreach (var rule in NumericRules.Strategy)
                if (rule.Control == key && config.Difficulty.Adjustments.TryGetValue(NumericRules.CampaignPrefix + rule.Key, out var replaced))
                    return labels.RuleName(rule) + " " + labels.DescribeEdit(replaced, rule.Key);
            if (key == "CheaperArmorsToggle" && config.Inputs.TryGetValue("Slot.InfantryArmor", out var armor))
                return labels.SettingName("Slot.InfantryArmor") + " " + labels.DescribeEdit(armor, "Slot.InfantryArmor");
            ResourceOption value = key switch {
                "InitialSquaddiesSlider" => config.Personnel,
                "InitialMaxSquaddiesSlider" => config.CapacityAdjustment,
                _ => config.Resources.GetValueOrDefault(key)
            };
            if (value != null && value.Mode != ValueMode.Keep) return labels.AmountDescription(value);
            string nativeKey = key switch {
                "Authority" => "InitialAuthoritySlider",
                "PromotionPoints" => "InitialPromotionPointsSlider",
                "OciComponents" => "InitialOciPointsSlider",
                "LeaderCount" => "InitialLeadersSlider",
                _ => key
            };
            if (config.NativeSettings.TryGetValue(nativeKey, out int current)) return native.Describe(nativeKey, current, English);
            string baseline = native.CurrentSetting(nativeKey, English);
            if (baseline == null && key is ("PlayerBaseSupplies" or "EnemyBasePoints" or "EnemySoftStart" or "EnemySoftEnd" or "OperationTimeoutBonus"))
                baseline = native.DisplayBaseline(key).ToString(CultureInfo.InvariantCulture);
            return baseline == null ? T("기본", "Keep") : T("기본 ", "Keep ") + baseline;
        }

        private void CampaignSearch(StartConfig snapshot)
        {
            var row = Row(Body);
            var query = Field(row, T("설정 이름 검색", "Find settings"), ruleLookup);
            var results = new VisualElement();
            Body.Add(results);
            void Result(string caption, Page dest, Action open = null) =>
                results.Add(Button(caption + " → " + labels.PageName(dest), () => Navigate(() =>
                {
                    open?.Invoke();
                    Form.Tab = dest;
                })));
            bool Matches(params string[] names) => names.Any(name => name.Contains(ruleLookup, StringComparison.OrdinalIgnoreCase));
            string Current(string key) => snapshot == null ? "" : " · " + SearchValue(snapshot, key);
            void Find()
            {
                ruleLookup = query.value.Trim();
                results.Clear();
                if (ruleLookup.Length == 0) return;
                foreach (var (dest, keys) in SearchGroups)
                    foreach (string key in keys)
                        if (Matches(labels.SettingName(key), key)) Result(labels.SettingName(key) + Current(key), dest);
                foreach (string slot in DifficultyOverrides.Slots)
                {
                    string key = "Slot." + slot;
                    if (Matches(labels.SettingName(key), key)) Result(labels.SettingName(key) + Current(key), Page.Supply);
                }
                foreach (Page dest in Enum.GetValues(typeof(Page)))
                    if (dest != Page.Summary && Matches(labels.PageName(dest)))
                        results.Add(Button("→ " + labels.PageName(dest), () => Navigate(() => Form.Tab = dest)));
                foreach (var rule in NumericRules.CampaignTargets)
                {
                    string title = labels.RuleName(rule);
                    if (!Matches(title, rule.Label, rule.Key)) continue;
                    var current = Draft.Difficulty.Adjustments.GetValueOrDefault(NumericRules.CampaignPrefix + rule.Key);
                    Result(title + " · " + (current == null ? T("기본", "Keep") : labels.DescribeEdit(current, rule.Key)), CampaignPages.Destination(rule));
                }
                if (Matches(T("재입고 단계별 가격", "Restock prices by stage"))) Result(T("재입고 단계별 가격", "Restock prices by stage"), Page.Economy);
                foreach (var rule in NumericRules.CombatTargets)
                {
                    string title = labels.CombatName(rule);
                    if (!Matches(title, rule.Label, rule.Key)) continue;
                    Page dest = rule.Key.StartsWith("AI", StringComparison.Ordinal) ? Page.AI : Page.Rules;
                    Result(title, dest, () => editor.combatRules.ShowMatches(dest, title));
                }
                var grants = new[] { T("시작 장비 지급 활성화", "Enable starting equipment"), T("최소 희귀도", "Min rarity"), T("최대 희귀도", "Max rarity") };
                foreach (string title in grants.Concat(Catalog.Categories.Select(labels.CategoryName)))
                    if (Matches(title)) Result(title, Page.Categories);
                foreach (string title in new[] { T("고용 후보 확대", "Expanded hiring pool"), T("시작 고용비 차감", "Charge starting hiring costs") })
                    if (Matches(title)) Result(title, Page.Leaders);
                string lookup = ruleLookup;
                int items = Catalog.Items.Count(item => Catalog.MatchesSearch(item, lookup));
                if (items > 0) Result(F($"장비·차량 {items}개", $"Equipment & vehicles: {items}"), Page.Items, () => editor.equipment.ShowMatches(lookup));
                string blueprint = T("OCI 모듈 시작 설계도", "Starting OCI module blueprints");
                if (Matches(blueprint)) Result(blueprint, Page.Resources, () => editor.blueprints.ShowMatches(""));
                else if (editor.blueprints.Matches(lookup)) Result(blueprint, Page.Resources, () => editor.blueprints.ShowMatches(lookup));
                foreach (var (type, fields) in TemplateFields.Catalog)
                {
                    int count = fields.Keys.Count(field => Matches(labels.TemplateFieldLabel(field), field));
                    bool named = Matches(labels.TypeLabel(type), type);
                    if (count == 0 && !named) continue;
                    results.Add(Button(T("고급 데이터", "Advanced data") + " · " + labels.TypeLabel(type) +
                        (count == 0 ? "" : " · " + F($"필드 {count}개", $"Fields: {count}")),
                        () => editor.templates.OpenData(type, count == 0 ? "" : lookup)));
                }
                if (results.childCount == 0) Text(results, T("일치하는 설정이 없습니다. 더 짧은 단어로 검색해 보세요. 분대장 이름과 고급 데이터의 항목 이름은 해당 탭에서 검색할 수 있습니다.",
                    "No matches. Try a shorter word. Leaders and advanced data records can be searched by name in their own tabs."));
                SettingsStyle.Readable(results);
            }
            BindListSearch(row, query, Find);
            Find();
        }

        // Runs the checks of the start button in advance, while every setting can still be reached.
        // 시작 버튼을 누를 때 하는 검사를 설정을 고칠 수 있는 단계에서 미리 실행합니다.
        private void StartCheck(Campaign.CampaignRuleValues values)
        {
            try
            {
                editor.CheckStart(values);
                Text(Body, T("시작 전 검사에서 시작을 막는 문제를 찾지 못했습니다.", "The start check found nothing that would block the launch."));
            }
            catch (Exception error)
            {
                var notice = SettingsStyle.Feedback();
                notice.text = T("이 설정으로는 시작할 수 없습니다. 아래 내용을 고치세요.", "The campaign cannot start with these settings. Fix the following.") + "\n" + Form.Describe(error);
                Body.Add(notice);
            }
        }

        // Applies what this game supports. Clearing the name keeps the original file from being overwritten.
        // 현재 게임에서 쓸 수 있는 설정만 적용합니다. 이름을 비워 원본 파일을 덮어쓰지 않게 합니다.
        private void Apply(StartConfig loaded, string source, List<string> skipped)
        {
            native.DropUnavailable(loaded, key => skipped.Add(labels.SettingName(key)));
            if (skipped.Count != 0) loaded.Name = "";
            editor.Select(loaded);
            if (skipped.Count == 0)
                Status.text = T("전체 탭에 적용 · ", "Loaded all tabs · ") + source;
            else
            {
                Jiangyu.Sdk.Log.Warn("Preset " + source + " skipped: " + string.Join(", ", skipped));
                Status.text = F($"부분 적용 · 원본 유지 · 제외 {skipped.Count}개 · ",
                    $"Partial load · Original preserved · {skipped.Count} skipped · ") +
                    string.Join(", ", skipped.Take(3)) + (skipped.Count > 3 ? " …" : "");
            }
            // Unfinished settings stay editable. Saving and launching run the same check again.
            // 미완성 설정도 계속 편집할 수 있습니다. 저장하거나 시작할 때 같은 검사를 다시 합니다.
            try { editor.CaptureSettings(); }
            catch (Exception error)
            {
                Status.text += "\n" + T("미완성 프리셋입니다. 시작하기 전에 고칠 내용 · ", "This preset is unfinished. Fix before starting · ") + Form.Describe(error);
            }
            try { hooks.Require(loaded); }
            catch (InvalidDataException error) { Status.text += "\n" + Form.Describe(error); }
        }

        private void AddRecord(VisualElement row, string record, string title)
        {
            if (store.RecordTime(record) is not DateTime time) return;
            row.Add(Button(title + " · " + time.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture), () =>
            {
                var skipped = new List<string>();
                Apply(store.LoadRecord(record, skipped.Add), title, skipped);
            }));
        }

        private void AddActiveRules()
        {
            try
            {
                var active = editor.activeRules();
                if (active == null) return;
                var panel = new Foldout { text = T("진행 중인 캠페인에 적용된 규칙", "Rules in the running campaign") + " · " + active.Count, value = false };
                Body.Add(panel);
                Text(panel, T("보기 전용입니다. 시작할 때 한 번 지급한 자원, 장비, 분대장은 표시하지 않습니다.",
                    "View only. Resources, equipment and leaders granted once at the start are not listed."));
                if (active.Count == 0) Text(panel, T("이 캠페인에 저장된 규칙이 없습니다.", "This campaign has no stored rules."));
                else AddLines(panel, active.Select(rule => rule.Key.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal)
                    ? labels.Title(rule.Key)
                    : labels.Title(rule.Key) + "  " + labels.DescribeEdit(rule.Value, rule.Key)).ToList());
            }
            catch (Exception error)
            {
                Jiangyu.Sdk.Log.Warn("Running campaign rules unavailable: " + error);
            }
        }

        internal void Build()
        {
            Text(Body, T("기준 난이도", "Base difficulty") + "  " + native.Title +
                (string.IsNullOrEmpty(editor.presetSource) ? "" : T("  ·  기준 프리셋 ", "  ·  Source preset ") + editor.presetSource));
            Text(Body, T("불러오기와 기본값 복원은 모든 탭에 적용합니다. 저장한 프리셋과 진행 중인 캠페인은 바뀌지 않습니다.",
                "Loading or resetting replaces all tabs. Saved presets and existing campaigns are unaffected."));
            var row = Row(Body);
            row.Add(Button(T("모든 탭을 현재 난이도로 초기화", "Reset all tabs to current difficulty"), editor.ConfirmReset));
            var refresh = Button(T("활성 콘텐츠 다시 읽기", "Refresh active content"), () => Navigate(editor.ReloadContent));
            Help(refresh, T("현재 게임과 활성 모드에서 분대장, 장비·차량, 팩션, OCI 설계도와 게임 데이터 목록을 다시 읽습니다.",
                "Reload the leader, equipment, vehicle, faction, OCI blueprint and game data lists from the game and its active mods."));
            row.Add(refresh);
            StartConfig snapshotForSummary = null;
            try
            {
                var values = editor.CaptureSettings();
                snapshotForSummary = values.Loadout;
                StartCheck(values);
            }
            catch (Exception error)
            {
                ShowError(error);
            }
            CampaignSearch(snapshotForSummary);
            Heading(T("프리셋 관리", "Manage presets"));
            var nameField = Field(Body, "프리셋 이름 / Preset name", Draft.Name);
            Text(Body, T("같은 이름으로 저장하면 기존 프리셋의 모든 탭을 덮어씁니다.", "Saving under an existing name overwrites all tabs in that preset."));
            Edits.Add(() => Draft.Name = nameField.value);
            var confirmation = new VisualElement();
            Action pending = null;
            void CancelPrompt()
            {
                pending = null;
                confirmation.Clear();
            }
            void Ask(VisualElement target, string message, string confirm, Action action)
            {
                CancelPrompt();
                pending = action;
                target.Add(confirmation);
                confirmation.Add(new Label(message) { enableRichText = false });
                confirmation.Add(Button(T("취소", "Cancel"), CancelPrompt));
                confirmation.Add(Button(confirm, () =>
                {
                    if (pending != action || confirmation.panel == null) return;
                    CancelPrompt();
                    action();
                }));
                SettingsStyle.Readable(confirmation);
            }
            void Overwrite(VisualElement target, bool exists, string name, Action write)
            {
                if (!exists) write();
                else Ask(target, T("같은 이름의 파일이 있습니다. 덮어쓰면 이전 내용을 복구할 수 없습니다. · ",
                    "A file with this name exists. Its contents cannot be recovered after overwriting. · ") + name, T("덮어쓰기", "Overwrite"), write);
            }
            var manage = Row(Body);
            manage.Add(Button("저장 / Save", () =>
            {
                var snapshot = editor.CaptureSettings().Loadout;
                Overwrite(manage, store.Exists(snapshot.Name), snapshot.Name, () =>
                {
                    store.Save(snapshot.Name, snapshot);
                    editor.presetSource = snapshot.Name;
                    Draw();
                    Status.text = T("저장 완료 · ", "Saved · ") + snapshot.Name;
                });
            }));
            manage.Add(Button("내보내기 / Export", () =>
            {
                var snapshot = editor.CaptureSettings().Loadout;
                Overwrite(manage, store.Exported(snapshot.Name), snapshot.Name, () =>
                {
                    string path = store.Export(snapshot.Name, snapshot);
                    Draw();
                    Status.text = path;
                });
            }));
            var records = Row(Body);
            AddRecord(records, PresetStore.DraftRecord, T("작성 중이던 설정 불러오기", "Load last draft"));
            AddRecord(records, PresetStore.StartedRecord, T("마지막으로 시작한 설정 불러오기", "Load last started settings"));
            var savedNames = store.Names();
            VisualElement savedList = Body;
            if (savedNames.Length > 6)
            {
                savedList = new Foldout { text = T("저장한 프리셋", "Saved presets") + " · " + savedNames.Length, value = false };
                Body.Add(savedList);
            }
            foreach (string saved in savedNames)
            {
                var savedRow = Row(savedList);
                savedRow.Add(Button(T("불러오기 · ", "Load · ") + saved, () =>
                {
                    var skipped = new List<string>();
                    Apply(store.Load(saved, skipped.Add), saved, skipped);
                }));
                savedRow.Add(Button("삭제 / Delete", () =>
                {
                    var remove = store.ConfirmDeletion(saved);
                    Ask(savedRow, T("삭제할 프리셋 · ", "Delete preset · ") + saved, T("삭제 확인", "Confirm deletion"), () =>
                    {
                        Commit();
                        remove();
                        if (editor.presetSource == saved) editor.presetSource = "";
                        Draw();
                        Status.text = T("삭제 완료 · ", "Deleted · ") + saved;
                    });
                }));
            }
            var exported = store.ExportedNames();
            var imports = new Foldout { text = T("파일에서 프리셋 가져오기", "Import presets from files") + " · " + exported.Length, value = false };
            Body.Add(imports);
            Text(imports, T("받은 프리셋 파일을 아래 폴더에 넣고 이 탭을 다시 열면 목록에 나타납니다. 내보낸 프리셋도 같은 폴더에 저장됩니다.",
                "Put a preset file in the folder below and reopen this tab to list it. Exported presets are saved in the same folder."));
            imports.Add(new Label(store.ExportDirectory) { enableRichText = false });
            foreach (string file in exported)
            {
                var fileRow = Row(imports);
                fileRow.Add(Button(T("가져오기 · ", "Import · ") + file, () => Overwrite(fileRow, store.Exists(file), file, () =>
                {
                    store.Import(file);
                    Commit();
                    Draw();
                    Status.text = T("프리셋 목록에 추가 · ", "Added to presets · ") + file;
                })));
            }
            AddActiveRules();
            Heading(T("난이도 기본값 대비 변경", "Changes from difficulty defaults"));
            try
            {
                if (snapshotForSummary != null) AddChangeSummary(snapshotForSummary);
            }
            catch (Exception error)
            {
                ShowError(error);
            }
        }

        private void AddChangeSummary(StartConfig config)
        {
            var lines = new List<string>();
            if (config.Difficulty.Adjustments.Keys.Any(key => key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)))
                lines.Add(labels.TemplateOrder());
            foreach (var (key, value) in config.NativeSettings)
                if (native.Default(key) != value && !NativeDifficultyPreset.Overridden(config, key))
                    lines.Add(labels.SettingName(key) + "  " + native.Describe(key, native.Default(key), English) + " → " +
                        native.Describe(key, value, English));
            foreach (var (key, option) in config.Resources)
                if (option.Mode != ValueMode.Keep) lines.Add(labels.SettingName(key) + "  " + labels.AmountDescription(option));
            if (config.Inputs.ContainsKey("LeaderCount") && !config.Leaders.FixedTeam)
                lines.Add(T("예상 선택 인원 ", "Expected picks ") + config.Leaders.SelectionCount);
            if (config.Personnel.Mode != ValueMode.Keep) lines.Add(labels.SettingName("InitialSquaddiesSlider") + "  " + labels.AmountDescription(config.Personnel));
            if (config.Leaders.Mode != LeaderMode.Vanilla)
                lines.Add(T("분대장", "Leaders") + "  " + labels.LeaderModeName(config.Leaders.Mode) +
                    (config.Leaders.Mode == LeaderMode.Selected ? " · " + string.Join(", ", config.Leaders.Selected.Select(id => labels.RecordName("UnitLeaderTemplate", id))) : ""));
            foreach (var (key, edit) in config.Difficulty.Adjustments)
                lines.Add(key.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal)
                    ? T("OCI 시작 설계도", "Starting OCI blueprint") + " · " + labels.RecordName("ShipUpgradeTemplate", key[NumericRules.BlueprintPrefix.Length..])
                    : $"{labels.AdjustmentName(key)}  {labels.DescribeEdit(edit,key)}");
            foreach (var (setting, edit) in config.Inputs)
                lines.Add(labels.SettingName(setting) + "  " + labels.DescribeEdit(edit, setting));

            if (config.Leaders.ExpandHiringPool) lines.Add(T("고용 후보 확대", "Expanded hiring pool"));
            if (config.Leaders.PayStartingCosts) lines.Add(T("시작 고용비 차감", "Charge starting hiring costs"));
            if (config.CapacityAdjustment is { Mode : not ValueMode.Keep } capacity) lines.Add(labels.SettingName("InitialMaxSquaddiesSlider") + "  " + labels.AmountDescription(capacity));
            var equipment = config.Equipment;
            if (equipment.Enabled)
            {
                if (equipment.MinRarity.HasValue || equipment.MaxRarity.HasValue)
                    lines.Add($"{T("희귀도","Rarity")}  {equipment.MinRarity?.ToString() ?? "–"} … {equipment.MaxRarity?.ToString() ?? "–"}");
                foreach (var (category, quantity) in equipment.Categories)
                    lines.Add($"{labels.CategoryName(category)}  {(equipment.AddCategories.Contains(category) ? T("가산","Add") : T("지정","Set"))} {quantity}");
                lines.Add($"{T("개별 지정 · 가산","Individual set · add")}  {equipment.Items.Count-equipment.AddItems.Count} · {equipment.AddItems.Count}");
                var estimate = Catalog.Estimate(config);
                lines.Add(F($"최대 추가 수량 {estimate.Objects:N0} · 차량 {estimate.Vehicles:N0} · 제외 {equipment.Excluded.Count}",
                    $"Maximum additions {estimate.Objects:N0} · Vehicles {estimate.Vehicles:N0} · Excluded {equipment.Excluded.Count}"));
            }
            else if (equipment.Items.Count + equipment.Categories.Count + equipment.Excluded.Count > 0 ||
                equipment.MinRarity.HasValue || equipment.MaxRarity.HasValue)
                lines.Add(T("시작 장비 지급 꺼짐", "Starting equipment disabled"));
            if (lines.Count == 0)
            {
                Text(Body, T("변경 없음", "No changes"));
                return;
            }
            Text(Body, F($"변경 요약 {lines.Count}행", $"{lines.Count} summary entries"));
            AddLines(Body, lines);
        }

        private static void AddLines(VisualElement parent, List<string> lines)
        {
            var summary = new ScrollView(ScrollViewMode.Vertical)
            {
                name = "CampaignCustomizationSummary",
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Auto,
                nestedInteractionKind = ScrollView.NestedInteractionKind.ForwardScrolling
            };
            summary.style.alignSelf = Align.Stretch;
            summary.style.minWidth = 0;
            summary.style.maxWidth = Length.Percent(100);
            summary.style.height = 260;
            summary.style.flexShrink = 0;
            summary.style.flexGrow = 0;
            summary.style.overflow = Overflow.Hidden;
            summary.style.backgroundColor = new UnityEngine.Color(.08f, .10f, .11f, .95f);
            summary.style.marginTop = 4;
            summary.style.marginBottom = 8;

            // Wrap against the visible width, excluding the vertical scrollbar.
            var viewport = summary.contentViewport;
            viewport.style.overflow = Overflow.Hidden;
            viewport.style.minWidth = 0;
            viewport.style.minHeight = 0;
            var rows = summary.contentContainer;
            rows.style.flexDirection = FlexDirection.Column;
            rows.style.flexWrap = Wrap.NoWrap;
            rows.style.alignItems = Align.Stretch;
            rows.style.minWidth = 0;
            rows.style.flexShrink = 0;
            rows.style.paddingLeft = rows.style.paddingRight = 10;
            rows.style.paddingTop = rows.style.paddingBottom = 8;
            viewport.RegisterCallback<GeometryChangedEvent>((Action<GeometryChangedEvent>)(evt =>
            {
                if (evt.newRect.width > 0 && evt.newRect.width != evt.oldRect.width)
                    rows.style.width = evt.newRect.width;
            }));
            foreach (string line in lines)
            {
                var entry = new Label(line) { enableRichText = false };
                entry.style.color = UnityEngine.Color.white;
                entry.style.whiteSpace = WhiteSpace.Normal;
                entry.style.alignSelf = Align.Stretch;
                entry.style.marginLeft = entry.style.marginRight = 0;
                entry.style.minWidth = 0;
                entry.style.height = StyleKeyword.Auto;
                entry.style.flexShrink = 0;
                entry.style.marginBottom = 3;
                rows.Add(entry);
            }
            parent.Add(summary);
        }
    }
}
