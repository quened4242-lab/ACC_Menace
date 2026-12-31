using CampaignCustomization.Campaign;
using Il2CppMenace.Strategy;
using Il2CppMenace.UI.Menu;

namespace CampaignCustomization.UI;

/// <summary>
/// Resolves and checks the launch copy before the game starts creating a campaign.
/// 게임이 캠페인을 만들기 전에 시작용 사본의 값을 확정하고 검사합니다.
/// </summary>
internal static class LaunchPreparation
{
    internal static void Prepare(NewGameWindow window, CampaignRuleValues snapshot, CampaignHooks hooks, NativeDifficultyPreset nativePreset)
    {
        // Resolve additive inputs on the launch copy. Presets must retain their original mode and offset.
        // 가산값은 시작용 사본에서만 계산합니다. 프리셋에는 원래 방식과 증감량이 남아야 합니다.
        var config = snapshot.Loadout;
        if (!config.HasChanges) return;
        hooks.Require(config, window.m_IronmanToggle.GetValue());
        Loadouts.StartLimits.CheckPersonnel(snapshot.Starting.Personnel ?? 0);
        var estimate = Loadouts.Catalog.Estimate(config);
        Loadouts.StartLimits.CheckInventory(estimate.Objects, estimate.Vehicles);
        if (config.Resources.TryGetValue("Authority", out var initialAuthority) && initialAuthority.Mode == Loadouts.ValueMode.Add)
            config.Resources["Authority"] = new Loadouts.ResourceOption { Mode = Loadouts.ValueMode.Set,
                Value = initialAuthority.Calculate(nativePreset.Default("InitialAuthoritySlider")) };
        if (config.Resources.TryGetValue("Intelligence", out var intel) && intel.Mode != Loadouts.ValueMode.Keep)
            config.Resources["Intelligence"] = new Loadouts.ResourceOption { Mode = Loadouts.ValueMode.Set,
                Value = StartingIntelligenceEditor.ResolvePreset(intel) };
        if (config.Personnel.Mode == Loadouts.ValueMode.Add && snapshot.Starting.Personnel.HasValue)
            config.Personnel = new Loadouts.ResourceOption { Mode = Loadouts.ValueMode.Set, Value = snapshot.Starting.Personnel.Value };
        nativePreset.FreezeDefaults(config);
        Loadouts.GameCatalog.Preflight(config);
        var native = window.CreateGlobalDifficultyObject();
        if (native == null || native.InitialStrategyVars == null)
            throw new InvalidDataException("초기 자원 배열 누락 / Missing starting resources");
        foreach (var slot in new[] { StrategyVars.Authority, StrategyVars.Intelligence, StrategyVars.PromotionPoints,
            StrategyVars.OciComponents, StrategyVars.DemoteRefundPercentage, StrategyVars.OciRefundPercentage, StrategyVars.OperationsTimeoutBonus })
            if ((int)slot < 0 || (int)slot >= native.InitialStrategyVars.Length)
                throw new InvalidDataException($"초기 자원 슬롯 누락 · {slot} / Missing starting slot · {slot}");
        var modifiers = config.Difficulty;
        if ((modifiers.EnemySoftStart.HasValue || modifiers.EnemySoftEnd.HasValue) &&
            (modifiers.EnemySoftStart ?? native.EnemyArmyPointsSoftCap.x) >= (modifiers.EnemySoftEnd ?? native.EnemyArmyPointsSoftCap.y))
            throw new InvalidDataException("적 소프트캡 시작은 끝보다 작아야 합니다 / Enemy soft cap start must be below its end");
        if (modifiers.DeploymentPercent.Count > 0 &&
            (native.ItemsDeployCostMult == null || native.ItemsDeployCostMult.Length < (int)Il2CppMenace.Items.ItemSlot.COUNT))
            throw new InvalidDataException("Missing deployment cost slots");
        Loadouts.GameCatalog.Forecast(config, native).RequireValid();
        if (config.Resources.TryGetValue("Authority", out var start) && start.Mode != Loadouts.ValueMode.Keep)
            Loadouts.Catalog.CheckResource("Authority", start.Calculate(native.InitialStrategyVars[(int)StrategyVars.Authority]));
    }
}
