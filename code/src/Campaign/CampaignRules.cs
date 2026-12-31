#if JIANGYU_DEV
using CampaignCustomization.Diagnostics;
#endif
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Jiangyu.Sdk;
using GameCampaign = Jiangyu.Game.Strategy.Campaign;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Coordinates launch, load and teardown hooks without replaying starting grants on load.
/// 시작·불러오기·종료 패치를 조율하며 불러올 때 시작 지급이 반복되지 않도록 합니다.
/// </summary>
internal sealed class CampaignRules
{
    internal const string SupplyKey = CampaignRuleLaunch.SavePrefix + "missionSupplies";
    internal const string ReductionKey = CampaignRuleLaunch.SavePrefix + "authorityReduction";

    internal TemplateSession Templates { get; } = new();
    internal CampaignNumbers Numbers { get; }
    internal BattleRules Battle { get; } = new();
    internal CampaignRuleLaunch Launch { get; }
    internal StartingLeaders Leaders { get; } = new();
    private readonly CampaignLifecycle lifecycle = new();

    internal CampaignRules()
    {
        Numbers = new CampaignNumbers(lifecycle);
        Launch = new CampaignRuleLaunch(lifecycle);
    }

    // Lists the persistent settings of the running campaign for display, including those stored by older versions.
    // Starting grants leave no record here. Returns null without an active campaign.
    // 진행 중인 캠페인에 저장된 지속 설정을 표시용으로 모읍니다. 이전 버전에서 저장한 값도 포함합니다.
    // 시작할 때 한 번 지급한 항목은 기록되지 않으며 활성 캠페인이 없으면 null을 반환합니다.
    internal Dictionary<string, Loadouts.NumericEdit> ActiveRules()
    {
        if (lifecycle.ReadingSave || string.IsNullOrEmpty(StrategyState.Get()?.m_CampaignGuid)) return null;
        var rules = new Dictionary<string, Loadouts.NumericEdit>(Numbers.Current());
        void Stored(string variable, string key, Loadouts.NumericMode mode)
        {
            int encoded = GameCampaign.ConversationVar(variable);
            if (CampaignRuleLaunch.IsEncoded(encoded))
                rules.TryAdd(key, new Loadouts.NumericEdit { Mode = mode, Value = CampaignRuleLaunch.DecodeValue(encoded) });
        }
        Stored(ReductionKey, "HireReduction", Loadouts.NumericMode.Set);
        Stored(SupplyKey, Loadouts.NumericRules.CampaignPrefix + Loadouts.RuleId.MissionSupplies, Loadouts.NumericMode.Set);
        foreach (var stat in Loadouts.CombatModifiers.All)
            Stored(BattleRules.KeyPrefix + stat.Key, Loadouts.NumericRules.All + "." + stat.Key, Loadouts.NumericMode.Percent);
        return rules;
    }

    private void ReleaseCampaign()
    {
        lifecycle.Release();
        Leaders.Clear();
        Battle.Clear();
        Numbers.Clear();
        Templates.Clear();
    }

    internal void ResetCampaign()
    {
        Launch.Clear();
        LaunchNotice.Dismiss();
        ReleaseCampaign();
    }

    internal void Register(CampaignHooks patches)
    {
        const string stateType = "Il2CppMenace.States.StrategyState";
        const string titleType = "Il2CppMenace.UI.Menu.TitleUIScreen";

        // A fresh game carries the approved launch across reset. Loading must discard it.
        // 새 캠페인은 초기화 이후에도 승인된 시작 설정을 유지하고, 불러오기는 이를 폐기합니다.
        patches.Prefix(stateType, "CreateNewGame", 7, info =>
        {
            try
            {
                ReleaseCampaign();
                var creatingState = info.Instance as StrategyState;
                lifecycle.BeginCreation(creatingState);
                Launch.BeginCreation(creatingState, info.Args[1] as GlobalDifficulty);
                Templates.Use(TemplateSession.Creating, Launch.CreationConfig(creatingState)?.Difficulty.Adjustments);
            }
            catch (Exception error)
            {
                Launch.Clear();
                LaunchNotice.Report("템플릿 실패, 지속 규칙·지급 중단 / Template failure, rules and grants skipped", error);
            }
        });
        // The same title screen can overlay a running campaign. Show the editor
        // unmodified template values without discarding that campaign's live rules.
        patches.Prefix(titleType, "OnOpened", 1, info =>
        {
            var state = StrategyState.Get();
            if (state == null)
            {
                // The title screen can reopen after the old state is removed and before
                // the new one exists. Keep the settings of a launch that is still running.
                // 이전 상태가 제거되고 새 상태가 만들어지기 전에 타이틀이 다시 열려도 진행 중인 시작 설정은 유지합니다.
                if (Launch.InProgress) ReleaseCampaign();
                else ResetCampaign();
                return;
            }
            Launch.CancelEditing();
            if (info.Instance is not Il2CppObjectBase screen || !patches.Available("MenuResume")) return;
            lifecycle.OpenMenu(screen);
            Templates.SetMenuOpen(state.m_CampaignGuid, true);
        });
        patches.For("MenuResume").Postfix(titleType, "OnInactive", 0, info =>
        {
            if (info.Instance is not Il2CppObjectBase screen || !lifecycle.CloseMenu(screen)) return;
            Templates.SetMenuOpen(StrategyState.Get()?.m_CampaignGuid, false);
        });
        patches.For(null);
        patches.Postfix(stateType, "OnAdded", 0, info =>
        {
            if (info.Instance is StrategyState state && state.Pointer == StrategyState.Get()?.Pointer)
                RestoreCampaign();
        });
        patches.Prefix(stateType, "OnRemoved", 0, info =>
        {
            if (info.Instance is not StrategyState old || !lifecycle.Accepts(old)) return;
            if (!Launch.Replaces(old))
            {
                bool interrupted = Launch.InProgress;
                Launch.Clear();
                if (interrupted) LaunchNotice.Report("시작 중 다른 캠페인 종료, 시작 설정 중단 / Another campaign closed during launch, start settings skipped");
            }
            ReleaseCampaign();
        });
        patches.Prefix(stateType, "ProcessSaveState", 2, info =>
        {
            if (info.Args[0] is not SaveState save || !save.IsLoading()) return;
            ResetCampaign();
            lifecycle.BeginLoad(info.Instance as StrategyState);
        });
        patches.Postfix(stateType, "ProcessSaveState", 2, info =>
        {
            if (!patches.Available("Templates") || info.Instance is not StrategyState state || !lifecycle.IsBoundTo(state) ||
                info.Args[0] is not SaveState save || !save.IsLoading()) return;
            if (!lifecycle.AttachReader(info.Result as Il2CppObjectBase))
                Log.Warn("Campaign save reader unavailable. Restore on strategy or battle entry.");
        });
        // Operations are read before the conversation variables. Only the matching
        // load (never a save writer) may release the deferred work.
        // Gate reads only once the SDK actually dispatches the matching iterator.
        // Merely constructing an unused reader must not disable every campaign rule.
        const string readerType = stateType + "+_ProcessSaveState_d__113";
        patches.For("Templates").Prefix(readerType, "MoveNext", 0, info =>
        {
            if (info.Instance is Il2CppObjectBase reader) lifecycle.BeginReading(reader);
        });
        patches.Postfix(readerType, "MoveNext", 0, info =>
        {
            if (info.Result is not false || info.Instance is not Il2CppObjectBase reader ||
                !lifecycle.CompleteReading(reader)) return;
            int load = lifecycle.LoadId;
            RestoreCampaign();
            if (lifecycle.AwaitingRestore(load)) Numbers.Coroutines.Start(RestoreWhenActive(load));
        });
        RegisterStartingInventory(patches.For(null));
        RegisterPersistentValues(patches, stateType);
        Numbers.Register(patches);
        Battle.Register(patches, this);
    }

    private void RegisterStartingInventory(CampaignHooks patches)
    {
        patches.Postfix("Il2CppMenace.Strategy.OwnedItems", "Init", 1, info =>
        {
            var state = StrategyState.Get();
            lifecycle.FinishCreation(state);
            CampaignRuleValues values;
            try
            {
                values = Launch.Consume(state, info.Instance as OwnedItems, info.Args[0] as GlobalDifficulty);
            }
            catch (Exception error)
            {
                Launch.Clear();
                LaunchNotice.Report("새 캠페인 불일치, 분대장·지속 규칙·지급 중단 / Campaign mismatch, leaders, rules and grants skipped", error);
                Templates.Clear();
                return;
            }
            if (values.Loadout == null) return;
            bool started = false, reduction = false, numeric = false;
            string stage = "시작 표식 / launch marker";
            try
            {
                if (string.IsNullOrEmpty(state.m_CampaignGuid) || GameCampaign.ConversationVar(LaunchNotice.Key) != 0)
                    throw new InvalidOperationException("Missing campaign ID or existing start marker");
                StartingLeaders.WriteMarker(state, LaunchNotice.Key, LaunchNotice.Started);
                started = true;
                stage = GameTerms.Authority + GameTerms.Text(" 감소", " reduction");
                Store(state, ReductionKey, values.AuthorityReduction);
                reduction = values.AuthorityReduction != 0;
                stage = "수치·템플릿 규칙 / numeric and template rules";
                Numbers.Store(state, values.Loadout.Difficulty.Adjustments);
                numeric = true;
                Templates.BindCreated(state.m_CampaignGuid);
                RestoreDeadlines(state, values.Loadout.Difficulty.Adjustments);
                stage = "시작 지급 준비 / grant setup";
                Leaders.Arm(state, values.Leaders, values.Loadout);
            }
            catch (Exception error)
            {
                Leaders.Clear();
                string keys = string.Join(", ", values.Loadout.Difficulty.Adjustments.Keys);
                Log.Error($"Requested numeric rules ({numeric} confirmed): {keys}");
                string missing = numeric ? "" : string.Join(", ", values.Loadout.Difficulty.Adjustments.Keys.Take(3));
                LaunchNotice.Report($"{stage} 실패 / failed. {GameTerms.Authority} · {GameTerms.Text("저장 확인", "stored")}={reduction}, " +
                    $"수치 단계 / numeric step={numeric} {missing}. 후속 지급 중단 / grants stopped", error);
                if (started) StartingLeaders.MarkFailure(state, LaunchNotice.Key, numeric || reduction ||
                    values.AuthorityReduction != 0 || values.Loadout.Difficulty.Adjustments.Count != 0);
                Numbers.Clear();
                if (!numeric) Templates.Clear();
            }
        });
    }

    private void RegisterPersistentValues(CampaignHooks patches, string stateType)
    {
        // Prefer the numeric rule. Older campaigns may only have the encoded fixed supply value.
        // 수치 규칙을 우선합니다. 이전 캠페인에는 인코딩된 고정 보급량만 있을 수 있습니다.
        patches.For(Loadouts.RuleId.MissionSupplies).Postfix(stateType, "GetMissionSupplies", 1, info =>
        {
            if (info.Instance is not StrategyState state || state.Pointer != StrategyState.Get()?.Pointer) return;
            var operation = state.Operations?.GetCurrentOperation();
            if (operation == null || (info.Args[0] == null && operation.GetCurrentMission() == null)) return;
            if (info.Result is OperationResources supplies && Numbers.Current().GetValueOrDefault(Loadouts.NumericRules.CampaignPrefix + Loadouts.RuleId.MissionSupplies) is Loadouts.NumericEdit edit)
            {
                info.Result = new OperationResources(edit.Integer(supplies.GetAmount()));
                return;
            }
            int encoded = GameCampaign.ConversationVar(SupplyKey);
            if (CampaignRuleLaunch.IsEncoded(encoded)) info.Result = new OperationResources(CampaignRuleLaunch.DecodeValue(encoded));
        });
        patches.For("HireReduction").Postfix(stateType, "CalcMaxAuthority", 1, info =>
        {
            if (info.Instance is not StrategyState state || state.Pointer != StrategyState.Get()?.Pointer) return;
#if JIANGYU_DEV
            CampaignSettingsProbe.ObserveAuthorityResult(info.Result);
#endif
            int encoded = GameCampaign.ConversationVar(ReductionKey);
            if (!CampaignRuleLaunch.IsEncoded(encoded)) return;

            int hired = state.Roster.GetCount(UnitLeaderStatus.Hired);
            info.Result = Loadouts.CampaignLimits.AdjustAuthorityMaximum(Convert.ToInt32(info.Result), hired,
                StrategyConfig.GetDefault().MaxAuthorityChangePerHiredLeader, CampaignRuleLaunch.DecodeValue(encoded));
        });
    }

    // The reader can finish before the loaded strategy becomes the active state.
    // Each load has its own number, so a reset or a same-save reload ends the older wait.
    private System.Collections.IEnumerator RestoreWhenActive(int load)
    {
        while (lifecycle.AwaitingRestore(load))
        {
            yield return null;
            if (lifecycle.AwaitingRestore(load)) RestoreCampaign();
        }
    }

    // Rebind derived state only. Launch.Consume and Leaders.Arm belong to new games.
    internal void RestoreCampaign(Mission battleMission = null)
    {
        if (lifecycle.Stage == CampaignStage.Reading) return;
        var state = StrategyState.Get();
        if (state == null || !lifecycle.Accepts(state) ||
            Launch.CreationConfig(state) != null || string.IsNullOrEmpty(state.m_CampaignGuid)) return;
        bool completingLoad = lifecycle.FinishLoad();
        if (completingLoad) battleMission = null; // Include all loaded operations, even if battle entry came first.
        if (battleMission != null &&
            state.Operations?.GetCurrentOperation()?.GetCurrentMission()?.Pointer != battleMission.Pointer) return;
        var rules = Numbers.Current();
        try { Templates.Use(state.m_CampaignGuid, rules); }
        catch (Exception error) { LaunchNotice.Report("템플릿 복원 실패 / Template restore failed: " + error.Message, error); }
        RestoreDeadlines(state, rules, battleMission);
        try { Battle.Restore(state, rules); }
        catch (Exception error) { LaunchNotice.Report("전투 규칙 복원 실패 / Battle rule restore failed", error); }
        try { Numbers.RefreshMarket(); }
        catch (Exception error) { LaunchNotice.Report("암시장 가격 복원 실패 / Market price restore failed", error); }
        if (completingLoad) LaunchNotice.CheckLoad();
    }

    private void RestoreDeadlines(StrategyState state, Dictionary<string, Loadouts.NumericEdit> rules,
        Mission battleMission = null)
    {
        try
        {
            if (battleMission == null) Numbers.Deadlines.RestoreCampaign(state, rules);
            else ObjectiveDeadlines.Restore(battleMission.Objectives, rules);
        }
        catch (Exception error)
        {
            LaunchNotice.Report("부목표 기한 복원 실패 / Secondary deadline restore failed", error);
        }
    }

    private static void Store(StrategyState state, string key, int encoded)
    {
        if (encoded == 0) return;
        if (GameCampaign.ConversationVar(key) != 0)
            throw new InvalidOperationException("Existing campaign value: " + key);
        StartingLeaders.WriteMarker(state, key, encoded);
    }
}
