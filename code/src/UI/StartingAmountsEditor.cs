using CampaignCustomization.Campaign;
using Il2CppMenace.Strategy;
using Il2CppMenace.UI;
using Il2CppMenace.UI.Menu;
using UnityEngine.UIElements;
using AmountMode = CampaignCustomization.Loadouts.ValueMode;

namespace CampaignCustomization.UI;

/// <summary>
/// Binds starting resources to native sliders and preserves explicit offsets in presets.
/// 시작 자원을 게임 슬라이더에 연결하고 프리셋에는 명시한 증감량을 보존합니다.
/// </summary>
internal sealed class StartingAmountsEditor : IDisposable
{
    internal VisualElement Root { get; } = new();
    private readonly Label resources = SettingsStyle.Heading(""), roster = SettingsStyle.Heading("");
    private readonly NativeDifficultyPreset difficulty;
    private readonly AmountRow promotion, oci, personnel, capacity;
    private bool english;
    private readonly Label error = SettingsStyle.Feedback();

    internal StartingAmountsEditor(NewGameWindow window, NativeDifficultyPreset difficulty)
    {
        this.difficulty = difficulty;
        var config = StrategyConfig.GetDefault();
        Root.Add(resources);
        promotion = new AmountRow(Root, "초기 진급 포인트 / Promotion points", window.m_InitialPromotionPointsSlider, () => difficulty.Default("InitialPromotionPointsSlider"),
            config.GetVarMin(StrategyVars.PromotionPoints), config.GetVarMaxRaw(StrategyVars.PromotionPoints), true);
        oci = new AmountRow(Root, "초기 OCI 부품 / OCI components", window.m_InitialOciPointsSlider, () => difficulty.Default("InitialOciPointsSlider"),
            config.GetVarMin(StrategyVars.OciComponents), config.GetVarMaxRaw(StrategyVars.OciComponents), true);
        Root.Add(roster);
        personnel = new AmountRow(Root, "초기 분대원 / Starting personnel", window.m_InitialSquaddiesSlider, () => difficulty.Default("InitialSquaddiesSlider"));
        capacity = new AmountRow(Root, "최대 분대원 수 / Personnel capacity", window.m_InitialMaxSquaddiesSlider, () => difficulty.Default("InitialMaxSquaddiesSlider"));
        Root.Add(error);
    }

    internal void Describe(bool english, Action<VisualElement, string> help)
    {
        this.english = english;
        resources.text = GameTerms.Text("진급과 함선 자원", "Promotion & ship resources");
        roster.text = GameTerms.Text("시작 병력과 수용량", "Starting personnel & capacity");
        promotion.Describe(english, help, difficulty, "InitialPromotionPointsSlider",
            GameTerms.Text("시작 시 진급에 쓸 포인트를 정합니다. 이후 임무 보상은 별도입니다.", "Sets the points available for promotions at campaign start. Mission rewards are separate."));
        oci.Describe(english, help, difficulty, "InitialOciPointsSlider",
            GameTerms.Text("함선 모듈 설치에 쓸 시작 부품입니다. 설계도는 아래에서 따로 해금합니다.", "Starting components pay for installations. Unlock module blueprints separately below."));
        personnel.Describe(english, help, difficulty, "InitialSquaddiesSlider",
            GameTerms.Text("분대장을 제외한 시작 분대원 수입니다. 수용량을 넘을 수 없습니다.", "Squaddies on the starting roster, excluding leaders. They must fit within capacity."));
        capacity.Describe(english, help, difficulty, "InitialMaxSquaddiesSlider",
            GameTerms.Text("새 분대원을 받을 공간을 정합니다. 수용량만 늘려도 시작 병력이 늘어나지는 않습니다.", "Sets roster capacity. Increasing it leaves room for recruits without adding squaddies."));
    }

    internal void ArrangeNativeInputs()
    {
        promotion.AttachNative();
        oci.AttachNative();
        personnel.AttachNative();
        capacity.AttachNative();
    }

    internal StartingAmounts Capture(Loadouts.StartConfig config)
    {
        config.Resources["PromotionPoints"] = promotion.Option(out var points);
        config.Resources["OciComponents"] = oci.Option(out var components);
        config.Personnel = personnel.Option(out var count);
        config.CapacityAdjustment = capacity.Option(out var cap);
        config.Rules.PersonnelCapacity = cap;
        var values = new StartingAmounts(points, components, count, cap);
        string message = values.PersonnelError(personnel.NativeValue, capacity.NativeValue);
        error.text = SettingHelp.Select(message, english) ?? "";
        if (message != null) throw new InvalidDataException(message);
        return values;
    }

    internal void Restore(Loadouts.StartConfig config)
    {
        promotion.Restore(config.Resources.GetValueOrDefault("PromotionPoints"));
        oci.Restore(config.Resources.GetValueOrDefault("OciComponents"));
        personnel.Restore(config.Personnel);
        capacity.Restore(config.CapacityAdjustment ?? (config.Rules.PersonnelCapacity is int cap
            ? new Loadouts.ResourceOption { Mode = Loadouts.ValueMode.Set, Value = cap }
            : null));
    }

    // Returns an action that puts back the current modes and text, including text that is not valid yet.
    // 아직 유효하지 않은 문구까지 포함해 현재 방식과 입력을 되돌리는 동작을 반환합니다.
    internal Action Remember()
    {
        var rows = new[] { promotion.Remember(), oci.Remember(), personnel.Remember(), capacity.Remember() };
        return () =>
        {
            foreach (var row in rows) row();
        };
    }

    public void Dispose()
    {
        promotion.Dispose();
        oci.Dispose();
        personnel.Dispose();
        capacity.Dispose();
    }

    private sealed class AmountRow : IDisposable
    {

        private readonly string title;
        private Action<int> describe;
        private readonly VisualElement baseline = new();
        private readonly LabeledIntSlider native;
        private readonly LabeledDropdown mode;
        private readonly TextField input = new("값 / Amount");
        private readonly Label message = SettingsStyle.Feedback();
        private readonly int min, max;
        private readonly Func<int> preset;
        private readonly Action<bool> blank;
        private readonly bool signedAdd;
        private readonly bool nativeEnabled;

        internal int NativeValue => native.GetValue();

        internal AmountRow(VisualElement section, string title, LabeledIntSlider native,
            Func<int> preset, int min = 0, int max = int.MaxValue, bool signedAdd = true)
        {
            this.native = native;
            this.preset = preset;
            this.min = min;
            this.max = max;
            this.signedAdd = signedAdd;
            nativeEnabled = native.m_Slider.enabledSelf;
            mode = new LabeledDropdown(title, new string[] { "기본 / Keep", "지정 / Set", "가산 / Add" }, 0, true, null);
            this.title = title;
            section.Add(mode);
            section.Add(baseline);
            section.Add(input);
            blank = SettingsStyle.BlankNotice(input, section);
            section.Add(message);
            SetMode(0);
            mode.SetOnValueChangedAction((Action<int>)SetMode);
        }

        internal void Describe(bool english, Action<VisualElement, string> help, NativeDifficultyPreset difficulty, string key, string note)
        {
            string heading = key switch
            {
                "InitialPromotionPointsSlider" => GameTerms.Resource("PromotionPoints"),
                "InitialOciPointsSlider" => GameTerms.Resource("OciComponents"),
                "InitialSquaddiesSlider" => GameTerms.Personnel,
                "InitialMaxSquaddiesSlider" => GameTerms.Capacity,
                _ => title
            };
            SettingsStyle.LocalizeMode(mode, heading, english);
            describe = index =>
            {
                string limits = max == int.MaxValue ? $"≥ {min}" : $"{min}–{max}";
                input.label = index == 2
                    ? GameTerms.Format($"기준 {preset()} 대비 증감 · 결과 {limits}", $"Change from {preset()} · result {limits}")
                    : GameTerms.Format($"지정 · {limits}", $"Set · {limits}");
                help(mode, difficulty.Extended(key, index != 0, note, english));
            };
            describe(mode.GetValueIdx());
            blank(mode.GetValueIdx() != 0);
        }

        internal void AttachNative() => baseline.Add(native);

        internal Loadouts.ResourceOption Option(out int? resolved)
        {
            int index = string.IsNullOrWhiteSpace(input.value) ? 0 : mode.GetValueIdx();
            if (!Read(out resolved)) throw new InvalidDataException(message.text);
            return new Loadouts.ResourceOption { Mode = (Loadouts.ValueMode)index,
                Value = index == 0 ? 0 : int.Parse(input.value, System.Globalization.CultureInfo.InvariantCulture) };
        }

        internal void Restore(Loadouts.ResourceOption saved)
        {
            var selected = saved?.Mode ?? Loadouts.ValueMode.Keep;
            int value = saved?.Value ?? 0;
            mode.SetValue((int)selected, true);
            SetMode((int)selected);
            input.value = selected == Loadouts.ValueMode.Keep ? "" : value.ToString();
            blank(selected != Loadouts.ValueMode.Keep);
        }

        internal Action Remember()
        {
            int index = mode.GetValueIdx();
            string text = input.value;
            return () =>
            {
                mode.SetValue(index, true);
                SetMode(index);
                input.value = text;
                blank(index != (int)AmountMode.Keep);
            };
        }

        private void SetMode(int index)
        {
            describe?.Invoke(index);
            if (index == 0) input.SetValueWithoutNotify("");
            input.style.display = index == (int)AmountMode.Keep ? DisplayStyle.None : DisplayStyle.Flex;
            baseline.style.display = index == (int)AmountMode.Keep ? DisplayStyle.Flex : DisplayStyle.None;
            native.m_Slider.SetEnabled(nativeEnabled && index != (int)AmountMode.Set);
            message.text = "";
            blank(index != (int)AmountMode.Keep);
        }

        internal bool Read(out int? result)
        {
            var selected = string.IsNullOrWhiteSpace(input.value) ? AmountMode.Keep : (AmountMode)mode.GetValueIdx();
            if (StartingAmounts.TryResolve(selected, input.value, selected == AmountMode.Add ? preset() : NativeValue, min, max, signedAdd, out result))
            {
                message.text = "";
                return true;
            }
            message.text = mode.m_Label.text + GameTerms.Format($" · 결과가 {min}–{max} 범위에 들도록 정수를 입력하세요.", $" · Enter a whole number giving a result of {min}–{max}.");
            input.Focus();
            return false;
        }

        public void Dispose()
        {
            describe = null;
            mode.SetOnValueChangedAction(null);
            native.m_Slider.SetEnabled(nativeEnabled);
        }
    }
}
