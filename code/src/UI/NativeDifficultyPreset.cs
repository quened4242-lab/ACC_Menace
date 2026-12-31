using Il2CppMenace.UI;
using Il2CppMenace.UI.Menu;

namespace CampaignCustomization.UI;

/// <summary>
/// Tracks the difficulty baseline separately from slider edits and resolved launch values.
/// 난이도 기준값을 슬라이더 편집값 및 캠페인 시작 시 확정한 값과 분리해 관리합니다.
/// </summary>
internal sealed class NativeDifficultyPreset
{
    private const string HardcoreEnemies = "HardcoreEnemiesToggle";
    private readonly NewGameWindow window;
    private readonly int initialHardcore;
    private Il2CppMenace.Strategy.GlobalDifficulty preview;
    private readonly Dictionary<string, LabeledIntSlider> sliders = new();
    private readonly Dictionary<IntPtr, string> fallbackKeys = new();
    private readonly Dictionary<string, string> originals = new();

    internal string FallbackHelp(IntPtr pointer, bool english)
    {
        if (!fallbackKeys.TryGetValue(pointer, out var key)) return null;
        return originals.GetValueOrDefault(key) ?? SettingHelp.Native(key, english);
    }

    // Only surface the game's paragraph on the extension when its own control is hidden.
    // 원본 조작부가 숨겨진 경우에만 확장 조작부에 게임 원문을 함께 표시합니다.
    internal string Extended(string key, bool hidden, string note, bool english)
    {
        if (!hidden || !originals.TryGetValue(key, out var original)) return note;
        return original + "\n\n" + GameTerms.Text("모드 설정", "Mod settings") + "\n" + note;
    }

    private void BindHelp(string name, LabeledElement element)
    {
        string original = element.tooltip;
        if (string.IsNullOrWhiteSpace(original)) original = SettingHelp.GameDescription(name);
        if (!string.IsNullOrWhiteSpace(original)) originals[name] = original;
        if (!element.HasTooltip() && element.m_InteractiveElement?.m_CreateTooltipFunc == null)
            fallbackKeys[element.Pointer] = name;
    }

    internal LabeledIntSlider Slider(string key) => sliders.GetValueOrDefault(key);
    private readonly Dictionary<string, (Func<int> Read, Action<int> Set, Func<int, bool> Valid)> controls = new();
    private readonly Dictionary<string, int> baseline = new();

    internal NativeDifficultyPreset(NewGameWindow window)
    {
        this.window = window;
        Bind(HardcoreEnemies, window.m_HardcoreEnemiesToggle);
        initialHardcore = controls[HardcoreEnemies].Read();
        Bind("PlayerSupplyPointsSlider", window.m_PlayerSupplyPointsSlider);
        Bind("EnemySupplyPointsSlider", window.m_EnemySupplyPointsSlider);
        Bind("EnemyActivityAmountDropdown", window.m_EnemyActivityAmountDropdown);
        Bind("DemotionRefundSlider", window.m_DemotionRefundSlider);
        Bind("OciRefundSlider", window.m_OciRefundSlider);
        Bind("BlackMarketResaleSlider", window.m_BlackMarketResaleSlider);
        Bind("LootDropChanceBonusSlider", window.m_LootDropChanceBonusSlider);
        Bind("MinLootPctSlider", window.m_MinLootPctSlider);
        Bind("BlackMarketHeadstartToggle", window.m_BlackMarketHeadstartToggle);
        Bind("RestockBlackMarketAfterMissionsToggle", window.m_RestockBlackMarketAfterMissionsToggle);
        Bind("CheapBlackMarketRestockToggle", window.m_CheapBlackMarketRestockToggle);
        Bind("InitialAuthoritySlider", window.m_InitialAuthoritySlider);
        Bind("BaseMaxAuthoritySlider", window.m_BaseMaxAuthoritySlider);
        Bind("InitialSquaddiesSlider", window.m_InitialSquaddiesSlider);
        Bind("InitialMaxSquaddiesSlider", window.m_InitialMaxSquaddiesSlider);
        Bind("InitialPromotionPointsSlider", window.m_InitialPromotionPointsSlider);
        Bind("InitialOciPointsSlider", window.m_InitialOciPointsSlider);
        Bind("InitialLeadersSlider", window.m_InitialLeadersSlider);
        Bind("LargerMagazinesToggle", window.m_LargerMagazinesToggle);
        Bind("CheaperArmorsToggle", window.m_CheaperArmorsToggle);
        Bind("NoExhaustionToggle", window.m_NoExhaustionToggle);
        Bind("GuaranteedLeaderGrowthToggle", window.m_GuaranteedLeaderGrowthToggle);
        Bind("SquaddieRescueDropdown", window.m_SquaddieRescueDropdown);
        Bind("UnlimitedLootableEnemiesToggle", window.m_UnlimitedLootableEnemiesToggle);
        RememberBaseline();
    }

    private void Bind(string name, LabeledIntSlider slider)
    {
        sliders.Add(name, slider);
        BindHelp(name, slider);
        controls.Add(name, (slider.GetValue, slider.SetValue, v => v >= slider.m_Slider.lowValue && v <= slider.m_Slider.highValue));
    }

    private void Bind(string name, LabeledToggle toggle)
    {
        BindHelp(name, toggle);
        controls.Add(name, (() => toggle.GetValue() ? 1 : 0, v => toggle.SetValue(v == 1), v => v is 0 or 1));
    }

    private void Bind(string name, LabeledDropdown menu)
    {
        BindHelp(name, menu);
        controls.Add(name, (menu.GetValueIdx, v => menu.SetValue(v, true), v => v >= 0 && v < menu.m_Values.Count));
    }

    internal void RememberBaseline()
    {
        preview = null;
        baseline.Clear();
        foreach (var kv in controls)
            baseline[kv.Key] = kv.Value.Read();
        baseline[HardcoreEnemies] = initialHardcore;
        RefreshSliderLabels();
    }

    internal void RefreshSliderLabels()
    {
        var activity = Activity;
        int index = activity.GetValueIdx();
        if (index >= 0 && index < activity.m_Values.Count)
            activity.m_Dropdown.SetValueWithoutNotify(activity.m_Values[index]);
        // Presets can move a detached slider without delivering its ChangeEvent.
        // 분리된 슬라이더는 프리셋으로 값이 바뀌어도 ChangeEvent가 전달되지 않을 수 있습니다.
        foreach (var (key, slider) in sliders)
        {
            int value = slider.m_Slider.value;
            var format = slider.m_FormatValueFunc;
            slider.m_ValueLabel.text = format != null ? format.Invoke(value) : (key == "BaseMaxAuthoritySlider" ? NewGameWindow.ConvertBaseMaxAuthorityFromSlider(value) : value).ToString();
        }
    }

    internal double DisplayBaseline(string key)
    {
        if (key == "BaseMaxAuthoritySlider") return NewGameWindow.ConvertBaseMaxAuthorityFromSlider(Default(key));
        if (sliders.ContainsKey(key)) return Default(key);
        return DifficultyValue(key);
    }

    internal double DifficultyValue(string key)
    {
        if (key == "Slot.InfantryArmor" && Default("CheaperArmorsToggle") != 0) return 50;
        return TemplateValue(key);
    }

    private double TemplateValue(string key)
    {
        preview ??= new Il2CppMenace.Strategy.GlobalDifficulty(
            Il2CppMenace.GameConfig.Get().GlobalDifficulties[window.m_DifficultyDropdown.GetValueIdx()],
            Il2CppMenace.Strategy.StrategyConfig.GetDefault());
        return key switch {
            "PlayerBaseSupplies" => preview.PlayerBaseSupplies,
            "EnemyBasePoints" => preview.EnemyArmyPoints,
            "EnemySoftStart" => preview.EnemyArmyPointsSoftCap.x,
            "EnemySoftEnd" => preview.EnemyArmyPointsSoftCap.y,
            "OperationTimeoutBonus" => preview.InitialStrategyVars[(int)Il2CppMenace.Strategy.StrategyVars.OperationsTimeoutBonus],
            _ when key.StartsWith("Slot.", StringComparison.Ordinal) =>
                preview.ItemsDeployCostMult[(int)Enum.Parse<Il2CppMenace.Items.ItemSlot>(key[5..])] * 100d,
            _ => throw new ArgumentException(key)
        };
    }

    internal LabeledDropdown Activity => window.m_EnemyActivityAmountDropdown;
    internal int ActivityPresetIndex => Default("EnemyActivityAmountDropdown");
    internal string Title => window.m_DifficultyDropdown.m_Dropdown.value;

    internal int Default(string key) => baseline[key];
    internal string CurrentSetting(string key, bool english) =>
        controls.TryGetValue(key, out var control) ? Describe(key, control.Read(), english) : null;

    internal string Describe(string key, int value, bool english)
    {
        if (key == "BaseMaxAuthoritySlider") return NewGameWindow.ConvertBaseMaxAuthorityFromSlider(value).ToString();
        if (key.EndsWith("Toggle", StringComparison.Ordinal))
            return value == 1 ? GameTerms.Text("켜짐", "On") : GameTerms.Text("꺼짐", "Off");
        var menu = key switch
        {
            "EnemyActivityAmountDropdown" => Activity,
            "SquaddieRescueDropdown" => window.m_SquaddieRescueDropdown,
            _ => null
        };
        if (menu != null && value >= 0 && value < menu.m_Values.Count) return menu.m_Values[value];
        return value.ToString();
    }

    internal static bool Overridden(Loadouts.StartConfig config, string key)
    {
        // The rule table supplies both the tooltip baseline and the value frozen for launch.
        // 툴팁 기준값과 시작 시 확정할 값은 모두 규칙 표에 적힌 조작부에서 가져옵니다.
        foreach (var rule in Loadouts.NumericRules.Strategy)
            if (rule.Control == key) return config.Difficulty.Adjustments.ContainsKey(Loadouts.NumericRules.CampaignPrefix + rule.Key);

        bool Resource(string id) => config.Resources.TryGetValue(id, out var option) && option.Mode != Loadouts.ValueMode.Keep;
        return key switch {
            "InitialLeadersSlider" => config.Leaders.FixedTeam || config.Inputs.ContainsKey("LeaderCount"),
            "InitialAuthoritySlider" => Resource("Authority"),
            "InitialPromotionPointsSlider" => Resource("PromotionPoints"),
            "InitialOciPointsSlider" => Resource("OciComponents"),
            "InitialSquaddiesSlider" => config.Personnel.Mode != Loadouts.ValueMode.Keep,
            "InitialMaxSquaddiesSlider" => config.Rules.PersonnelCapacity.HasValue,
            "CheaperArmorsToggle" => config.Inputs.ContainsKey("Slot.InfantryArmor"),
            _ => config.Inputs.ContainsKey(key)
        };
    }

    // Only the launch copy needs these values after the native window closes.
    // 게임 창이 닫힌 뒤에도 이 값이 필요한 대상은 캠페인 시작용 사본뿐입니다.
    internal void FreezeDefaults(Loadouts.StartConfig config)
    {
        foreach (string key in controls.Keys)
            if (Overridden(config, key)) config.NativeSettings[key] = Default(key);
    }

    // Resolve offsets against the same baseline shown in the editor. Set values need no native lookup.
    // 가산값은 편집기에 표시한 기준으로 계산합니다. 지정값은 게임 기준값을 조회할 필요가 없습니다.
    private void ResolveInputs(Loadouts.StartConfig config)
    {
        double? Resolve(string key) => config.Inputs.TryGetValue(key, out var edit) ? ResolveInput(key, edit) : null;
        config.MapInputs((key, _) => (int?)Resolve(key), (key, _) => (float?)Resolve(key));
    }

    private static readonly HashSet<string> integerInputs = FindIntegerInputs();

    // MapInputs already separates whole-number settings from percentages.
    // MapInputs에서 이미 정수 설정과 백분율 설정을 구분합니다.
    private static HashSet<string> FindIntegerInputs()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        new Loadouts.StartConfig().MapInputs((key, value) => { keys.Add(key); return value; }, (_, value) => value);
        return keys;
    }

    // The editor calls this when an input is stored. Capture repeats it because the difficulty baseline can change later.
    // 편집기는 입력을 저장할 때 호출합니다. 이후 난이도 기준값이 바뀔 수 있어 설정을 수집할 때 다시 검사합니다.
    internal double ResolveInput(string key, Loadouts.NumericEdit edit)
    {
        if (edit == null || edit.Mode is not (Loadouts.NumericMode.Set or Loadouts.NumericMode.Add))
            throw new InvalidDataException(key);
        bool whole = integerInputs.Contains(key);
        double minimum = key switch {
            "OperationTimeoutBonus" or "LootDropChanceBonusSlider" => int.MinValue,
            "EnemySoftEnd" => 1,
            _ => 0
        };
        double maximum = whole ? int.MaxValue : float.MaxValue;
        double result = edit.Mode == Loadouts.NumericMode.Set ? edit.Value : DisplayBaseline(key) + edit.Value;
        if (whole && result != Math.Truncate(result)) throw Loadouts.SettingError.For(key, Loadouts.SettingError.WholeNumber);
        if (result < minimum && minimum >= 0)
            throw Loadouts.SettingError.For(key, edit.Mode == Loadouts.NumericMode.Set
                ? Loadouts.SettingError.AtLeast(minimum)
                : Loadouts.SettingError.Result(result, minimum));
        if (!double.IsFinite(result) || result < minimum || result > maximum)
            throw Loadouts.SettingError.For(key, Loadouts.SettingError.OutOfRange(minimum, maximum));
        return result;
    }

    internal void Capture(Loadouts.StartConfig config)
    {
        config.NativeTemplateId = Il2CppMenace.GameConfig.Get().GlobalDifficulties[window.m_DifficultyDropdown.GetValueIdx()].GetID();
        ResolveInputs(config);
        config.NativeSettings = new();
        foreach (var kv in controls)
        {
            int current = kv.Value.Read();
            // Hardcore enemies is a campaign creation argument independent of the difficulty template.
            // 하드코어 적은 난이도 템플릿과 독립적인 캠페인 생성 인수입니다.
            if (kv.Key == HardcoreEnemies || baseline[kv.Key] != current) config.NativeSettings[kv.Key] = current;
        }
    }

    private static int TemplateIndex(string id)
    {
        var templates = Il2CppMenace.GameConfig.Get().GlobalDifficulties;
        for (int i = 0; i < templates.Length; i++)
            if (templates[i]?.GetID() == id) return i;
        return -1;
    }

    // Lets the rest of a preset load when its difficulty or a control value does not exist here.
    // The current difficulty and the control's default take their place.
    // 기준 난이도나 조작부의 값이 현재 게임에 없어도 프리셋의 나머지를 불러올 수 있게 합니다.
    // 빠진 자리에는 현재 난이도와 조작부의 기본값을 사용합니다.
    internal void DropUnavailable(Loadouts.StartConfig config, Action<string> skipped)
    {
        if (config.NativeTemplateId != null)
        {
            int index = TemplateIndex(config.NativeTemplateId);
            if (index < 0 || index >= window.m_DifficultyDropdown.m_Values.Count)
            {
                skipped(GameTerms.Text("기준 난이도", "Base difficulty") + " " + config.NativeTemplateId);
                config.NativeTemplateId = null;
            }
        }
        if (config.NativeSettings == null) return;
        foreach (string key in config.NativeSettings.Keys.ToArray())
        {
            if (controls.TryGetValue(key, out var control) && control.Valid(config.NativeSettings[key])) continue;
            config.NativeSettings.Remove(key);
            skipped(key);
        }
    }

    internal void Restore(Loadouts.StartConfig config)
    {
        if (config.NativeSettings == null) throw new InvalidDataException("Missing native settings");
        int index = window.m_DifficultyDropdown.GetValueIdx();
        if (config.NativeTemplateId != null) index = TemplateIndex(config.NativeTemplateId);
        if (index < 0 || index >= window.m_DifficultyDropdown.m_Values.Count)
            throw new InvalidDataException(GameTerms.Text("프리셋의 기준 난이도를 현재 게임에서 찾을 수 없습니다.",
                "The preset's base difficulty is not available in this game version."));
        foreach (var (key, value) in config.NativeSettings)
            if (!controls.TryGetValue(key, out var control) || !control.Valid(value))
                throw Loadouts.SettingError.For(key, GameTerms.Text(" · 저장된 값을 게임 조작부에 적용할 수 없습니다.",
                    " · The saved value does not fit the game's control."));
        if (index != window.m_DifficultyDropdown.GetValueIdx()) window.m_DifficultyDropdown.SetValue(index, true);
        window.ApplySelectedDifficultyTemplateToElements();
        // ApplySelectedDifficultyTemplateToElements refreshes the baseline through Sync.
        // ApplySelectedDifficultyTemplateToElements에서 Sync를 거쳐 기준값을 갱신합니다.
        if (!config.NativeSettings.ContainsKey(HardcoreEnemies)) controls[HardcoreEnemies].Set(initialHardcore);
        foreach (var (key, value) in config.NativeSettings)
            controls[key].Set(value);
        RefreshSliderLabels();
    }
}
