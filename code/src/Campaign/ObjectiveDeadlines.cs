using CampaignCustomization.Loadouts;
using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Il2CppMenace.Tactical.Objectives;
using Jiangyu.Sdk;

namespace CampaignCustomization.Campaign;

// Objective instances can be created before the save reader reaches the campaign variables.
// 로드 중에는 캠페인 규칙보다 임무 목표가 먼저 만들어질 수 있다.
internal sealed class ObjectiveDeadlines
{
    private const string Finish = NumericRules.CampaignPrefix + RuleId.BlitzRounds;
    private const string Primary = NumericRules.CampaignPrefix + RuleId.BlitzPrimaryRounds;
    private const string Namespace = "Il2CppMenace.Tactical.Objectives.";

    private readonly List<(Objective Objective, ObjectiveConfig Source)> deferred = new();

    internal void Clear() => deferred.Clear();

    internal void Register(CampaignHooks patches, CampaignNumbers numbers)
    {
        void Created(PatchInfo info)
        {
            if (info.Instance is not ObjectiveConfig source || info.Result is not Objective objective) return;
            if (numbers.ReadingSave)
            {
                deferred.Add((objective, source));
                return;
            }
            Apply(objective, source, numbers.Current(), created: true);
        }
        patches.For(RuleId.BlitzRounds).Postfix(Namespace + "BlitzConfig", "CreateObjective", 0, Created);
        patches.For(RuleId.BlitzPrimaryRounds).Postfix(Namespace + "BlitzPrimaryObjectivesConfig", "CreateObjective", 0, Created);
        patches.For("ObjectiveRefresh").Prefix(Namespace + "ObjectiveManager", "OnMissionStarted", 0, info =>
        {
            if (info.Instance is ObjectiveManager manager) Restore(manager, numbers.Current());
        });
    }

    internal void RestoreCampaign(StrategyState state, Dictionary<string, NumericEdit> rules)
    {
        // A restored mission may not yet be in the operation's list. Use its captured
        // factory input only while both still belong to this load and the config is intact.
        try
        {
            if (!Enabled(rules)) return;
            foreach (var (objective, source) in deferred)
                Apply(objective, source, rules);
        }
        finally { deferred.Clear(); }
        if (state.Operations == null) return;
        var current = state.Operations.GetCurrentOperation();
        void RestoreOperation(Operation operation)
        {
            var missions = operation?.m_Missions;
            if (missions == null) return;
            for (int i = 0; i < missions.Count; i++)
                Restore(missions[i]?.Objectives, rules);
        }
        RestoreOperation(current);
        var available = state.Operations.m_AvailableOperations;
        if (available == null) return;
        for (int i = 0; i < available.Count; i++)
            if (available[i]?.Pointer != current?.Pointer) RestoreOperation(available[i]);
    }

    private static bool Enabled(Dictionary<string, NumericEdit> rules) =>
        rules.ContainsKey(Finish) || rules.ContainsKey(Primary);

    internal static void Restore(ObjectiveManager manager, Dictionary<string, NumericEdit> rules)
    {
        if (manager == null || !Enabled(rules)) return;
        var groups = manager.m_ObjectiveGroups;
        if (groups == null) return;
        foreach (var group in groups)
        {
            var originals = group?.m_Config?.Objectives;
            var objectives = group?.m_Objectives;
            if (originals == null || objectives == null) continue;
            foreach (var objective in objectives)
            {
                var config = objective?.m_Config;
                if (config == null) continue;
                // Only the unchanged group reference needs replacing. A copy already carries
                // this mod's deadline or another mod's changes. Never use it as an Add/Scale base.
                foreach (var original in originals)
                {
                    if (original?.Pointer != config.Pointer) continue;
                    Apply(objective, original, rules);
                    break;
                }
            }
        }
    }

    private static void Apply(Objective objective, ObjectiveConfig source, Dictionary<string, NumericEdit> rules,
        bool created = false)
    {
        if (objective.m_Config?.Pointer != source.Pointer) return;
        // Both GetRoundLimit implementations read the derived config. Leave an already
        // replaced reference alone even when the base reference still points at the original.
        bool CanUpdate(ObjectiveConfig current) => current?.Pointer == source.Pointer &&
            (created || (!objective.IsCompleted() && !objective.IsFailed()));
        if (rules.TryGetValue(Finish, out var finish) &&
            source.TryCast<BlitzConfig>() is { } mission &&
            objective.TryCast<Blitz>() is { } blitz && CanUpdate(blitz.m_Config))
        {
            int limit = finish.Integer(mission.RoundLimit);
            if (limit == mission.RoundLimit) return;
            var copy = mission.MemberwiseClone().Cast<BlitzConfig>();
            copy.RoundLimit = limit;
            objective.m_Config = copy;
            blitz.m_Config = copy;
        }
        else if (rules.TryGetValue(Primary, out var primary) &&
            source.TryCast<BlitzPrimaryObjectivesConfig>() is { } goals &&
            objective.TryCast<BlitzPrimaryObjectives>() is { } timed && CanUpdate(timed.m_Config))
        {
            int limit = primary.Integer(goals.RoundLimit);
            if (limit == goals.RoundLimit) return;
            var copy = goals.MemberwiseClone().Cast<BlitzPrimaryObjectivesConfig>();
            copy.RoundLimit = limit;
            objective.m_Config = copy;
            timed.m_Config = copy;
        }
    }
}
