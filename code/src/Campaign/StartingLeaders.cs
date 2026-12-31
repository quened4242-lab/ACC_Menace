using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Il2CppMenace.Tools;
using Il2CppMenace.UI;
using Jiangyu.Sdk;
using GameCampaign = Jiangyu.Game.Strategy.Campaign;
using LeaderCandidates = Il2CppSystem.Collections.Generic.HashSet<Il2CppMenace.Strategy.UnitLeaderTemplate>;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Defers hiring costs, inventory grants and pool expansion until the starting roster is known.
/// 시작 명단이 확정될 때까지 고용비 차감, 장비 지급과 후보 확대를 미룹니다.
/// </summary>
internal sealed class StartingLeaders
{
#if JIANGYU_DEV
    internal static string DescribeRoster(StrategyState state)
    {
        var roster = state.Roster;
        var seen = new HashSet<string>();
        int duplicates = 0;
        foreach (var hired in roster.m_HiredLeaders)
            if (!seen.Add(hired.LeaderTemplate.GetID())) duplicates++;
        foreach (var available in roster.m_HirableLeaders)
            if (!seen.Add(available.GetID())) duplicates++;
        return $"Hired={roster.m_HiredLeaders.Count}, Available={roster.m_HirableLeaders.Count}, " +
            $"MissingCandidates={Loadouts.Catalog.Metadata?.Leaders.Count(row => !seen.Contains(row.Id))}, DuplicateEntries={duplicates}";
    }

#endif
    private StrategyState owner;
    private OwnedItems inventory;
    private string guid;
    private LeaderStartOptions options;
    private Loadouts.StartConfig loadout;
    private bool replacingDialog;

    internal static UnitLeaderTemplate[] ResolveCandidates() =>
        Loadouts.Catalog.Metadata.Leaders.Select(row => Loadouts.GameCatalog.Leader(row.Id)).ToArray();

    internal void Register(CampaignHooks patches)
    {
        const string stateType = "Il2CppMenace.States.StrategyState";
        patches.For("LeaderDialog").Prefix("Il2CppMenace.UI.PickInitialLeadersDialog", "Init", 2, PrepareDialog);
        patches.For("StartingGrants").Postfix(stateType, "CompletePickingInitialLeaders", 0, info =>
        {
            if (info.Instance is StrategyState state && Matches(state) && state.HasPickedInitialLeaders())
                Finish(state);
        });
    }

    internal void Arm(StrategyState state, LeaderStartOptions selected, Loadouts.StartConfig config)
    {
        if (!selected.HasChanges && config?.Equipment.Enabled != true && config?.Leaders.FixedTeam != true &&
            config?.Leaders.PayStartingCosts != true)
        {
            WriteMarker(state, LaunchNotice.Key, LaunchNotice.Completed);
            return;
        }
        owner = state;
        inventory = state.OwnedItems;
        guid = state.m_CampaignGuid;
        options = selected;
        loadout = config;
        if (state.HasPickedInitialLeaders()) Finish(state);
    }

    internal void Clear()
    {
        owner = null;
        inventory = null;
        guid = null;
        options = default;
        loadout = null;
        replacingDialog = false;
    }

    private bool Matches(StrategyState state) => owner != null && state != null &&
        state.Pointer == owner.Pointer && state.Pointer == StrategyState.Get()?.Pointer &&
        state.OwnedItems?.Pointer == inventory?.Pointer && state.m_CampaignGuid == guid;

    private void PrepareDialog(PatchInfo info)
    {
        bool fixedTeam = loadout?.Leaders.FixedTeam == true;
        if (replacingDialog || (!fixedTeam && !options.ChangesDialog) || info.Instance is not PickInitialLeadersDialog dialog ||
            !Matches(StrategyState.Get())) return;
        try
        {
            var choices = (LeaderCandidates)info.Args[1];
            if (fixedTeam)
            {
                choices = new LeaderCandidates();
                foreach (var leader in ResolveCandidates())
                    if (loadout.Leaders.Mode == Loadouts.LeaderMode.All || loadout.Leaders.Selected.Contains(leader.GetID()))
                        choices.Add(leader);
            }
            else if (options.ExpandSelection)
            {
                var pool = new LeaderCandidates();
                var seen = new HashSet<string>();
                foreach (var leader in choices)
                {
                    pool.Add(leader);
                    seen.Add(leader.GetID());
                }
                foreach (var candidate in ResolveCandidates())
                    if (seen.Add(candidate.GetID())) pool.Add(candidate);
                choices = pool;
            }
            int count = fixedTeam ? choices.Count : options.PickCount ?? Convert.ToInt32(info.Args[0]);
            if (count < 1 || count > choices.Count)
                throw new InvalidOperationException($"Pick count {count}, actual pool {choices.Count}.");
            replacingDialog = true;
            info.Skip = true;
            dialog.Init(count, choices);
            Log.Info($"Starting leader dialog: {choices.Count} candidates, pick {count}.");
        }
        catch (Exception error)
        {
            info.Skip = false;
            var state = owner;
            Clear();
            MarkFailure(state, LaunchNotice.Key, true);
            LaunchNotice.Report("분대장 선택 실패, 후속 지급 중단 / Leader setup failed, grants stopped", error);
        }
        finally
        {
            replacingDialog = false;
        }
    }

    private static Func<string> PlanHiringCost(StrategyState state)
    {
        int cost = 0;
        foreach (var hired in state.Roster.m_HiredLeaders)
        {
            int price = hired.LeaderTemplate.HiringCosts;
            if (price < 0) throw new InvalidDataException($"{hired.LeaderTemplate.GetID()} HiringCosts={price} < 0");
            cost = checked(cost + price);
        }
        int before = state.GetVarRaw(StrategyVars.Authority);
        int target = checked(before - cost);
        if (target < 0 || target > state.CalcMaxAuthority(out _))
            throw new InvalidDataException($"{GameTerms.InitialAuthority} {before} − " + GameTerms.Text("고용비", "Hiring costs") +
                $" {cost} = {target} · " + GameTerms.Text("고용 후 허용 범위 초과", "Outside post-hiring limits"));
        return () =>
        {
            if (state.GetVarRaw(StrategyVars.Authority) != before) throw new InvalidOperationException(GameTerms.Authority + GameTerms.Text(" 변경 감지", " changed"));
            state.SetVar(StrategyVars.Authority, target, false, true, false);
            int actual = state.GetVarRaw(StrategyVars.Authority);
            if (actual != target) throw new InvalidOperationException($"{GameTerms.Authority} {before} → {actual} · " + GameTerms.Text("예상", "Expected") + $" {target}");
            Log.Info($"Starting hiring costs: {before} - {cost} = {actual}.");
            return $"{GameTerms.Authority} {before} → {actual}";
        };
    }

    // Persist the start marker before mutating the roster or inventory. Partial work must never be replayed.
    // 명단이나 인벤토리를 바꾸기 전에 시작 표식을 저장합니다. 일부만 적용된 작업도 다시 실행하지 않습니다.
    internal static void WriteMarker(StrategyState state, string key, int value)
    {
        state.SetConversationVarValue(key, value);
        if (GameCampaign.ConversationVar(key) != value)
            throw new InvalidOperationException($"Could not confirm campaign marker {key} = {value}.");
    }

    internal static void MarkFailure(StrategyState state, string key, bool partial)
    {
        try { WriteMarker(state, key, partial ? LaunchNotice.Partial : LaunchNotice.Failed); }
        catch (Exception error) { Log.Error($"Could not mark failure for {key}: {error}"); }
    }

    private static void RunOnce(StrategyState state, string feature, Func<string> apply, List<string> done)
    {
        string key = CampaignRuleLaunch.SavePrefix + feature;
        if (GameCampaign.ConversationVar(key) != 0) throw new InvalidOperationException("Existing marker " + key);
        WriteMarker(state, key, LaunchNotice.Started);
        try
        {
            done.Add(apply());
            WriteMarker(state, key, LaunchNotice.Completed);
        }
        catch
        {
            MarkFailure(state, key, true);
            throw;
        }
    }

    private void Finish(StrategyState state)
    {
        bool expand = options.ExpandHiring;
        var config = loadout;
        Clear();
        var steps = new List<(string Key, Func<string> Apply)>();
        var done = new List<string>();
        string stage = "계획 / plan";
        bool attempted = false;
        try
        {
            if (GameCampaign.ConversationVar(LaunchNotice.Key) != LaunchNotice.Started)
                throw new InvalidOperationException("Launch is no longer pending");
            if (config.Leaders.PayStartingCosts) steps.Add(("startingHiringCost", PlanHiringCost(state)));
            if (config.Equipment.Enabled) steps.Add(("startingEquipment", Loadouts.ItemGrant.Plan(state, config)));
            if (expand) steps.Add(("startingHiringPool", PlanHiringPool(state)));
            foreach (var step in steps)
                if (GameCampaign.ConversationVar(CampaignRuleLaunch.SavePrefix + step.Key) != 0)
                    throw new InvalidOperationException("Prior start action: " + step.Key);
            foreach (var step in steps)
            {
                stage = step.Key;
                attempted = true;
                RunOnce(state, stage, step.Apply, done);
            }
            stage = "완료 기록 / completion marker";
            WriteMarker(state, LaunchNotice.Key, LaunchNotice.Completed);
        }
        catch (Exception error)
        {
            MarkFailure(state, LaunchNotice.Key, attempted);
            LaunchNotice.Report($"처리 / Applied [{string.Join(", ", done)}]. 중단 / Stopped at {stage}: {error.Message}", error);
        }
    }

    private static Func<string> PlanHiringPool(StrategyState state)
    {
        var roster = state.Roster;
        var seen = new HashSet<string>();
        foreach (var hired in roster.m_HiredLeaders) seen.Add(hired.LeaderTemplate.GetID());
        foreach (var candidate in roster.m_HirableLeaders) seen.Add(candidate.GetID());
        var additions = ResolveCandidates().Where(candidate => seen.Add(candidate.GetID())).ToArray();
        return () =>
        {
            int completed = 0;
            foreach (var candidate in additions)
            {
                try
                {
                    roster.AddHirableLeader(candidate, false);
                    if (!roster.m_HirableLeaders.Contains(candidate)) throw new InvalidOperationException("Unconfirmed");
                    completed++;
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException($"후보 / Candidates {completed}/{additions.Length}, ? {candidate.GetID()}", error);
                }
            }
            return $"후보 / Candidates +{completed}";
        };
    }
}
