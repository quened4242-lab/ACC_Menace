using CampaignCustomization.Loadouts;
using UnityEngine.UIElements;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Combat stats and AI scores share one scope selection but keep separate searches and pages.
    // 전투 능력치와 AI 점수는 적용 범위를 함께 쓰고 검색어와 페이지는 따로 유지합니다.
    private sealed class CombatRulesPage(EditorForm form, SettingLabels labels, NumericInputs inputs) : EditorPart(form)
    {
        private sealed class ListState
        {
            internal string Filter = "";
            internal int Page;
        }

        private ListState stats = new(), actions = new();
        private int ruleGroup, ruleScope;
        private string[] tacticalFactions;
        private ListState View => Form.Tab == Page.AI ? actions : stats;

        internal override void ResetContent()
        {
            stats = new ListState();
            actions = new ListState();
            ruleGroup = ruleScope = 0;
            tacticalFactions = null;
        }

        internal void ShowMatches(Page page, string query)
        {
            var state = page == Page.AI ? actions : stats;
            state.Filter = query;
            state.Page = 0;
        }

        internal void Build()
        {
            string[] groups = { T("전체 진영", "All factions"), T("전투 진영", "Tactical side"), T("개별 팩션", "Individual faction") };
            var group = Menu(T("적용 범위", "Rule scope"), groups, ruleGroup, true);
            Body.Add(group);
            group.SetOnValueChangedAction((Action<int>)(index => Navigate(() =>
            {
                ruleGroup = index;
                ruleScope = View.Page = 0;
            })));
            string scope = NumericRules.All;
            string scopeLabel = groups[ruleGroup];
            if (ruleGroup >= 1)
            {
                var factions = labels.Factions;
                bool individual = ruleGroup == 2;
                var ids = individual ? factions.Keys.ToArray() : (tacticalFactions ??= GameCatalog.TacticalFactions(factions.Values));
                if (ids.Length == 0)
                {
                    Text(Body, T("활성 팩션이 없습니다.", "No active factions."));
                    return;
                }
                var captions = individual ? ids.Select(id =>
                {
                    string name = GameCatalog.TranslatedName(factions[id].Name, id);
                    return name == id ? id : $"{name}  [{id}]";
                }).ToArray() : ids.Select(GameTerms.TacticalSide).ToArray();
                var choose = Menu(scopeLabel, captions, ruleScope, true);
                Help(choose, individual ? T("전투에 어느 편으로 참가하든 선택한 팩션에 우선 적용합니다.", "Takes priority for the selected faction regardless of its side in battle.") : T("전투에서 이 편에 속한 팩션에 적용합니다. 개별 팩션에서 지정한 항목은 그 설정을 따릅니다.", "Applies to factions fighting on this side unless a faction has its own override for the setting."));
                Body.Add(choose);
                if (individual) WithIcon(Body, factions[ids[ruleScope]].Icon);
                choose.SetOnValueChangedAction((Action<int>)(index => Navigate(() =>
                {
                    ruleScope = index;
                    View.Page = 0;
                })));
                scope = individual ? NumericRules.FactionPrefix + ids[ruleScope] : ids[ruleScope];
                scopeLabel = captions[ruleScope];
            }
            Text(Body, T("개별 팩션 → 전투 진영 → 전체 진영 순으로 첫 번째 설정을 적용합니다.",
                "Priority follows individual faction, tactical side, then all factions."));
            var find = Field(Body, T("규칙 검색", "Find rules"), View.Filter);
            SearchActions(Body, find, query =>
            {
                View.Filter = query;
                View.Page = 0;
            });
            var targets = NumericRules.CombatTargets.Where(target =>
                target.Key.StartsWith("AI", StringComparison.Ordinal) == (Form.Tab == Page.AI) &&
                (labels.CombatName(target).Contains(View.Filter, StringComparison.OrdinalIgnoreCase) ||
                    target.Label.Contains(View.Filter, StringComparison.OrdinalIgnoreCase) ||
                    target.Key.Contains(View.Filter, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            if (targets.Length == 0)
            {
                Text(Body, T("검색 결과 없음", "No matching rules"));
                return;
            }
            View.Page = PageControls(View.Page, targets.Length, index => View.Page = index, scopeLabel + "  ");
            foreach (var target in targets.Skip(View.Page * EditorForm.RulesPerPage).Take(EditorForm.RulesPerPage))
            {
                string key = scope + "." + target.Key;
                inputs.EditNumber(key, labels.CombatName(target));
            }
        }
    }
}
