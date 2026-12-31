using System.Globalization;
using AmountMode = CampaignCustomization.Loadouts.ValueMode;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Carries resolved starting values. A missing value leaves the corresponding native setting intact.
/// 계산된 시작 수치를 전달합니다. 값이 없으면 해당 게임 설정을 유지합니다.
/// </summary>
internal readonly struct StartingAmounts
{
    internal int? Promotion { get; }
    internal int? Oci { get; }
    internal int? Personnel { get; }
    internal int? Capacity { get; }

    internal StartingAmounts(int? promotion, int? oci, int? personnel, int? capacity)
    {
        Promotion = promotion;
        Oci = oci;
        Personnel = personnel;
        Capacity = capacity;
    }

    internal static bool TryResolve(AmountMode mode, string text, int baseline, int min, int max,
        bool allowNegativeAdd, out int? result)
    {
        result = null;
        if (mode == AmountMode.Keep) return true;
        if (!int.TryParse(text?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                out int input)) return false;
        if (mode is not (AmountMode.Set or AmountMode.Add)) return false;
        if (mode == AmountMode.Add && input < 0 && !allowNegativeAdd) return false;
        long target = mode == AmountMode.Add ? (long)baseline + input : input;
        if (target < min || target > max) return false;
        result = (int)target;
        return true;
    }

    internal string PersonnelError(int nativeCount, int nativeCapacity)
    {
        if (!Personnel.HasValue && !Capacity.HasValue) return null;
        int count = Personnel ?? nativeCount;
        int capacity = Capacity ?? nativeCapacity;
        if (count > capacity) return GameTerms.PersonnelExceeded(count, capacity);
        return null;
    }
}
