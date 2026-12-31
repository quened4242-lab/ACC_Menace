using Il2CppMenace.Tools;

namespace CampaignCustomization.Loadouts;

/// <summary>
/// Resolves template IDs against the active content, including records supplied by other mods.
/// 다른 모드가 추가한 항목을 포함해 활성 콘텐츠에서 템플릿 ID를 찾습니다.
/// </summary>
internal interface ITemplateAccess
{
    string[] Ids(IEnumerable<string> fallback = null);
    object Resolve(string id);
}

internal sealed class Access<T> : ITemplateAccess
    where T : DataTemplate
{
    internal static readonly Access<T> Instance = new();
    public string[] Ids(IEnumerable<string> fallback = null)
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        // GetAll initializes the type cache. Mods can add lookup IDs without replacing the bulk array.
        // GetAll로 유형별 캐시를 초기화합니다. 다른 모드가 전체 배열을 바꾸지 않고 조회용 맵에만 ID를 추가할 수도 있습니다.
        try
        {
            var collection = DataTemplateLoader.GetAll<T>();
            var loader = DataTemplateLoader.GetSingleton();
            var type = Il2CppInterop.Runtime.Il2CppType.Of<T>();
            if (loader.m_TemplateArrays.TryGetValue(type, out var records) && records != null)
            {
                foreach (var item in records)
                    if (item != null && !item.m_IsGarbage && !string.IsNullOrEmpty(item.GetID())) ids.Add(item.GetID());
            }
            else if (collection != null)
            {
                var items = collection.Cast<Il2CppSystem.Collections.Generic.IEnumerable<T>>().GetEnumerator();
                var iterator = items.Cast<Il2CppSystem.Collections.IEnumerator>();
                while (iterator.MoveNext())
                {
                    var item = items.Current;
                    if (item != null && !item.m_IsGarbage && !string.IsNullOrEmpty(item.GetID())) ids.Add(item.GetID());
                }
            }
        }
        catch (Exception error)
        {
            Jiangyu.Sdk.Log.Warn($"{typeof(T).Name}: template collection unavailable: {error.Message}");
        }
        try
        {
            var maps = DataTemplateLoader.GetSingleton()?.m_TemplateMaps;
            if (maps != null && maps.TryGetValue(Il2CppInterop.Runtime.Il2CppType.Of<T>(), out var map) && map != null)
                foreach (var id in map.Keys)
                    if (!string.IsNullOrEmpty(id)) ids.Add(id);
        }
        catch (Exception error)
        {
            Jiangyu.Sdk.Log.Warn($"{typeof(T).Name}: template lookup map unavailable: {error.Message}");
        }
        if (ids.Count == 0)
        {
            ids.UnionWith(TemplateAccess.KnownIds.Value.GetValueOrDefault(typeof(T).Name) ?? Array.Empty<string>());
            if (fallback != null) ids.UnionWith(fallback);
            ids.RemoveWhere(id => Resolve(id) == null);
        }
        return ids.ToArray();
    }

    public object Resolve(string id)
    {
        var record = DataTemplateLoader.Get<T>(id, false);
        return record == null || record.m_IsGarbage ? null : record;
    }
}

/// <summary>
/// Maps supported record types to their native lookup and checks field types before editing.
/// 지원하는 자료 유형을 게임의 조회 경로에 연결하고 편집 전 필드 형식을 확인합니다.
/// </summary>
internal static class TemplateAccess
{
    internal static readonly Lazy<Dictionary<string, string[]>> KnownIds = new(() =>
        ConfigJson.ReadResource<Dictionary<string, string[]>>("template-ids.json"));

    // Cache only managed interop metadata. Template instances can change when a campaign is loaded.
    // 관리형 인터롭 메타데이터만 캐시합니다. 캠페인을 불러올 때 템플릿 인스턴스가 바뀔 수 있습니다.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Type, string Key, string Kind), System.Reflection.PropertyInfo> properties = new();

    internal static System.Reflection.PropertyInfo Property(object target, string key, string kind)
    {
        if (target == null) return null;
        var identity = (Type: target.GetType(), Key: key, Kind: kind);
        if (properties.TryGetValue(identity, out var cached)) return cached;
        var result = ResolveProperty(identity.Type, key, kind);
        if (result != null) properties.TryAdd(identity, result);
        return result;
    }

    private static System.Reflection.PropertyInfo ResolveProperty(Type type, string key, string kind)
    {
        if (key.EndsWith(".x") || key.EndsWith(".y"))
        {
            var vector = type.GetProperty(key[..^2]);
            return vector?.CanRead == true && vector.CanWrite && vector.PropertyType == typeof(UnityEngine.Vector2Int) ? vector : null;
        }
        // Try the requested spelling first, then its IL2CPP field alias.
        // 요청된 이름을 우선 조회하고 이어서 IL2CPP 필드 별칭을 확인합니다.
        System.Reflection.PropertyInfo Match(string name)
        {
            var property = type.GetProperty(name);
            return property?.CanWrite == true && property.CanRead && property.PropertyType.FullName == kind
                ? property
                : null;
        }
        return Match(key) ?? Match(key.StartsWith("m_", StringComparison.Ordinal) ? key[2..] : "m_" + key);
    }

    internal static object ReadValue(object target, string key, string kind)
    {
        var value = Property(target, key, kind)?.GetValue(target);
        return value is UnityEngine.Vector2Int range ? (key.EndsWith(".x") ? range.x : range.y) : value;
    }

    // GetPromotionCost follows StrategyConfig.UnitRanks, including ranks supplied by mods.
    // 진급 비용 계산은 모드가 추가한 계급을 포함한 StrategyConfig.UnitRanks를 사용합니다.
    private sealed class UnitRanks : ITemplateAccess
    {
        internal static readonly UnitRanks Instance = new();

        private static IEnumerable<Il2CppMenace.Strategy.UnitRankTemplate> Active()
        {
            var ranks = Il2CppMenace.Strategy.StrategyConfig.GetDefault()?.UnitRanks;
            if (ranks == null) yield break;
            for (int i = 0; i < ranks.Length; i++)
            {
                var rank = ranks[i];
                if (rank != null && !rank.m_IsGarbage && !string.IsNullOrEmpty(rank.GetID())) yield return rank;
            }
        }

        public string[] Ids(IEnumerable<string> fallback = null) => Active().Select(r => r.GetID()).Distinct().ToArray();

        public object Resolve(string id) => Active().FirstOrDefault(r => r.GetID() == id);
    }

    private sealed class AiWeights : ITemplateAccess
    {
        internal static readonly AiWeights Instance = new();
        public string[] Ids(IEnumerable<string> fallback = null) => new[] { "ai_config" };

        public object Resolve(string id) => id == "ai_config" ? Il2CppMenace.Tactical.AI.AIConfig.WEIGHTS : null;
    }

    internal static ITemplateAccess For(string type) => type switch {
        "ArmyTemplate" => Access<Il2CppMenace.Strategy.ArmyTemplate>.Instance,
        "EnemyAssetTemplate" => Access<Il2CppMenace.Strategy.EnemyAssetTemplate>.Instance,
        "CommodityTemplate" => Access<Il2CppMenace.Items.CommodityTemplate>.Instance,
        "ModularVehicleWeaponTemplate" => Access<Il2CppMenace.Strategy.ModularVehicleWeaponTemplate>.Instance,
        "EnemyActivityTemplate" => Access<Il2CppMenace.Strategy.EnemyActivityTemplate>.Instance,
        "AIWeightsTemplate" => AiWeights.Instance,
        "StrategyConfig" => Access<Il2CppMenace.Strategy.StrategyConfig>.Instance,
        "MissionEnemyDifficultyTemplate" => Access<Il2CppMenace.Strategy.MissionEnemyDifficultyTemplate>.Instance,
        "MissionTypeDifficultyTemplate" => Access<Il2CppMenace.Strategy.MissionTypeDifficultyTemplate>.Instance,
        "OperationTemplate" => Access<Il2CppMenace.Strategy.OperationTemplate>.Instance,
        "OperationDurationTemplate" => Access<Il2CppMenace.Strategy.OperationDurationTemplate>.Instance,
        "BlackMarketConfig" => Access<Il2CppMenace.BlackMarketConfig>.Instance,
        "RewardTableTemplate" => Access<Il2CppMenace.Strategy.RewardTableTemplate>.Instance,
        "FactionTemplate" => Access<Il2CppMenace.Strategy.FactionTemplate>.Instance,
        "StoryFactionTemplate" => Access<Il2CppMenace.Strategy.StoryFactionTemplate>.Instance,
        "CampaignProgressConfig" => Access<Il2CppMenace.Strategy.CampaignProgressConfig>.Instance,
        "SquaddiesConfig" => Access<Il2CppMenace.SquaddiesConfig>.Instance,
        "GenericMissionTemplate" => Access<Il2CppMenace.Strategy.Missions.GenericMissionTemplate>.Instance,
        "StrategicAssetTemplate" => Access<Il2CppMenace.Strategy.StrategicAssetTemplate>.Instance,
        "ShipUpgradeTemplate" => Access<Il2CppMenace.Strategy.ShipUpgradeTemplate>.Instance,
        "EmotionalStatesConfig" => Access<Il2CppMenace.Strategy.EmotionalStatesConfig>.Instance,
        "WeaponTemplate" => Access<Il2CppMenace.Items.WeaponTemplate>.Instance,
        "ArmorTemplate" => Access<Il2CppMenace.Items.ArmorTemplate>.Instance,
        "EntityTemplate" => Access<Il2CppMenace.Tactical.EntityTemplate>.Instance,
        "SkillTemplate" => Access<Il2CppMenace.Tactical.Skills.SkillTemplate>.Instance,
        "UnitLeaderTemplate" => Access<Il2CppMenace.Strategy.UnitLeaderTemplate>.Instance,
        "UnitRankTemplate" => UnitRanks.Instance,
        "VehicleItemTemplate" => Access<Il2CppMenace.Items.VehicleItemTemplate>.Instance,
        "AccessoryTemplate" => Access<Il2CppMenace.Items.AccessoryTemplate>.Instance,
        "BiomeTemplate" => Access<Il2CppMenace.Strategy.BiomeTemplate>.Instance,
        _ => throw new InvalidDataException("Unknown template class: " + type)
    };
}
