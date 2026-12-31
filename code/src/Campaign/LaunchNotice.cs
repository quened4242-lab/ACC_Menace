using Il2CppMenace.UI;
using Jiangyu.Sdk;
using UnityEngine.UIElements;
using GameCampaign = Jiangyu.Game.Strategy.Campaign;

namespace CampaignCustomization.Campaign;

internal static class LaunchNotice
{
    internal const string Key = CampaignRuleLaunch.SavePrefix + "launchStatus";
    internal const int Started = 1, Completed = 2, Failed = 3, Partial = 4;

    private static VisualElement banner;
    private static Label message;
    private const int VisibleDetails = 5;
    private static readonly List<string> details = new();

    internal static void Dismiss()
    {
        details.Clear();
        RemoveBanner();
    }

    private static void RemoveBanner()
    {
        var previous = banner;
        banner = null;
        message = null;
        try { previous?.RemoveFromHierarchy(); }
        catch (Exception error) { Log.Warn("Campaign warning teardown: " + error); }
    }

    internal static void Report(string detail, Exception error = null)
    {
        Log.Error($"Campaign customization: {detail} {error}");
        // Keep earlier problems visible until the banner is dismissed.
        // 안내를 닫을 때까지 앞서 발생한 문제도 함께 표시합니다.
        if (!details.Contains(detail)) details.Add(detail);
        int hidden = Math.Max(0, details.Count - VisibleDetails);
        string text = "캠페인 설정 일부 미적용 / Campaign settings incomplete\n" +
            string.Join("\n", details.Skip(hidden)) +
            (hidden > 0 ? $"\n이전 {hidden}건은 로그 참고 / {hidden} earlier in log" : "") +
            "\n자동 재시도 없음. 로그 확인 후 필요시 새로 시작 / No retry. Check log and restart if needed.";
        try
        {
            // Keep failures visible through the loading screen, including ironman starts.
            var root = UIManager.Get()?.GetPermanentLayersRoot();
            if (root == null) throw new InvalidOperationException("No permanent UI layer");
            if (banner?.parent?.Pointer != root.Pointer)
            {
                RemoveBanner();
                banner = new VisualElement();
                banner.style.position = Position.Absolute;
                banner.style.top = 30;
                banner.style.left = Length.Percent(20);
                banner.style.width = Length.Percent(60);
                banner.style.backgroundColor = new UnityEngine.Color(.19f, .08f, .05f, .98f);
                message = new Label { enableRichText = false };
                message.style.whiteSpace = WhiteSpace.Normal;
                message.style.color = UnityEngine.Color.white;
                message.style.fontSize = 16;
                banner.Add(message);
                banner.Add(CampaignCustomization.UI.SettingsStyle.Button("확인 / Dismiss", Dismiss));
                root.Add(banner);
            }
            message.text = text;
        }
        catch (Exception display)
        {
            Log.Error("Campaign warning UI: " + display);
            try { UIManager.Get()?.ShowNotification(text, true, 45f); }
            catch (Exception fallback) { Log.Error("Campaign notification: " + fallback); }
        }
    }

    internal static void CheckLoad()
    {
        int status = GameCampaign.ConversationVar(Key);
        if (status != 0 && status != Completed)
            Report($"시작 상태 / Start status {status} (1 pending, 3 failed, 4 partial). " +
                $"고용비/장비/후보 Cost/items/pool: {Status("startingHiringCost")}/{Status("startingEquipment")}/{Status("startingHiringPool")} (0 skipped, 2 done)");
    }

    private static int Status(string feature) => GameCampaign.ConversationVar(CampaignRuleLaunch.SavePrefix + feature);
}
