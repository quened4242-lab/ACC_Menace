using CampaignCustomization.Loadouts;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Keep selections independent of the current blueprint search.
    // 설계도의 검색 결과와 별개로 선택 상태를 유지합니다.
    private sealed class BlueprintSection(EditorForm form, SettingLabels labels) : EditorPart(form)
    {
        private Il2CppMenace.Strategy.ShipUpgradeTemplate[] blueprints;
        private string blueprintSearch = "";
        private bool showBlueprints;
        private int blueprintSort;

        internal override void ResetContent() => blueprints = null;

        internal bool Matches(string query)
        {
            blueprints ??= GameCatalog.FactionBlueprints();
            return blueprints.Any(upgrade => upgrade.GetID().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                GameCatalog.TranslatedName(upgrade.Name, upgrade.GetID()).Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        internal void ShowMatches(string query)
        {
            blueprintSearch = query;
            showBlueprints = true;
        }

        internal void Build()
        {
            string heading = T("OCI 모듈 시작 설계도", "Starting OCI module blueprints");
            int selectedCount = Draft.Difficulty.Adjustments.Keys.Count(k => k.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal));
            var disclosure = Button((showBlueprints ? "▾ " : "▸ ") + heading + (showBlueprints ? "" : " · " + selectedCount), () => Navigate(() => showBlueprints = !showBlueprints));
            Body.Add(disclosure);
            if (!showBlueprints) return;
            var section = new VisualElement();
            Body.Add(section);
            var blueprintCount = new Label();
            section.Add(blueprintCount);
            void Count() => blueprintCount.text = T("전체 선택 수 ", "Total selected ") + selectedCount;
            Count();
            Text(section, T("설계도만 해금합니다. 설치에는 OCI 부품과 슬롯이 필요합니다.",
                "Unlocks blueprints only. Installation still requires OCI components and a slot."));
            var search = Field(section, T("설계도 이름·ID·팩션 검색", "Find blueprint by name, ID or faction"), blueprintSearch);
            SearchActions(section, search, query =>
            {
                blueprintSearch = query;
                showBlueprints = true;
            });
            var sorting = SortMenu(blueprintSort, T("팩션 오름차순", "Faction A–Z"), T("팩션 내림차순", "Faction Z–A"), T("선택한 설계도 먼저", "Selected first"));
            section.Add(sorting);
            sorting.SetOnValueChangedAction((Action<int>)(index => Navigate(() =>
            {
                blueprintSearch = search.value.Trim();
                blueprintSort = index;
            })));
            blueprints ??= GameCatalog.FactionBlueprints();
            var factionNames = new Dictionary<Il2CppMenace.Strategy.StoryFactionType, string>();
            foreach (var record in labels.Factions.Values)
            {
                var story = record.TryCast<Il2CppMenace.Strategy.StoryFactionTemplate>();
                if (story != null) factionNames[story.FactionType] = GameCatalog.TranslatedName(story.Name, story.FactionType.ToString());
            }
            var available = new HashSet<string>(StringComparer.Ordinal);
            var matching = new List<string>();
            var bulk = Row(section);
            void SelectMatches(bool select)
            {
                Commit();
                foreach (string id in matching)
                {
                    string key = NumericRules.BlueprintPrefix + id;
                    if (select && available.Contains(id)) Draft.Difficulty.Adjustments[key] = new NumericEdit { Mode = NumericMode.Set, Value = 1 };
                    if (!select) Draft.Difficulty.Adjustments.Remove(key);
                }
                Draw();
            }
            bulk.Add(Button(T("검색 결과 전체 선택", "Select all matches"), () => SelectMatches(true)));
            bulk.Add(Button(T("검색 결과 전체 해제", "Clear all matches"), () => SelectMatches(false)));
            void Option(string id, string caption, string help, UnityEngine.Sprite icon = null)
            {
                matching.Add(id);
                string key = NumericRules.BlueprintPrefix + id;
                Toggle(WithIcon(section, icon), caption, Draft.Difficulty.Adjustments.ContainsKey(key), selected =>
                {
                    if (selected)
                    {
                        if (Draft.Difficulty.Adjustments.TryAdd(key, new NumericEdit { Mode = NumericMode.Set, Value = 1 }))
                            selectedCount++;
                    }
                    else if (Draft.Difficulty.Adjustments.Remove(key))
                        selectedCount--;
                    Count();
                },
                    help);
            }
            var matches = new List<(string Id, string Name, string Faction, int Cost, UnityEngine.Sprite Icon)>();
            foreach (var upgrade in blueprints)
            {
                string id = upgrade.GetID();
                if (!available.Add(id)) continue;
                string module = GameCatalog.TranslatedName(upgrade.Name, id);
                string faction = factionNames.GetValueOrDefault(upgrade.UnlockedByFaction) ?? upgrade.UnlockedByFaction.ToString();
                string caption = $"{module} · {faction}";
                if (!caption.Contains(blueprintSearch, StringComparison.OrdinalIgnoreCase) &&
                    !id.Contains(blueprintSearch, StringComparison.OrdinalIgnoreCase) &&
                    !upgrade.UnlockedByFaction.ToString().Contains(blueprintSearch, StringComparison.OrdinalIgnoreCase)) continue;
                int cost = TemplateFields.PreviewInteger(Draft, "ShipUpgradeTemplate", id, "OciPointsCosts", upgrade.OciPointsCosts);
                matches.Add((id, module, faction, cost, upgrade.Icon));
            }
            foreach (var entry in Sorted(matches, blueprintSort, x => x.Name, x => x.Faction,
                x => Draft.Difficulty.Adjustments.ContainsKey(NumericRules.BlueprintPrefix + x.Id)))
            {
                var (id, module, faction, cost, icon) = entry;
                string help = F($"{faction}의 우호도 보상은 소모되지 않아 이 설계도가 나중에 다시 제시될 수 있습니다.",
                    $"This leaves the trust reward from {faction} available, so the blueprint may be offered again.");
                Option(id, $"{module} · {faction} · " + F($"설치 기본 비용 {cost} OCI", $"Base installation cost {cost} OCI"), help, icon);
            }
            foreach (string key in Draft.Difficulty.Adjustments.Keys.Where(k => k.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal)))
            {
                string id = key[NumericRules.BlueprintPrefix.Length..];
                if (!available.Contains(id) && id.Contains(blueprintSearch, StringComparison.OrdinalIgnoreCase)) Option(id, T("사용할 수 없는 설계도", "Unavailable blueprint") + " · " + id,
                    T("현재 활성 콘텐츠에서 이 설계도를 찾을 수 없습니다. 선택을 해제하면 시작 설정에서 제외합니다.",
                        "This blueprint is unavailable in the active content. Clear the selection to remove it from the starting settings."));
            }
            if (matching.Count == 0) Text(section, T("일치하는 팩션 설계도가 없습니다.", "No matching faction blueprints."));
        }
    }

    // Keep selections independent of the current leader search.
    // 분대장의 검색 결과와 별개로 선택 상태를 유지합니다.
    private sealed class LeaderPage(EditorForm form, SettingLabels labels, CampaignRuleEditor rules) : EditorPart(form)
    {
        private string leaderSearch = "";
        private int leaderSort;

        internal override void ResetContent() => leaderSearch = "";

        internal void Build()
        {
            var row = Row(Body);
            foreach (LeaderMode mode in Enum.GetValues(typeof(LeaderMode)))
            {
                var choice = Button(labels.LeaderModeName(mode), () => Navigate(() =>
                {
                    Draft.Leaders.Mode = mode;
                    rules.SetMode(mode);
                }));
                Help(choice, mode switch {
                    LeaderMode.Selected => T("목록에서 체크한 분대장으로 시작합니다. 검색 결과 밖의 선택도 포함됩니다.", "Start with every checked leader, including selections outside the current search."),
                    LeaderMode.All => T("현재 시작 명단에 등록된 분대장 전원을 고용한 상태로 시작합니다.", "Start with every eligible starting leader hired."),
                    LeaderMode.ExpandedCandidates => T("선택할 수 있는 후보를 늘립니다. 실제 시작 인원은 아래에서 정합니다.", "Adds candidates to the initial picker. Choose how many to recruit below."),
                    _ => T("게임이 제공하는 기본 후보 중에서 시작 분대장을 고릅니다.", "Pick your starting leaders from the game's usual candidates.")
                });
                SettingsStyle.Selected(choice, Draft.Leaders.Mode == mode);
                row.Add(choice);
            }
            Body.Add(rules.LeaderRows);
            Text(Body, Draft.Leaders.FixedTeam ? T("고정 팀에서는 구성원 수로 시작 인원이 정해집니다.", "The fixed roster determines the starting count.") : T("고용비 차감은 지정 또는 전원 모드에서만 선택할 수 있습니다.", "Hiring charges are available for Selected team and Everyone."));
            if (Draft.Leaders.FixedTeam)
                Toggle(Body, T("시작 고용비 차감", "Pay starting hiring costs"), Draft.Leaders.ChargeHiringCosts,
                    v => Draft.Leaders.ChargeHiringCosts = v,
                    T("고정 팀의 고용비를 시작 지휘력에서 한 번 차감합니다. 고용당 최대 지휘력 감소는 별도입니다.",
                        "Deduct the fixed team's hiring costs once from starting authority. The maximum authority loss per hire is separate."));
            if (Draft.Leaders.Mode != LeaderMode.Selected) return;
            var filter = Field(Body, T("분대장 이름·ID 검색", "Find leaders by name or ID"), leaderSearch);
            SearchActions(Body, filter, query => leaderSearch = query);
            var sorting = SortMenu(leaderSort, T("고용비 낮은 순", "Lowest hiring cost"), T("고용비 높은 순", "Highest hiring cost"), T("선택한 분대장 먼저", "Selected first"));
            Body.Add(sorting);
            sorting.SetOnValueChangedAction((Action<int>)(index => Navigate(() =>
            {
                leaderSearch = filter.value.Trim();
                leaderSort = index;
            })));
            var total = new Label();
            Body.Add(total);
            void Count() => total.text = T("선택한 분대장 ", "Selected leaders ") + Draft.Leaders.Selected.Count + " / " + Catalog.Metadata.Leaders.Length;
            Count();
            var matches = new List<(string Id, string Name, int Cost, UnityEngine.Sprite Icon)>();
            foreach (var leader in Catalog.Metadata.Leaders)
            {
                var record = GameCatalog.Leader(leader.Id);
                string name = record.SpeakerTemplate?.FullName ?? leader.Id;
                if (!name.Contains(leaderSearch, StringComparison.OrdinalIgnoreCase) &&
                    !leader.Id.Contains(leaderSearch, StringComparison.OrdinalIgnoreCase)) continue;
                int cost = TemplateFields.PreviewInteger(Draft, "UnitLeaderTemplate", leader.Id, "HiringCosts", record.HiringCosts);
                matches.Add((leader.Id, name, cost, record.Slot));
            }
            foreach (var leader in Sorted(matches, leaderSort, x => x.Name, x => x.Cost, x => Draft.Leaders.Selected.Contains(x.Id)))
            {
                Toggle(WithIcon(Body, leader.Icon), $"{leader.Name} · {T("고용비","Cost")} {leader.Cost}",
                    Draft.Leaders.Selected.Contains(leader.Id), selected =>
                    {
                        if (selected) Draft.Leaders.Selected.Add(leader.Id);
                        else Draft.Leaders.Selected.Remove(leader.Id);
                        Count();
                    },
                    T("검색을 바꾸어도 선택은 유지됩니다. 고용비 차감을 켠 경우에만 표시된 비용을 냅니다.",
                        "Selections persist across searches. The displayed cost applies only if starting hiring charges are enabled."));
            }
            if (matches.Count == 0) Text(Body, T("일치하는 분대장이 없습니다.", "No matching leaders."));
        }
    }
}
