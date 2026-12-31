using CampaignCustomization.Loadouts;
using Il2CppMenace.UI;
using UnityEngine.UIElements;
using Limits = CampaignCustomization.Loadouts.StartLimits;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

/// <summary>
/// Replaces and captures the draft and draws the selected page. Each nested page class owns its own view state.
/// 초안을 교체하거나 수집하고 선택한 페이지를 그립니다. 각 페이지의 화면 상태는 중첩 클래스가 따로 관리합니다.
/// </summary>
internal sealed partial class LoadoutEditor : IDisposable
{
    internal VisualElement Root { get; } = new() { name = "CampaignCustomizationSettings" };
    private readonly EditorForm form;
    private readonly PresetStore store;
    private readonly Func<StartConfig, Campaign.CampaignRuleValues> capture;
    private readonly Action<StartConfig> restore;
    private readonly Action<Campaign.CampaignRuleValues> check;
    private readonly Func<Dictionary<string, NumericEdit>> activeRules;
    private readonly CampaignRuleEditor rules;
    private readonly StartingAmountsEditor amounts;
    private readonly StartingIntelligenceEditor intelligence;
    private readonly NativeOptionPages pages;
    private readonly NativeDifficultyPreset native;
    private readonly SettingLabels labels;
    private readonly TemplatePage templates;
    private readonly CampaignPages campaign;
    private readonly CombatRulesPage combatRules;
    private readonly EquipmentPages equipment;
    private readonly BlueprintSection blueprints;
    private readonly LeaderPage leaders;
    private readonly SummaryPage summary;
    private readonly EditorPart[] parts;
    private readonly VisualElement navigation = new();
    private readonly VisualElement resetPrompt = new();
    private LabeledDropdown language;
    private Page? drawnTab;
    private string drawnLanguage;
    private bool selectingPreset;
    private string presetSource = "";

    private string LanguagePath => Path.Combine(store.Folder, "interface-language.txt");

    internal LoadoutEditor(Func<StartConfig, Campaign.CampaignRuleValues> capture, Action<StartConfig> restore, CampaignRuleEditor rules, StartingAmountsEditor amounts,
        StartingIntelligenceEditor intelligence, NativeOptionPages pages, NativeDifficultyPreset native, Campaign.CampaignHooks hooks,
        Action<Campaign.CampaignRuleValues> check, Func<Dictionary<string, NumericEdit>> activeRules)
    {
        this.capture = capture;
        this.restore = restore;
        this.check = check;
        this.activeRules = activeRules;
        this.rules = rules;
        this.amounts = amounts;
        this.intelligence = intelligence;
        this.pages = pages;
        this.native = native;
        store = new PresetStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MENACE", "AdvancedCampaignCustomization", "campaign-profiles"));
        // Catalog names follow the editor language, so read the preference first.
        // 목록 이름은 편집기 언어를 따르므로 언어 설정을 먼저 읽습니다.
        ModLanguage.Current = ReadLanguage();
        Catalog.Init();
        amounts.ArrangeNativeInputs();
        rules.AttachNative();
        form = new EditorForm(native, Draw);
        form.Draft.Language = ModLanguage.Current;
        labels = new SettingLabels(form);
        form.SettingTitle = labels.Title;
        var inputs = new NumericInputs(form, labels, pages, native, hooks);
        templates = new TemplatePage(form, labels, inputs);
        campaign = new CampaignPages(form, labels, inputs, pages, native, templates.OpenData);
        combatRules = new CombatRulesPage(form, labels, inputs);
        equipment = new EquipmentPages(form, labels);
        blueprints = new BlueprintSection(form, labels);
        leaders = new LeaderPage(form, labels, rules);
        summary = new SummaryPage(this, labels, native, store, hooks);
        parts = new EditorPart[] { labels, inputs, templates, campaign, combatRules, equipment, blueprints, leaders, summary };
        Root.Add(navigation);
        Root.Add(resetPrompt);
        Root.Add(form.Status);
        Root.Add(form.Body);
        try
        {
            Draw();
        }
        catch
        {
            // The owner cannot dispose an editor whose constructor failed.
            // 생성자가 실패하면 소유자가 편집기를 해제할 수 없으므로 여기서 정리합니다.
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        form.Dispose();
        language?.SetOnValueChangedAction(null);
        ResetContent();
        resetPrompt.Clear();
        navigation.Clear();
    }

    private void ResetContent()
    {
        foreach (var part in parts)
            part.ResetContent();
    }

    private void ReloadContent()
    {
        Catalog.Init();
        ResetContent();
    }

    internal void ShowError(Exception error) => form.ShowError(error);

    private string ReadLanguage()
    {
        try
        {
            if (File.Exists(LanguagePath))
            {
                string saved = File.ReadAllText(LanguagePath).Trim();
                if (ModLanguage.Index(saved) >= 0) return saved;
            }
            return ModLanguage.FromGame(Il2CppMenace.Tools.LocaManager.Get()?.GetCurrentLanguage());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Jiangyu.Sdk.Log.Warn("Could not read interface language: " + error.Message);
            return "ko";
        }
    }

    // Capture on a copy because resolving a difficulty preset populates derived fields.
    // 난이도 프리셋을 해석하면 파생 필드가 채워지므로 사본에 설정을 수집합니다.
    internal Campaign.CampaignRuleValues CaptureSettings()
    {
        form.Commit();
        var copy = ConfigJson.Clone(form.Draft);
        var result = capture(copy);
        Catalog.Validate(copy);
        Campaign.TemplateSession.Preflight(copy.Difficulty.Adjustments);
        return result;
    }

    internal void RefreshNative()
    {
        if (selectingPreset) return;
        form.HideHelp();
        if (form.Tab == Page.Resources) amounts.Describe(form.English, form.Help);
        if (form.Tab is Page.Leaders or Page.Authority) rules.Describe(form.English, form.Help);
        foreach (var refresh in form.NativeUpdates)
            refresh();
        if (form.Tab == Page.Summary)
        {
            form.Commit();
            Draw();
        }
    }

    // Restoring native controls can trigger Sync before the new draft is ready to draw.
    // 게임 조작부를 복원하면 새 초안을 그릴 준비가 되기 전에 Sync가 호출될 수 있습니다.
    private void Select(StartConfig config)
    {
        Catalog.ValidateContent(config);
        config.RestoreInputs();
        selectingPreset = true;
        try
        {
            restore(config);
        }
        finally
        {
            selectingPreset = false;
        }
        config.Language = form.Draft.Language;
        form.Draft = config;
        presetSource = config.Name ?? "";
        rules.SetMode(config.Leaders.Mode);
        equipment.FirstPage();
        Draw();
    }

    // Draft inputs survive a redraw. Native controls are moved between pages instead of being recreated.
    // 화면을 다시 그려도 초안 입력은 유지합니다. 게임 조작부는 다시 생성하지 않고 페이지 사이에서 옮깁니다.
    private void Draw()
    {
        resetPrompt.Clear();
        form.Clear();
        if (drawnTab != form.Tab || drawnLanguage != form.Draft.Language)
        {
            BuildNavigation();
            drawnTab = form.Tab;
            drawnLanguage = form.Draft.Language;
            SettingsStyle.Readable(navigation);
        }
        if (form.Tab == Page.Resources)
        {
            amounts.Describe(form.English, form.Help);
            intelligence.Describe(form.English, form.Help);
        }
        if (form.Tab is Page.Leaders or Page.Authority) rules.Describe(form.English, form.Help);
        form.Heading(labels.PageName(form.Tab));
        form.Body.Add(pages.Section(form.Tab));
        switch (form.Tab)
        {
            case Page.Summary:
                summary.Build();
                break;
            case Page.Resources:
                form.Body.Add(intelligence.Root);
                form.Body.Add(amounts.Root);
                form.Text(form.Body, GameTerms.Format($"{GameTerms.Personnel} 상한 {Limits.PersonnelLimit:N0}명 · 대량 생성 시 시작이 지연될 수 있습니다.",
                    $"{GameTerms.Personnel} limit {Limits.PersonnelLimit:N0} · Large rosters can delay campaign start."));
                blueprints.Build();
                break;
            case Page.Authority:
                campaign.Authority();
                form.Body.Add(rules.AuthorityRow);
                break;
            case Page.Leaders:
                form.Body.Add(form.Button(form.T("피로 발생까지 연속 출격 횟수", "Deployments before weariness"), () => templates.OpenData("EmotionalStatesConfig", "ApplyWearyAfter")));
                form.Heading(form.T("시작 분대장 구성", "Starting roster"));
                leaders.Build();
                break;
            case Page.Categories:
                equipment.Categories();
                form.Text(form.Body, GameTerms.Format($"추가 장비 상한 {Limits.ItemLimit:N0}개 (차량 포함) · 대량 지급 시 시작이 지연될 수 있습니다.",
                    $"Additional item limit {Limits.ItemLimit:N0} including vehicles · Large grants can delay campaign start."));
                break;
            case Page.Items:
                equipment.Items();
                break;
            case Page.Supply:
                campaign.Supply();
                break;
            case Page.Strategy:
                campaign.Operations();
                break;
            case Page.Enemy:
                campaign.Enemy();
                break;
            case Page.Combat:
                campaign.Combat();
                break;
            case Page.Rules:
            case Page.AI:
                combatRules.Build();
                break;
            case Page.Economy:
                campaign.Economy();
                break;
            case Page.Growth:
                campaign.Growth();
                break;
            case Page.Templates:
                templates.Build();
                break;
        }
        templates.RelatedData();
        SettingsStyle.Readable(form.Body);
        native.RefreshSliderLabels();
    }

    private void BuildNavigation()
    {
        navigation.Clear();
        language?.SetOnValueChangedAction(null);
        language = new LabeledDropdown(form.T("모드 표시 언어 · 공통", "Mod language · all presets"), ModLanguage.Supported.Select(entry => entry.Name).ToArray(),
            ModLanguage.Index(ModLanguage.Current), true, null);
        navigation.Add(language);
        language.SetOnValueChangedAction((Action<int>)(index => form.Navigate(() =>
        {
            string selected = ModLanguage.Supported[index].Code;
            PresetStore.AtomicWrite(LanguagePath, selected);
            form.Draft.Language = selected;
            ModLanguage.Current = selected;
            ReloadContent();
        })));
        var tabs = EditorForm.Row(navigation);
        void Link(VisualElement parent, Page dest, string ko, string en, bool active)
        {
            var button = form.Button(form.T(ko, en), () => form.Navigate(() => form.Tab = dest));
            SettingsStyle.Selected(button, active);
            parent.Add(button);
        }
        bool start = form.Tab is Page.Resources or Page.Authority or Page.Leaders;
        bool inventory = form.Tab is Page.Categories or Page.Items;
        bool combat = form.Tab is Page.Combat or Page.Rules or Page.AI;
        bool economy = form.Tab is Page.Economy or Page.Growth;
        Link(tabs, Page.Summary, "프리셋·요약", "Presets & summary", form.Tab == Page.Summary);
        Link(tabs, Page.Resources, "시작 자원·인원", "Resources & roster", start);
        Link(tabs, Page.Categories, "장비·차량", "Equipment & vehicles", inventory);
        Link(tabs, Page.Supply, "보급·배치", "Supply & deployment", form.Tab == Page.Supply);
        Link(tabs, Page.Strategy, "작전 진행", "Operations", form.Tab == Page.Strategy);
        Link(tabs, Page.Enemy, "적·난이도", "Enemy difficulty", form.Tab == Page.Enemy);
        Link(tabs, Page.Combat, "전투·AI", "Combat & AI", combat);
        Link(tabs, Page.Economy, "경제·성장", "Economy & growth", economy);
        Link(tabs, Page.Templates, "고급 데이터", "Advanced data", form.Tab == Page.Templates);
        if (form.Tab != Page.Summary)
        {
            var reset = form.Button(form.T("모든 탭을 현재 난이도로 초기화", "Reset all tabs to current difficulty"), ConfirmReset);
            tabs.Add(reset);
            tabs.Add(form.Button(form.T("현재 탭만 초기화", "Reset this tab only"), ConfirmTabReset));
        }
        if (!start && !inventory && !combat && !economy) return;
        var sub = EditorForm.Row(navigation);
        void Sub(Page dest, string ko, string en) => Link(sub, dest, ko, en, form.Tab == dest);
        if (start)
        {
            Sub(Page.Resources, "자원·병력·OCI", "Resources, personnel & OCI");
            Sub(Page.Authority, GameTerms.Authority, GameTerms.Authority);
            Sub(Page.Leaders, "분대장·피로", "Leaders & fatigue");
        }
        if (inventory)
        {
            Sub(Page.Categories, "지급·분류·희귀도", "Grants, categories & rarity");
            Sub(Page.Items, "개별 수량·제외", "Item quantities & exclusions");
        }
        if (combat)
        {
            Sub(Page.Combat, "구조·전투 자원", "Rescue & capacities");
            Sub(Page.Rules, "진영 능력치", "Faction stats");
            Sub(Page.AI, "AI 행동", "AI behavior");
        }
        if (economy)
        {
            Sub(Page.Economy, "암시장·거래", "Market & trade");
            Sub(Page.Growth, "성장·보상·전리품", "Progression, rewards & loot");
        }
    }
}
