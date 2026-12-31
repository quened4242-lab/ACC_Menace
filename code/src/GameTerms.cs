using Il2CppMenace.Tools;

namespace CampaignCustomization;

/// <summary>
/// Reads terms from the game's own catalogs in the editor language, which is independent of the campaign or preset.
/// 게임의 번역 목록에서 편집기 언어의 용어를 읽습니다. 편집기 언어는 캠페인이나 프리셋과 별개입니다.
/// </summary>
internal static class GameTerms
{
    // Everything except Korean starts from the English text and then looks up its translation.
    // 한국어를 제외한 모든 언어는 영어 문구를 기준으로 번역을 찾습니다.
    internal static bool English => ModLanguage.Current != ModLanguage.Korean;
    internal static string Text(string ko, string en) => English ? ModLanguage.Translate(en) : ko;

    // Language files keep the placeholders, for example "Restock {0}".
    // 언어 파일의 문구에는 "Restock {0}"처럼 자리표시자가 그대로 들어갑니다.
    internal static string Format(FormattableString ko, FormattableString en) =>
        English ? string.Format(ModLanguage.Translate(en.Format), en.GetArguments()) : ko.ToString();

    private static LocaData catalog;
    private static LocaLanguage catalogLanguage;
    private static readonly HashSet<string> warned = new();

    private static void Warn(string message)
    {
        if (warned.Add(message)) Jiangyu.Sdk.Log.Warn(message);
    }

    // Use the active game's catalog, including translation overrides. If the editor uses another
    // language, load a separate catalog without changing the game's language.
    // 게임이 사용 중인 목록에는 번역 모드의 변경도 들어 있습니다. 편집기 언어가 다르면 게임 언어를 바꾸지 않고 별도로 읽습니다.
    private static LocaData Data(LocaManager manager)
    {
        var language = ModLanguage.Game;
        if (language == LocaLanguage.English || manager.GetCurrentLanguage() == language) return manager.GetData();
        if (catalog == null || catalogLanguage != language)
        {
            var loaded = new LocaData();
            if (!loaded.LoadTranslation(language, true))
            {
                Warn("Game terminology unavailable: " + language);
                return null;
            }
            catalog = loaded;
            catalogLanguage = language;
        }
        return catalog;
    }

    private static string Find(LocaCategory category, string key)
    {
        try
        {
            var manager = LocaManager.Get();
            var table = manager == null ? null : Data(manager)?.GetCategory(category);
            if (table == null) return null;
            string entry = table.HasEntry(key) ? key : category + "/" + key;
            if (!table.HasEntry(entry)) return null;
            string value;
            if (ModLanguage.Game == LocaLanguage.English && manager.GetCurrentLanguage() != LocaLanguage.English)
                value = table.GetDefaultTranslation(entry);
            else if (!table.TryGetTranslation(entry, out value) || string.IsNullOrWhiteSpace(value))
                value = English ? table.GetDefaultTranslation(entry) : null;
            return string.IsNullOrWhiteSpace(value) || value == entry ? null : value.Replace("<shy>", "").Trim();
        }
        catch (Exception error)
        {
            Warn("Game terminology unavailable: " + error.Message);
            return null;
        }
    }

    // Returns null when the game's own translation call already gives the right language or must fill placeholders.
    // 게임의 번역 호출로 충분하거나 자리표시자를 채워야 하면 null을 반환합니다.
    internal static string Find(BaseLocalizedString line)
    {
        if (LocaManager.Get()?.GetCurrentLanguage() == ModLanguage.Game || line.HasPlaceholders()) return null;
        string key = line.GetKey();
        return string.IsNullOrEmpty(key) ? null : Find(line.GetCategory(), key);
    }

    private static string Linked(LocaCategory category, string key)
    {
        string term = Find(category, key);
        // The built-in name still works, but the link to the game's text needs a new key.
        // 내장 이름으로 계속 표시하지만 게임 원문과 연결하려면 키를 고쳐야 합니다.
        if (term == null) Warn("Game term not linked: " + category + "/" + key + " · " + ModLanguage.Current);
        return term;
    }

    private static string Read(LocaCategory category, string key, string ko, string en) =>
        Linked(category, key) ?? Text(ko, en);

    internal static string Slot(string slot)
    {
        if (LocaManager.Get()?.GetCurrentLanguage() != ModLanguage.Game)
        {
            string key = System.Text.RegularExpressions.Regex.Replace(slot, "(?<=[a-z0-9])(?=[A-Z])", "_").ToLowerInvariant();
            string found = Find(LocaCategory.Enums, "ItemSlot/" + key);
            if (found != null) return found;
        }
        string title = Loca.TranslateEnum(Enum.Parse<Il2CppMenace.Items.ItemSlot>(slot));
        return string.IsNullOrWhiteSpace(title) ? slot : title;
    }

    private static string Heading(string id, string ko, string en) =>
        Read(LocaCategory.Links, "text_tooltips_config/Heading/custom_diff_" + id, ko, en);

    // The methods below return null when the game has no matching term, so callers keep their own wording.
    // 아래 메서드는 게임에 대응하는 용어가 없으면 null을 반환하며 호출하는 쪽의 문구를 그대로 씁니다.
    internal static string Setting(string id, string suffix = "") =>
        Linked(LocaCategory.Links, "text_tooltips_config/Heading/custom_diff_" + id) is string name ? name + suffix : null;

    // Some game keys are cut off or split abbreviations, so they are listed instead of derived from the field name.
    // 게임 키에는 끝이 잘리거나 약어가 나뉜 것이 있어 필드 이름에서 만들지 않고 직접 적습니다.
    private static (LocaCategory Category, string Key) StatKey(string field)
    {
        string property = field switch {
            "ActionPoints" => "action_points",
            "Accuracy" => "accuracy",
            "AccuracyDropoff" => "accuracy_dropoff",
            "AdditionalMovementCost" => "additional_movement_cost",
            "Armor" => "armor",
            "ArmorDurability" or "DurabilityPerElement" => "armor_durability_per_element",
            "ArmorPenetration" => "armor_penetration",
            "ArmorPenetrationDropoff" => "armor_penetration_dropoff",
            "Concealment" => "concealment",
            "Damage" => "damage",
            "DamageDropoff" => "damage_dropoff",
            "ArmorDamage" or "DamageToArmorDurability" => "damage_to_armor_durability",
            "DamageToArmorDurabilityDropoff" => "damage_to_armor_durability_dro",
            "Detection" => "detection",
            "Discipline" => "discipline",
            "EnterCost" => "a_p_enter_cost",
            "LeaveCost" => "a_p_leave_cost",
            "GetDismemberedChanceBonus" => "get_dismembered_chance_bonus",
            "HitpointsPerElement" => "hitpoints_per_element",
            "Vision" => "vision",
            _ => null
        };
        if (property != null) return (LocaCategory.Enums, "EntityPropertyType/" + property);
        return field switch {
            "Defense" => (LocaCategory.Properties, "property.defense/Name"),
            "Suppression" => (LocaCategory.Properties, "property.suppression/Name"),
            "DamagePctCurrentHitpoints" => (LocaCategory.Properties, "property.damage_percentage_current_hitpoints/Name"),
            "DamagePctMaxHitpoints" => (LocaCategory.Properties, "property.damage_percentage_max_hitpoints/Name"),
            "GrowthPotential" => (LocaCategory.Links, "text_tooltips_config/Heading/growth_potential"),
            "VictoryPoints" => (LocaCategory.Links, "text_tooltips_config/Heading/operation_victory_points"),
            _ => (LocaCategory.Enums, null)
        };
    }

    // Korean multipliers combine the game's stat name with the mod's own word. Other languages differ in word order.
    // 한국어 배율은 게임의 능력치 이름에 모드의 "배율"을 붙입니다. 다른 언어는 어순이 달라 기존 문구를 씁니다.
    internal static string Stat(string field)
    {
        var (category, key) = StatKey(field);
        if (key != null) return Linked(category, key);
        if (English || !field.EndsWith("Mult", StringComparison.Ordinal)) return null;
        (category, key) = StatKey(field[..^4]);
        return key != null && Linked(category, key) is string name ? name + " 배율" : null;
    }

    // Equipment categories use the slot names already shown for deployment costs.
    // 장비 분류에는 배치 비용에 표시하는 슬롯 이름을 함께 씁니다.
    internal static string Category(string category) => category switch {
        "armor" => Linked(LocaCategory.Enums, "ItemSlot/infantry_armor"),
        "infantry_weapon" or "infantry_special" or "infantry_accessory" or "vehicle_accessory" =>
            Linked(LocaCategory.Enums, "ItemSlot/" + category),
        "vehicle" => Vehicle,
        "vehicle_weapon" or "crafting_material" => Linked(LocaCategory.Tags, category + "/Name"),
        _ => null
    };

    internal static string RecordType(string type) => type switch {
        "BlackMarketConfig" => Linked(LocaCategory.UI, "screen_header/blackmarket"),
        "SquaddiesConfig" => Linked(LocaCategory.Links, "text_tooltips_config/Heading/squaddies"),
        "WeaponTemplate" => Linked(LocaCategory.Tags, "weapon/Name"),
        "AccessoryTemplate" => Linked(LocaCategory.Tags, "accessory/Name"),
        "UnitLeaderTemplate" => Leader,
        "VehicleItemTemplate" => Vehicle,
        _ => null
    };

    // Neutral shares its game name with Civilian, and the player and local sides have no name of their own.
    // Neutral은 게임에서 Civilian과 이름이 같고 플레이어와 현지 세력 쪽은 고유 이름이 없어 내부 이름을 유지합니다.
    internal static string TacticalSide(string id)
    {
        string faction = id switch {
            "Pirates" => "pirates",
            "Wildlife" => "alien_wildlife",
            "Constructs" => "constructs",
            "RogueArmy" => "rogue_army",
            "Civilian" => "civilians",
            _ => null
        };
        return faction != null && Linked(LocaCategory.Factions, "faction." + faction + "/Name") is string name ? $"{name}  [{id}]" : id;
    }

    internal static string ActivityTier(string tier, string ko, string en) =>
        Read(LocaCategory.Enums, "EnemyActivitiesAmount/" + tier, ko, en);

    internal static string PromotionPoints => Read(LocaCategory.Links, "text_tooltips_config/Heading/promotion_points", "진급 포인트", "Promotion points");
    internal static string OciComponents => Read(LocaCategory.Links, "text_tooltips_config/Heading/oci_components", "OCI 부품", "OCI components");
    internal static string TradeValue => Read(LocaCategory.Links, "text_tooltips_config/Heading/trade_value", "거래 가치", "Trade value");
    internal static string Authority => Read(LocaCategory.Enums, "StrategyVars/authority", "지휘력", "Authority");
    internal static string InitialAuthority => Heading("initial_authority", "초기 지휘력", "Initial Authority");
    internal static string BaseAuthority => Heading("base_max_authority", "기본 최대 지휘력", "Base Max Authority");
    internal static string Intelligence => Read(LocaCategory.Enums, "StrategyVars/intelligence", "정보력", "Intelligence");
    internal static string InitialIntelligence => Text("초기 ", "Initial ") + Intelligence;
    internal static string Personnel => Heading("initial_squaddies", "초기 분대원", "Initial Squaddies");
    internal static string Capacity => Heading("initial_max_squaddies", "최대 분대원 수", "Max. Squaddies");
    internal static string Leader => Read(LocaCategory.Enums, "RewardType/squad_leader", "분대장", "Squad Leader");
    internal static string Vehicle => Read(LocaCategory.UI, "common/vehicle", "차량", "Vehicle");
    internal static string Equipment => Read(LocaCategory.UI, "mission_prep/LoadoutLabel", "장비", "Loadout");
    internal static string EnemyActivities => Heading("enemy_activities_amount", "적 활동 양", "Enemy Activities Amount");
    internal static string Resource(string key) => key switch
    {
        "Authority" => InitialAuthority,
        "Intelligence" => InitialIntelligence,
        "PromotionPoints" => Heading("initial_promotion_points", "초기 진급 포인트", "Initial Promotion Points"),
        "OciComponents" => Heading("initial_oci_points", "초기 OCI 부품", "Initial OCI Components"),
        _ => key
    };

    internal static string PersonnelExceeded(long count, long capacity) =>
        $"{Personnel} {count:N0} > {Capacity} {capacity:N0}. " +
        Text("두 값 중 하나를 조정하세요.", "Adjust either value.");

    internal static string Range(string name, long value, long min, long max) =>
        $"{name} {value:N0} · " + Text("허용 범위", "Allowed range") + $" {min:N0}–{max:N0}";
}
