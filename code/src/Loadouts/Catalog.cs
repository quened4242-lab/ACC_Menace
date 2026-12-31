namespace CampaignCustomization.Loadouts;

public sealed class CatalogItem
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Category { get; set; } = "";
    public int Target { get; set; }
    internal string CraftingBlueprintId { get; set; }
}

public sealed class ItemMetadata
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Rarity { get; set; }
}

public sealed class LeaderMetadata
{
    public string Id { get; set; } = "";
    public string Actor { get; set; } = "";
    public int Cost { get; set; }
    public string Speaker { get; set; } = "";
    public bool AllowFutureContent { get; set; }
}

public sealed class Metadata
{
    public ItemMetadata[] Items { get; set; } = Array.Empty<ItemMetadata>();
    public LeaderMetadata[] Leaders { get; set; } = Array.Empty<LeaderMetadata>();
}

public sealed class CatalogData
{
    public CatalogItem[] Items { get; set; } = Array.Empty<CatalogItem>();
}

/// <summary>
/// Indexes managed item and leader metadata. Refresh all indexes when active content changes.
/// 장비와 분대장의 관리형 메타데이터를 색인합니다. 활성 콘텐츠가 바뀌면 모든 색인을 갱신합니다.
/// </summary>
public static class Catalog
{
    public static CatalogItem[] Items { get; private set; }
    public static Metadata Metadata { get; private set; }
    // Read once with the rest of the content so preset checks need no game objects.
    // 프리셋 검사에서 게임 객체를 조회하지 않도록 다른 콘텐츠와 함께 한 번 읽어 둡니다.
    internal static int NativeLeaderCount { get; private set; }
    private static Dictionary<string, string[]> aliases;
    private static Dictionary<string, ItemMetadata> metadataById;
    private static Dictionary<string, CatalogItem> itemsById;
    private static Dictionary<string, LeaderMetadata> leadersById;

    internal static void RestoreContent(StartConfig config, Action<string> skipped)
    {
        var equipment = config.Equipment;
        var leaders = config.Leaders;
        if (equipment?.Items == null || equipment.AddItems == null || equipment.Excluded == null ||
            equipment.Categories == null || equipment.AddCategories == null || leaders?.Selected == null ||
            config.Difficulty == null || config.Inputs == null)
            throw new InvalidDataException("Missing configuration section");

        foreach (var id in equipment.Items.Keys.Union(equipment.Excluded).ToArray())
        {
            if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Missing item ID");
            if (itemsById.ContainsKey(id)) continue;
            equipment.Items.Remove(id);
            equipment.AddItems.Remove(id);
            equipment.Excluded.Remove(id);
            skipped(id);
        }
        foreach (var category in equipment.Categories.Keys.Where(c => !Categories.Contains(c)).ToArray())
        {
            equipment.Categories.Remove(category);
            equipment.AddCategories.Remove(category);
            skipped(category);
        }
        int selected = leaders.Selected.Count;
        foreach (var id in leaders.Selected.Where(id => LeaderDetails(id) == null).ToArray())
        {
            if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Missing leader ID");
            leaders.Selected.Remove(id);
            skipped(id);
        }
        if (leaders.Mode == LeaderMode.Selected && selected > 0 && leaders.Selected.Count == 0)
        {
            leaders.Mode = LeaderMode.Vanilla;
            leaders.ChargeHiringCosts = false;
            leaders.SelectionCount = 0;
            config.Inputs.Remove("LeaderCount");
            skipped("Selected → Vanilla");
        }
        // Fewer candidates than the saved count leave no valid pick, so the difficulty decides again.
        // 후보가 저장된 인원보다 적으면 그대로 선택할 수 없으므로 난이도 기본 인원으로 되돌립니다.
        int candidates = leaders.Mode == LeaderMode.Vanilla ? NativeLeaderCount : Metadata.Leaders.Length;
        if (leaders.SelectionCount > candidates)
        {
            skipped(GameTerms.Text("시작 분대장 수", "Starting leaders") + " " + leaders.SelectionCount);
            leaders.SelectionCount = 0;
            config.Inputs.Remove("LeaderCount");
        }
        GameCatalog.RestoreRules(config.Difficulty.Adjustments, skipped, preset: true);
    }

    internal static LeaderMetadata LeaderDetails(string id) => id == null ? null : leadersById.GetValueOrDefault(id);
    internal static ItemMetadata Details(string id) => metadataById[id];
    public static string[] Categories { get; private set; } = Array.Empty<string>();
    public static readonly string[] ResourceNames = { "Authority", "PromotionPoints", "OciComponents", "Intelligence" };

    public static void Init()
    {
        var baseline = ConfigJson.ReadResource<CatalogData>("catalog.json").Items;
        var additional = ConfigJson.ReadResource<CatalogData>("additional-items.json").Items;
        var known = baseline.Concat(additional).ToArray();
        var bundled = ConfigJson.ReadResource<Metadata>("campaign-metadata.json");
        var active = GameCatalog.Discover(known, bundled);
        var details = new Dictionary<string, ItemMetadata>();
        foreach (var item in active.Metadata.Items)
            details.TryAdd(item.Id, item);
        var records = new Dictionary<string, CatalogItem>();
        foreach (var item in active.Items)
            records.Add(item.Id, item);
        var leaders = new Dictionary<string, LeaderMetadata>(StringComparer.Ordinal);
        foreach (var leader in active.Metadata.Leaders)
            leaders.TryAdd(leader.Id, leader);

        var categories = active.Items.Select(item => item.Category).Distinct().ToArray();
        int nativeLeaders = GameCatalog.NativeLeaderCount();
        aliases = ConfigJson.ReadResource<Dictionary<string, string[]>>("wiki-aliases.json");
        Items = active.Items;
        Metadata = active.Metadata;
        NativeLeaderCount = nativeLeaders;
        metadataById = details;
        itemsById = records;
        leadersById = leaders;
        Categories = categories;
    }

    public static bool MatchesSearch(CatalogItem item, string search)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (item.Id.Contains(search, comparison) || Details(item.Id).Name.Contains(search, comparison))
            return true;
        if (!aliases.TryGetValue(item.Id, out var names)) return false;
        foreach (string name in names)
            if (name.Contains(search, comparison)) return true;
        return false;
    }

    // A zero item override still suppresses its category. Exclusions and rarity apply to both.
    // 개별 수량 0도 분류 지급보다 우선합니다. 제외와 희귀도 조건은 두 방식에 모두 적용합니다.
    internal static int Target(ItemOptions equipment, CatalogItem item)
    {
        if (!equipment.Enabled || equipment.Excluded.Contains(item.Id)) return 0;
        int rarity = Details(item.Id).Rarity;
        if (rarity < equipment.MinRarity || rarity > equipment.MaxRarity) return 0;
        return equipment.Items.TryGetValue(item.Id, out int quantity)
            ? quantity
            : equipment.Categories.GetValueOrDefault(item.Category);
    }

    // Preserve catalog order for preflight and grants without building an intermediate ID index.
    // 사전 확인과 지급에서 별도 ID 색인을 만들지 않고 목록 순서를 유지합니다.
    internal static IEnumerable<(CatalogItem Item, int Quantity)> GrantTargets(ItemOptions equipment)
    {
        if (!equipment.Enabled) yield break;
        foreach (var item in Items)
        {
            int quantity = Target(equipment, item);
            if (quantity > 0) yield return (item, quantity);
        }
    }

    public static Dictionary<string, int> Targets(StartConfig c)
    {
        var targets = new Dictionary<string, int>();
        foreach (var (item, quantity) in GrantTargets(c.Equipment))
            targets.Add(item.Id, quantity);
        return targets;
    }

    internal static bool Adds(ItemOptions equipment, CatalogItem item) =>
        equipment.Items.ContainsKey(item.Id) ? equipment.AddItems.Contains(item.Id) : equipment.AddCategories.Contains(item.Category);

    public static (long Objects, long Vehicles) Estimate(StartConfig c)
    {
        if (!c.Equipment.Enabled) return (0, 0);
        long objects = 0, vehicles = 0;
        foreach (var item in Items)
        {
            int target = Target(c.Equipment, item);
            if (target <= 0) continue;
            objects = checked(objects + target);
            if (item.Category == "vehicle") vehicles = checked(vehicles + target);
        }
        return (objects, vehicles);
    }

    /// <summary>
    /// Validates preset structure and content references before checking native limits at launch.
    /// 시작 단계에서 게임 한도를 검사하기 전에 프리셋 구조와 콘텐츠 참조를 확인합니다.
    /// </summary>
    public static void Validate(StartConfig c)
    {
        ValidateContent(c);
        ValidateComplete(c);
    }

    // Unfinished settings can be loaded and edited, but not saved under a name or launched.
    // 미완성 설정은 불러와 편집할 수 있지만 이름을 붙여 저장하거나 시작할 수는 없습니다.
    private static void ValidateComplete(StartConfig c)
    {
        c.Difficulty.ValidateSoftCap();
        if (c.Personnel.Mode == ValueMode.Set && c.Rules.PersonnelCapacity.HasValue && c.Personnel.Value > c.Rules.PersonnelCapacity.Value)
            throw new InvalidDataException(GameTerms.PersonnelExceeded(c.Personnel.Value, c.Rules.PersonnelCapacity.Value));
        if (c.Equipment.MinRarity > c.Equipment.MaxRarity) throw new InvalidDataException(GameTerms.Equipment + SettingError.RarityRange);
        if (c.Leaders.Mode == LeaderMode.Selected && c.Leaders.Selected.Count == 0) throw new InvalidDataException(GameTerms.Format($"{GameTerms.Leader}을 최소 1명 선택하세요.", $"Select at least one {GameTerms.Leader}."));
    }

    internal static void ValidateContent(StartConfig c)
    {
        if (c == null || c.SchemaVersion != StartConfig.CurrentSchema) throw new InvalidDataException("Unsupported preset schema.");
        if (c.Equipment == null || c.Leaders == null || c.Resources == null ||
            c.Equipment.Items == null || c.Equipment.Categories == null ||
            c.Equipment.Excluded == null || c.Leaders.Selected == null)
            throw new InvalidDataException("Missing configuration section");
        if (c.Difficulty == null) throw new InvalidDataException("Missing difficulty settings");
        if (c.Inputs == null || c.Inputs.Any(p => p.Value == null || p.Value.Mode is not (NumericMode.Set or NumericMode.Add) ||
            p.Value.Maximum.HasValue || p.Value.MinRarity.HasValue || p.Value.MaxRarity.HasValue || p.Value.Bands != null || !double.IsFinite(p.Value.Value)))
            throw new InvalidDataException("Invalid campaign input");
        if (c.Equipment.AddItems == null || c.Equipment.AddCategories == null ||
            !c.Equipment.AddItems.IsSubsetOf(c.Equipment.Items.Keys) || !c.Equipment.AddCategories.IsSubsetOf(c.Equipment.Categories.Keys))
            throw new InvalidDataException(GameTerms.Equipment + GameTerms.Text(" 수량 지정 방식을 확인하세요.", " · Invalid quantity modes."));
        c.Difficulty.Validate();
        foreach (var (key, edit) in c.Difficulty.Adjustments)
            if (edit.Mode == NumericMode.Percent && !NumericRules.CanScale(key))
                throw new InvalidDataException("Unsupported percentage: " + key);
        if (ModLanguage.Index(c.Language) < 0)
            throw new InvalidDataException("Language: " + string.Join(", ", ModLanguage.Supported.Select(language => language.Code)));
        ValidatePersonnel(c);
        ValidateEquipment(c.Equipment);
        ValidateResources(c.Resources);
        ValidateLeaders(c.Leaders);
    }

    private static void ValidatePersonnel(StartConfig c)
    {
        if (c.Personnel == null || !Enum.IsDefined(typeof(ValueMode), c.Personnel.Mode) ||
            (c.Personnel.Mode == ValueMode.Set && c.Personnel.Value < 0))
            throw new InvalidDataException(GameTerms.Personnel + " ≥ 0");
        if (c.CapacityAdjustment is { } capacity && (!Enum.IsDefined(typeof(ValueMode), capacity.Mode) || (capacity.Mode == ValueMode.Set && capacity.Value < 0)))
            throw new InvalidDataException(GameTerms.Capacity + GameTerms.Text(" 설정을 확인하세요.", " · Invalid capacity adjustment."));
        if (c.Rules == null) throw new InvalidDataException("Missing campaign rules");
        if (c.Rules.AuthorityBaseMaximum < 0) throw SettingError.For("BaseMaxAuthoritySlider", SettingError.AtLeast(0));
        if (c.Rules.AuthorityReductionPerLeader < 0) throw SettingError.For("HireReduction", SettingError.AtLeast(0));
        if (c.Rules.PersonnelCapacity < 0) throw SettingError.For("InitialMaxSquaddiesSlider", SettingError.AtLeast(0));
    }

    private static void ValidateEquipment(ItemOptions equipment)
    {
        foreach (var (id, n) in equipment.Items)
            if (!itemsById.ContainsKey(id) || n < 0) throw new InvalidDataException(GameTerms.Equipment + GameTerms.Text(" 또는 수량 오류 · ", " or quantity invalid · ") + id);
        foreach (var (cat, n) in equipment.Categories)
            if (!Categories.Contains(cat) || n < 0) throw new InvalidDataException("Invalid category/quantity: " + cat);
        foreach (var id in equipment.Excluded)
            if (!itemsById.ContainsKey(id)) throw new InvalidDataException("Unknown exclusion: " + id);
    }

    private static void ValidateResources(Dictionary<string, ResourceOption> resources)
    {
        foreach (var (key, opt) in resources)
        {
            if (!ResourceNames.Contains(key) || opt == null || !Enum.IsDefined(typeof(ValueMode), opt.Mode)) throw new InvalidDataException(GameTerms.Text("자원 설정 오류 · ", "Invalid resource · ") + GameTerms.Resource(key));
            if (opt.Mode == ValueMode.Set) CheckResource(key, opt.Value);
        }
    }

    private static void ValidateLeaders(LeaderOptions leaders)
    {
        if (!Enum.IsDefined(typeof(LeaderMode), leaders.Mode)) throw new InvalidDataException("Invalid leader mode");
        foreach (var id in leaders.Selected)
            if (LeaderDetails(id) == null) throw new InvalidDataException(GameTerms.Leader + GameTerms.Text(" 사용 불가 · ", " unavailable · ") + id);
        if (leaders.SelectionCount < 0 || leaders.SelectionCount > Metadata.Leaders.Length) throw new InvalidDataException(GameTerms.Range(GameTerms.Leader, leaders.SelectionCount, 0, Metadata.Leaders.Length));
        if (leaders.Mode == LeaderMode.Vanilla && leaders.SelectionCount > NativeLeaderCount)
            throw new InvalidDataException(GameTerms.Range(GameTerms.Leader, leaders.SelectionCount, 0, NativeLeaderCount));
    }

    public static void CheckResource(string key, int value)
    {
        int min = key == "Authority" ? CampaignLimits.MinimumAuthority : 0, max = int.MaxValue;
        // Resource-specific engine limits are checked when the native difficulty is available.
        // 자원별 게임 한도는 실제 난이도 정보를 얻을 수 있을 때 검사합니다.
        if (value < min || value > max) throw new InvalidDataException(GameTerms.Range(GameTerms.Resource(key), value, min, max));
    }
}
