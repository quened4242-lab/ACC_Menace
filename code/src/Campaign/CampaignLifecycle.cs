using Il2CppInterop.Runtime.InteropTypes;
using Il2CppMenace.States;

namespace CampaignCustomization.Campaign;

// Each launch step may only follow the one before it. EndLaunch returns to None from any step.
// 시작 단계는 바로 앞 단계에서만 넘어갈 수 있습니다. EndLaunch는 어느 단계에서든 None으로 돌아갑니다.
internal enum LaunchStage
{
    None,
    Approved,
    Launching,
    Creating
}

internal enum CampaignStage
{
    None,
    Creating,
    // The save reader exists, but the game has not run it yet.
    // 세이브 읽기 반복자가 만들어졌지만 아직 실행되지 않았습니다.
    Loading,
    Reading,
    // Every value is read. Rules wait until the loaded state becomes active.
    // 값을 모두 읽었으며, 불러온 상태가 활성화되기를 기다립니다.
    ReadComplete,
    Active
}

/// <summary>
/// Owns the progress of a new-game launch and of the bound campaign. A launch can be under way
/// while the previous campaign is still active, so the two are tracked side by side.
/// 새 게임 시작과 연결된 캠페인의 진행 단계를 관리합니다. 이전 캠페인이 활성 상태일 때도
/// 새 게임을 시작할 수 있으므로 두 단계를 나란히 추적합니다.
/// </summary>
internal sealed class CampaignLifecycle
{
    private IntPtr state;
    private IntPtr menuScreen;
    // Retaining the wrapper keeps the native pointer from being reused during the load.
    // 불러오는 동안 네이티브 포인터가 재사용되지 않도록 래퍼를 유지합니다.
    private Il2CppObjectBase reader;

    internal LaunchStage Launch { get; private set; }
    internal CampaignStage Stage { get; private set; }
    internal int LoadId { get; private set; }

    // Campaign variables are incomplete while the reader runs and unbound until the restore.
    // 읽는 동안에는 캠페인 변수가 불완전하고, 복원 전까지는 상태에 연결되지 않습니다.
    internal bool ReadingSave => Stage is CampaignStage.Reading or CampaignStage.ReadComplete;

    internal bool Advance(LaunchStage next)
    {
        if (next == LaunchStage.None || Launch != next - 1) return false;
        Launch = next;
        return true;
    }

    internal void EndLaunch() => Launch = LaunchStage.None;

    // An unbound lifecycle accepts any state, such as a campaign that began without a hook.
    // 연결된 상태가 없으면 패치를 거치지 않고 시작한 캠페인을 포함해 모든 상태를 받아들입니다.
    internal bool Accepts(StrategyState candidate) =>
        state == IntPtr.Zero || (candidate != null && candidate.Pointer == state);

    internal bool IsBoundTo(StrategyState candidate) =>
        state != IntPtr.Zero && candidate != null && candidate.Pointer == state;

    internal void Release()
    {
        Stage = CampaignStage.None;
        state = IntPtr.Zero;
        menuScreen = IntPtr.Zero;
        reader = null;
    }

    internal void BeginCreation(StrategyState created)
    {
        Release();
        if (created == null) return;
        state = created.Pointer;
        Stage = CampaignStage.Creating;
    }

    internal void FinishCreation(StrategyState created)
    {
        if (Stage == CampaignStage.Creating && IsBoundTo(created)) Stage = CampaignStage.Active;
    }

    internal void BeginLoad(StrategyState loaded)
    {
        Release();
        LoadId++;
        if (loaded == null) return;
        state = loaded.Pointer;
        Stage = CampaignStage.Loading;
    }

    internal bool AttachReader(Il2CppObjectBase iterator)
    {
        if (Stage != CampaignStage.Loading) return false;
        reader = iterator;
        if (reader == null) Stage = CampaignStage.Active;
        return reader != null;
    }

    private bool IsReader(Il2CppObjectBase candidate) =>
        reader != null && candidate != null && candidate.Pointer == reader.Pointer;

    internal void BeginReading(Il2CppObjectBase candidate)
    {
        if (Stage == CampaignStage.Loading && IsReader(candidate)) Stage = CampaignStage.Reading;
    }

    internal bool CompleteReading(Il2CppObjectBase candidate)
    {
        if (Stage is not (CampaignStage.Loading or CampaignStage.Reading) || !IsReader(candidate)) return false;
        Stage = CampaignStage.ReadComplete;
        return true;
    }

    internal bool AwaitingRestore(int loadId) => Stage == CampaignStage.ReadComplete && LoadId == loadId;

    internal bool FinishLoad()
    {
        if (Stage != CampaignStage.ReadComplete) return false;
        Stage = CampaignStage.Active;
        reader = null;
        return true;
    }

    internal void OpenMenu(Il2CppObjectBase screen) => menuScreen = screen.Pointer;

    internal bool CloseMenu(Il2CppObjectBase screen)
    {
        if (menuScreen != screen.Pointer) return false;
        menuScreen = IntPtr.Zero;
        return true;
    }
}
