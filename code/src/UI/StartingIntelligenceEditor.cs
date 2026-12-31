using Il2CppMenace.Strategy;
using Il2CppMenace.UI;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

/// <summary>
/// Uses the strategy configuration as the intelligence baseline and validates the resolved amount.
/// 전략 설정에서 정보의 기준값을 가져오고 조정 후 수치를 검사합니다.
/// </summary>
internal sealed class StartingIntelligenceEditor : IDisposable
{
    private const StrategyVars Resource = StrategyVars.Intelligence;
    private readonly LabeledDropdown mode;
    private readonly Label nativeAmount;
    private readonly Action<bool> blank;
    private readonly TextField delta = new("정보 수치 / Intelligence amount");
    public VisualElement Root { get; } = new() { name = "CampaignCustomizationStartingIntelligence" };

    public StartingIntelligenceEditor()
    {
        mode = new LabeledDropdown("시작 정보 / Starting intelligence",
            new string[] { "기본 / Keep", "지정 / Set", "가산 / Add" }, 0, true, null);
        nativeAmount = SettingsStyle.DefaultValue(mode);
        nativeAmount.text = StrategyConfig.GetDefault().GetVarInitial(Resource).ToString();
        Root.Add(mode);
        Root.Add(delta);
        blank = SettingsStyle.BlankNotice(delta, Root);
        SetMode(0);
        mode.SetOnValueChangedAction((Action<int>)SetMode);
    }

    internal void Describe(bool english, Action<VisualElement, string> help)
    {
        SettingsStyle.LocalizeMode(mode, GameTerms.InitialIntelligence, english);
        help(mode, GameTerms.Text("가산은 게임의 초기 정보력을 기준으로 합니다. 지정에 0을 입력하면 0으로 설정하고, 비워 두면 초기값을 유지합니다.", "Add adjusts the game's initial intelligence. Set to 0 explicitly requests zero. A blank field keeps the initial amount."));
        DescribeValue(mode.GetValueIdx());
        blank(mode.GetValueIdx() != 0);
    }

    private void DescribeValue(int index)
    {
        var config = StrategyConfig.GetDefault();
        string limits = $"{config.GetVarMin(Resource)}–{config.GetVarMaxRaw(Resource)}";
        nativeAmount.text = GameTerms.Text("기준 ", "Base ") + config.GetVarInitial(Resource);
        delta.label = index == 2 ? GameTerms.Format($"증감 · 결과 {limits}", $"Change · result {limits}")
            : GameTerms.Format($"지정 · {limits}", $"Set · {limits}");
    }

    private void SetMode(int index)
    {
        var selected = (Loadouts.ValueMode)index;
        if (selected == Loadouts.ValueMode.Keep) delta.SetValueWithoutNotify("");
        DescribeValue(index);
        delta.style.display = selected == Loadouts.ValueMode.Keep ? DisplayStyle.None : DisplayStyle.Flex;
        blank(selected != Loadouts.ValueMode.Keep);
    }

    internal Loadouts.ResourceOption Option()
    {
        var selected = string.IsNullOrWhiteSpace(delta.value) ? Loadouts.ValueMode.Keep : (Loadouts.ValueMode)mode.GetValueIdx();
        int value = 0;
        if (selected != Loadouts.ValueMode.Keep && !int.TryParse(delta.value, out value))
            throw new InvalidDataException(GameTerms.InitialIntelligence + GameTerms.Text(" · 정수를 입력하세요.", " · Enter a whole number."));
        var option = new Loadouts.ResourceOption { Mode = selected, Value = value };
        ResolvePreset(option);
        return option;
    }

    internal static int ResolvePreset(Loadouts.ResourceOption option)
    {
        var config = StrategyConfig.GetDefault();
        int native = config.GetVarInitial(Resource);
        int target = option?.Calculate(native) ?? native;
        if (target < config.GetVarMin(Resource) || target > config.GetVarMaxRaw(Resource))
            throw new InvalidDataException(GameTerms.Range(GameTerms.InitialIntelligence, target, config.GetVarMin(Resource), config.GetVarMaxRaw(Resource)));
        return target;
    }

    internal void Restore(Loadouts.ResourceOption option)
    {
        var selected = option?.Mode ?? Loadouts.ValueMode.Keep;
        delta.value = selected != Loadouts.ValueMode.Keep ? option.Value.ToString() : "";
        mode.SetValue((int)selected, true);
        SetMode((int)selected);
    }

    internal Action Remember()
    {
        int index = mode.GetValueIdx();
        string text = delta.value;
        return () =>
        {
            mode.SetValue(index, true);
            SetMode(index);
            delta.value = text;
            blank(index != 0);
        };
    }

    public void Dispose() => mode.SetOnValueChangedAction(null);
}
