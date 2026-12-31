using CampaignCustomization.Campaign;
using CampaignCustomization.Loadouts;
using Il2CppMenace.Strategy;
using Il2CppMenace.UI;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

/// <summary>
/// Collects hiring rules and validates picker counts against the current candidate pool.
/// 고용 규칙을 수집하고 현재 후보 명단을 기준으로 선택 인원을 검사합니다.
/// </summary>
internal sealed class CampaignRuleEditor : IDisposable
{
    private sealed class IntegerOption
    {
        internal readonly VisualElement Root = new();
        private readonly LabeledDropdown mode;
        private readonly string title, note;
        private Action<int> describe;
        private readonly TextField field = new("수치 / Value");
        private readonly VisualElement baseline = new();
        private readonly Action<bool> blank;

        internal IntegerOption(string title, string help)
        {
            mode = new LabeledDropdown(title, new string[] { "기본 / Keep", "지정 / Set", "가산 / Add" }, 0, true, null);
            this.title = title;
            note = help;
            Root.Add(mode);
            Root.Add(baseline);
            Root.Add(field);
            blank = SettingsStyle.BlankNotice(field, Root);
            Display(0);
            mode.SetOnValueChangedAction((Action<int>)Display);
        }

        internal void Describe(bool english, Action<VisualElement, string> help, NativeDifficultyPreset native, LeaderMode team)
        {
            SettingsStyle.LocalizeMode(mode, title, english);
            describe = index =>
            {
                bool leaders = defaultValue == null;
                string text = SettingHelp.Select(note, english);
                string label = index == 2 ? GameTerms.Text("증감", "Change") : GameTerms.Text("지정", "Set");
                if (leaders)
                {
                    int candidates = team == LeaderMode.ExpandedCandidates ? Catalog.Metadata.Leaders.Length : Catalog.NativeLeaderCount;
                    int basis = native.Default("InitialLeadersSlider");
                    if (index == 2) label += GameTerms.Format($" · 기준 {basis}", $" from {basis}");
                    label += GameTerms.Format($" · 1–{candidates}명 선택", $" · pick 1–{candidates}");
                    text = native.Extended("InitialLeadersSlider", index != 0, text, english);
                }
                else
                {
                    defaultValue.text = GameTerms.Text("기준 ", "Base ") + checked(-StrategyConfig.GetDefault().MaxAuthorityChangePerHiredLeader);
                    label += GameTerms.Text(" · 감소량 ≥ 0", " · loss ≥ 0");
                }
                field.label = label;
                help(mode, text);
            };
            describe(mode.GetValueIdx());
            blank(mode.GetValueIdx() != 0);
        }

        internal void Attach(VisualElement original) => baseline.Add(original);

        internal void ShowDefault(int value)
        {
            var label = SettingsStyle.DefaultValue(mode);
            label.text = value.ToString();
            defaultValue = label;
        }

        private Label defaultValue;

        private void Display(int index)
        {
            describe?.Invoke(index);
            if (index == 0) field.SetValueWithoutNotify("");
            baseline.style.display = index == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            field.style.display = index == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            blank(index != 0);
        }

        internal int? Read(int original)
        {
            int index = mode.GetValueIdx();
            if (index == 0 || string.IsNullOrWhiteSpace(field.value)) return null;
            if (!int.TryParse(field.value, out int n)) throw new InvalidDataException(mode.m_Label.text + GameTerms.Text(" · 정수를 입력하세요.", " · Enter a whole number."));
            return index == 1 ? n : checked(original + n);
        }

        internal void Save(StartConfig config, string key)
        {
            int index = mode.GetValueIdx();
            if (index == 0 || string.IsNullOrWhiteSpace(field.value))
                config.Inputs.Remove(key);
            else
                config.Inputs[key] = new NumericEdit { Mode = (NumericMode)(index - 1), Value = int.Parse(field.value) };
        }

        internal void Restore(StartConfig config, string key)
        {
            var option = config.Inputs.GetValueOrDefault(key);
            int index = option == null ? 0 : (int)option.Mode + 1;
            mode.SetValue(index, true);
            Display(index);
            field.value = option?.Value.ToString() ?? "";
            blank(index != 0);
        }

        internal Action Remember()
        {
            int index = mode.GetValueIdx();
            string text = field.value;
            return () =>
            {
                mode.SetValue(index, true);
                Display(index);
                field.value = text;
                blank(index != 0);
            };
        }

        internal void Dispose()
        {
            describe = null;
            mode.SetOnValueChangedAction(null);
        }
    }

    private readonly IntegerOption reduction = new("고용당 최대 지휘력 감소 / Authority lost per hire",
        "분대장 한 명당 최대 지휘력에서 뺄 양입니다. 지정 0은 고용에 따른 한도 감소를 없앱니다. 고용비는 그대로입니다. / Reduces maximum authority per hired leader. Set to 0 removes this reduction. Hiring costs still apply.");
    private readonly IntegerOption count = new("시작 분대장 선택 인원 / Starting leader count",
        "시작 후보 중 직접 고를 인원입니다. 후보 확대만으로 선택 인원이 늘어나지는 않습니다. / How many leaders to pick. Expanding the pool alone does not increase the number of picks.");
    private readonly Toggle hiring = new("선택 후 고용 후보 확대 / Expand hiring pool");
    private readonly Label feedback = SettingsStyle.Feedback();
    private readonly NativeDifficultyPreset native;
    private LeaderMode team;
    internal VisualElement AuthorityRow => reduction.Root;
    internal VisualElement LeaderRows { get; } = new();

    internal CampaignRuleEditor(NativeDifficultyPreset native)
    {
        this.native = native;
        reduction.ShowDefault(checked(-StrategyConfig.GetDefault().MaxAuthorityChangePerHiredLeader));
        LeaderRows.Add(count.Root);
        LeaderRows.Add(hiring);
        LeaderRows.Add(feedback);
    }

    internal void Describe(bool english, Action<VisualElement, string> help)
    {
        reduction.Describe(english, help, native, team);
        if (team is not (LeaderMode.Selected or LeaderMode.All)) count.Describe(english, help, native, team);
        hiring.label = GameTerms.Text("선택 후 고용 후보 확대", "Expand hiring pool after selection");
        help(hiring, GameTerms.Text("시작 팀을 구성한 뒤 고용할 수 있는 후보를 늘립니다. 시작 선택 인원에는 영향을 주지 않습니다.", "Adds candidates for later hiring. It does not grant more starting picks."));
    }

    internal void AttachNative() => count.Attach(native.Slider("InitialLeadersSlider"));

    internal void SetMode(LeaderMode mode)
    {
        team = mode;
        count.Root.style.display = mode is LeaderMode.All or LeaderMode.Selected ? DisplayStyle.None : DisplayStyle.Flex;
    }

    internal void ResetAuthority() => reduction.Restore(new StartConfig(), "HireReduction");

    internal void ResetLeaders()
    {
        count.Restore(new StartConfig(), "LeaderCount");
        hiring.value = false;
        SetMode(LeaderMode.Vanilla);
    }

    internal Action Remember()
    {
        var inputs = new[] { reduction.Remember(), count.Remember() };
        bool expand = hiring.value;
        var selected = team;
        return () =>
        {
            foreach (var input in inputs) input();
            hiring.value = expand;
            SetMode(selected);
        };
    }

    private bool ReadLeaders(out LeaderStartOptions options)
    {
        options = default;
        try
        {
            bool expanded = team == LeaderMode.ExpandedCandidates;
            var n = team is LeaderMode.Selected or LeaderMode.All ? null : count.Read(native.Default("InitialLeadersSlider"));
            return LeaderStartOptions.TryRead(expanded, n?.ToString(), hiring.value, expanded ? Catalog.Metadata.Leaders.Length : Catalog.NativeLeaderCount, out options);
        }
        catch (Exception error)
        {
            feedback.text = error.Message;
            return false;
        }
    }

    internal CampaignRuleValues Capture(StartConfig config, StartingAmounts amounts)
    {
        feedback.text = "";
        var loss = reduction.Read(checked(-StrategyConfig.GetDefault().MaxAuthorityChangePerHiredLeader));
        if (loss < 0) throw new InvalidDataException(GameTerms.Authority + GameTerms.Text(" · 고용당 감소량은 0 이상이어야 합니다.", " · Reduction per hire must be nonnegative."));
        if (!ReadLeaders(out var leaders)) throw new InvalidDataException(GameTerms.Leader + GameTerms.Text(" 선택 인원을 확인하세요.", " · Check the selection count."));
        reduction.Save(config, "HireReduction");
        if (team is LeaderMode.Selected or LeaderMode.All)
            config.Inputs.Remove("LeaderCount");
        else
            count.Save(config, "LeaderCount");
        config.Rules.AuthorityReductionPerLeader = loss;
        config.Leaders.SelectionCount = leaders.PickCount ?? 0;
        if (!config.Leaders.FixedTeam) config.Leaders.ChargeHiringCosts = false;
        config.Leaders.ExpandHiringPool = hiring.value;
        return new CampaignRuleValues(loss.HasValue ? CampaignRuleLaunch.EncodeValue(loss.Value) : 0,
            amounts, leaders, config);
    }

    internal void Restore(StartConfig config)
    {
        reduction.Restore(config, "HireReduction");
        count.Restore(config, "LeaderCount");
        hiring.value = config.Leaders.ExpandHiringPool;
        SetMode(config.Leaders.Mode);
    }

    public void Dispose()
    {
        reduction.Dispose();
        count.Dispose();
    }
}
