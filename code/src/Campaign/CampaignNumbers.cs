using System.Text;
using CampaignCustomization.Loadouts;
using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Jiangyu.Sdk;
using MarketScreen = Il2CppMenace.UI.Strategy.BlackMarketUIScreen;
using GameCampaign = Jiangyu.Game.Strategy.Campaign;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Stores numeric edits in the campaign and adjusts values at their native calculation sites.
/// 캠페인에 수치 설정을 저장하고 게임이 해당 값을 계산하는 지점에서 조정합니다.
/// </summary>
internal sealed class CampaignNumbers(CampaignLifecycle lifecycle)
{
    private const string Prefix = "mod.campaign_customization.v2.numeric.";
    private const string LengthKey = Prefix + "length";
    private static readonly System.Text.Json.JsonSerializerOptions Compact = new(ConfigJson.Options) { WriteIndented = false };
    private const int WordSize = sizeof(int);
    private static readonly Dictionary<OperationPropertyMultType, string> OperationKeys = BuildOperationKeys();
    private static readonly Dictionary<string, NumericEdit> Empty = new();
    private string owner;
    private IntPtr statePointer;
    private Dictionary<string, NumericEdit> cached;
    private MarketScreen pendingMarket;
    private bool marketWaiting;
    internal bool ReadingSave => lifecycle.ReadingSave;
    internal ObjectiveDeadlines Deadlines { get; } = new();

    private Action restoreActivity;
    private int generationDepth;
    private CampaignHooks hooks;
    internal IModCoroutines Coroutines { get; set; }
    private object generation;

    // IModPatches has no finalizer. Recover abandoned synchronous scopes on the next frame.
    private System.Collections.IEnumerator RecoverGeneration(object token)
    {
        yield return null;
        if (generation != token) yield break;
        generationDepth = 0;
        RestoreActivity();
        Log.Warn("Recovered unfinished GenerateMissions scope.");
    }

    private static Dictionary<OperationPropertyMultType, string> BuildOperationKeys()
    {
        var keys = new Dictionary<OperationPropertyMultType, string>();
        foreach (var (type, name) in NumericRules.Operation)
            keys.Add(type, NumericRules.CampaignPrefix + "Op" + name);
        return keys;
    }

    internal void Clear()
    {
        generationDepth = 0;
        RestoreActivity();
        owner = null;
        cached = null;
        statePointer = IntPtr.Zero;
        pendingMarket = null;
        marketWaiting = false;
        Deadlines.Clear();
    }

    private void RestoreActivity()
    {
        var restore = restoreActivity;
        generation = null;
        restoreActivity = null;
        try { restore?.Invoke(); }
        catch (Exception error) { Log.Error("Activity restoration: " + error); }
    }

    private static UnityEngine.Vector2Int AdjustActivity(NumericEdit edit, UnityEngine.Vector2Int native)
    {
        var (min, max) = edit.ActivityRange(native.x, native.y);
        return new UnityEngine.Vector2Int(min, max);
    }

    // Only the outer call owns the temporary range. A failed prefix may never reach its postfix.
    // 최외곽 호출만 임시 범위를 관리합니다. 전처리 실패 시 후처리가 실행되지 않을 수 있습니다.
    private void BeginGeneration(PatchInfo info)
    {
        if (generationDepth++ != 0) return;
        try
        {
            if (info.Instance is Operation operation &&
                Find(NumericRules.CampaignPrefix + RuleId.EnemyActivityCount) is NumericEdit edit)
            {
                generation = new object();
                Coroutines.Start(RecoverGeneration(generation));
                ApplyActivityRange(operation, edit);
            }
            else generationDepth = 0;
        }
        catch
        {
            generationDepth = 0;
            RestoreActivity();
            throw;
        }
    }

    // Let GenerateMissions roll the adjusted range to preserve the game's random number sequence.
    // 게임의 난수 순서를 유지하도록 조정한 범위에서 GenerateMissions가 직접 추첨하게 합니다.
    private void ApplyActivityRange(Operation operation, NumericEdit edit)
    {
        var duration = operation.m_Duration;
        var difficulty = StrategyState.Get()?.GetGlobalDifficulty();
        if (duration == null || difficulty == null) return;
        var tier = difficulty.EnemyActivitiesAmount;
        var original = duration.GetEnemyActivitiesAmountRange(tier);
        var adjusted = AdjustActivity(edit, original);
        if (adjusted.x == original.x && adjusted.y == original.y) return;
        // None and Max use constants. Temporarily route those rolls through Normal.
        // None과 Max는 상수를 사용하므로 추첨 중에만 Normal 범위를 거치게 합니다.
        var slot = tier is EnemyActivitiesAmount.Few or EnemyActivitiesAmount.Many ? tier : EnemyActivitiesAmount.Normal;
        UnityEngine.Vector2Int Read() => slot switch {
            EnemyActivitiesAmount.Few => duration.m_FewEnemyActivities,
            EnemyActivitiesAmount.Many => duration.m_ManyEnemyActivities,
            _ => duration.m_NormalEnemyActivities
        };
        var before = Read();
        void Write(UnityEngine.Vector2Int range)
        {
            if (slot == EnemyActivitiesAmount.Few)
                duration.m_FewEnemyActivities = range;
            else if (slot == EnemyActivitiesAmount.Many)
                duration.m_ManyEnemyActivities = range;
            else
                duration.m_NormalEnemyActivities = range;
        }
        restoreActivity = () =>
        {
            try
            {
                if (slot != tier && difficulty.EnemyActivitiesAmount == slot) difficulty.EnemyActivitiesAmount = tier;
            }
            catch (Exception error) { Log.Error("Activity tier restore: " + error); }
            if (duration != null)
            {
                var current = Read();
                if (current.x == adjusted.x && current.y == adjusted.y) Write(before);
            }
        };
        Write(adjusted);
        if (slot != tier) difficulty.EnemyActivitiesAmount = slot;
    }

    internal void Store(StrategyState state, Dictionary<string, NumericEdit> rules)
    {
        if (rules == null || rules.Count == 0) return;
        byte[] bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(rules, Compact);
        if (GameCampaign.ConversationVar(LengthKey) != 0)
            throw new InvalidOperationException("Campaign numeric rules are already committed");
        // Publish the length last. A partial record cannot become active.
        // 일부만 기록된 규칙이 적용되지 않도록 길이를 마지막에 씁니다.
        for (long offset = 0; offset < bytes.Length; offset += WordSize)
        {
            int word = 0;
            for (int j = 0; j < WordSize && offset + j < bytes.Length; j++)
                word |= bytes[offset + j] << (8 * j);
            string key = Prefix + offset;
            state.SetConversationVarValue(key, word);
            if (GameCampaign.ConversationVar(key) != word)
                throw new InvalidOperationException("Incomplete numeric rule write at " + offset);
        }
        if (GameCampaign.ConversationVar(LengthKey) != 0)
            throw new InvalidOperationException("Unexpected numeric record during write");
        state.SetConversationVarValue(LengthKey, bytes.Length);
        if (GameCampaign.ConversationVar(LengthKey) != bytes.Length)
            throw new InvalidOperationException("Campaign numeric record was not committed");
        Clear();
    }

    /// <summary>
    /// Reuse decoded rules only while both campaign ID and native strategy state match.
    /// 캠페인 ID와 네이티브 전략 상태가 모두 일치할 때만 해석한 규칙을 재사용합니다.
    /// </summary>
    internal Dictionary<string, NumericEdit> Current()
    {
        // Loading writes the conversation variables in stages. Do not cache an incomplete
        // record or validate its references against the outgoing campaign.
        if (ReadingSave) return Empty;
        var state = StrategyState.Get();
        string guid = state?.m_CampaignGuid;
        if (string.IsNullOrEmpty(guid)) return Empty;
        if (cached != null && owner == guid && statePointer == state.Pointer) return cached;
        int length = GameCampaign.ConversationVar(LengthKey);
        if (length == 0) return Empty;

        // Remember a failed read for this state so frequently called patches do not retry or log repeatedly.
        // 자주 호출되는 패치에서 읽기와 오류 로그를 반복하지 않도록 이 상태의 읽기 실패도 기억합니다.
        owner = guid;
        statePointer = state.Pointer;
        cached = Empty;
        try
        {
            var rules = ReadRules(length);
            GameCatalog.RestoreRules(rules, key => LaunchNotice.Report("누락 규칙 / Skipped rule: " + key));
            foreach (string key in rules.Keys.ToArray())
            {
                if (hooks?.Missing(key) == null) continue;
                rules.Remove(key);
                LaunchNotice.Report("규칙 연결 누락 / Unavailable hook: " + key);
            }
            cached = rules;
        }
        catch (Exception error)
        {
            LaunchNotice.Report("수치 규칙 읽기 실패 / Numeric rules unavailable", error);
        }
        return cached;
    }

    // Read little-endian words incrementally. A missing word is zero, which UTF-8 JSON cannot contain.
    // 리틀 엔디언 워드를 순차적으로 읽습니다. 누락된 워드의 값인 0은 UTF-8 JSON에 나타날 수 없습니다.
    private static Dictionary<string, NumericEdit> ReadRules(int length)
    {
        if (length < 0) throw new InvalidDataException("Invalid campaign numeric record size");
        using var bytes = new MemoryStream();
        for (long offset = 0; offset < length; offset += WordSize)
        {
            int word = GameCampaign.ConversationVar(Prefix + offset);
            if (word == 0) throw new InvalidDataException("Incomplete numeric record");
            for (int j = 0; j < WordSize && offset + j < length; j++)
                bytes.WriteByte((byte)(word >> (8 * j)));
        }
        string json = Encoding.UTF8.GetString(bytes.GetBuffer(), 0, length);
        return ConfigJson.Read<Dictionary<string, NumericEdit>>(json);
    }

    private NumericEdit Find(string fullKey) => Current().GetValueOrDefault(fullKey);

    internal void Register(CampaignHooks patches)
    {
        hooks = patches;
        RegisterRestock(patches.For(RuleId.RestockPrice));
        RegisterMissionResults(patches);
        Deadlines.Register(patches, this);
        RegisterUnlocksAndSkills(patches);
        RegisterOperations(patches.For(RuleId.EnemyActivityCount));
        RegisterMarketPrices(patches.For(RuleId.MarketBuy));
    }

    private void RegisterRestock(CampaignHooks patches)
    {
        patches.Postfix("Il2CppMenace.Items.TokenTemplate", "GetTradeValue", 0, info =>
        {
            if (info.Instance is not Il2CppMenace.Items.TokenTemplate token || token.GetID() != NumericRules.RestockToken ||
                info.Result is not int price) return;
            var rules = Current();
            if (rules.Count == 0) return;
            var edit = rules.GetValueOrDefault(NumericRules.CampaignPrefix + RuleId.RestockPrice);
            var state = StrategyState.Get();
            var prices = token.m_TradeValues;
            if (prices != null && prices.Length > 0 && state?.BlackMarket != null)
            {
                int stage = state.GetGlobalDifficulty()?.CheapBlackMarketRestock == true
                    ? 0
                    : Math.Clamp(state.BlackMarket.GetRestocksSinceLastOperation(), 0, prices.Length - 1);
                edit = rules.GetValueOrDefault(NumericRules.RestockKey(stage)) ?? edit;
            }
            if (edit != null) info.Result = edit.Integer(price);
        });
    }

    private void RegisterMissionResults(CampaignHooks patches)
    {
        patches.For(RuleId.LootableCount).Postfix("Il2CppMenace.Tools.BalancingCurve", "Evaluate", 1, info =>
        {
            if (info.Instance is not Il2CppMenace.Tools.BalancingCurve curve || info.Result is not float amount ||
                curve.Pointer != StrategyConfig.GetDefault()?.CampaignProgressConfig?.MaxLootableEnemies?.Pointer) return;
            if (Find(NumericRules.CampaignPrefix + RuleId.LootableCount) is NumericEdit edit) info.Result = edit.Single(amount);
        });
        patches.For(RuleId.SquadRescue).Postfix("Il2CppMenace.Strategy.Squaddies", "OnMissionEnd", 2, info =>
        {
            if (Find(NumericRules.CampaignPrefix + RuleId.SquadRescue) is not NumericEdit edit || edit.Value <= 0 ||
                info.Args[1] is not Il2CppSystem.Collections.Generic.List<BaseUnitLeader> leaders) return;
            foreach (var leader in leaders)
            {
                var stats = leader?.m_Statistics;
                var downed = stats?.m_LastMissionDownedSquaddieIds;
                var wounded = stats?.m_LastMissionWoundedSquaddieIds;
                if (downed == null || wounded == null) continue;
                // Collect IDs before TrackSquaddieWounded can modify the mission lists.
                // TrackSquaddieWounded가 임무 목록을 변경할 수 있으므로 먼저 ID를 수집합니다.
                var pending = new List<int>();
                int count = downed.Count;
                for (int i = 0; i < count && pending.Count < edit.Value; i++)
                {
                    int id = downed[i];
                    if (!wounded.Contains(id) && !pending.Contains(id)) pending.Add(id);
                }
                foreach (int id in pending)
                    stats.TrackSquaddieWounded(id);
            }
        });
    }

    private void RegisterUnlocksAndSkills(CampaignHooks patches)
    {
        // Grant installation access without consuming a reward in the faction's unlock history.
        // 팩션 보상은 자체 해금 이력을 사용하므로 시작 설계도는 신뢰 보상을 소모하지 않고 설치 권한만 부여합니다.
        patches.For("Blueprints").Postfix("Il2CppMenace.Strategy.ShipUpgradeTemplate", "IsUnlocked", 0, info =>
        {
            if (info.Result is not false || info.Instance is not ShipUpgradeTemplate upgrade ||
                !GameCatalog.IsFactionBlueprint(upgrade) ||
                !Current().ContainsKey(NumericRules.BlueprintPrefix + upgrade.GetID())) return;
            var state = StrategyState.Get();
            var faction = state?.StoryFactions?.GetFaction(upgrade.UnlockedByFaction);
            if (faction != null && faction.GetStatus() != StoryFactionStatus.Destroyed &&
                state.ShipUpgrades != null && !state.ShipUpgrades.IsLockedByGameEffects(upgrade))
                info.Result = true;
        });
        patches.For(NumericRules.SkillHook).Postfix("Il2CppMenace.Tactical.Skills.SkillTemplate", "GetModifiedSkillUsesAmount", 4, info =>
        {
            if (info.Instance is not Il2CppMenace.Tactical.Skills.SkillTemplate skill ||
                !skill.IsLimitedUses || info.Result is not int capacity) return;
            string key = skill.UsesDisplayTemplate?.name switch {
                "skill_uses_display.ammo" => NumericRules.CampaignPrefix + RuleId.MagazineCapacity,
                "skill_uses_display.charges" => NumericRules.CampaignPrefix + RuleId.ChargeCapacity,
                "skill_uses_display.heat" => NumericRules.CampaignPrefix + RuleId.HeatCapacity,
                _ => null
            };
            if (key != null && Find(key) is NumericEdit edit)
                info.Result = edit.Integer(capacity);
        });
    }

    private void RegisterOperations(CampaignHooks patches)
    {
        patches.Prefix("Il2CppMenace.Strategy.Operation", "GenerateMissions", 1, BeginGeneration);
        patches.Postfix("Il2CppMenace.Strategy.Operation", "GenerateMissions", 1,
            _ =>
            {
                if (generationDepth > 0 && --generationDepth == 0) RestoreActivity();
            });
        patches.Postfix("Il2CppMenace.Strategy.OperationDurationTemplate", "GetEnemyActivitiesAmountRange", 1, info =>
        {
            if (generationDepth == 0 && restoreActivity == null && info.Result is UnityEngine.Vector2Int range &&
                Find(NumericRules.CampaignPrefix + RuleId.EnemyActivityCount) is NumericEdit edit) info.Result = AdjustActivity(edit, range);
        });
        foreach (var target in NumericRules.Strategy)
        {
            if (target.Type == null) continue;
            string fullKey = NumericRules.CampaignPrefix + target.Key;
            patches.For(target.Key).Postfix("Il2CppMenace." + target.Type, target.Method, target.Args, info =>
            {
                var rule = Find(fullKey);
                if (rule == null) return;
                if (rule.HasRarity)
                {
                    if (info.Args[0] is not float rarity) return;
                    rule = rule.ForRarity(rarity);
                    if (rule == null) return;
                }
                if (info.Result is int n)
                    info.Result = rule.Integer(n);
                else if (info.Result is float f)
                    info.Result = rule.Single(f);
            });
        }
        patches.For(NumericRules.OperationHook).Postfix("Il2CppMenace.Strategy.OperationProperties", "GetClamped", 1, info =>
        {
            if (!OperationKeys.TryGetValue((OperationPropertyMultType)Convert.ToInt32(info.Args[0]), out var key)) return;
            if (info.Result is float f && Find(key) is NumericEdit edit) info.Result = edit.Single(f);
        });
    }

    private void RegisterMarketPrices(CampaignHooks patches)
    {
        // OnOpened initializes the screen's merchant factor before its first UpdateWindow.
        // OnOpened에서 첫 UpdateWindow 호출 전에 상인 가격 계수가 초기화됩니다.
        patches.Prefix("Il2CppMenace.UI.Strategy.BlackMarketUIScreen", "OnOpened", 1, info =>
        {
            pendingMarket = info.Instance as MarketScreen;
            marketWaiting = false;
        });
        patches.Prefix("Il2CppMenace.UI.Strategy.BlackMarketUIScreen", "UpdateWindow", 0, info =>
        {
            if (info.Instance is not MarketScreen screen || screen.Pointer != pendingMarket?.Pointer) return;
            if (ReadingSave)
            {
                marketWaiting = true;
                return;
            }
            pendingMarket = null;
            marketWaiting = false;
            if (Find(NumericRules.CampaignPrefix + RuleId.MarketBuy) is NumericEdit edit)
                screen.m_MerchantItemsValueMult = edit.Single(screen.m_MerchantItemsValueMult);
        });
    }

    internal void RefreshMarket()
    {
        // Only refresh a screen whose first update was deferred. Its prefix consumes the
        // pending handle before applying an additive or percentage modifier.
        if (!marketWaiting || pendingMarket == null || ReadingSave) return;
        marketWaiting = false;
        if (pendingMarket.IsActiveScreen()) pendingMarket.UpdateWindow();
        else pendingMarket = null;
    }
}
