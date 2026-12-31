using Il2CppMenace.Items;
using Il2CppMenace.Strategy;
using Il2CppMenace.Tools;

namespace CampaignCustomization.Loadouts;

/// <summary>
/// Combines bundled metadata with currently available game templates and active mods.
/// 기본 메타데이터를 현재 게임과 활성 모드의 템플릿 정보와 결합합니다.
/// </summary>
public static class GameCatalog
{
    // Names follow the editor language. Text built from placeholders only exists in the game's language.
    // 이름은 편집기 언어를 따릅니다. 자리표시자로 만드는 문구는 게임에 설정된 언어로만 얻을 수 있습니다.
    internal static string TranslatedName(BaseLocalizedString line, string fallback)
    {
        if (line == null) return fallback;
        string text = GameTerms.Find(line) ?? GameText(line, fallback);
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }

    internal static string GameText(BaseLocalizedString line, string fallback)
    {
        string text = line?.GetTranslated(Array.Empty<string>());
        if (string.IsNullOrWhiteSpace(text)) text = line?.GetDefaultTranslation();
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }

    internal static SortedDictionary<string, FactionTemplate> ActiveFactions()
    {
        var records = new SortedDictionary<string, FactionTemplate>(StringComparer.Ordinal);
        void Include(ITemplateAccess source)
        {
            foreach (var id in source.Ids())
                if (source.Resolve(id) is FactionTemplate record) records[record.GetID()] = record;
        }
        Include(Access<FactionTemplate>.Instance);
        Include(Access<StoryFactionTemplate>.Instance);
        return records;
    }

    internal static string[] TacticalFactions(IEnumerable<FactionTemplate> factions)
    {
        var ids = new HashSet<string>(NumericRules.EngineFactions, StringComparer.Ordinal);
        void Add(Il2CppMenace.Tactical.FactionType faction)
        {
            if ((int)faction >= 0) ids.Add(faction.ToString());
        }
        foreach (var faction in factions)
        {
            Add(faction.AlliedFactionType);
            Add(faction.EnemyFactionType);
        }
        foreach (var id in Access<ArmyTemplate>.Instance.Ids())
            if (Access<ArmyTemplate>.Instance.Resolve(id) is ArmyTemplate army) Add(army.FactionType);
        return ids.OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    internal static bool IsFactionBlueprint(ShipUpgradeTemplate upgrade) =>
        upgrade != null && !upgrade.m_IsGarbage && upgrade.ContentVisibility == ContentVisibilityType.Regular &&
        upgrade.UnlockType == ShipUpgradeUnlockType.Faction && upgrade.UpgradeType != ShipUpgradeType.Hidden;

    internal static ShipUpgradeTemplate[] FactionBlueprints() =>
        Access<ShipUpgradeTemplate>.Instance.Ids()
            .Select(id => DataTemplateLoader.Get<ShipUpgradeTemplate>(id, false))
            .Where(IsFactionBlueprint)
            .ToArray();
    // Some released blueprints still point to equipment marked FutureContent.
    // 공개된 설계도 중 일부는 아직 FutureContent로 표시된 장비를 결과물로 참조합니다.
    private static ItemTemplate CraftingResult(string id)
    {
        if (id == null || Access<BlueprintTemplate>.Instance.Resolve(id) is not BlueprintTemplate blueprint ||
            blueprint.GetID() != id || blueprint.ContentVisibility != ContentVisibilityType.Regular) return null;
        var result = blueprint.GetCraftingResult()?.TryCast<ItemTemplate>();
        if (result == null || result.m_IsGarbage || string.IsNullOrWhiteSpace(result.GetID())) return null;
        var materials = blueprint.GetCraftingMaterials();
        if (materials == null || materials.Count == 0) return null;
        for (int i = 0; i < materials.Count; i++)
        {
            var material = materials[i];
            if (material == null || material.Count <= 0 || material.Template == null || material.Template.m_IsGarbage)
                return null;
        }
        return result;
    }

    internal static int NativeLeaderCount() => StrategyConfig.GetDefault().InitialPickableUnitLeaders?
        .Where(leader => leader != null)
        .Select(leader => leader.GetID())
        .Distinct()
        .Count() ?? 0;

    internal static (CatalogItem[] Items, Metadata Metadata) Discover(CatalogItem[] known, Metadata bundled)
    {
        var blueprints = CraftingBlueprints();
        var (items, descriptions) = DiscoverItems(known, blueprints);
        return (items, new Metadata { Items = descriptions, Leaders = DiscoverLeaders(bundled.Leaders) });
    }

    // Pointer identity links a crafting result to its item only during this discovery pass.
    // 제작 결과와 품목을 연결하는 포인터는 이번 콘텐츠 조회 중에만 사용합니다.
    private static Dictionary<IntPtr, string> CraftingBlueprints()
    {
        var blueprints = new Dictionary<IntPtr, string>();
        foreach (string id in Access<BlueprintTemplate>.Instance.Ids())
        {
            try
            {
                if (CraftingResult(id) is { } result) blueprints.TryAdd(result.Pointer, id);
            }
            catch (Exception error)
            {
                Jiangyu.Sdk.Log.Warn($"Skipping crafting blueprint {id}: {error.Message}");
            }
        }
        return blueprints;
    }

    private static (CatalogItem[] Items, ItemMetadata[] Descriptions) DiscoverItems(
        CatalogItem[] known, Dictionary<IntPtr, string> blueprints)
    {
        var rows = new SortedDictionary<string, CatalogItem>(StringComparer.Ordinal);
        var descriptions = new Dictionary<string, ItemMetadata>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        var itemTypes = known.GroupBy(row => row.Type);
        foreach (var group in itemTypes)
        {
            var existing = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
            foreach (var row in group)
                existing.Add(row.Id, row);
            var access = TemplateAccess.For(group.Key);
            var originalIds = TemplateAccess.KnownIds.Value.GetValueOrDefault(group.Key)
                ?.ToHashSet(StringComparer.Ordinal);
            foreach (string id in access.Ids(existing.Keys))
            {
                existing.TryGetValue(id, out var original);
                // Preserve the original omissions of tutorial and enemy-only gear.
                // 튜토리얼 전용 장비와 적 전용 장비는 기존과 같이 제외합니다.
                if (access.Resolve(id) is not BaseItemTemplate item ||
                    item.GetID() != id || (group.Key == "VehicleItemTemplate" && item.TryCast<VehicleItemTemplate>()?.EntityTemplate == null)) continue;
                blueprints.TryGetValue(item.Pointer, out var blueprintId);
                if (original == null && blueprintId == null && originalIds?.Contains(id) == true) continue;
                if (item.ContentVisibility != ContentVisibilityType.Regular &&
                    !(item.ContentVisibility == ContentVisibilityType.FutureContent && blueprintId != null)) continue;
                if (group.Key == "WeaponTemplate" && item.TryCast<ModularVehicleWeaponTemplate>() != null) continue;
                string category = original?.Category ?? Category(item, group.Key);
                if (category == null) continue;
                if (ambiguous.Contains(id)) continue;
                if (rows.Remove(id))
                {
                    descriptions.Remove(id);
                    ambiguous.Add(id);
                    Jiangyu.Sdk.Log.Warn("Inventory ID is shared by different template types and cannot identify a grant: " + id);
                    continue;
                }
                rows[id] = original ?? new CatalogItem { Id = id, Type = group.Key, Category = category };
                rows[id].CraftingBlueprintId = blueprintId;
                descriptions[id] = new ItemMetadata { Id = id, Name = TranslatedName(item.Title, id), Rarity = item.Rarity };
            }
        }
        return (rows.Values.ToArray(), descriptions.Values.ToArray());
    }

    private static LeaderMetadata[] DiscoverLeaders(LeaderMetadata[] bundled)
    {
        var knownLeaders = new Dictionary<string, LeaderMetadata>(StringComparer.Ordinal);
        foreach (var row in bundled)
            knownLeaders.Add(row.Id, row);
        var leaderIds = new SortedSet<string>(Access<UnitLeaderTemplate>.Instance.Ids(knownLeaders.Keys), StringComparer.Ordinal);
        void Include(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnitLeaderTemplate> pool)
        {
            if (pool == null) return;
            foreach (var candidate in pool)
            {
                if (candidate == null || candidate.m_IsGarbage) continue;
                string id = candidate.GetID();
                if (!string.IsNullOrEmpty(id)) leaderIds.Add(id);
            }
        }
        var strategy = StrategyConfig.GetDefault();
        Include(strategy.InitialPickableUnitLeaders);
        Include(strategy.InitialUnlockedUnitLeaders);
        Include(strategy.InitialHirableUnitLeaders);
        foreach (string id in Access<DossierItemTemplate>.Instance.Ids())
            if (Access<DossierItemTemplate>.Instance.Resolve(id) is DossierItemTemplate dossier)
                Include(dossier.m_UnlockedLeaders);
        var leaders = new List<LeaderMetadata>();
        foreach (string id in leaderIds)
        {
            if (id == "squad_leader.pike_tutorial") continue;
            bool future = knownLeaders.GetValueOrDefault(id)?.AllowFutureContent == true;
            var leader = DataTemplateLoader.Get<UnitLeaderTemplate>(id, false);
            if (!AvailableLeader(leader, future)) continue;
            leaders.Add(new LeaderMetadata { Id = id, AllowFutureContent = future, Cost = leader.HiringCosts,
                Actor = leader.UnitActorType.ToString() });
        }
        return leaders.ToArray();
    }

    private static string Category(BaseItemTemplate item, string type)
    {
        if (type == "VehicleItemTemplate") return "vehicle";
        if (type == "ModularVehicleWeaponTemplate") return "vehicle_weapon";
        if (type == "CommodityTemplate") return item.HasTag(Il2CppMenace.Tags.TagType.CRAFTING_MATERIAL, false) ? "crafting_material" : "trade_goods";
        return item.TryCast<ItemTemplate>()?.SlotType switch {
            ItemSlot.InfantryWeapon => "infantry_weapon",
            ItemSlot.InfantrySpecial => "infantry_special",
            ItemSlot.InfantryArmor => "armor",
            ItemSlot.VehicleAccessory => "vehicle_accessory",
            ItemSlot.InfantryAccessory => item.HasTag(Il2CppMenace.Tags.TagType.LIMITED_AMMO, false) ? "limited_use_accessory" : "infantry_accessory",
            ItemSlot.VehicleLightTurret or ItemSlot.VehicleHeavyTurret or ItemSlot.ModularVehicleLight or
                ItemSlot.ModularVehicleMedium or ItemSlot.ModularVehicleHeavy => "vehicle_weapon",
            _ => null
        };
    }

    private static bool AvailableLeader(UnitLeaderTemplate t, bool allowFuture) =>
        t != null && !t.m_IsGarbage && (t.ContentVisibility == ContentVisibilityType.Regular || (allowFuture && t.ContentVisibility == ContentVisibilityType.FutureContent)) && t.IsValid() &&
        t.SpeakerTemplate != null && t.InitialPerk != null && t.PerkTrees != null && t.PerkTrees.Length > 0 &&
        (t.UnitActorType == Il2CppMenace.Tactical.ActorType.Infantry && t.InfantryUnitTemplate != null ||
            t.UnitActorType == Il2CppMenace.Tactical.ActorType.Vehicle && t.PilotInventoryTemplate != null);

    public static BaseItemTemplate Resolve(CatalogItem e) => e.Type switch {
        "WeaponTemplate" => DataTemplateLoader.Get<WeaponTemplate>(e.Id, false),
        "ArmorTemplate" => DataTemplateLoader.Get<ArmorTemplate>(e.Id, false),
        "AccessoryTemplate" => DataTemplateLoader.Get<AccessoryTemplate>(e.Id, false),
        "CommodityTemplate" => DataTemplateLoader.Get<CommodityTemplate>(e.Id, false),
        "VehicleItemTemplate" => DataTemplateLoader.Get<VehicleItemTemplate>(e.Id, false),
        "ModularVehicleWeaponTemplate" => DataTemplateLoader.Get<ModularVehicleWeaponTemplate>(e.Id, false),
        _ => throw new InvalidDataException(e.Type)
    };

    public static UnitLeaderTemplate Leader(string id)
    {
        var row = Catalog.LeaderDetails(id) ?? throw new InvalidDataException("Unavailable leader: " + id);
        var t = DataTemplateLoader.Get<UnitLeaderTemplate>(id, false);
        if (!AvailableLeader(t, row.AllowFutureContent)) throw new InvalidDataException("Unavailable leader: " + id);
        return t;
    }

    internal static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> RestockPrices() =>
        DataTemplateLoader.Get<TokenTemplate>(NumericRules.RestockToken, false)?.m_TradeValues;

    private static bool AvailableReference(string key)
    {
        if (key.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal))
            return NumericRules.RestockIndex(key) < (RestockPrices()?.Length ?? 0);
        if (key.StartsWith(NumericRules.FactionPrefix, StringComparison.Ordinal))
        {
            string id = key[NumericRules.FactionPrefix.Length..key.LastIndexOf('.')];
            return Access<FactionTemplate>.Instance.Resolve(id) != null || Access<StoryFactionTemplate>.Instance.Resolve(id) != null;
        }
        if (key.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal))
        {
            string id = key[NumericRules.BlueprintPrefix.Length..];
            return IsFactionBlueprint(DataTemplateLoader.Get<ShipUpgradeTemplate>(id, false));
        }
        return true;
    }

    // Filter only the decoded copy. Launch validation remains strict and never edits a saved record.
    // 읽어 온 사본만 걸러내며, 시작 시에는 모든 참조를 다시 검사합니다.
    internal static void RestoreRules(Dictionary<string, NumericEdit> rules, Action<string> skipped, bool preset = false)
    {
        if (rules == null) throw new InvalidDataException("Missing numeric rules");
        var single = new Dictionary<string, NumericEdit>();
        foreach (string key in rules.Keys.ToArray())
        {
            single.Clear();
            single.Add(key, rules[key]);
            try
            {
                NumericRules.Validate(single);
                if (AvailableReference(key))
                {
                    if (!key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)) continue;
                    var parts = TemplateFields.Parse(key);
                    var target = TemplateAccess.For(parts[1]).Resolve(parts[2]);
                    if (target is UnityEngine.ScriptableObject asset && asset != null &&
                        (target is not DataTemplate record || (!record.m_IsGarbage && record.GetID() == parts[2])) &&
                        TemplateAccess.Property(target, parts[3], TemplateFields.Catalog[parts[1]][parts[3]]) != null) continue;
                }
            }
            catch (Exception error) when (!preset || error is InvalidDataException)
            {
                Jiangyu.Sdk.Log.Warn($"Invalid stored rule {key}: {error.Message}");
            }
            rules.Remove(key);
            skipped(key);
        }
    }

    public static void Preflight(StartConfig c)
    {
        foreach (string key in c.Difficulty.Adjustments.Keys)
            if (!AvailableReference(key))
                throw SettingError.For(key, SettingError.Unavailable);
        foreach (var (item, _) in Catalog.GrantTargets(c.Equipment))
            ValidateItem(item);
        if (c.Leaders.Mode != LeaderMode.Vanilla || c.Leaders.ExpandHiringPool)
            foreach (var row in Catalog.Metadata.Leaders)
                Leader(row.Id);
    }

    public static StartForecast Forecast(StartConfig c, GlobalDifficulty difficulty = null)
    {
        var strategy = StrategyConfig.GetDefault();
        int delta = TemplateFields.PreviewInteger(c, "StrategyConfig", strategy.GetID(),
            "MaxAuthorityChangePerHiredLeader", strategy.MaxAuthorityChangePerHiredLeader);
        var defaults = difficulty == null ? null : new StartDefaults
        {
            AuthorityMaximum = difficulty.BaseMaxAuthority,
            AuthorityChangePerLeader = delta,
            LeaderCount = difficulty.InitialLeaderCount,
            PersonnelCapacity = difficulty.InitialMaxSquaddies,
            Personnel = difficulty.InitialSquaddies,
            Authority = difficulty.InitialStrategyVars[(int)StrategyVars.Authority]
        };
        var forecast = StartLimits.Evaluate(c, defaults, delta);
        if (difficulty != null && c.Leaders.PayStartingCosts)
        {
            int available = defaults.Authority;
            if (c.Resources.TryGetValue("Authority", out var option)) available = option.Calculate(available);
            // Initial SetVar clamps raw authority before the starting roster is hired.
            // 시작 명단을 고용하기 전에 최초 SetVar 호출이 지휘력에 상한을 적용합니다.
            int initialMaximum = c.Rules.AuthorityBaseMaximum ?? defaults.AuthorityMaximum;
            if (available > initialMaximum && option != null && option.Mode != ValueMode.Keep)
                forecast.Errors.Add(GameTerms.Text("고용 전 ", "Before hiring · ") + $"{GameTerms.Authority} {available} > {GameTerms.BaseAuthority} {initialMaximum}");
            available = System.Math.Min(available, initialMaximum);
            long cost = Catalog.Metadata.Leaders.Where(row => c.Leaders.Mode == LeaderMode.All || c.Leaders.Selected.Contains(row.Id))
                .Sum(row =>
                {
                    int price = TemplateFields.PreviewInteger(c, "UnitLeaderTemplate", row.Id, "HiringCosts", Leader(row.Id).HiringCosts);
                    if (price < 0) throw new InvalidDataException($"{row.Id} HiringCosts = {price} · 0 이상 / Use ≥ 0");
                    return (long)price;
                });
            if (cost is < int.MinValue or > int.MaxValue)
                forecast.Errors.Add(GameTerms.Text("고용비가 정수 범위를 벗어납니다.", "Hiring costs outside Int32"));
            else if (available < cost)
                forecast.Errors.Add(GameTerms.Text("고용비", "Hiring costs") + $" {cost} > {GameTerms.InitialAuthority} {available}");
            else if (forecast.AuthorityMaximum is long maximum && available - cost > maximum)
                forecast.Errors.Add(GameTerms.Text("고용 후 ", "After hiring · ") + $"{GameTerms.Authority} {available - cost} > {maximum}");
        }
        return forecast;
    }

    public static BaseItemTemplate ValidateItem(CatalogItem row)
    {
        var t = Resolve(row);
        if (t == null || t.m_IsGarbage || t.GetID() != row.Id ||
            (t.ContentVisibility != ContentVisibilityType.Regular &&
             !(t.ContentVisibility == ContentVisibilityType.FutureContent && CraftingResult(row.CraftingBlueprintId)?.Pointer == t.Pointer)))
            throw new InvalidDataException("Unavailable item: " + row.Id);
        if (row.Type == "VehicleItemTemplate" && t.TryCast<VehicleItemTemplate>()?.EntityTemplate == null)
            throw new InvalidDataException("Missing vehicle entity: " + row.Id);
        return t;
    }
}
