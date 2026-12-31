using Jiangyu.Sdk;

namespace CampaignCustomization.Core;

/// <summary>
/// Reports the loaded assembly version in both DEV and Release builds.
/// DEV와 Release에서 로드한 어셈블리 버전을 기록합니다.
/// </summary>
public sealed class FoundationSystem : JiangyuSystem
{
    public override void OnInit()
    {
        var version = typeof(FoundationSystem).Assembly.GetName().Version;
        Log.Info($"Campaign customization {version} loaded.");
    }
}
