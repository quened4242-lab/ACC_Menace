using CampaignCustomization.Loadouts;
using UnityEngine.UIElements;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Route each campaign rule to its player-facing page and retain native controls for Keep.
    // 플레이어가 찾을 페이지에 각 캠페인 규칙을 배치하고 기본 모드에서 게임 조작부를 유지합니다.
    private sealed class CampaignPages(EditorForm form, SettingLabels labels, NumericInputs inputs, NativeOptionPages pages,
        NativeDifficultyPreset native, Action<string, string> openData) : EditorPart(form)
    {
        internal static Page Destination(NumericTarget rule) => rule.Group switch {
            RuleGroup.Supply => Page.Supply,
            RuleGroup.Enemy => Page.Enemy,
            RuleGroup.Combat => Page.Combat,
            RuleGroup.Economy => Page.Economy,
            RuleGroup.Growth => Page.Growth,
            _ => Page.Strategy
        };

        private void CampaignRule(string id, string help, VisualElement original = null) =>
            inputs.EditNumber(NumericRules.CampaignPrefix + id, labels.RuleName(NumericRules.Target(NumericRules.Campaign, id)), false, help, original);

        private void CampaignOptions(bool multipliers = false)
        {
            foreach (var target in NumericRules.CampaignTargets)
            {
                if (Destination(target) != Form.Tab) continue;
                bool factor = target.Key.StartsWith("Op", StringComparison.Ordinal);
                if (factor != multipliers || (!factor && target.Type == null && target.Key != RuleId.MarketBuy)) continue;
                inputs.EditNumber(NumericRules.CampaignPrefix + target.Key, labels.RuleName(target));
            }
        }

        internal void Supply()
        {
            inputs.NumberOption("PlayerBaseSupplies", T("기본 플레이어 보급", "Base supplies"), T("임무 보급 배율을 적용하기 전의 기본 예산입니다.", "Deployment budget before supply multipliers."));
            inputs.NumberOption("PlayerSupplyPointsSlider", labels.SettingName("PlayerSupplyPointsSlider"), T("임무 배치 보급 예산을 조정합니다. 100%는 원래 예산, 50%는 절반입니다.", "Scales the mission deployment supply budget. 100% keeps the budget, 50% halves it."));
            CampaignRule(RuleId.MissionSupplies,
                T("게임이 해당 임무의 기본 보급, 난이도 배율과 진행도 등을 반영한 뒤 돌려주는 배치 예산입니다. 지정 800은 각 임무의 예산을 800점으로 고정합니다. 가산 100은 임무 간 예산 차이를 유지하면서 각각 100점을 더합니다.",
                    "The deployment budget returned for a mission after base supplies, difficulty and campaign progress are taken into account. Set to 800 fixes each mission's budget at 800. Add 100 preserves the differences between missions and grants 100 more supply points on each."));
            Text(Body, T("최종 보급량을 지정하면 기본 보급과 배율로 계산된 예산을 대체합니다.", "Setting final supplies replaces the budget calculated from base supplies and modifiers."));
            Heading(T("작전별 비용 계수", "Operation cost factors"));
            CampaignOptions(true);
            DeploymentCosts();
        }

        internal void Operations()
        {
            inputs.NumberOption("OperationTimeoutBonus", T("작전 만료 기한 보정", "Operation expiry allowance"), T("새 캠페인에서 만료 가능한 작전의 기한을 계산할 때 쓰는 시간 보정입니다. 여유를 늘리면 다른 작전을 먼저 진행할 수 있는 시간이 늘어납니다. 지정은 보정치 자체를 정하고 가산은 선택한 난이도의 보정치에 더합니다. 전투 턴 제한과 적 활동 카운트다운은 별개입니다.", "Adjusts the time allowance for operations that can expire in a new campaign. A larger allowance leaves more time to pursue another operation first. Set replaces the bonus itself. Add offsets the selected difficulty's bonus. Battle turn limits and enemy activity countdowns are separate."));
            CampaignOptions();
            CampaignOptions(true);
            Heading(T("속전속결 부목표", "Timed secondary objectives"));
            CampaignRule(RuleId.BlitzRounds,
                T("속전속결 부목표에서 임무 전체를 완료할 기한입니다. 가산 2는 각 임무의 원래 기한보다 두 라운드 더 줍니다. 방어·생존 임무의 지속 시간은 별도입니다.",
                    "Deadline for the secondary objective to finish the mission. Add 2 gives two more rounds than that mission normally allows. Defense and survival durations are separate."));
            CampaignRule(RuleId.BlitzPrimaryRounds,
                T("주목표를 정해진 라운드 안에 달성해야 주는 부목표 보상의 기한입니다. 지정은 이 유형의 부목표에 같은 기한을 적용하고 가산은 원래 기한을 조정합니다.",
                    "Deadline for earning the secondary reward by completing the primary objectives in time. Set applies one deadline to these objectives. Add adjusts each original deadline."));
        }

        internal void Enemy()
        {
            inputs.NumberOption("EnemyBasePoints", T("기본 적 편성 점수", "Base enemy points"), T("게임이 임무의 적 부대를 편성할 때 출발점으로 쓰는 예산입니다. 높이면 같은 조건에서 적 부대에 배정할 점수가 늘어납니다. 실제 편성은 난이도 배율, 임무 보정과 점수 완화를 거쳐 결정되므로 1점이 적 1명을 뜻하지는 않습니다.", "The starting budget for an enemy formation. Raising it gives the game more points to spend under the same conditions. Difficulty, mission modifiers and the soft cap shape the final force. One point does not equal one enemy."));
            inputs.NumberOption("EnemySupplyPointsSlider", labels.SettingName("EnemySupplyPointsSlider"), T("적 부대 생성에 쓸 점수를 조정합니다. 100%는 원래 예산, 150%는 1.5배입니다.", "Scales the points available for enemy formations. 100% keeps the budget, 150% gives 1.5 times as many points."));
            inputs.NumberOption("EnemySoftStart", T("적 편성 점수 완화 시작점", "Enemy soft cap start"), T("적 편성 예산이 이 점수에 도달하면 게임이 높은 점수대의 증가분을 완화하기 시작합니다. 낮추면 더 작은 편성부터 완화가 걸리고, 높이면 더 큰 편성까지 원래 증가폭을 유지합니다. 완화 끝점보다 작아야 합니다.", "The enemy budget at which growth starts to taper. Lowering it brings more formations into the soft-cap range. Raising it lets budgets grow further before tapering begins. It must be below the end threshold."));
            inputs.NumberOption("EnemySoftEnd", T("적 편성 점수 완화 끝점", "Enemy soft cap end"), T("게임이 높은 적 점수를 보간할 때 사용하는 구간의 위쪽 기준점입니다. 시작점을 유지한 채 끝점을 높이면 완화 구간이 넓어지고, 두 값을 가깝게 하면 짧아집니다. 이 값으로 개별 임무의 적 수나 동시 출현 수를 지정할 수는 없습니다.", "The upper reference point for interpolation of high enemy budgets. With the start held fixed, raising the end spreads the transition over a wider range. Moving the endpoints together narrows it. This is measured in budget points, not simultaneous enemies."));
            CampaignOptions(true);
            Heading(T("임무별 적 예산과 증원", "Mission budgets & reinforcements"));
            CampaignOptions();
            Heading(T("작전별 적 활동", "Enemy activities"));
            CampaignRule(RuleId.EnemyActivityCount,
                T("지정은 활동 수를 고정합니다. 가산과 배율은 난이도·작전 기간별 양 끝값에 적용합니다. 범위는 양 끝값을 포함해 게임이 추첨합니다. 추첨 상한은 2,147,483,646이며 실제 배치는 임무와 활동 조건에 따릅니다.",
                    "Set fixes the count. Add and Scale adjust both endpoints for the difficulty and duration. Range uses an inclusive game roll up to 2,147,483,646. Placement still depends on mission and activity eligibility."),
                native.Activity);
            var links = Row(Body);
            links.Add(Button(T("기간별 활동 범위", "Ranges by duration"), () => openData("OperationDurationTemplate", "EnemyActivities.")));
            links.Add(Button(T("활동별 카운트다운", "Activity countdowns"), () => openData("EnemyActivityTemplate", "Countdown")));
        }

        internal void Combat()
        {
            CampaignRule(RuleId.SquadRescue,
                T("지정은 쓰러진 분대원 중 입력한 수까지 부상자로 구조합니다. 가산은 난이도 기본 구조 판정이 끝난 뒤 남은 인원에서 추가로 구조합니다. 추가 구조 인원은 0 이상입니다.",
                    "Set rescues up to this many downed squaddies per squad as wounded. Add rescues additional casualties after the difficulty’s normal rescue rolls, up to the number still down. Enter a nonnegative count."),
                pages.Rescue);
            Heading(T("스킬별 사용 한도", "Skill use limits"));
            Text(Body, T("이 한도는 진영을 구분하지 않으므로 적 유닛의 스킬에도 적용될 수 있습니다.",
                "These limits make no distinction between factions, so they can also affect enemy skills."));
            CampaignRule(RuleId.MagazineCapacity,
                T("탄약을 쓰는 스킬의 탄창당 최대 발수입니다. 지정은 각 탄창의 발수를 고정하고 가산은 스킬별로 계산된 탄창에 발수를 더합니다.",
                    "Maximum rounds in a magazine for skills that use ammunition. Set gives each magazine the chosen capacity. Add adjusts each skill's calculated capacity."),
                pages.Magazine);
            CampaignRule(RuleId.ChargeCapacity,
                T("충전식 스킬이 보유할 수 있는 최대 사용 횟수입니다. 가산 1은 해당 스킬이 원래 보유하는 충전에 한 회를 더합니다. 재충전 속도는 스킬 자체의 규칙을 따릅니다.",
                    "Maximum stored uses for skills with charge counters. Add 1 grants one extra charge over each skill's calculated capacity. Recharge timing follows the skill's own rules."));
            CampaignRule(RuleId.HeatCapacity,
                T("과열 게이지를 쓰는 스킬의 열 용량입니다. 지정은 게이지 용량을 고정하고 가산은 스킬별 용량을 조정합니다. 사용 시 발생하는 열과 냉각 속도는 스킬 자체의 규칙을 따릅니다.",
                    "Capacity of the heat counter for skills that use heat. Set fixes the size of the counter. Add adjusts each skill's calculated capacity. Heat per use and cooling follow the skill's own rules."));
        }

        internal void Economy()
        {
            Heading(T("구매 가격과 재입고 추첨", "Purchase prices & stock selection"));
            inputs.NumberOption("BlackMarketResaleSlider", labels.SettingName("BlackMarketResaleSlider"), T("암시장에 장비를 팔 때 받는 금액에 적용됩니다. 25%는 기본 판매가, 50%는 그 두 배입니다.", "Sets resale value. Vanilla 25 corresponds to a multiplier of one."));
            CampaignOptions();
            var stock = Row(Body);
            stock.Add(Button(T("일반·특별 상품 입고 수", "Regular & special item counts"), () => openData("BlackMarketConfig", "Count")));
            stock.Add(Button(T("상품 유지 기간", "Item duration"), () => openData("BlackMarketConfig", "ItemTimeout")));
            Heading(T("재입고 토큰", "Restock token"));
            CampaignRule(RuleId.RestockPrice,
                T("수동 재입고 토큰의 거래 가치입니다. 지정은 공통 가격을 고정합니다. 가산과 배율은 난이도의 비용 절감 여부에 따라 선택된 단계 가격에 적용합니다. 단계별 입력이 있으면 해당 입력이 우선합니다.",
                    "Trade value of a manual restock token. Set fixes the general price. Add and Scale adjust the stage price selected by the difficulty’s cheap restock rule. An individual stage edit takes priority."),
                pages.Restock);
            var prices = GameCatalog.RestockPrices();
            var stages = Draft.Difficulty.Adjustments.Keys.Where(k => k.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal))
                .Select(NumericRules.RestockIndex)
                .ToArray();
            int count = prices?.Length ?? 0;
            if (count > 1 || stages.Length > 0)
            {
                var panel = new Foldout { text = T("재입고 단계별 가격", "Restock prices by stage"), value = count <= 5 || stages.Length > 0 };
                Body.Add(panel);
                string help = T("작전 이후 재입고 횟수로 가격 단계를 정합니다. 마지막 단계는 이후에도 유지되며 비용 절감이 적용되면 첫 단계만 사용합니다. 단계별 입력은 공통 가격보다 우선하며 원래 단계 가격에 한 번 적용됩니다.",
                    "Restocks since the last operation select the price. Later purchases reuse the final stage. Cheap restock uses the first stage. A stage edit takes priority over the general rule and adjusts the native price once.");
                foreach (int i in Enumerable.Range(0, count).Union(stages))
                {
                    string title = F($"재입고 {i+1}회", $"Restock {i+1}") + (i == count-1 ? "+" : "");
                    inputs.EditNumber(NumericRules.RestockKey(i), title, false, help,
                        defaultText: i < count ? T("원가 ", "Base ") + prices[i] : T("사용 불가", "Unavailable"), container: panel);
                }
            }
        }

        internal void Growth()
        {
            Heading(T("진급·환불·목표 보상", "Promotion, refunds & objective rewards"));
            Body.Add(Button(T("계급별 기본 진급 비용", "Base promotion costs by rank"), () => openData("UnitRankTemplate", "PromotionCost")));
            CampaignOptions();
            inputs.NumberOption("DemotionRefundSlider", labels.SettingName("DemotionRefundSlider"), T("분대장 강등 시 돌려받는 진급 포인트의 비율입니다.", "Percentage of promotion points returned on demotion."));
            inputs.NumberOption("OciRefundSlider", labels.SettingName("OciRefundSlider"), T("OCI 환불 계산에 적용하는 백분율입니다.", "Percentage of OCI components refunded."));
            Heading(T("작전 보상 계수", "Operation reward factors"));
            CampaignOptions(true);
            Heading(T("임무 전리품", "Mission loot"));
            CampaignRule(RuleId.LootableCount,
                T("수치를 입력하면 무제한 설정 대신 적 수 한도를 사용합니다. 가산과 배율은 진행도에 따른 한도를 조정합니다. 각 품목의 드롭 확률은 별도입니다.",
                    "Entering a value replaces unlimited loot with a cap. Add and Scale adjust the progress-based limit. Items still use separate drop rolls."),
                pages.Loot);
            inputs.NumberOption("LootDropChanceBonusSlider", labels.SettingName("LootDropChanceBonusSlider"), T("전리품 판정에 더하는 확률 보너스입니다.", "Bonus applied to loot drop rolls."));
            inputs.NumberOption("MinLootPctSlider", labels.SettingName("MinLootPctSlider"), T("전투 전리품의 최소 비율입니다.", "Sets the minimum proportion of loot."));
        }

        private void DeploymentCosts()
        {
            var slots = new Foldout { text = T("슬롯별 배치 비용 (%)", "Deployment cost by slot (%)"), value = Draft.Inputs.Keys.Any(k => k.StartsWith("Slot.", StringComparison.Ordinal)) };
            Body.Add(slots);
            foreach (string slot in DifficultyOverrides.Slots)
            {
                string title = labels.SlotName(slot);
                inputs.NumberOption("Slot." + slot, title + " (%)", T("해당 슬롯 장비의 배치 비용입니다. 100은 기본 비용, 50은 절반입니다.", "Deployment cost of equipment in this slot. Enter 100 for normal cost or 50 for half cost."), slots);
            }
        }

        internal void Authority()
        {
            var authority = Draft.Resources.GetValueOrDefault("Authority") ?? new ResourceOption();
            inputs.NumberOption("BaseMaxAuthoritySlider", GameTerms.BaseAuthority, T("고용 인원과 효과 보정을 적용하기 전의 최대 지휘력입니다.", "Maximum authority before hiring and effect modifiers."));
            var mode = Menu(GameTerms.InitialAuthority, new string[] { T("기본", "Keep"), T("지정", "Set"), T("가산", "Add") },
                (int)authority.Mode, true);
            Body.Add(mode);
            var field = Field(Body, "지휘력 값 / Authority amount", authority.Mode == ValueMode.Keep ? "" : authority.Value.ToString());
            var blank = SettingsStyle.BlankNotice(field, Body);
            var baseline = new VisualElement();
            Body.Add(baseline);
            baseline.Add(pages.InitialAuthority);
            void ShowMode(int index)
            {
                int basis = native.Default("InitialAuthoritySlider");
                const int minimum = CampaignLimits.MinimumAuthority;
                field.label = index == 2
                    ? F($"기준 {basis} 대비 증감 · 결과 ≥ {minimum}", $"Change from {basis} · result ≥ {minimum}")
                    : $"{GameTerms.InitialAuthority} ≥ {minimum}";
                Help(mode, native.Extended("InitialAuthoritySlider", index != 0,
                    T("고정 팀의 고용비를 차감하기 전 지휘력입니다. 최대 지휘력은 위에서 따로 설정합니다.",
                        "Starting authority before any fixed team hiring charges. Set the maximum separately above."),
                    English));
                if (index == 0) field.SetValueWithoutNotify("");
                baseline.style.display = index == (int)ValueMode.Keep ? DisplayStyle.Flex : DisplayStyle.None;
                field.style.display = index == (int)ValueMode.Keep ? DisplayStyle.None : DisplayStyle.Flex;
                blank(index != (int)ValueMode.Keep);
            }
            ShowMode(mode.GetValueIdx());
            NativeUpdates.Add(() => ShowMode(mode.GetValueIdx()));
            mode.SetOnValueChangedAction((Action<int>)ShowMode);
            Edits.Add(() =>
            {
                var selected = (ValueMode)mode.GetValueIdx();
                if (selected != ValueMode.Keep && string.IsNullOrWhiteSpace(field.value)) Form.Blank(GameTerms.InitialAuthority);
                Draft.Resources["Authority"] = selected == ValueMode.Keep || string.IsNullOrWhiteSpace(field.value) ? new ResourceOption() : new ResourceOption { Mode = selected, Value = Number(field.value, field.label) };
            });
        }
    }
}
