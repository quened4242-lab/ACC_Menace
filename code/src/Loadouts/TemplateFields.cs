namespace CampaignCustomization.Loadouts;

/// <summary>
/// Defines the persisted template key format and allowed field types.
/// 저장에 사용하는 템플릿 키 형식과 허용하는 필드 형식을 정의합니다.
/// </summary>
internal static class TemplateFields
{
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> catalog = new(() =>
        ConfigJson.ReadResource<Dictionary<string, Dictionary<string, string>>>("gameplay-fields.json"));

    internal static Dictionary<string, Dictionary<string, string>> Catalog => catalog.Value;
    internal const string Prefix = "Template|";

    internal static string Key(string type, string id, string field) => $"{Prefix}{type}|{id}|{field}";
    // Keep roster and blueprint previews on the same signed integer path as campaign templates.
    // 명단과 설계도 미리보기에서도 캠페인 템플릿과 같은 부호 있는 정수 계산을 사용합니다.
    internal static int PreviewInteger(StartConfig config, string type, string id, string field, int original)
    {
        var edits = config.Difficulty.Adjustments;
        if (edits.Count == 0) return original;
        return edits.TryGetValue(Key(type, id, field), out var edit)
            ? ResolveInteger(Key(type, id, field), edit, original)
            : original;
    }

    internal static string[] Parse(string key)
    {
        var p = key.Split('|');
        if (p.Length != 4 || p[0] != "Template" || string.IsNullOrWhiteSpace(p[2]) ||
            !Catalog.TryGetValue(p[1], out var fields) || !fields.ContainsKey(p[3]))
            throw new InvalidDataException("Unsupported template field: " + key);
        return p;
    }

    // Quantities, prices, distances and chances that have no meaning below zero.
    // 0보다 작은 값이 의미가 없는 수량, 가격, 거리, 확률입니다.
    private static readonly HashSet<string> NonNegative = new(StringComparer.Ordinal)
    {
        "TradeValue", "Rarity", "MinCampaignProgress", "BlackMarketMaxQuantity", "MinCountdown", "MaxCountdown",
        "InitialDeployedUnits", "LootDropChancePerItem", "OciChoicesOnTrustLevelGain", "PlanetOperationCooldown",
        "PrimaryObjectivesPromotionPoints", "SecondaryObjectivesPromotionPoints", "VictoryPoints", "ReqVictoryPoints",
        "IdealPlayedMissions", "DefaultSquaddiePerInitialSquad", "MaxInstallsCount", "OciPointsCosts", "UnlockSelectWeight",
        "DeployedInTheXMissionsBeforeCurrent", "NotDeployedInTheXMissionsBeforeCurrent", "KilledXCivilianElements",
        "KilledXEnemyEntities", "KilledXEnemyMiniBosses", "LostOverXPercentHitpoints", "MinRange", "MaxRange", "IdealRange",
        "Damage", "ArmorPenetration", "DamageToArmorDurability", "Suppression", "DamagePctCurrentHitpoints",
        "DamagePctCurrentHitpointsMin", "DamagePctMaxHitpoints", "DamagePctMaxHitpointsMin", "DurabilityPerElement",
        "ArmyPointCost", "ChanceForFemaleElements", "DestroyPropsRadius", "ActionPointCost", "AoEChanceToHitCenter",
        "ConeAngle", "MalfunctionChance", "Scatter", "ScatterChance", "Uses", "PromotionCost", "FixedSupplyCost",
        "GrowthPotential", "HiringCosts"
    };

    // AI weights use negative factors as penalties, so their multipliers stay unrestricted.
    // AI 가중치는 음수 배율을 감점으로 쓸 수 있어 제한하지 않습니다.
    internal static bool IsNonNegative(string type, string field) =>
        type != "AIWeightsTemplate" && (NonNegative.Contains(field) || field.EndsWith(".x") || field.EndsWith(".y") ||
            field.EndsWith("Mult", StringComparison.Ordinal) || field.EndsWith("Multiplier", StringComparison.Ordinal));

    internal static bool CanScale(string key)
    {
        var parts = Parse(key);
        return Catalog[parts[1]][parts[3]] != "System.Boolean";
    }

    // Checks a value typed in the editor and reports whether it changes the record.
    // Saved presets and campaigns skip the sign check, so values accepted by earlier versions still load.
    // 편집기에 입력한 값을 검사하고 원본에서 바뀌는지 반환합니다.
    // 이전 버전에서 저장한 프리셋과 캠페인을 계속 불러올 수 있도록 음수 검사는 입력할 때만 합니다.
    internal static bool CheckInput(string key, NumericEdit edit, object original)
    {
        if (original is bool flag) return flag != (edit.Value == 1);
        double before, after;
        if (original is int n) (before, after) = (n, ResolveInteger(key, edit, n));
        else if (original is float f) (before, after) = (f, ResolveSingle(key, edit, f));
        else return true;
        if (after == before) return false;
        var parts = Parse(key);
        if (after < 0 && IsNonNegative(parts[1], parts[3])) throw SettingError.For(key, SettingError.Result(after, 0));
        return true;
    }

    internal static int ResolveInteger(string key, NumericEdit edit, int original)
    {
        double result = edit.Apply(original);
        if (edit.Mode == NumericMode.Percent) result = Math.Round(result, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(result) || result < int.MinValue || result > int.MaxValue)
            throw SettingError.For(key, SettingError.OutOfRange(int.MinValue, int.MaxValue));
        if (result != Math.Truncate(result)) throw SettingError.For(key, SettingError.WholeNumber);
        string field = Parse(key)[3];
        // Preserve an existing sentinel on unrelated records and exact no-op edits.
        // Both ends of a range must be nonnegative, as TemplateSession requires before a launch.
        // 범위의 양 끝값은 0 이상이어야 하며 TemplateSession도 시작 전에 같은 조건을 요구합니다.
        if (result < 0 && (field == "HiringCosts" || field.EndsWith(".x") || field.EndsWith(".y") || (result != original &&
            field is "PromotionCost" or "OciPointsCosts" or "BlackMarketMaxQuantity" or "ActionPointCost" or "DurabilityPerElement")))
            throw SettingError.For(key, SettingError.Result(result, 0));
        return (int)result;
    }

    internal static float ResolveSingle(string key, NumericEdit edit, float original)
    {
        double result = edit.Apply(original);
        if (!double.IsFinite(result) || Math.Abs(result) > float.MaxValue)
            throw SettingError.For(key, SettingError.OutOfRange(-float.MaxValue, float.MaxValue));
        return (float)result;
    }

    internal static void Validate(string key, NumericEdit edit)
    {
        var p = Parse(key);
        var kind = Catalog[p[1]][p[3]];
        if (kind == "System.Boolean")
        {
            if (edit.Mode != NumericMode.Set || edit.Value is not (0 or 1))
                throw SettingError.For(key, SettingError.OnOff);
            return;
        }
        if (edit.Mode == NumericMode.Percent && edit.Value < 0) throw SettingError.For(key, SettingError.AtLeast(0));
        if (kind == "System.Int32" && edit.Mode != NumericMode.Percent)
        {
            if (Math.Truncate(edit.Value) != edit.Value) throw SettingError.For(key, SettingError.WholeNumber);
            if (edit.Value < int.MinValue || edit.Value > int.MaxValue)
                throw SettingError.For(key, SettingError.OutOfRange(int.MinValue, int.MaxValue));
            if (p[3] == "HiringCosts" && edit.Mode == NumericMode.Set) ResolveInteger(key, edit, 0);
        }
        else if (Math.Abs(edit.Value) > float.MaxValue)
            throw SettingError.For(key, SettingError.OutOfRange(-float.MaxValue, float.MaxValue));
    }
}
