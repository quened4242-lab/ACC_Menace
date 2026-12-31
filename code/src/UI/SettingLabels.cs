using CampaignCustomization.Loadouts;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

/// <summary>
/// Names settings, records and adjustments for every editor page. Record names are cached until the content is reloaded.
/// 모든 편집기 페이지에서 쓰는 설정, 항목, 조정값의 이름을 만듭니다. 항목 이름은 콘텐츠를 다시 읽을 때까지 보관합니다.
/// </summary>
internal sealed class SettingLabels(EditorForm form) : EditorPart(form)
{
    private static readonly string[] NameProperties = { "Name", "Title", "ShortName" };
    private readonly Dictionary<(Type Type, string Name), System.Reflection.PropertyInfo> displayProperties = new();
    private readonly Dictionary<(string Type, string Id), string> recordNames = new();
    private SortedDictionary<string, Il2CppMenace.Strategy.FactionTemplate> factions;

    internal SortedDictionary<string, Il2CppMenace.Strategy.FactionTemplate> Factions => factions ??= GameCatalog.ActiveFactions();

    internal override void ResetContent()
    {
        recordNames.Clear();
        factions = null;
    }

    internal string PageName(Page page) => page switch {
        Page.Summary => T("캠페인 프리셋과 변경 요약", "Campaign presets & changes"),
        Page.Resources => T("시작 자원·병력·OCI", "Starting resources, personnel & OCI"),
        Page.Authority => T("지휘력과 고용 한도", "Authority & hiring limits"),
        Page.Leaders => T("분대장과 피로", "Leaders & fatigue"),
        Page.Categories => T("시작 장비 지급과 분류별 수량", "Starting equipment & category quantities"),
        Page.Items => T("장비·차량 개별 수량과 제외", "Item quantities & exclusions"),
        Page.Supply => T("임무 보급과 배치 비용", "Mission supplies & deployment costs"),
        Page.Strategy => T("작전 진행과 승리 조건", "Operations & victory conditions"),
        Page.Enemy => T("적 편성과 활동", "Enemy forces & activities"),
        Page.Combat => T("분대원 구조와 전투 자원", "Squad rescue & combat resources"),
        Page.Rules => T("진영별 전투 능력치", "Combat stats by faction"),
        Page.AI => T("진영별 AI 행동 점수", "AI action scores by faction"),
        Page.Economy => T("암시장과 거래", "Black market & trade"),
        Page.Growth => T("성장·임무 보상·전리품", "Progression, rewards & loot"),
        _ => T("고급 게임 데이터", "Advanced game data")
    };

    internal string CategoryName(string category) => GameTerms.Category(category) ?? category switch {
        "armor" => T("보병 장갑", "Infantry armor"),
        "infantry_weapon" => T("보병 무기", "Infantry weapons"),
        "infantry_special" => T("보병 특수 장비", "Infantry special equipment"),
        "infantry_accessory" => T("보병 부속품", "Infantry accessories"),
        "limited_use_accessory" => T("횟수 제한 보조 장비", "Limited-use accessories"),
        "vehicle" => T("차량", "Vehicles"),
        "vehicle_accessory" => T("차량 부속품", "Vehicle accessories"),
        "vehicle_weapon" => T("차량 무기", "Vehicle weapons"),
        "crafting_material" => T("제작 재료", "Crafting materials"),
        "trade_goods" => T("거래 물품", "Trade goods"),
        _ => category
    };

    internal string LeaderModeName(LeaderMode mode) => mode switch {
        LeaderMode.Selected => T("분대장 지정", "Selected team"),
        LeaderMode.All => T("전원", "Everyone"),
        LeaderMode.ExpandedCandidates => T("후보 확대", "Expanded candidates"),
        _ => T("게임 선택", "Native picker")
    };

    internal string RuleName(NumericTarget target) => Localized(target.Label);

    internal string SlotName(string slot)
    {
        return GameTerms.Slot(slot);
    }

    internal string CombatName(NumericTarget target)
    {
        if (!target.Key.StartsWith("AI", StringComparison.Ordinal)) return GameTerms.Stat(target.Key) ?? Localized(target.Label);
        string action = target.Key switch {
            "AIInflictDamage" => "피해주기",
            "AIInflictSuppression" => "제압",
            "AIStun" => "기절",
            "AIMove" => "이동",
            "AIDeploy" => "배치",
            "AIScan" => "탐색",
            "AIReload" => "재장전",
            "AITurnArmorTowardsThreat" => "위협 방향으로 장갑 회전",
            "AITransportEntity" => "수송",
            "AIRemoveStatusEffect" => "상태 효과 제거",
            "AIBuff" => "강화",
            "AICreateLOSBlocker" => "시야 차단",
            "AISupplyAmmo" => "탄약 보급",
            "AITargetDesignator" => "표적 지정",
            "AISpawnHovermine" => "호버 지뢰 생성",
            "AISpawnPhantom" => "팬텀 생성",
            "AIMindray" => "마인드레이",
            "AIGainBonusTurn" => "추가 턴 획득",
            "AIJetpack" => "제트팩",
            "AIUseOnCooldown" => "재사용 대기 스킬 사용",
            "AIConfusion" => "혼란",
            "AIIdle" => "대기",
            _ => target.Key[2..]
        };
        return T(action, System.Text.RegularExpressions.Regex.Replace(target.Key[2..], "(?<=[a-z])(?=[A-Z])", " "));
    }

    internal string SettingName(string key) => key switch {
        "Authority" or "PromotionPoints" or "OciComponents" or "Intelligence" => GameTerms.Resource(key),
        "InitialSquaddiesSlider" => GameTerms.Personnel,
        "InitialMaxSquaddiesSlider" => GameTerms.Capacity,
        "BaseMaxAuthoritySlider" => GameTerms.BaseAuthority,
        "HireReduction" => T("고용당 감소량", "Authority lost per hire"),
        "LeaderCount" => T("시작 분대장 수", "Starting leaders"),
        "HardcoreEnemiesToggle" => T("하드코어 적", "Hardcore enemies"),
        "PlayerSupplyPointsSlider" => GameTerms.Setting("player_supplies", " (%)") ?? T("플레이어 보급 (%)", "Player supplies (%)"),
        "EnemySupplyPointsSlider" => GameTerms.Setting("enemy_supplies", " (%)") ?? T("적 편성 점수 (%)", "Enemy army points (%)"),
        "EnemyActivityAmountDropdown" => GameTerms.EnemyActivities,
        "DemotionRefundSlider" => GameTerms.Setting("demotion_refund", " (%)") ?? T("강등 환불률 (%)", "Demotion refund (%)"),
        "OciRefundSlider" => GameTerms.Setting("oci_refund", " (%)") ?? T("OCI 환불률 (%)", "OCI refund (%)"),
        "BlackMarketResaleSlider" => GameTerms.Setting("black_market_resale_value", " (%)") ?? T("재판매율 (%)", "Resale (%)"),
        "LootDropChanceBonusSlider" => GameTerms.Setting("loot_drop_chance_bonus", $" ({T("%p", " pp").Trim()})") ?? T("전리품 확률 보너스 (%p)", "Loot chance bonus (pp)"),
        "MinLootPctSlider" => GameTerms.Setting("min_loot_pct", " (%)") ?? T("최소 전리품 비율 (%)", "Minimum loot (%)"),
        "BlackMarketHeadstartToggle" => GameTerms.Setting("black_market_headstart") ?? T("시작 거래 물품", "Starting trade goods"),
        "RestockBlackMarketAfterMissionsToggle" => GameTerms.Setting("black_market_restock_after_missions") ?? T("임무 후 재입고", "Restock after missions"),
        "CheapBlackMarketRestockToggle" => GameTerms.Setting("cheap_black_market_restock") ?? T("재입고 비용 절감", "Cheap restock"),
        "LargerMagazinesToggle" => GameTerms.Setting("larger_magazines") ?? T("탄창 용량 증가", "Larger magazines"),
        "CheaperArmorsToggle" => GameTerms.Setting("cheaper_armors") ?? T("장갑 비용 절감", "Cheaper armor"),
        "NoExhaustionToggle" => GameTerms.Setting("no_exhaustion") ?? T("피로 없음", "No exhaustion"),
        "GuaranteedLeaderGrowthToggle" => GameTerms.Setting("guaranteed_leader_growth") ?? T("분대장 성장 보장", "Guaranteed growth"),
        "SquaddieRescueDropdown" => GameTerms.Setting("squaddie_rescue_mode") ?? T("분대원 구조 방식", "Rescue mode"),
        "UnlimitedLootableEnemiesToggle" => GameTerms.Setting("unlimited_loot") ?? T("전리품 대상 제한 해제", "Unlimited lootable enemies"),
        "PlayerBaseSupplies" => T("기본 보급", "Base supplies"),
        "EnemyBasePoints" => T("기본 적 편성 점수", "Base enemy points"),
        "EnemySoftStart" => T("적 점수 완화 시작", "Enemy soft cap start"),
        "EnemySoftEnd" => T("적 점수 완화 끝", "Enemy soft cap end"),
        "OperationTimeoutBonus" => T("작전 만료 기한 보정", "Operation expiry allowance"),
        "InitialAuthoritySlider" => SettingName("Authority"),
        "InitialPromotionPointsSlider" => SettingName("PromotionPoints"),
        "InitialOciPointsSlider" => SettingName("OciComponents"),
        "InitialLeadersSlider" => SettingName("LeaderCount"),
        _ when key.StartsWith("Slot.", StringComparison.Ordinal) =>
            T("배치 비용 (%) · ", "Deployment (%) · ") + SlotName(key[5..]),
        _ => key
    };

    // Names the setting key carried by an error. A lookup failure must not hide the original error.
    // 오류에 담긴 설정 키의 이름을 찾습니다. 이름을 찾지 못해도 원래 오류는 표시해야 합니다.
    internal string Title(string key)
    {
        try
        {
            if (key.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal))
                return T("OCI 시작 설계도", "Starting OCI blueprint") + " · " + RecordName("ShipUpgradeTemplate", key[NumericRules.BlueprintPrefix.Length..]);
            if (!key.StartsWith("Slot.", StringComparison.Ordinal) &&
                (key.Contains('.') || key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal))) return AdjustmentName(key);
            return key switch {
                "Leaders" => T("분대장", "Leaders"),
                "Equipment" => GameTerms.Equipment,
                "ExpandHiringPool" => T("고용 후보 확대", "Expanded hiring pool"),
                "PayStartingCosts" => T("시작 고용비 차감", "Charge starting hiring costs"),
                _ => SettingName(key)
            };
        }
        catch (Exception error)
        {
            Jiangyu.Sdk.Log.Warn("Setting name unavailable: " + key + " · " + error.Message);
            return key;
        }
    }

    internal string AdjustmentName(string key)
    {
        if (key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal))
        {
            var parts = TemplateFields.Parse(key);
            return TypeLabel(parts[1]) + " · " + RecordName(parts[1], parts[2]) + " · " + TemplateFieldLabel(parts[3]);
        }
        if (key.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal))
            return T("재입고 단계 ", "Restock stage ") + (NumericRules.RestockIndex(key) + 1L);
        int dot = key.LastIndexOf('.');
        if (dot < 1) return key;
        string scope = key[..dot], stat = key[(dot + 1)..];
        if (scope == NumericRules.Campaign)
        {
            var rule = NumericRules.Target(scope, stat);
            return rule == null ? key : RuleName(rule);
        }
        var combat = NumericRules.Target(scope, stat);
        string scopeName = scope == NumericRules.All ? T("전체 진영", "All factions") : GameTerms.TacticalSide(scope);
        if (scope.StartsWith(NumericRules.FactionPrefix, StringComparison.Ordinal))
        {
            string id = scope[NumericRules.FactionPrefix.Length..];
            scopeName = Factions.TryGetValue(id, out var faction) ? GameCatalog.TranslatedName(faction.Name, id) : id;
        }
        return scopeName +
            " · " + (combat == null ? stat : CombatName(combat));
    }

    internal string AmountDescription(ResourceOption value) =>
        (value.Mode == ValueMode.Add ? T("가산 ", "Add ") : T("지정 ", "Set ")) + value.Value;

    internal string DescribeEdit(NumericEdit edit, string key = null)
    {
        string description = edit.Mode switch {
            NumericMode.Percent => T("배율 ", "Scale ") + edit.Value + "%",
            NumericMode.Range => T("범위 ", "Range ") + edit.Value + " … " + edit.Maximum,
            _ => (edit.Mode == NumericMode.Set ? T("지정 ", "Set ") : T("가산 ", "Add ")) + edit.Value
        };
        if (key != null && edit.Mode is (NumericMode.Set or NumericMode.Add))
        {
            if (key.StartsWith("Slot.", StringComparison.Ordinal) || key is "PlayerSupplyPointsSlider" or "EnemySupplyPointsSlider" or "OciRefundSlider" or "DemotionRefundSlider" or "BlackMarketResaleSlider" or "MinLootPctSlider" or "LootDropChanceBonusSlider")
                description += edit.Mode == NumericMode.Add || key == "LootDropChanceBonusSlider" ? T("%p", " pp") : "%";
            else if (!key.EndsWith("Slider", StringComparison.Ordinal))
            {
                string field = key[(key.LastIndexOf('.') + 1)..];
                if (key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal))
                {
                    var parts = TemplateFields.Parse(key);
                    field = parts[3];
                    if (TemplateFields.Catalog[parts[1]][field] == "System.Boolean") return edit.Value == 1 ? T("켜짐", "On") : T("꺼짐", "Off");
                }
                if (key.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal)) field = RuleId.RestockPrice;
                string unit = SettingHelp.Unit(field, English);
                if (unit != T("수치", "value")) description += " " + unit;
            }
        }
        if (edit.MinRarity.HasValue || edit.MaxRarity.HasValue)
            description += T(" · 희귀도 ", " · Rarity ") + (edit.MinRarity?.ToString() ?? "–") + " … " + (edit.MaxRarity?.ToString() ?? "–");
        if (edit.Bands != null)
            foreach (var band in edit.Bands)
                description += "  |  " + DescribeEdit(band, key);
        return description;
    }

    internal string TemplateOrder() => T(
        "고급 템플릿을 먼저 적용합니다. 시작 고용비는 변경된 비용을 사용하고, 고용당 지휘력 감소 지정은 기본 감소량을 대체합니다. 진급 비용·행동 포인트·적 활동 수 규칙은 게임 계산값이나 범위에 적용됩니다. 전투는 개별 팩션 → 전술 진영 → 전체 순으로 첫 설정을 사용합니다.",
        "Templates apply first. Starting hires use edited costs. Authority loss per hire replaces the base loss. Promotion cost, AP and enemy activity rules adjust game results or ranges. Combat uses the first match from faction, tactical side, then all.");

    // Only cache accessors. Values and Unity references belong to the currently selected record.
    // 접근자만 캐시합니다. 실제 값과 Unity 참조는 현재 선택한 항목에서 읽습니다.
    internal object DisplayValue(object record, string property)
    {
        var key = (Type: record.GetType(), Name: property);
        if (!displayProperties.TryGetValue(key, out var accessor))
            displayProperties[key] = accessor = key.Type.GetProperty(property);
        return accessor?.GetValue(record);
    }

    internal string TypeLabel(string type)
    {
        if (GameTerms.RecordType(type) is string term) return term;
        string english = System.Text.RegularExpressions.Regex.Replace(type.Replace("Template", "").Replace("Config", ""), "(?<=[a-z])(?=[A-Z])", " ");
        string korean = type switch {
            "StrategyConfig" => "전략 기본 규칙",
            "UnitRankTemplate" => "계급별 진급 비용",
            "MissionEnemyDifficultyTemplate" => "임무 적 난이도",
            "MissionTypeDifficultyTemplate" => "임무 유형 난이도",
            "OperationTemplate" => "작전",
            "OperationDurationTemplate" => "작전 기간",
            "BlackMarketConfig" => "암시장",
            "RewardTableTemplate" => "보상표",
            "FactionTemplate" => "전투 진영",
            "StoryFactionTemplate" => "스토리 진영",
            "CampaignProgressConfig" => "캠페인 진행도",
            "SquaddiesConfig" => "분대원",
            "GenericMissionTemplate" => "임무",
            "StrategicAssetTemplate" => "전략 자산",
            "ShipUpgradeTemplate" => "함선 업그레이드",
            "EmotionalStatesConfig" => "감정 상태",
            "WeaponTemplate" => "무기",
            "ArmorTemplate" => "방어구",
            "EntityTemplate" => "전장 개체",
            "SkillTemplate" => "스킬",
            "UnitLeaderTemplate" => "분대장",
            "VehicleItemTemplate" => "차량",
            "AccessoryTemplate" => "액세서리",
            "BiomeTemplate" => "생물군계",
            "EnemyActivityTemplate" => "적 활동",
            "ArmyTemplate" => "적 편성·출현 진행도",
            "EnemyAssetTemplate" => "적 작전 자산",
            "CommodityTemplate" => "거래 물품·제작 재료",
            "ModularVehicleWeaponTemplate" => "모듈식 차량 무장",
            "AIWeightsTemplate" => "AI 행동 가중치",
            _ => english
        };
        return T(korean, english);
    }

    internal string RecordName(string type, string id, bool includeId = false)
    {
        if (!recordNames.TryGetValue((type, id), out string name))
        {
            var record = TemplateAccess.For(type).Resolve(id);
            name = record is Il2CppMenace.Strategy.UnitLeaderTemplate leader ? leader.SpeakerTemplate?.FullName : null;
            if (record != null && string.IsNullOrWhiteSpace(name))
                foreach (string property in NameProperties)
                    if (DisplayValue(record, property) is Il2CppMenace.Tools.BaseLocalizedString line)
                    {
                        name = GameCatalog.TranslatedName(line, null);
                        if (!string.IsNullOrWhiteSpace(name)) break;
                    }
            recordNames[(type, id)] = name = string.IsNullOrWhiteSpace(name) ? id : name;
        }
        return includeId && name != id ? $"{name}  [{id}]" : name;
    }

    internal string TemplateFieldLabel(string field)
    {
        if (field == "PromotionCost")
            return T("계급 기본 진급 비용", "Base promotion cost for rank");
        if (field.Contains("EnemyActivities."))
        {
            string tier = field.Contains("Few") ? GameTerms.ActivityTier("few", "적음", "Few") : field.Contains("Many") ? GameTerms.ActivityTier("many", "많음", "Many")
                : GameTerms.ActivityTier("normal", "보통", "Normal");
            return tier + " · " + (field.EndsWith(".x") ? T("최소 적 활동 수", "Minimum enemy activities") : T("최대 적 활동 수", "Maximum enemy activities"));
        }
        return field switch {
            "MinCountdown" => T("최소 카운트다운", "Minimum countdown"),
            "MaxCountdown" => T("최대 카운트다운", "Maximum countdown"),
            "ApplyWearyAfterXConsecutiveMissions.x" => T("피로 발생 최소 연속 출격 횟수", "Minimum deployments before weariness"),
            "ApplyWearyAfterXConsecutiveMissions.y" => T("피로 발생 최대 연속 출격 횟수", "Maximum deployments before weariness"),
            "ReqCampaignProgress.x" => T("출현 최소 진행도", "Minimum campaign progress"),
            "ReqCampaignProgress.y" => T("출현 최대 진행도", "Maximum campaign progress"),
            "RegularItemCount.x" => T("일반 상품 최소 수", "Minimum regular items"),
            "RegularItemCount.y" => T("일반 상품 최대 수", "Maximum regular items"),
            "PostGateDestroyRegularItemCount.x" => T("게이트 파괴 후 일반 상품 최소 수", "Minimum regular items after gate destruction"),
            "PostGateDestroyRegularItemCount.y" => T("게이트 파괴 후 일반 상품 최대 수", "Maximum regular items after gate destruction"),
            "SpecialOfferCount.x" => T("특별 상품 최소 수", "Minimum special offers"),
            "SpecialOfferCount.y" => T("특별 상품 최대 수", "Maximum special offers"),
            "ItemTimeout.x" => T("상품 최소 유지 기간", "Minimum item duration"),
            "ItemTimeout.y" => T("상품 최대 유지 기간", "Maximum item duration"),
            "MaxAuthorityChangePerHiredLeader" => T("고용당 최대 지휘력 변화량", "Maximum authority change per hire"),
            "PrimaryObjectivesPromotionPoints" => T("주목표 기본 진급 보상", "Base primary objective reward"),
            "SecondaryObjectivesPromotionPoints" => T("부목표 기본 진급 보상", "Base secondary objective reward"),
            "PromotionCostMult" => T("진급 비용 배율", "Promotion cost multiplier"),
            "HiringCosts" => T("분대장 고용비", "Leader hiring cost"),
            "PlayerSupplyMult" => T("플레이어 보급 배율", "Player supply multiplier"),
            "EnemyArmyPointsMult" => T("적 편성 점수 배율", "Enemy army points multiplier"),
            "TradeValue" => GameTerms.TradeValue,
            "Rarity" => T("희귀도", "Rarity"),
            "BlackMarketMaxQuantity" => T("암시장 최대 입고량", "Maximum market quantity"),
            "MinCampaignProgress" => T("최소 캠페인 진행도", "Minimum campaign progress"),
            _ => SettingHelp.FieldName(field, English)
        };
    }
}
