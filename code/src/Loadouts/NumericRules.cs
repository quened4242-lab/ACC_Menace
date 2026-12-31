namespace CampaignCustomization.Loadouts;

public enum NumericMode
{
    Set,
    Add,
    Percent,
    Range
}

/// <summary>
/// Represents a saved adjustment. Range and rarity bounds only apply to supported rules.
/// 저장할 수치 조정을 나타냅니다. 범위와 희귀도 경계는 지원하는 규칙에만 적용됩니다.
/// </summary>
public sealed class NumericEdit
{
    public NumericMode Mode { get; set; }
    public double Value { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Maximum { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? MinRarity { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? MaxRarity { get; set; }
    // Further rarity ranges of a weight rule. The first matching range applies.
    // 가중치 규칙에 추가한 희귀도 구간입니다. 처음 일치하는 구간을 적용합니다.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NumericEdit[] Bands { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    internal bool HasRarity => MinRarity.HasValue || MaxRarity.HasValue || Bands != null;

    internal bool IncludesRarity(float rarity) =>
        (!MinRarity.HasValue || rarity >= MinRarity.Value) && (!MaxRarity.HasValue || rarity <= MaxRarity.Value);

    internal NumericEdit ForRarity(float rarity)
    {
        if (IncludesRarity(rarity)) return this;
        return Bands == null ? null : Array.Find(Bands, band => band.IncludesRarity(rarity));
    }

    internal (int Min, int Max) ActivityRange(int lower, int upper)
    {
        // The native inclusive roll calls Next(min, max + 1).
        // 게임은 최댓값을 포함하기 위해 Next(min, max + 1)을 호출합니다.
        if (Mode == NumericMode.Range) return ((int)Value, Maximum.Value);
        return (Math.Min(int.MaxValue - 1, Integer(lower)), Math.Min(int.MaxValue - 1, Integer(upper)));
    }

    internal double Apply(double native) => Mode switch {
        NumericMode.Set => Value,
        NumericMode.Add => native + Value,
        NumericMode.Percent => native * Value / 100d,
        _ => throw new InvalidDataException("Unknown numeric mode")
    };

    // At 100% keep even native values outside the limits used for edited results.
    // 100%에서는 조정 결과에 적용하는 한도를 벗어난 게임 원래 값도 그대로 유지합니다.
    internal int Integer(int native, int minimum = 0) =>
        Mode == NumericMode.Percent && Value == 100
            ? native
            : (int)Math.Clamp(Math.Round(Apply(native), MidpointRounding.AwayFromZero), minimum, int.MaxValue);

    internal float Single(float native) =>
        Mode == NumericMode.Percent && Value == 100
            ? native
            : (float)Math.Clamp(Apply(native), 0, float.MaxValue);

    // Combat stats can be negative. Scaling leaves nonpositive values alone, and an offset
    // never lowers a value past its floor. An explicit Set uses its own floor.
    // 전투 능력치는 음수일 수 있습니다. 배율은 0 이하의 값을 유지하고 가산은 하한 아래로 값을 낮추지 않습니다.
    // 지정에는 별도의 하한을 적용합니다.
    internal int Stat(int native, int minimum, int setMinimum)
    {
        if (Mode == NumericMode.Set) return Integer(native, setMinimum);
        if (Mode == NumericMode.Percent && native <= 0) return native;
        return Integer(native, Math.Min(native, minimum));
    }

    internal float Stat(float native)
    {
        if (Mode == NumericMode.Set) return Single(native);
        if (Mode == NumericMode.Percent && native <= 0) return native;
        return (float)Math.Clamp(Apply(native), Math.Min(native, 0f), float.MaxValue);
    }
}

// Persisted campaign rule names. Renaming a value breaks existing saves and presets.
// 저장 파일에 기록되는 캠페인 규칙 이름입니다. 값을 바꾸면 기존 세이브와 프리셋을 읽을 수 없습니다.
internal static class RuleId
{
    internal const string BlitzRounds = "BlitzRounds", BlitzPrimaryRounds = "BlitzPrimaryRounds",
        LootableCount = "LootableCount", SquadRescue = "SquadRescue", RestockPrice = "RestockPrice",
        MagazineCapacity = "MagazineCapacity", ChargeCapacity = "ChargeCapacity", HeatCapacity = "HeatCapacity",
        MissionSupplies = "MissionSupplies", EnemyActivityCount = "EnemyActivityCount",
        VictoryRequired = "VictoryRequired", VictoryAvailable = "VictoryAvailable",
        EnemyBudget = "EnemyBudget", EnemyPeak = "EnemyPeak",
        PrimaryReward = "PrimaryReward", SecondaryReward = "SecondaryReward",
        RewardWeight = "RewardWeight", MarketWeight = "MarketWeight",
        PromotionCost = "PromotionCost", MarketBuy = "MarketBuy";
}

// The editor maps each group to its page. Rules do not depend on UI types.
// 편집기에서 각 묶음을 페이지에 연결합니다. 규칙은 UI 형식을 참조하지 않습니다.
internal enum RuleGroup
{
    Strategy,
    Supply,
    Enemy,
    Combat,
    Economy,
    Growth
}

/// <summary>
/// Describes one rule: its label, unit, page group, replaced native control, patch group and default caption.
/// 규칙 하나의 이름, 단위, 페이지 묶음, 대체하는 게임 조작부, 패치 묶음과 기본값 안내를 정의합니다.
/// </summary>
internal sealed class NumericTarget(string key, string label, bool integer, string type = null, string method = null, int args = 0,
    RuleGroup group = RuleGroup.Strategy, string unit = null, string control = null, string hook = null, string baseline = null)
{
    internal readonly string Key = key, Label = label, Type = type, Method = method;
    internal readonly string Unit = unit, Control = control, Hook = hook ?? key, Baseline = baseline;
    internal readonly bool Integer = integer;
    internal readonly int Args = args;
    internal readonly RuleGroup Group = group;
}

/// <summary>
/// Shares stable rule identifiers between the editor, preset validation and game patches.
/// 편집기와 프리셋 검사 및 게임 패치가 같은 규칙 식별자를 사용하도록 관리합니다.
/// </summary>
internal static class NumericRules
{
    internal const string Campaign = "Campaign", All = "All";
    internal static readonly string[] EngineFactions = Enum.GetNames(typeof(Il2CppMenace.Tactical.FactionType));
    internal const string CampaignPrefix = Campaign + ".";
    internal const string BlueprintPrefix = CampaignPrefix + "OciBlueprint|";
    internal const string RestockPrefix = CampaignPrefix + "RestockStage";
    internal const string RestockToken = "token.black_market_restock";

    internal static string RestockKey(int stage) => RestockPrefix + stage.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static int RestockIndex(string key)
    {
        if (key.StartsWith(RestockPrefix, StringComparison.Ordinal) &&
            int.TryParse(key[RestockPrefix.Length..], out int index) && index >= 0 && RestockKey(index) == key)
            return index;
        throw new InvalidDataException("Invalid restock stage: " + key);
    }

    internal const string FactionPrefix = "Faction|";
    internal static readonly string[] Behaviors = { "InflictDamage", "InflictSuppression", "Stun", "Move", "Deploy",
        "Scan", "Reload", "TurnArmorTowardsThreat", "TransportEntity", "RemoveStatusEffect", "Buff", "CreateLOSBlocker",
        "SupplyAmmo", "TargetDesignator", "SpawnHovermine", "SpawnPhantom", "Mindray", "GainBonusTurn", "Jetpack",
        "UseOnCooldown", "Confusion", "Idle" };
    internal static readonly Dictionary<Il2CppMenace.Strategy.OperationPropertyMultType, string> Operation = OperationNames();
    private static Dictionary<Il2CppMenace.Strategy.OperationPropertyMultType, string> OperationNames()
    {
        var names = new Dictionary<Il2CppMenace.Strategy.OperationPropertyMultType, string>();
        foreach (string name in Enum.GetNames(typeof(Il2CppMenace.Strategy.OperationPropertyMultType)))
            if (name.EndsWith("Mult", StringComparison.Ordinal))
                names.TryAdd(Enum.Parse<Il2CppMenace.Strategy.OperationPropertyMultType>(name), name);
        return names;
    }

    internal const string SkillHook = "SkillUses", OperationHook = "Operations";
    internal const string PromotionUnit = "진급 포인트 / promotion points", TradeUnit = "거래 가치 / trade value";

    // This table is the only place that describes a campaign rule. Rules without a method use dedicated patches.
    // 캠페인 규칙의 정보는 이 표에서만 정의합니다. 메서드가 없는 규칙은 전용 패치에서 처리합니다.
    internal static readonly NumericTarget[] Strategy =
    {
        new(RuleId.BlitzRounds, "부목표 · 임무 완료 기한 / Secondary objective · finish mission", true,
            unit: "라운드 / rounds", baseline: "부목표별 기한 / Per objective"),
        new(RuleId.BlitzPrimaryRounds, "부목표 · 주목표 완료 기한 / Secondary objective · finish primary objectives", true,
            unit: "라운드 / rounds", baseline: "부목표별 기한 / Per objective"),
        new(RuleId.LootableCount, "전리품 대상 적 한도 / Lootable enemy limit", true,
            group: RuleGroup.Growth, unit: "개체 / enemies", control: "UnlimitedLootableEnemiesToggle"),
        new(RuleId.SquadRescue, "분대별 구조 인원 / Squaddies rescued per squad", true,
            group: RuleGroup.Combat, unit: "명 / squaddies", control: "SquaddieRescueDropdown"),
        new(RuleId.RestockPrice, "암시장 재입고 토큰 가격 / Restock token price", true,
            group: RuleGroup.Economy, unit: TradeUnit, control: "CheapBlackMarketRestockToggle"),
        new(RuleId.MagazineCapacity, "탄창 용량 / Magazine capacity", true,
            group: RuleGroup.Combat, unit: "발 / rounds", control: "LargerMagazinesToggle", hook: SkillHook, baseline: "스킬별 용량 / Per skill"),
        new(RuleId.ChargeCapacity, "충전 횟수 / Charge capacity", true,
            group: RuleGroup.Combat, unit: "회 / charges", hook: SkillHook, baseline: "스킬별 용량 / Per skill"),
        new(RuleId.HeatCapacity, "과열 용량 / Heat capacity", true,
            group: RuleGroup.Combat, unit: "열 단위 / heat units", hook: SkillHook, baseline: "스킬별 용량 / Per skill"),
        new(RuleId.MissionSupplies, "임무 배치용 최종 보급량 / Final mission deployment supplies", true,
            group: RuleGroup.Supply, unit: "보급점 / supply points", baseline: "임무별 계산 / Per mission"),
        new(RuleId.EnemyActivityCount, "작전의 적 활동 수 / Enemy activity count per operation", true,
            group: RuleGroup.Enemy, unit: "개수 / count", control: "EnemyActivityAmountDropdown"),
        new(RuleId.VictoryRequired, "작전 승리 필요 점수 / Required victory points", true, "Strategy.Operation", "GetRequiredVictoryPoints",
            unit: "점 / points"),
        new(RuleId.VictoryAvailable, "임무 잠재 승리 포인트 / Potential mission victory points", true, "Strategy.Mission", "GetPotentialVictoryPoints",
            unit: "점 / points", baseline: "임무별 계산 / Per mission"),
        new(RuleId.EnemyBudget, "임무 적 편성·증원 예산 / Enemy army budget", false, "Strategy.Mission", "GetEnemyArmyPoints",
            group: RuleGroup.Enemy, unit: "점 / points", baseline: "임무별 계산 / Per mission"),
        new(RuleId.EnemyPeak, "동시 적 병력 예상치 / Expected peak enemy strength", false, "Strategy.Mission", "CalcExpectedPeakConcurrentEnemyArmyStrength",
            group: RuleGroup.Enemy, baseline: "임무별 계산 / Per mission"),
        new(RuleId.PrimaryReward, "주목표 진급 보상 / Primary objective promotion points", true, "Strategy.StrategyConfig", "GetPrimaryObjectivesPromotionPoints",
            group: RuleGroup.Growth, unit: PromotionUnit, baseline: "기본 보상과 조건별 보정 / Base reward and conditional modifiers"),
        new(RuleId.SecondaryReward, "부목표 진급 보상 / Secondary objective promotion points", true, "Strategy.StrategyConfig", "GetSecondaryObjectivesPromotionPoints",
            group: RuleGroup.Growth, unit: PromotionUnit, baseline: "기본 보상과 조건별 보정 / Base reward and conditional modifiers"),
        new(RuleId.RewardWeight, "보상 희귀도 추첨 가중치 / Reward rarity weight", true, "Strategy.StrategyConfig", "ConvertRewardRarityToPickWeight", 1,
            group: RuleGroup.Growth, unit: "가중치 / weight", baseline: "희귀도별 가중치 / Per rarity"),
        new(RuleId.MarketWeight, "암시장 재입고 추첨 가중치 / Market stock rarity weight", true, "BlackMarketConfig", "ConvertItemRarityToPickWeight", 1,
            group: RuleGroup.Economy, unit: "가중치 / weight", baseline: "희귀도별 가중치 / Per rarity"),
        new(RuleId.PromotionCost, "진급 비용 / Promotion cost", true, "Strategy.BaseUnitLeader", "GetPromotionCost", 1,
            group: RuleGroup.Growth, unit: PromotionUnit, baseline: "분대장·계급별 비용 / Per leader and rank"),
        new(RuleId.MarketBuy, "암시장 구매 가격 계수 / Merchant price factor", false,
            group: RuleGroup.Economy, unit: "×", baseline: "거래 시 계산 / At market opening")
    };

    private static readonly Dictionary<string, (string Label, RuleGroup Group)> OperationRules = new()
    {
        ["DeployCostMult"] = ("작전 배율 · 전체 배치 비용 / Operation factor · All deployment costs", RuleGroup.Supply),
        ["DeployCostInfantryMult"] = ("작전 배율 · 보병 배치 비용 / Operation factor · Infantry deployment costs", RuleGroup.Supply),
        ["DeployCostVehicleMult"] = ("작전 배율 · 차량 배치 비용 / Operation factor · Vehicle deployment costs", RuleGroup.Supply),
        ["DeployCostInfantryAccessoryMult"] = ("작전 배율 · 보병 보조 장비 배치 비용 / Operation factor · Infantry accessory costs", RuleGroup.Supply),
        ["DeployCostVehicleAccessoryMult"] = ("작전 배율 · 차량 보조 장비 배치 비용 / Operation factor · Vehicle accessory costs", RuleGroup.Supply),
        ["EnemyArmyPointsMult"] = ("작전 배율 · 적 편성 점수 / Operation factor · Enemy army points", RuleGroup.Enemy),
        ["OperationRatingMult"] = ("작전 배율 · 작전 평가 / Operation factor · Operation rating", RuleGroup.Strategy),
        ["PromotionPointsMult"] = ("작전 배율 · 진급 포인트 보상 / Operation factor · Promotion rewards", RuleGroup.Growth),
        ["OCIPointsMult"] = ("작전 배율 · OCI 부품 보상 / Operation factor · OCI rewards", RuleGroup.Growth),
        ["PlayerRankPointsMult"] = ("작전 배율 · 플레이어 계급 점수 / Operation factor · Player rank points", RuleGroup.Growth)
    };

    // A factor added by a game update still appears under its native name.
    // 게임 업데이트로 추가된 배율은 게임 내부 이름으로 표시합니다.
    private static NumericTarget OperationTarget(string name)
    {
        if (!OperationRules.TryGetValue(name, out var rule))
            rule = ("작전 / " + name, name.StartsWith("DeployCost", StringComparison.Ordinal) ? RuleGroup.Supply : RuleGroup.Strategy);
        return new NumericTarget("Op" + name, rule.Label, false, group: rule.Group, unit: "×", hook: OperationHook);
    }

    internal static readonly NumericTarget[] CampaignTargets = Strategy.Concat(Operation.Values.Select(OperationTarget)).ToArray();
    internal static readonly NumericTarget[] CombatTargets = CombatModifiers.All
        .Select(x => new NumericTarget(x.Key, x.Label, x.Integer, unit: x.Unit))
        .Concat(Behaviors.Select(x => new NumericTarget("AI" + x, "AI / " + x, true, unit: "점수 / score")))
        .ToArray();

    private static readonly Dictionary<string, NumericTarget> CampaignIndex = Index(CampaignTargets);
    private static readonly Dictionary<string, NumericTarget> CombatIndex = Index(CombatTargets);

    // The arrays define UI order. The indexes preserve first-match lookup for validation and summaries.
    // 배열은 UI 순서를 정합니다. 색인은 검사와 요약에서 처음 일치한 항목을 반환하는 방식을 유지합니다.
    private static Dictionary<string, NumericTarget> Index(NumericTarget[] targets)
    {
        var result = new Dictionary<string, NumericTarget>(StringComparer.Ordinal);
        foreach (var target in targets) result.TryAdd(target.Key, target);
        return result;
    }

    internal static NumericTarget Target(string scope, string stat) =>
        (scope == Campaign ? CampaignIndex : CombatIndex).GetValueOrDefault(stat);

    // Rule names and the template fields that share them use the same unit.
    // 규칙과 이름이 같은 템플릿 필드는 단위도 같습니다.
    internal static string Unit(string stat) =>
        (CampaignIndex.GetValueOrDefault(stat) ?? CombatIndex.GetValueOrDefault(stat))?.Unit;

    internal static string Control(string key) => key.StartsWith(CampaignPrefix, StringComparison.Ordinal)
        ? CampaignIndex.GetValueOrDefault(key[CampaignPrefix.Length..])?.Control
        : null;

    internal static bool IsWeight(string key) =>
        key == CampaignPrefix + RuleId.RewardWeight || key == CampaignPrefix + RuleId.MarketWeight;

    internal static bool CanScale(string key) => key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)
        ? TemplateFields.CanScale(key)
        : !key.StartsWith(BlueprintPrefix, StringComparison.Ordinal) && key != CampaignPrefix + RuleId.SquadRescue;

    internal static void Validate(Dictionary<string, NumericEdit> rules)
    {
        if (rules == null) throw new InvalidDataException("Missing numeric rules");
        foreach (var (key, edit) in rules)
        {
            if (edit == null || !Enum.IsDefined(typeof(NumericMode), edit.Mode) || !double.IsFinite(edit.Value))
                throw new InvalidDataException("Invalid numeric edit: " + key);
            if (edit.MinRarity.HasValue || edit.MaxRarity.HasValue)
            {
                if (!IsWeight(key) || edit.MinRarity > edit.MaxRarity ||
                    !float.IsFinite(edit.MinRarity ?? 0) || !float.IsFinite(edit.MaxRarity ?? 0))
                    throw SettingError.For(key, SettingError.RarityRange);
            }
            if (edit.Bands != null)
            {
                if (!IsWeight(key)) throw new InvalidDataException("Unexpected rarity ranges: " + key);
                foreach (var band in edit.Bands)
                {
                    if (band == null || band.Bands != null || band.Mode == NumericMode.Range)
                        throw new InvalidDataException("Invalid rarity range: " + key);
                    Validate(new Dictionary<string, NumericEdit> { [key] = band });
                }
            }
            if (edit.Mode == NumericMode.Range)
            {
                if (key != CampaignPrefix + RuleId.EnemyActivityCount || edit.Maximum is not int upper)
                    throw new InvalidDataException("Invalid numeric range: " + key);
                if (edit.Value != Math.Truncate(edit.Value)) throw SettingError.For(key, SettingError.WholeNumber);
                if (edit.Value < 0) throw SettingError.For(key, SettingError.AtLeast(0));
                if (upper == int.MaxValue) throw SettingError.For(key, SettingError.OutOfRange(0, int.MaxValue - 1));
                if (edit.Value > upper) throw SettingError.For(key, SettingError.MinimumExceeds(edit.Value, upper));
                continue;
            }
            if (edit.Maximum.HasValue) throw new InvalidDataException("Unexpected maximum: " + key);
            if (key.StartsWith(BlueprintPrefix, StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(key[BlueprintPrefix.Length..]) || edit.Mode != NumericMode.Set || edit.Value != 1)
                    throw new InvalidDataException("Invalid OCI blueprint selection: " + key);
                continue;
            }
            if (key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal))
            {
                TemplateFields.Validate(key, edit);
                continue;
            }
            int separator = key.LastIndexOf('.');
            if (separator < 1) throw new InvalidDataException("Missing rule scope: " + key);
            string scope = key[..separator], stat = key[(separator + 1)..];
            if (key.StartsWith(RestockPrefix, StringComparison.Ordinal))
            {
                RestockIndex(key);
                stat = RuleId.RestockPrice;
            }
            if (scope != Campaign && scope != All && !EngineFactions.Contains(scope) &&
                !(scope.StartsWith(FactionPrefix, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(scope[FactionPrefix.Length..])) &&
                !(int.TryParse(scope, out int faction) && faction >= 0 && scope == faction.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                throw new InvalidDataException("Unknown rule scope: " + key);
            var target = Target(scope, stat);
            if (scope == Campaign && stat == RuleId.SquadRescue && edit.Value < 0)
                throw new InvalidDataException("구조 인원은 0 이상입니다 / Rescue count must be nonnegative.");
            if (target == null)
                throw new InvalidDataException("Invalid rule: " + key);
            bool whole = target.Integer && edit.Mode != NumericMode.Percent;
            double max = whole ? int.MaxValue : (double)float.MaxValue;
            double min = edit.Mode == NumericMode.Add ? (target.Integer ? int.MinValue : -max) : 0;
            if (whole && edit.Value != Math.Truncate(edit.Value)) throw SettingError.For(key, SettingError.WholeNumber);
            if (edit.Mode != NumericMode.Add && edit.Value < min) throw SettingError.For(key, SettingError.AtLeast(min));
            if (edit.Value < min || edit.Value > max) throw SettingError.For(key, SettingError.OutOfRange(min, max));
        }
    }
}
