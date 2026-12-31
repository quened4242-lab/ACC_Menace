using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppMenace.Strategy;
using Il2CppMenace.UI.Menu;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Writes resolved starting values to the difficulty object of a single launch.
/// 확정된 시작값을 이번 시작에만 쓰이는 난이도 객체에 기록합니다.
/// </summary>
internal static class DifficultySettings
{
    internal static void Apply(GlobalDifficulty difficulty, StartingAmounts amounts, Loadouts.StartConfig config)
    {
        ApplyAmounts(difficulty, amounts, config);
        if (config != null) ApplyModifiers(difficulty, config);
    }

    private static bool Has(Loadouts.DifficultyOverrides modifiers, string rule) =>
        modifiers.Adjustments.ContainsKey(Loadouts.NumericRules.CampaignPrefix + rule);

    // The rule table names the native control whose frozen value accompanies the rule.
    // 규칙과 함께 고정한 게임 조작부의 값은 규칙 표에 적힌 조작부 이름으로 찾습니다.
    private static int NativeSetting(Loadouts.StartConfig config, string rule) =>
        config.NativeSettings[Loadouts.NumericRules.Target(Loadouts.NumericRules.Campaign, rule).Control];

    private static void ApplyModifiers(GlobalDifficulty difficulty, Loadouts.StartConfig config)
    {
        if (config.Rules.AuthorityBaseMaximum is int cap) difficulty.BaseMaxAuthority = cap;
        var modifiers = config.Difficulty;
        if (Has(modifiers, Loadouts.RuleId.EnemyActivityCount))
            difficulty.EnemyActivitiesAmount = (EnemyActivitiesAmount)NativeSetting(config, Loadouts.RuleId.EnemyActivityCount);
        if (Has(modifiers, Loadouts.RuleId.LootableCount)) difficulty.LimitedLootableEnemies = true;
        if (modifiers.Adjustments.TryGetValue(Loadouts.NumericRules.CampaignPrefix + Loadouts.RuleId.SquadRescue, out var rescue))
            difficulty.SquaddieRescueMode = rescue.Mode == Loadouts.NumericMode.Set
                ? SquaddieRescueMode.None
                : (SquaddieRescueMode)NativeSetting(config, Loadouts.RuleId.SquadRescue);
        if (Has(modifiers, Loadouts.RuleId.RestockPrice))
            difficulty.CheapBlackMarketRestock = NativeSetting(config, Loadouts.RuleId.RestockPrice) != 0;
        if (Has(modifiers, Loadouts.RuleId.MagazineCapacity))
            difficulty.LargerMagazines = NativeSetting(config, Loadouts.RuleId.MagazineCapacity) != 0;
        if (modifiers.LootChanceBonus is int chance) difficulty.LootDropChanceBonus = chance;
        if (modifiers.MinimumLootPercent is int loot) difficulty.MinLootPct = loot;
        if (modifiers.PlayerBaseSupplies is int supplies) difficulty.PlayerBaseSupplies = supplies;
        if (modifiers.EnemyBasePoints is int enemies) difficulty.EnemyArmyPoints = enemies;
        if (modifiers.EnemySoftStart.HasValue || modifiers.EnemySoftEnd.HasValue)
        {
            var softCap = difficulty.EnemyArmyPointsSoftCap;
            difficulty.EnemyArmyPointsSoftCap = new UnityEngine.Vector2Int(modifiers.EnemySoftStart ?? softCap.x,
                modifiers.EnemySoftEnd ?? softCap.y);
        }
        if (modifiers.DeploymentPercent.Count > 0)
        {
            // Keep the template array intact when changing a single campaign's slot costs.
            // 한 캠페인의 슬롯 비용을 변경할 때 원본 템플릿 배열을 보존합니다.
            var original = difficulty.ItemsDeployCostMult;
            var copy = new Il2CppStructArray<float>(original.Length);
            for (int i = 0; i < original.Length; i++)
                copy[i] = original[i];
            foreach (var (slot, percent) in modifiers.DeploymentPercent)
                copy[(int)Enum.Parse<Il2CppMenace.Items.ItemSlot>(slot)] = percent / 100f;
            difficulty.ItemsDeployCostMult = copy;
        }
        if (modifiers.PlayerSupplyPercent is float player) difficulty.PlayerSupplyMult = player / 100f;
        if (modifiers.EnemySupplyPercent is float enemy) difficulty.EnemyArmyPointsMult = enemy / 100f;
        // The resale slider uses 25 percent for a native trade multiplier of one.
        // 재판매 슬라이더의 25%는 게임의 거래 배율 1에 해당합니다.
        const float NeutralResalePercent = 25f;
        if (modifiers.ResalePercent is float resale) difficulty.PlayerItemsTradeValueMult = resale / NeutralResalePercent;
    }

    private static void ApplyAmounts(GlobalDifficulty difficulty, StartingAmounts amounts, Loadouts.StartConfig config)
    {
        var authority = config?.Resources.GetValueOrDefault("Authority");
        var intel = config?.Resources.GetValueOrDefault("Intelligence");
        bool changeAuthority = authority != null && authority.Mode != Loadouts.ValueMode.Keep;
        bool changeIntel = intel != null && intel.Mode != Loadouts.ValueMode.Keep;
        if (amounts.Promotion.HasValue || amounts.Oci.HasValue || changeAuthority || changeIntel || config?.Difficulty.DemotionRefund != null || config?.Difficulty.OciRefund != null || config?.Difficulty.OperationTimeoutBonus != null)
        {
            var source = difficulty.InitialStrategyVars;
            int points = (int)StrategyVars.PromotionPoints;
            int oci = (int)StrategyVars.OciComponents;
            if (source == null || source.Length <= Math.Max(points, oci))
                throw new InvalidOperationException("Missing starting resource slots.");
            // Replace the launch array without changing the difficulty template used by the next draft.
            // 다음 초안이 사용할 난이도 템플릿을 변경하지 않도록 이번 시작용 배열만 교체합니다.
            var copy = new Il2CppStructArray<int>(source.Length);
            for (int i = 0; i < source.Length; i++)
                copy[i] = source[i];
            if (amounts.Promotion.HasValue) copy[points] = amounts.Promotion.Value;
            if (amounts.Oci.HasValue) copy[oci] = amounts.Oci.Value;
            if (changeAuthority) copy[(int)StrategyVars.Authority] = authority.Calculate(source[(int)StrategyVars.Authority]);
            if (changeIntel) copy[(int)StrategyVars.Intelligence] = intel.Value;
            if (config?.Difficulty.DemotionRefund is int demotion) copy[(int)StrategyVars.DemoteRefundPercentage] = demotion;
            if (config?.Difficulty.OciRefund is int ociRefund) copy[(int)StrategyVars.OciRefundPercentage] = ociRefund;
            if (config?.Difficulty.OperationTimeoutBonus is int timeout) copy[(int)StrategyVars.OperationsTimeoutBonus] = timeout;
            difficulty.InitialStrategyVars = copy;
        }
        if (amounts.Capacity.HasValue) difficulty.InitialMaxSquaddies = amounts.Capacity.Value;
        if (amounts.Personnel.HasValue) difficulty.InitialSquaddies = amounts.Personnel.Value;
    }
}
