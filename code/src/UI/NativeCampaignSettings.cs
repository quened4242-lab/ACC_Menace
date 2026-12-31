using CampaignCustomization.Campaign;
using Il2CppMenace.Strategy;
using Il2CppMenace.UI.Menu;
using Jiangyu.Sdk;

namespace CampaignCustomization.UI;

/// <summary>
/// Owns the editor and patch lifecycle for a single native new-game window.
/// 게임의 새 게임 창 하나에 연결된 편집기와 패치의 생명주기를 관리합니다.
/// </summary>
public sealed class NativeCampaignSettings : JiangyuSystem
{
    private const string WindowType = "Il2CppMenace.UI.Menu.NewGameWindow";
    private NativeOptionPages optionPages;
    private StartingIntelligenceEditor intelligence;
    private CampaignRuleEditor rulesEditor;
    private StartingAmountsEditor startingEditor;
    private LoadoutEditor loadoutEditor;
    private NativeDifficultyPreset nativePreset;
    private readonly CampaignRules rules = new();
    private bool rulesReady;
    private CampaignHooks hooks;
    private string unavailable;
    private IntPtr ownerWindow;
    private IntPtr ownerScreen;
    private IntPtr closingWindow;

    /// <summary>
    /// Register launch guards before the dependent leader hooks. Generated callback names depend on the game version.
    /// 분대장 패치가 의존하는 시작 보호 절차를 먼저 등록합니다. 생성된 콜백 이름은 게임 버전에 따라 달라집니다.
    /// </summary>
    public override void OnInit()
    {
        // The native toggle calls refresh only on its ON branch. Observe both boundaries.
        // 게임 토글은 켤 때만 갱신하므로 켜기와 끄기 양쪽을 관찰합니다.
        hooks = new CampaignHooks(Context.Patches);
        rules.Numbers.Coroutines = Context.Coroutines;
        try
        {
            hooks.Postfix(WindowType, "ApplySelectedDifficultyTemplateToElements", 0, info => Sync(info, true));
            hooks.Postfix(WindowType, "__ctor_b__36_8", 1, info => Sync(info, false));
            hooks.Postfix(WindowType, "CreateGlobalDifficultyObject", 0, ApplyStartingValues);
            // OpenWindow may construct the next editor before closing the previous
            // window on the same screen. Only dispose the window actually closed.
            const string title = "Il2CppMenace.UI.Menu.TitleUIScreen";
            hooks.Prefix(title, "TryCloseOpenWindow", 1, info =>
            {
                if (info.Instance is TitleUIScreen screen && screen.Pointer == ownerScreen)
                    closingWindow = screen.GetOpenWindow()?.Pointer ?? IntPtr.Zero;
            });
            hooks.Postfix(title, "TryCloseOpenWindow", 1, info =>
            {
                if (info.Instance is not TitleUIScreen screen || screen.Pointer != ownerScreen) return;
                var closed = closingWindow;
                closingWindow = IntPtr.Zero;
                if (info.Result is true && closed != IntPtr.Zero && closed == ownerWindow)
                    EndEditing();
            });
            hooks.Prefix(WindowType, "PickSaveGameNameWhenRequired", 0, info => ValidateStart(info, false));
            hooks.For("Ironman").Prefix(WindowType, "_ShowPickIronManSaveGameDialog_b__46_0", 1, info => ValidateStart(info, true));
            hooks.For(null).Postfix(WindowType, "ExecNewGame", 1, info => rules.Launch.BeginLaunch(info.Instance as NewGameWindow, info.Result != null));
            rules.Register(hooks);
            rules.Leaders.Register(hooks);
            rulesReady = true;
        }
        catch (Exception error)
        {
            unavailable = "모드 설정 비활성화 / Custom settings disabled: " + error.Message;
            Log.Error(unavailable);
        }
    }

    private void ValidateStart(PatchInfo info, bool ironmanNameConfirmed)
    {
        if (info.Instance is not NewGameWindow window || window.Pointer != ownerWindow) return;
        rules.Launch.Clear();
        if (!window.m_CustomizeDifficultyToggle.GetValue()) return;

        if (ironmanNameConfirmed && string.IsNullOrWhiteSpace(info.Args[0]?.ToString()))
            return;
        if (loadoutEditor == null) return;
        CampaignRuleValues snapshot;
        Loadouts.StartConfig started;
        try
        {
            snapshot = loadoutEditor.CaptureSettings();
            // Preparation resolves values in the snapshot, so keep the settings as they were entered.
            // 시작 준비 과정에서 스냅샷의 값이 확정되므로 입력한 상태의 설정을 따로 남깁니다.
            started = Loadouts.ConfigJson.Clone(snapshot.Loadout);
            LaunchPreparation.Prepare(window, snapshot, hooks, nativePreset);
        }
        catch (Exception error)
        {
            info.Skip = true;
            loadoutEditor.ShowError(error);
            return;
        }
        bool confirmed = ironmanNameConfirmed || !window.m_IronmanToggle.GetValue();
        rules.Launch.Approve(window, snapshot, confirmed && snapshot.Loadout.HasChanges);
        if (confirmed) loadoutEditor.SaveStarted(started);
    }

    private void Sync(PatchInfo info, bool presetApplied)
    {
        try
        {
            if (info.Instance is not NewGameWindow window) return;
            var toggle = window.m_CustomizeDifficultyToggle;
            var host = toggle?.parent;
            if (host == null) return;
            rules.Launch.CancelEditing();
            if (ownerWindow != window.Pointer)
            {
                EndEditing();
                ownerWindow = window.Pointer;
                ownerScreen = window.m_Screen.Pointer;
            }
            if (!toggle.GetValue())
            {
                DetachControls();
                return;
            }

            if (!rulesReady)
            {
                if (unavailable != null)
                {
                    Il2CppMenace.UI.UIManager.Get()?.ShowNotification(unavailable, true, 25f);
                    unavailable = null;
                }
                return;
            }
            if (nativePreset == null)
                nativePreset = new NativeDifficultyPreset(window);
            else if (presetApplied)
                nativePreset.RememberBaseline();
            intelligence ??= new StartingIntelligenceEditor();
            startingEditor ??= new StartingAmountsEditor(window, nativePreset);
            rulesEditor ??= new CampaignRuleEditor(nativePreset);
            bool existingEditor = loadoutEditor != null;
            if (loadoutEditor == null)
            {
                optionPages = new NativeOptionPages(window);
                try
                {
                    loadoutEditor = new LoadoutEditor(CapturePreset, RestorePreset, rulesEditor,
                        startingEditor, intelligence, optionPages, nativePreset, hooks,
                        values => LaunchPreparation.Prepare(window, values, hooks, nativePreset), rules.ActiveRules);
                    if (hooks.Summary.Length != 0)
                    {
                        var reason = new UnityEngine.UIElements.Label("사용 불가 / Unavailable\n" + hooks.Summary);
                        reason.style.whiteSpace = UnityEngine.UIElements.WhiteSpace.Normal;
                        loadoutEditor.Root.Insert(0, reason);
                    }
                }
                catch
                {
                    optionPages.Dispose();
                    optionPages = null;
                    throw;
                }
            }
            if (loadoutEditor.Root.parent == null)
            {
                int index = host.IndexOf(toggle) + 1;
                if (index < host.childCount && host[index].ClassListContains("settings-warning-label")) index++;
                host.Insert(index, loadoutEditor.Root);
            }
            if (presetApplied && existingEditor) loadoutEditor.RefreshNative();
        }
        catch (Exception error)
        {
            Log.Warn("New-game controls unavailable: " + error);
        }
    }

    private CampaignRuleValues CapturePreset(Loadouts.StartConfig config)
    {
        var amounts = startingEditor.Capture(config);
        var values = rulesEditor.Capture(config, amounts);
        nativePreset.Capture(config);
        config.Resources["Intelligence"] = intelligence.Option();
        return values;
    }

    private void RestorePreset(Loadouts.StartConfig config)
    {
        var intelligenceOption = config.Resources.GetValueOrDefault("Intelligence");
        StartingIntelligenceEditor.ResolvePreset(intelligenceOption);
        nativePreset.Restore(config);
        intelligence.Restore(intelligenceOption);
        startingEditor.Restore(config);
        rulesEditor.Restore(config);
    }

    private void ApplyStartingValues(PatchInfo info)
    {
        try
        {
            if (info.Instance is not NewGameWindow window || info.Result is not GlobalDifficulty difficulty) return;
            var amounts = rules.Launch.BindDifficulty(window, difficulty, out var config);
            DifficultySettings.Apply(difficulty, amounts, config);
        }
        catch (Exception error)
        {
            rules.Launch.Clear();
            LaunchNotice.Report("시작값 실패, 규칙·지급 중단 / Starting values incomplete, rules and grants skipped", error);
        }
    }

    private void DetachControls()
    {
        if (loadoutEditor?.Root.parent != null) loadoutEditor.Root.RemoveFromHierarchy();
    }

    private void EndEditing()
    {
        loadoutEditor?.SaveDraft();
        DetachControls();
        rules.Launch.CancelEditing();
        loadoutEditor?.Dispose();
        rulesEditor?.Dispose();
        rulesEditor = null;
        startingEditor?.Dispose();
        startingEditor = null;
        loadoutEditor = null;
        nativePreset = null;
        intelligence?.Dispose();
        intelligence = null;
        optionPages?.Dispose();
        optionPages = null;
        ownerWindow = IntPtr.Zero;
        ownerScreen = IntPtr.Zero;
        closingWindow = IntPtr.Zero;
    }

    public override void OnUnload()
    {
        try
        {
            rules.ResetCampaign();
        }
        finally
        {
            EndEditing();
        }
    }
}
