using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Jiangyu.Sdk;

namespace CampaignCustomization.Diagnostics;

/// <summary>
/// Exposes DEV diagnostics by method name. Keep the public signatures stable for bridge callers.
/// 메서드 이름으로 DEV 진단 기능을 제공합니다. 브리지 호출과 호환되도록 공개 시그니처를 유지합니다.
/// </summary>
[DevVerb]
public static class CampaignSettingsProbe
{
    public static string TemplateField(string type, string id, string field)
    {
        // Use the editor's field aliases and vector components for the same persisted key.
        // 같은 저장 키에 대해 편집기와 동일한 필드 별칭 및 벡터 성분을 사용합니다.
        Loadouts.TemplateFields.Parse(Loadouts.TemplateFields.Key(type, id, field));
        var api = Loadouts.TemplateAccess.For(type);
        var target = api.Resolve(id) ?? throw new InvalidDataException("Template unavailable: " + id);
        string kind = Loadouts.TemplateFields.Catalog[type][field];
        var value = Loadouts.TemplateAccess.ReadValue(target, field, kind)
            ?? throw new InvalidDataException("Missing property: " + field);
        return $"{type}/{id}/{field}={value}; listed={api.Ids().Contains(id)}";
    }

    private static StrategyState CurrentState() =>
        StrategyState.Get() ?? throw new InvalidOperationException("Open a test campaign first.");

    [ThreadStatic]
    private static Action<object> authorityObserver;

    internal static void ObserveAuthorityResult(object result) => authorityObserver?.Invoke(result);

    // Read the stored base independently of the effective cap after hiring.
    // 고용 후의 실제 상한과 구분하기 위해 저장된 기본 상한을 직접 읽습니다.
    public static int BaseMaxAuthority()
    {
        var difficulty = StrategyState.Get()?.GetGlobalDifficulty() ?? throw new InvalidOperationException("Open a test campaign before reading its difficulty.");
        return difficulty.BaseMaxAuthority;
    }

    public static string AuthorityMaximum()
    {
        var state = CurrentState();
        int? beforeRule = null;
        authorityObserver = result => beforeRule = Convert.ToInt32(result);
        try
        {
            int maximum = state.CalcMaxAuthority(out int beforeHiring);
            int hired = state.Roster.GetCount(UnitLeaderStatus.Hired);
            int nativeChange = StrategyConfig.GetDefault().MaxAuthorityChangePerHiredLeader;
            return $"BeforeRule={beforeRule?.ToString() ?? "unobserved"}, NativeChange={nativeChange}, " +
                $"BeforeHiringOut={beforeHiring}, Hired={hired}, Maximum={maximum}";
        }
        finally
        {
            authorityObserver = null;
        }
    }

    public static int MissionSupplies()
    {
        var state = CurrentState();
        return state.GetMissionSupplies(null).GetAmount();
    }

    public static string StartingLeaderRoster()
    {
        var state = CurrentState();
        return Campaign.StartingLeaders.DescribeRoster(state);
    }

    public static string DifficultyModifiers()
    {
        var state = CurrentState();
        var d = state.GetGlobalDifficulty();
        var slots = d.ItemsDeployCostMult;
        return $"Base supplies={d.PlayerBaseSupplies}, player={d.PlayerSupplyMult}, base enemy={d.EnemyArmyPoints}, " +
            $"enemy={d.EnemyArmyPointsMult}, soft cap={d.EnemyArmyPointsSoftCap}, resale={d.PlayerItemsTradeValueMult}, " +
            $"refunds={state.GetVarRaw(StrategyVars.DemoteRefundPercentage)}/{state.GetVarRaw(StrategyVars.OciRefundPercentage)}, " +
            $"deployment=[{string.Join(", ", slots.ToArray())}], loot={d.LootDropChanceBonus}/{d.MinLootPct}, " +
            $"operation timeout bonus={state.GetVarRaw(StrategyVars.OperationsTimeoutBonus)}";
    }

    public static string StartingAmounts()
    {
        var state = CurrentState();
        var difficulty = state.GetGlobalDifficulty();
        var vars = difficulty.InitialStrategyVars;
        return $"Promotion={vars[(int)StrategyVars.PromotionPoints]}/{state.GetVarRaw(StrategyVars.PromotionPoints)}, " +
            $"OCI={vars[(int)StrategyVars.OciComponents]}/{state.GetVarRaw(StrategyVars.OciComponents)}, " +
            $"Personnel={difficulty.InitialSquaddies}/{state.Squaddies.m_AliveSquaddies.Count}, " +
            $"Capacity={difficulty.InitialMaxSquaddies}/{state.CalcMaxSquaddies()}";
    }
}
