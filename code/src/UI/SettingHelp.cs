using CampaignCustomization.Loadouts;

namespace CampaignCustomization.UI;

/// <summary>
/// Resolves game tooltip text separately from the editor's localized supplemental explanations.
/// 게임의 원본 툴팁과 편집기에서 추가한 현지화 설명을 구분해 조회합니다.
/// </summary>
internal static class SettingHelp
{
    // The text lives in setting-help.json so wording changes need no code edits.
    // 문구만 바꿀 때 코드를 고치지 않도록 내용을 setting-help.json에 보관합니다.
    private static readonly Lazy<HelpData> data = new(() => ConfigJson.ReadResource<HelpData>("setting-help.json"));
    private static readonly Lazy<Dictionary<string, HelpLine>> effects = new(() =>
    {
        var result = new Dictionary<string, HelpLine>(StringComparer.Ordinal);
        foreach (var entry in Text.Effects)
            foreach (string key in entry.Keys)
                result.Add(key, entry);
        return result;
    });

    private static HelpData Text => data.Value;

    // {0} in a note marks the setting or stat name.
    // 문구의 {0}에는 설정이나 능력치 이름이 들어갑니다.
    private static string Note(string id, bool english, string subject = null)
    {
        string text = Text.Notes[id].In(english);
        return subject == null ? text : text.Replace("{0}", subject);
    }

    internal static string GameDescription(string option)
    {
        if (option == "HardcoreEnemiesToggle")
            return GameCatalog.GameText(
                Il2CppMenace.TextTooltipsConfig.Get()?.GetById("hardcore_enemies")?.TooltipText, null);
        string suffix = option switch {
            "PlayerSupplyPointsSlider" => "player_supplies", "EnemySupplyPointsSlider" => "enemy_supplies",
            "EnemyActivityAmountDropdown" => "enemy_activities_amount", "DemotionRefundSlider" => "demotion_refund",
            "OciRefundSlider" => "oci_refund", "BlackMarketResaleSlider" => "black_market_resale_value",
            "LootDropChanceBonusSlider" => "loot_drop_chance_bonus", "MinLootPctSlider" => "min_loot_pct",
            "BlackMarketHeadstartToggle" => "black_market_headstart", "RestockBlackMarketAfterMissionsToggle" => "black_market_restock_after_missions",
            "CheapBlackMarketRestockToggle" => "cheap_black_market_restock", "InitialAuthoritySlider" => "initial_authority",
            "BaseMaxAuthoritySlider" => "base_max_authority", "InitialSquaddiesSlider" => "initial_squaddies",
            "InitialMaxSquaddiesSlider" => "initial_max_squaddies", "InitialPromotionPointsSlider" => "initial_promotion_points",
            "InitialOciPointsSlider" => "initial_oci_points", "InitialLeadersSlider" => "initial_leaders",
            "CheaperArmorsToggle" => "cheaper_armors", "LargerMagazinesToggle" => "larger_magazines",
            "NoExhaustionToggle" => "no_exhaustion", "GuaranteedLeaderGrowthToggle" => "guaranteed_leader_growth",
            "SquaddieRescueDropdown" => "squaddie_rescue_mode", "UnlimitedLootableEnemiesToggle" => "unlimited_loot",
            _ => null
        };
        if (suffix == null) return null;
        var tooltip = Il2CppMenace.TextTooltipsConfig.Get()?.GetById("custom_diff_" + suffix);
        return GameCatalog.GameText(tooltip?.TooltipText, null);
    }

    internal static string Native(string option, bool english) => Text.Native.GetValueOrDefault(option)?.In(english);

    internal static string Select(string text, bool english)
    {
        int split = text?.IndexOf(" / ", StringComparison.Ordinal) ?? -1;
        return split < 0 ? text : english ? ModLanguage.Translate(text[(split + 3)..])
            : text[..split];
    }

    internal static string Unit(string field, bool english, bool boolean = false)
    {
        if (boolean) return GameTerms.Text("전환", "switch");
        if (field.StartsWith("m_", StringComparison.Ordinal)) field = field[2..];
        // Rule units come from the rule table. The rest are template fields.
        // 규칙의 단위는 규칙 표를 따르고 나머지는 템플릿 필드입니다.
        if (NumericRules.Unit(field) is string rule)
            return rule switch {
                NumericRules.PromotionUnit => GameTerms.PromotionPoints,
                NumericRules.TradeUnit => GameTerms.TradeValue,
                _ => Select(rule, english)
            };
        if (field is "ReqVictoryPoints" or "VictoryPoints" or "ArmyPointCost" or "EnemyArmyPointsBonus")
            return GameTerms.Text("점", "points");
        if (field == "TradeValue") return GameTerms.TradeValue;
        if (field is "PrimaryObjectivesPromotionPoints" or "SecondaryObjectivesPromotionPoints")
            return GameTerms.PromotionPoints;
        if (field is "HiringCosts" or "MaxAuthorityChangePerHiredLeader" or "AuthorityChangeOnDismiss") return GameTerms.Authority;
        if (field == "OciPointsCosts") return GameTerms.OciComponents;
        if (field == "UnlockSelectWeight") return GameTerms.Text("가중치", "weight");
        if (field.StartsWith("ApplyWearyAfter", StringComparison.Ordinal)) return GameTerms.Text("임무", "missions");
        if (field.Contains("EnemyActivities.") || field.Contains("ItemCount.") || field.StartsWith("SpecialOfferCount.", StringComparison.Ordinal) || field is "Uses" or "MaxInstallsCount" or "BlackMarketMaxQuantity")
            return GameTerms.Text("개수", "count");
        if (field == "FixedSupplyCost") return GameTerms.Text("보급점", "supply points");
        if (field == "OperationRewardRarityIncreasePctPerStar" || field.StartsWith("DamagePct", StringComparison.Ordinal))
            return GameTerms.Text("게임 원본 수치", "raw game value");
        if (field == "LostOverXPercentHitpoints") return "%";
        if (field.EndsWith("Mult") || field.EndsWith("Multiplier")) return "×";
        if (field.StartsWith("AI")) return GameTerms.Text("점수", "score");
        if (field == "ActionPointCost") return "AP";
        if (field is "MinRange" or "MaxRange" or "IdealRange") return GameTerms.Text("타일", "tiles");
        return GameTerms.Text("수치", "value");
    }

    internal static string Explain(string field, string type, bool english)
    {
        if (type == null && field.StartsWith("AI", StringComparison.Ordinal))
            return Note("AiAction", english);
        if (type == null && field == "Vision")
            return Note("VisionRule", english);
        if (type == "UnitRankTemplate" && field == "PromotionCost")
            return Note("RankPromotionCost", english);
        if (field is "PrimaryReward" or "SecondaryReward")
            return Note("ObjectiveReward", english);
        if (field is "PrimaryObjectivesPromotionPoints" or "SecondaryObjectivesPromotionPoints")
            return Note("ObjectiveBaseReward", english);
        string key = field.StartsWith("m_") ? field[2..] : field;
        string effect = Effect(key, english);
        if (effect != null) return effect;
        if (key.StartsWith("Op") && type == null)
        {
            string subject = Text.Operations.GetValueOrDefault(key[2..])?.In(english) ?? Term(key[2..]);
            return Note("OperationFactor", english, subject);
        }
        if (key.Contains("EnemyActivities."))
            return Note("ActivityRange", english);
        if (key == "DamageToArmorDurabilityDropoffMult")
            return Note("ArmorDurabilityDropoff", english);
        if (key.Contains("Dropoff"))
            return Note("Dropoff", english, english ? Term(key.Split("Dropoff")[0]) : Stat(key.Split("Dropoff")[0]));
        if (type == "AIWeightsTemplate") return AiWeight(key, english);
        if (key.EndsWith("Mult"))
            return Note("RecordMultiplier", english, english ? Term(key[..^4]) : Stat(key[..^4]));
        return Note("RecordValue", english);
    }

    private static string Words(string field) => System.Text.RegularExpressions.Regex.Replace(field, "(?<=[a-z])(?=[A-Z])", " ");

    private static string Term(string field) => ModLanguage.Translate(Words(field));

    internal static string FieldName(string field, bool english)
    {
        string name = field.StartsWith("m_", StringComparison.Ordinal) ? field[2..] : field;
        if (GameTerms.Stat(name) is string term) return term;
        if (!english) return Text.NamesKo.GetValueOrDefault(field) ?? Words(name);
        if (name.EndsWith("Mult", StringComparison.Ordinal)) name = name[..^4] + "Multiplier";
        if (name.EndsWith("POW", StringComparison.Ordinal)) name = name[..^3] + "Exponent";
        return ModLanguage.Translate(Text.NamesEn.GetValueOrDefault(name) ??
            Words(name).Replace("Oci ", "OCI ").Replace("APTo", "AP to ").Replace("Ao E", "area effect"));
    }

    private static string Stat(string key) => GameTerms.Stat(key) ?? Text.Stats.GetValueOrDefault(key) ?? Words(key);

    private static string AiWeight(string key, bool english)
    {
        if (key == "DeploymentConcealmentMult")
            return Note("AiDeploymentConcealment", english);
        string subject = ModLanguage.Current == ModLanguage.English ? Words(key) : FieldName(key, english);
        if (key.StartsWith("ThreatFrom"))
            return Note("AiThreat", english, Term(key[10..]));
        if (key.EndsWith("FromTile"))
            return Note("AiFromTile", english);
        if (key.EndsWith("BaseScore"))
            return Note("AiBaseScore", english);
        if (key.EndsWith("ScoreMult"))
            return Note("AiScoreMultiplier", english);
        if (key.EndsWith("POW") || key.EndsWith("Pow"))
            return Note("AiExponent", english, Term(key[..^3]));
        if (key.Contains("Threshold") || key.Contains("EnoughAP") || key.Contains("BetterBy"))
            return Note("AiThreshold", english, subject);
        return Note("AiWeight", english, subject);
    }

    private static string Effect(string field, bool english) => effects.Value.GetValueOrDefault(field)?.In(english);
}

/// <summary>
/// Mirrors setting-help.json. Effects that share one explanation are listed under a single entry.
/// setting-help.json의 구조입니다. 설명이 같은 항목은 하나로 묶어 둡니다.
/// </summary>
internal sealed class HelpData
{
    public Dictionary<string, HelpLine> Native { get; set; } = new();
    public Dictionary<string, HelpLine> Notes { get; set; } = new();
    public Dictionary<string, HelpLine> Operations { get; set; } = new();
    public Dictionary<string, string> Stats { get; set; } = new();
    public Dictionary<string, string> NamesKo { get; set; } = new();
    public Dictionary<string, string> NamesEn { get; set; } = new();
    public HelpEffect[] Effects { get; set; } = Array.Empty<HelpEffect>();
}

internal class HelpLine
{
    public string Ko { get; set; }
    public string En { get; set; }

    internal string In(bool english) => english ? ModLanguage.Translate(En) : Ko;
}

internal sealed class HelpEffect : HelpLine
{
    public string[] Keys { get; set; } = Array.Empty<string>();
}
