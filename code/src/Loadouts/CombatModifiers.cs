namespace CampaignCustomization.Loadouts;

// Keys identify preset settings and per-campaign save entries.
// 이 키는 프리셋 설정과 캠페인별 저장 항목을 식별합니다.
internal sealed class CombatModifier(string key, string label, string method, bool integer = false,
    int minimumResult = 0, int minimumPercent = 0, string unit = null)
{
    internal string Key { get; } = key;
    internal string Label { get; } = label;
    internal string Method { get; } = method;
    internal bool Integer { get; } = integer;
    internal int MinimumResult { get; } = minimumResult;
    internal int MinimumPercent { get; } = minimumPercent;
    internal string Unit { get; } = unit;
}

/// <summary>
/// Maps combat settings to native getters and preserves legacy percentage rules.
/// 전투 설정을 게임의 접근자에 연결하고 기존 백분율 규칙을 유지합니다.
/// </summary>
internal static class CombatModifiers
{
    internal const int MaxPercent = int.MaxValue;
    internal static readonly CombatModifier[] All =
    {
        new("ActionPoints", "행동력 / Action points", "GetActionPoints", true, 1, 1, "AP"),
        new("SkillApCost", "스킬 행동 포인트 비용 / Skill AP cost", "GetActionPointCost", true, 1, 1, "AP"),
        new("Accuracy", "명중 능력치 / Accuracy", "GetAccuracy"),
        new("Damage", "피해량 / Damage", "GetDamage"),
        new("ArmorPenetration", "장갑 관통 / Armor penetration", "GetArmorPenetration"),
        new("ArmorDamage", "장갑 내구도 피해 / Armor durability damage", "GetDamageToArmorDurability"),
        new("Suppression", "제압량 / Suppression", "GetSuppression"),
        new("Vision", "시야 거리 / Vision", "GetVision", true, 1, 1, "타일 / tiles"),
        new("Discipline", "규율 / Discipline", "GetDiscipline", true),
        new("Concealment", "은폐 / Concealment", "GetConcealment", true),
        new("IncomingDamage", "받는 피해 계수 / Damage sustained", "GetDamageSustainedMult", unit: "×"),
        new("ArmorDurability", "개체당 장갑 내구도 / Armor durability per element", "GetArmorDurabilityPerElement", true),
        new("EnterCost", "탑승 AP / Enter AP cost", "GetAPEnterCost", true, unit: "AP"),
        new("LeaveCost", "하차 AP / Leave AP cost", "GetAPLeaveCost", true, unit: "AP"),
        new("Detection", "탐지 거리 / Detection", "GetDetection", true),
        new("HitpointsPerElement", "개체당 체력 / Hitpoints per element", "GetHitpointsPerElement", true, 1, 1),
        new("Armor", "장갑 / Armor", "GetArmor", true)
    };

    internal static void Validate(string key, int percent)
    {
        var stat = Array.Find(All, entry => entry.Key == key) ?? throw new InvalidDataException("Unknown combat modifier: " + key);
        if (percent < stat.MinimumPercent || percent > MaxPercent)
            throw new InvalidDataException($"{stat.Label}: {stat.MinimumPercent}–{MaxPercent}%");
    }

    internal static int Scale(int original, int percent, int minimum)
    {
        if (original <= 0 || percent == 100) return original;
        long rounded = ((long)original * percent + 50) / 100;
        return (int)Math.Clamp(rounded, minimum, int.MaxValue);
    }
}
