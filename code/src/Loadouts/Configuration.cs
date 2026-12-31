using System.Text.Json.Serialization;

namespace CampaignCustomization.Loadouts;

public enum ValueMode
{
    Keep,
    Set,
    Add
}

public enum LeaderMode
{
    Vanilla,
    ExpandedCandidates,
    Selected,
    All
}

/// <summary>
/// Keeps explicit zero distinct from a missing adjustment when resolving starting resources.
/// 시작 자원을 계산할 때 명시한 0과 미설정을 구분합니다.
/// </summary>
public sealed class ResourceOption
{
    public ValueMode Mode { get; set; }
    public int Value { get; set; }
    public int Calculate(int before) => Mode switch {
        ValueMode.Keep => before,
        ValueMode.Set => Value,
        ValueMode.Add => checked(before + Value),
        _ => throw new InvalidDataException("Invalid resource mode")
    };
}

public sealed class ItemOptions
{
    public bool Enabled { get; set; }
    public Dictionary<string, int> Categories { get; set; } = new();
    public Dictionary<string, int> Items { get; set; } = new();
    public HashSet<string> AddItems { get; set; } = new();
    public HashSet<string> AddCategories { get; set; } = new();
    public HashSet<string> Excluded { get; set; } = new();
    public int? MinRarity { get; set; }
    public int? MaxRarity { get; set; }
}

public sealed class LeaderOptions
{
    public LeaderMode Mode { get; set; }
    // Zero delegates the number of picks to the selected difficulty.
    // 0이면 선택 인원은 현재 난이도에서 정합니다.
    public int SelectionCount { get; set; }
    public HashSet<string> Selected { get; set; } = new();
    public bool ChargeHiringCosts { get; set; }
    [JsonIgnore]
    public bool FixedTeam => Mode is LeaderMode.Selected or LeaderMode.All;
    [JsonIgnore]
    public bool PayStartingCosts => FixedTeam && ChargeHiringCosts;
    public bool ExpandHiringPool { get; set; }
}

public sealed class DifficultyOverrides
{
    public float? PlayerSupplyPercent { get; set; }
    public float? EnemySupplyPercent { get; set; }
    public float? ResalePercent { get; set; }
    public int? PlayerBaseSupplies { get; set; }
    public int? EnemyBasePoints { get; set; }
    public int? EnemySoftStart { get; set; }
    public int? EnemySoftEnd { get; set; }
    public int? DemotionRefund { get; set; }
    public int? OciRefund { get; set; }
    public int? OperationTimeoutBonus { get; set; }
    public int? LootChanceBonus { get; set; }
    public int? MinimumLootPercent { get; set; }
    public Dictionary<string, NumericEdit> Adjustments { get; set; } = new();
    public Dictionary<string, float> DeploymentPercent { get; set; } = new();
    internal static readonly string[] Slots = Enum.GetValues(typeof(Il2CppMenace.Items.ItemSlot))
        .Cast<Il2CppMenace.Items.ItemSlot>()
        .Where(slot => (int)slot >= 0 && (int)slot < (int)Il2CppMenace.Items.ItemSlot.COUNT)
        .Distinct()
        .Select(slot => slot.ToString())
        .ToArray();
    [JsonIgnore]
    public bool HasChanges => PlayerBaseSupplies.HasValue || EnemyBasePoints.HasValue ||
        EnemySoftStart.HasValue || EnemySoftEnd.HasValue || DemotionRefund.HasValue || OciRefund.HasValue ||
        DeploymentPercent.Count != 0 || PlayerSupplyPercent.HasValue || EnemySupplyPercent.HasValue || ResalePercent.HasValue ||
        OperationTimeoutBonus.HasValue || LootChanceBonus.HasValue || MinimumLootPercent.HasValue || Adjustments.Count != 0;

    public void Validate()
    {
        NumericRules.Validate(Adjustments);
        Check("PlayerSupplyPointsSlider", PlayerSupplyPercent, 0, float.MaxValue);
        Check("EnemySupplyPointsSlider", EnemySupplyPercent, 0, float.MaxValue);
        Check("PlayerBaseSupplies", PlayerBaseSupplies, 0, int.MaxValue);
        Check("EnemyBasePoints", EnemyBasePoints, 0, int.MaxValue);
        Check("EnemySoftStart", EnemySoftStart, 0, int.MaxValue);
        Check("EnemySoftEnd", EnemySoftEnd, 1, int.MaxValue);
        Check("DemotionRefundSlider", DemotionRefund, 0, int.MaxValue);
        Check("OciRefundSlider", OciRefund, 0, int.MaxValue);
        Check("OperationTimeoutBonus", OperationTimeoutBonus, int.MinValue, int.MaxValue);
        Check("LootDropChanceBonusSlider", LootChanceBonus, int.MinValue, int.MaxValue);
        Check("MinLootPctSlider", MinimumLootPercent, 0, int.MaxValue);
        if (DeploymentPercent == null) throw new InvalidDataException("Missing deployment cost settings.");
        foreach (var (slot, percent) in DeploymentPercent)
        {
            if (!Slots.Contains(slot)) throw new InvalidDataException("Unknown deployment slot: " + slot);
            Check("Slot." + slot, percent, 0, float.MaxValue);
        }
        Check("BlackMarketResaleSlider", ResalePercent, 0, float.MaxValue);
    }

    internal void ValidateSoftCap()
    {
        if (EnemySoftStart >= EnemySoftEnd) throw new InvalidDataException(GameTerms.Text(
            "적 소프트캡 시작은 끝보다 작아야 합니다", "Enemy soft cap start must be below its end"));
    }

    private static void Check(string key, float? value, float min, float max)
    {
        if (value < min) throw SettingError.For(key, SettingError.AtLeast(min));
        if (value.HasValue && (!float.IsFinite(value.Value) || value > max))
            throw SettingError.For(key, SettingError.OutOfRange(min, max));
    }
}

/// <summary>
/// Defines the versioned preset model. Property names and enum values are part of the file format.
/// 버전이 있는 프리셋 모델입니다. 속성 이름과 열거형 값은 파일 형식의 일부입니다.
/// </summary>
public sealed class StartConfig
{
    internal const int CurrentSchema = 8;
    public int SchemaVersion { get; set; } = CurrentSchema;
    public string Name { get; set; } = "";
    public Dictionary<string, NumericEdit> Inputs { get; set; } = new();
    public string NativeTemplateId { get; set; }
    public Dictionary<string, int> NativeSettings { get; set; } = new();
    public DifficultyOverrides Difficulty { get; set; } = new();
    public string Language { get; set; } = "ko";
    public Dictionary<string, ResourceOption> Resources { get; set; } = new();
    public ItemOptions Equipment { get; set; } = new();
    public LeaderOptions Leaders { get; set; } = new();
    public ResourceOption CapacityAdjustment { get; set; }
    public ResourceOption Personnel { get; set; } = new();
    public CampaignLimits Rules { get; set; } = new();
    // Keep the legacy v8 key recognizable to strict preset readers. Its value is ignored.
    [JsonIgnore]
    public bool AcknowledgeLargeInventory { get; set; }
    // A single key map is used for recovery and for resolving the launch copy.
    internal void MapInputs(Func<string, int?, int?> integer, Func<string, float?, float?> single)
    {
        var d = Difficulty;
        d.PlayerSupplyPercent = single("PlayerSupplyPointsSlider", d.PlayerSupplyPercent);
        d.EnemySupplyPercent = single("EnemySupplyPointsSlider", d.EnemySupplyPercent);
        d.ResalePercent = single("BlackMarketResaleSlider", d.ResalePercent);
        d.DemotionRefund = integer("DemotionRefundSlider", d.DemotionRefund);
        d.OciRefund = integer("OciRefundSlider", d.OciRefund);
        d.LootChanceBonus = integer("LootDropChanceBonusSlider", d.LootChanceBonus);
        d.MinimumLootPercent = integer("MinLootPctSlider", d.MinimumLootPercent);
        Rules.AuthorityBaseMaximum = integer("BaseMaxAuthoritySlider", Rules.AuthorityBaseMaximum);
        d.PlayerBaseSupplies = integer("PlayerBaseSupplies", d.PlayerBaseSupplies);
        d.EnemyBasePoints = integer("EnemyBasePoints", d.EnemyBasePoints);
        d.EnemySoftStart = integer("EnemySoftStart", d.EnemySoftStart);
        d.EnemySoftEnd = integer("EnemySoftEnd", d.EnemySoftEnd);
        d.OperationTimeoutBonus = integer("OperationTimeoutBonus", d.OperationTimeoutBonus);
        foreach (var slot in DifficultyOverrides.Slots)
        {
            float? old = d.DeploymentPercent.TryGetValue(slot, out float n) ? n : null;
            if (single("Slot." + slot, old) is float value) d.DeploymentPercent[slot] = value;
            else d.DeploymentPercent.Remove(slot);
        }
    }

    // Old profiles may carry only resolved values. An explicit input (including Add 0) wins.
    // 이전 프리셋에는 계산 결과만 있을 수 있습니다. 가산 0을 포함해 명시한 입력값을 우선합니다.
    internal void RestoreInputs()
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        void Recover(string key, double? value)
        {
            known.Add(key);
            if (value.HasValue) Inputs.TryAdd(key, new NumericEdit { Mode = NumericMode.Set, Value = value.Value });
        }
        MapInputs((key, n) => { Recover(key, n); return n; },
            (key, n) => { Recover(key, n); return n; });
        Recover("HireReduction", Rules.AuthorityReductionPerLeader);
        Recover("LeaderCount", Leaders.SelectionCount > 0 && !Leaders.FixedTeam ? Leaders.SelectionCount : null);
        foreach (var (key, edit) in Inputs)
        {
            if (!known.Contains(key)) throw new InvalidDataException("Unknown campaign input: " + key);
            if (key is "HireReduction" or "LeaderCount" &&
                (edit.Value < int.MinValue || edit.Value > int.MaxValue || edit.Value != Math.Truncate(edit.Value)))
                throw SettingError.For(key, SettingError.WholeNumber);
        }
    }
    [JsonIgnore]
    public bool HasChanges => Difficulty.HasChanges || Equipment.Enabled || Resources.Values.Any(x => x.Mode != ValueMode.Keep) ||
        Leaders.Mode != LeaderMode.Vanilla || Leaders.SelectionCount != 0 || Leaders.ExpandHiringPool || Personnel.Mode != ValueMode.Keep || Rules.HasChanges;
}

/// <summary>
/// Holds serializable campaign limits independently of the runtime patch owner.
/// 런타임 패치 관리 객체와 분리하여 직렬화할 캠페인 한도를 보관합니다.
/// </summary>
public sealed class CampaignLimits
{
    internal const int MinimumAuthority = -30;
    public int? AuthorityBaseMaximum { get; set; }
    public int? AuthorityReductionPerLeader { get; set; }
    public int? PersonnelCapacity { get; set; }
    [JsonIgnore]
    public bool HasChanges => AuthorityBaseMaximum.HasValue || AuthorityReductionPerLeader.HasValue || PersonnelCapacity.HasValue;
    // Remove the native per-hire term before applying the replacement, keeping other modifiers intact.
    // 기존 고용 보정만 빼고 지정한 감소량을 적용해 다른 보정은 그대로 유지합니다.
    public static int AdjustAuthorityMaximum(int nativeMaximum, int hired, int nativeChange, int reduction) =>
        (int)Math.Clamp((long)nativeMaximum - (long)hired * nativeChange - (long)hired * reduction,
            MinimumAuthority, int.MaxValue);
}
