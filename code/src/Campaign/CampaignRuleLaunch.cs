using System.Globalization;
using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Il2CppMenace.UI.Menu;

namespace CampaignCustomization.Campaign;

internal readonly struct LeaderStartOptions
{
    internal bool ExpandSelection { get; }
    internal int? PickCount { get; }
    internal bool ExpandHiring { get; }
    internal bool ChangesDialog => ExpandSelection || PickCount.HasValue;
    internal bool HasChanges => ChangesDialog || ExpandHiring;

    internal LeaderStartOptions(bool expandSelection, int? pickCount, bool expandHiring)
    {
        ExpandSelection = expandSelection;
        PickCount = pickCount;
        ExpandHiring = expandHiring;
    }

    internal static bool TryRead(bool expand, string text, bool hiring, int poolSize, out LeaderStartOptions options)
    {
        int? count = null;
        options = default;
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ||
                n < 1 || n > poolSize) return false;
            count = n;
        }
        options = new LeaderStartOptions(expand, count, hiring);
        return true;
    }
}

internal readonly struct CampaignRuleValues
{
    internal int AuthorityReduction { get; }
    internal StartingAmounts Starting { get; }
    internal LeaderStartOptions Leaders { get; }
    internal Loadouts.StartConfig Loadout { get; }

    internal CampaignRuleValues(int authorityReduction, StartingAmounts starting = default,
        LeaderStartOptions leaders = default, Loadouts.StartConfig loadout = null)
    {
        AuthorityReduction = authorityReduction;
        Starting = starting;
        Leaders = leaders;
        Loadout = loadout;
    }
}

/// <summary>
/// Tracks one approved new game from its window through difficulty creation to inventory initialization.
/// 승인된 새 게임 하나를 창에서 난이도 생성과 인벤토리 초기화까지 추적합니다.
/// </summary>
internal sealed class CampaignRuleLaunch(CampaignLifecycle lifecycle)
{
    internal const string SavePrefix = "mod.campaign_customization.v1.";

    // Retain the wrappers while matching their native identities across coroutine steps.
    // 코루틴 단계 사이에 래퍼를 유지하고 네이티브 포인터로 동일한 객체인지 확인합니다.
    private NewGameWindow window;
    private StrategyState outgoing;
    private GlobalDifficulty difficulty;
    private StrategyState creating;
    private CampaignRuleValues pending;

    // Zero means absent. The maximum input uses the only negative marker recognized by v1 saves.
    // 0은 미설정입니다. 최댓값은 v1 저장 형식에서 허용하는 유일한 음수 표식으로 기록합니다.
    internal static int EncodeValue(int value) => value == int.MaxValue ? int.MinValue : checked(value + 1);

    internal static int DecodeValue(int encoded) => encoded == int.MinValue ? int.MaxValue : checked(encoded - 1);
    internal static bool IsEncoded(int encoded) => encoded > 0 || encoded == int.MinValue;

    internal void Clear()
    {
        lifecycle.EndLaunch();
        window = null;
        outgoing = null;
        difficulty = null;
        creating = null;
        pending = default;
    }

    internal void Approve(NewGameWindow source, CampaignRuleValues values, bool confirmed)
    {
        Clear();
        if (!confirmed || values.Loadout == null || !lifecycle.Advance(LaunchStage.Approved)) return;
        window = source;
        pending = values;
    }

    internal void CancelEditing()
    {
        // Closing during a real launch may precede the coroutine's difficulty construction.
        // 실제 시작 절차에서는 코루틴이 난이도를 생성하기 전에 창이 닫힐 수 있습니다.
        if (lifecycle.Launch == LaunchStage.Approved) Clear();
    }

    internal void BeginLaunch(NewGameWindow source, bool iteratorCreated)
    {
        if (lifecycle.Launch != LaunchStage.Approved || source?.Pointer != window.Pointer) return;
        if (!iteratorCreated || !lifecycle.Advance(LaunchStage.Launching))
        {
            Clear();
            return;
        }
        LaunchNotice.Dismiss();
        outgoing = StrategyState.Get();
    }

    // The coroutine has started but has not reached CreateNewGame yet.
    // 코루틴이 시작되었지만 아직 CreateNewGame에 도달하지 않은 상태입니다.
    internal bool InProgress => lifecycle.Launch == LaunchStage.Launching;

    // ExecNewGame removes the old state before it constructs the new difficulty.
    // Only a confirmed launch from that particular campaign can cross its teardown.
    internal bool Replaces(StrategyState state) =>
        InProgress && outgoing != null && outgoing.Pointer == state?.Pointer;

    internal StartingAmounts BindDifficulty(NewGameWindow source, GlobalDifficulty result, out Loadouts.StartConfig config)
    {
        config = null;
        if (!InProgress || source.Pointer != window.Pointer) return default;
        difficulty = result.IsCustomized ? result : null;
        if (difficulty == null)
        {
            Clear();
            LaunchNotice.Report("사용자 난이도 생성 실패 / Custom difficulty unavailable, settings skipped");
            return default;
        }
        config = pending.Loadout;
        return pending.Starting;
    }

    internal void BeginCreation(StrategyState state, GlobalDifficulty argument)
    {
        if (!InProgress || state == null || difficulty == null || argument?.Pointer != difficulty.Pointer ||
            !lifecycle.Advance(LaunchStage.Creating))
        {
            bool expected = InProgress;
            Clear();
            if (expected) LaunchNotice.Report("시작 난이도 불일치 / Difficulty mismatch, persistent rules and grants skipped");
            return;
        }
        window = null;
        outgoing = null;
        creating = state;
    }

    internal Loadouts.StartConfig CreationConfig(StrategyState state) =>
        lifecycle.Launch == LaunchStage.Creating && state?.Pointer == creating.Pointer ? pending.Loadout : null;

    // Consume only the inventory bound to this launch, before any callback can re-enter.
    // 콜백이 다시 진입하기 전에 이번 시작 절차에 연결된 인벤토리에서만 확정값을 소비합니다.
    internal CampaignRuleValues Consume(StrategyState current, OwnedItems inventory, GlobalDifficulty argument)
    {
        if (lifecycle.Launch != LaunchStage.Creating || inventory == null || inventory.Pointer != creating.OwnedItems?.Pointer) return default;
        bool matches = current?.Pointer == creating.Pointer && argument?.Pointer == difficulty.Pointer;
        var result = pending;
        Clear();
        if (!matches)
            throw new InvalidOperationException("New campaign state or difficulty changed during inventory initialization.");
        return result;
    }
}
