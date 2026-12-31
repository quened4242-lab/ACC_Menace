using System.Globalization;
using CampaignCustomization.Loadouts;
using UnityEngine.UIElements;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Discover records on demand and list them only for the current editor.
    // 필요한 시점에 항목을 조회하고 목록은 현재 편집기에서만 유지합니다.
    private sealed class TemplatePage(EditorForm form, SettingLabels labels, NumericInputs inputs) : EditorPart(form)
    {
        private static readonly string[] IconProperties = { "Slot", "Icon", "PreviewMapIcon", "SystemMapHUDIcon" };
        private readonly Dictionary<string, string[]> idsByType = new();
        private string templateType = "OperationDurationTemplate", templateId, templateFilter = "";
        private string typeFilter = "", fieldFilter = "";
        private int templatePage;
        private string bulkField;
        private bool bulkOpen;
        private (string[] Ids, string[] Captions)? templateChoices;

        internal override void ResetContent()
        {
            idsByType.Clear();
            templateChoices = null;
            templateId = null;
        }

        internal void RelatedData()
        {
            string[] types = Form.Tab switch {
                Page.Strategy => new[] { "OperationTemplate", "OperationDurationTemplate", "CampaignProgressConfig", "MissionTypeDifficultyTemplate", "StrategicAssetTemplate" },
                Page.Enemy => new[] { "ArmyTemplate", "MissionEnemyDifficultyTemplate", "GenericMissionTemplate", "EnemyActivityTemplate", "EnemyAssetTemplate" },
                Page.Supply => new[] { "GenericMissionTemplate", "MissionEnemyDifficultyTemplate", "WeaponTemplate", "ArmorTemplate", "VehicleItemTemplate" },
                Page.Combat => new[] { "SkillTemplate", "SquaddiesConfig", "EntityTemplate" },
                Page.AI => new[] { "AIWeightsTemplate", "FactionTemplate", "StoryFactionTemplate" },
                Page.Growth => new[] { "UnitRankTemplate", "UnitLeaderTemplate", "StrategyConfig", "RewardTableTemplate", "OperationDurationTemplate" },
                Page.Rules => new[] { "FactionTemplate", "StoryFactionTemplate", "EntityTemplate", "SkillTemplate", "BiomeTemplate" },
                Page.Economy => new[] { "BlackMarketConfig", "RewardTableTemplate", "CommodityTemplate" },
                Page.Items or Page.Categories => new[] { "WeaponTemplate", "ArmorTemplate", "AccessoryTemplate", "VehicleItemTemplate", "ModularVehicleWeaponTemplate" },
                Page.Resources => new[] { "ShipUpgradeTemplate", "SquaddiesConfig", "StrategyConfig" },
                Page.Leaders => new[] { "UnitLeaderTemplate", "UnitRankTemplate", "EmotionalStatesConfig" },
                Page.Authority => new[] { "StrategyConfig" },
                _ => Array.Empty<string>()
            };
            if (types.Length == 0) return;
            var links = new Foldout { text = T("관련 게임 데이터", "Related game data"), value = false };
            Body.Add(links);
            foreach (string type in types)
                links.Add(Button(labels.TypeLabel(type), () => OpenData(type, "")));
        }

        internal void OpenData(string type, string field) => Navigate(() =>
        {
            typeFilter = templateFilter = "";
            templateType = type;
            fieldFilter = field;
            templateId = null;
            templateChoices = null;
            templatePage = 0;
            Form.Tab = Page.Templates;
        });

        // Keep IDs and labels in the same order until the type, query or active content changes.
        // 유형, 검색어 또는 활성 콘텐츠가 바뀔 때까지 ID와 표시명의 순서를 일치시켜 보관합니다.
        private (string[] Ids, string[] Captions) FindRecords(ITemplateAccess api)
        {
            if (!idsByType.TryGetValue(templateType, out var allIds))
                idsByType[templateType] = allIds = api.Ids();

            var ids = new List<string>();
            var captions = new List<string>();
            foreach (string id in allIds)
            {
                string caption = labels.RecordName(templateType, id, true);
                if (!caption.Contains(templateFilter, StringComparison.OrdinalIgnoreCase)) continue;
                ids.Add(id);
                captions.Add(caption);
            }

            // A directly resolvable ID may be absent from the enumerated list.
            // 직접 조회할 수 있는 ID라도 열거된 목록에 없을 수 있습니다.
            if (ids.Count == 0 && templateFilter.Length != 0 && api.Resolve(templateFilter) != null)
            {
                ids.Add(templateFilter);
                captions.Add(labels.RecordName(templateType, templateFilter, true));
            }
            return (ids.ToArray(), captions.ToArray());
        }

        internal void Build()
        {
            Text(Body, T("유형과 항목을 선택하면 이 캠페인에서 바꿀 수 있는 게임 변수와 원래 값이 표시됩니다.",
                "Choose a type and a record to edit its game variables for this campaign."));
            var typeSearch = Field(Body, T("유형 이름 또는 클래스 검색", "Find a type or class"), typeFilter);
            SearchActions(Body, typeSearch, query => typeFilter = query);
            var types = TemplateFields.Catalog.Keys.Where(k => k.Contains(typeFilter, StringComparison.OrdinalIgnoreCase) ||
                labels.TypeLabel(k).Contains(typeFilter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(labels.TypeLabel)
                .ToArray();
            if (types.Length == 0)
            {
                Text(Body, T("일치하는 자료 유형이 없습니다.", "No matching types."));
                return;
            }
            void SelectType(string selected)
            {
                templateType = selected;
                templateId = null;
                templateChoices = null;
                templateFilter = fieldFilter = "";
                templatePage = 0;
            }
            if (!types.Contains(templateType)) SelectType(types[0]);
            var type = Menu(T("자료 유형", "Record type"), types.Select(labels.TypeLabel).ToArray(), Array.IndexOf(types, templateType), true);
            Body.Add(type);
            type.SetOnValueChangedAction((Action<int>)(index => Navigate(() => SelectType(types[index]))));
            var filter = Field(Body, T("항목 이름·ID 검색", "Find a record by name or ID"), templateFilter);
            SearchActions(Body, filter, query =>
            {
                templateFilter = query;
                templateChoices = null;
                templatePage = 0;
            });
            var api = TemplateAccess.For(templateType);
            templateChoices ??= FindRecords(api);
            var (templateIds, captions) = templateChoices.Value;
            if (templateIds.Length == 0)
            {
                templateChoices = null;
                Text(Body, T("선택한 유형에 일치하는 항목 ID가 없습니다.", "No matching record IDs for this type."));
                return;
            }
            int selectedIndex = Array.IndexOf(templateIds, templateId);
            if (selectedIndex < 0)
            {
                selectedIndex = 0;
                templateId = templateIds[0];
            }
            var ids = Menu(T("항목", "Record"), captions, selectedIndex, true);
            Body.Add(ids);
            ids.SetOnValueChangedAction((Action<int>)(index => Navigate(() =>
            {
                templateId = templateIds[index];
                templatePage = 0;
            })));
            var target = api.Resolve(templateId);
            if (target != null)
                foreach (string property in IconProperties)
                    if (labels.DisplayValue(target, property) is UnityEngine.Sprite icon && icon != null)
                    {
                        WithIcon(Body, icon);
                        break;
                    }
            if (target == null)
            {
                Text(Body, T("설치본에서 이 항목을 불러올 수 없습니다. 다른 ID를 선택하세요.", "This record is unavailable in the installed game. Choose another ID."));
                return;
            }
            var fieldSearch = Field(Body, T("필드 검색", "Find fields"), fieldFilter);
            SearchActions(Body, fieldSearch, query =>
            {
                fieldFilter = query;
                templatePage = 0;
            });
            var fields = TemplateFields.Catalog[templateType].Where(pair => (pair.Key.Contains(fieldFilter, StringComparison.OrdinalIgnoreCase) || labels.TemplateFieldLabel(pair.Key).Contains(fieldFilter, StringComparison.OrdinalIgnoreCase)) &&
                TemplateAccess.Property(target, pair.Key, pair.Value) != null)
                .ToArray();
            if (fields.Length == 0)
            {
                Text(Body, T("검색 결과 없음", "No matching fields"));
                return;
            }
            templatePage = PageControls(templatePage, fields.Length, index => templatePage = index);
            foreach (var (field, kind) in fields.Skip(templatePage * EditorForm.RulesPerPage).Take(EditorForm.RulesPerPage))
            {
                var value = TemplateAccess.ReadValue(target, field, kind);
                if (value != null) inputs.EditNumber(TemplateFields.Key(templateType, templateId, field),
                    labels.TemplateFieldLabel(field), kind == "System.Boolean", defaultText: value is bool flag ? (flag ? T("켜짐", "On") : T("꺼짐", "Off")) : Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            if (templateIds.Length > 1) BulkEdit(api, templateIds);
        }

        private void BulkEdit(ITemplateAccess api, string[] targets)
        {
            string type = templateType;
            var names = TemplateFields.Catalog[type].Keys.ToArray();
            int chosen = Math.Max(0, Array.IndexOf(names, bulkField));
            string field = names[chosen], kind = TemplateFields.Catalog[type][field];
            bool boolean = kind == "System.Boolean";
            var panel = new Foldout { text = T("여러 항목을 한 번에 바꾸기", "Edit several records at once"), value = bulkOpen };
            Body.Add(panel);
            Text(panel, F($"검색된 항목 {targets.Length}개에서 아래 필드를 함께 바꿉니다. 대상을 줄이려면 위에서 항목을 검색하세요. 같은 필드에 이미 입력한 설정은 새 값으로 바뀝니다.",
                $"Changes the field below on all {targets.Length} matching records. Search records above to narrow the targets. Existing settings for the field are replaced."));
            var selector = Menu(T("필드", "Field"), names.Select(labels.TemplateFieldLabel).ToArray(), chosen, true);
            panel.Add(selector);
            selector.SetOnValueChangedAction((Action<int>)(index => Navigate(() =>
            {
                bulkField = names[index];
                bulkOpen = true;
            })));
            var mode = Menu(T("방식", "Method"), boolean ? new[] { T("켜짐", "On"), T("꺼짐", "Off") }
                : new[] { T("지정", "Set"), T("가산", "Add"), T("배율 (%)", "Scale (%)") }, 0, true);
            panel.Add(mode);
            var input = boolean ? null : Field(panel, T("수치", "Value"), "");

            NumericEdit Create()
            {
                int index = mode.GetValueIdx();
                return boolean ? new NumericEdit { Mode = NumericMode.Set, Value = index == 0 ? 1 : 0 }
                    : new NumericEdit { Mode = (NumericMode)index, Value = Real(input.value, labels.TemplateFieldLabel(field)) };
            }
            void Finish(Dictionary<string, NumericEdit> edits, string message)
            {
                Draft.Difficulty.Adjustments = edits;
                bulkField = field;
                bulkOpen = true;
                Draw();
                Status.text = message;
            }
            var actions = Row(panel);
            // Check each record together with its other settings. A record that cannot take the value keeps what it had.
            // 항목마다 기존 설정과 함께 검사합니다. 값을 적용할 수 없는 항목은 이전 설정을 유지합니다.
            actions.Add(Button(F($"검색된 {targets.Length}개에 적용", $"Apply to {targets.Length} records"), () =>
            {
                Commit();
                // A mistyped value applies to no record, so report it before the loop.
                // 잘못 입력한 값은 모든 항목에 적용할 수 없으므로 반복하기 전에 알립니다.
                TemplateFields.Validate(TemplateFields.Key(type, targets[0], field), Create());
                var edits = new Dictionary<string, NumericEdit>(Draft.Difficulty.Adjustments);
                var seen = new HashSet<IntPtr>();
                var excluded = new List<string>();
                string reason = null;
                int changed = 0;
                foreach (string id in targets)
                {
                    object target = api.Resolve(id);
                    if (target is not UnityEngine.ScriptableObject asset || asset == null || !seen.Add(asset.Pointer) ||
                        (target is Il2CppMenace.Tools.DataTemplate record && (record.m_IsGarbage || record.GetID() != id)) ||
                        TemplateAccess.Property(target, field, kind) == null) continue;
                    string key = TemplateFields.Key(type, id, field);
                    var edit = Create();
                    try
                    {
                        // Records that already have the value need no stored rule.
                        // 이미 같은 값인 항목에는 규칙을 저장하지 않습니다.
                        bool changes = TemplateFields.CheckInput(key, edit, TemplateAccess.ReadValue(target, field, kind));
                        string prefix = TemplateFields.Key(type, id, "");
                        var fields = new Dictionary<string, NumericEdit>(edits.Where(entry => entry.Key.StartsWith(prefix, StringComparison.Ordinal)));
                        if (changes) fields[key] = edit;
                        else fields.Remove(key);
                        Campaign.TemplateSession.Preflight(fields);
                        if (changes)
                        {
                            edits[key] = edit;
                            changed++;
                        }
                        else edits.Remove(key);
                    }
                    catch (InvalidDataException error)
                    {
                        excluded.Add(labels.RecordName(type, id));
                        reason ??= Form.Describe(error);
                    }
                }
                string message = F($"값이 바뀌는 항목 {changed}개에 적용했습니다.", $"Applied to {changed} records whose value changes.");
                if (excluded.Count != 0)
                    message += "\n" + F($"적용할 수 없는 항목 {excluded.Count}개는 제외하고 이전 설정을 유지했습니다. · ",
                        $"Skipped {excluded.Count} records that cannot take this value. They keep their previous settings. · ") +
                        string.Join(", ", excluded.Take(3)) + (excluded.Count > 3 ? " …" : "") + "\n" + reason;
                Finish(edits, message);
            }));
            actions.Add(Button(T("검색된 항목의 이 필드 설정 지우기", "Clear this field on matching records"), () =>
            {
                Commit();
                var edits = new Dictionary<string, NumericEdit>(Draft.Difficulty.Adjustments);
                int removed = targets.Count(id => edits.Remove(TemplateFields.Key(type, id, field)));
                Finish(edits, F($"설정 {removed}개를 지웠습니다.", $"Cleared {removed} settings."));
            }));
        }
    }
}
