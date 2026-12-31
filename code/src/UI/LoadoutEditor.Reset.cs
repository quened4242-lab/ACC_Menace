using CampaignCustomization.Loadouts;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

// Restores defaults and keeps automatic copies of the settings being edited.
// 기본값 복원과 편집 중인 설정의 자동 보관을 처리합니다.
internal sealed partial class LoadoutEditor
{
    // Native controls and numeric inputs shown on each page. Rules and equipment are assigned separately.
    // 각 페이지에 표시하는 게임 조작부와 수치 입력입니다. 규칙과 장비 설정은 따로 구분합니다.
    private static readonly Dictionary<Page, string[]> PageSettings = new()
    {
        [Page.Resources] = new[] { "InitialSquaddiesSlider", "InitialMaxSquaddiesSlider", "InitialPromotionPointsSlider", "InitialOciPointsSlider" },
        [Page.Authority] = new[] { "InitialAuthoritySlider", "BaseMaxAuthoritySlider", "HireReduction" },
        [Page.Leaders] = new[] { "InitialLeadersSlider", "NoExhaustionToggle", "LeaderCount" },
        [Page.Supply] = new[] { "PlayerBaseSupplies", "PlayerSupplyPointsSlider", "CheaperArmorsToggle" },
        [Page.Strategy] = new[] { "OperationTimeoutBonus" },
        [Page.Enemy] = new[] { "HardcoreEnemiesToggle", "EnemyBasePoints", "EnemySupplyPointsSlider", "EnemySoftStart", "EnemySoftEnd", "EnemyActivityAmountDropdown" },
        [Page.Combat] = new[] { "LargerMagazinesToggle", "SquaddieRescueDropdown" },
        [Page.Economy] = new[] { "BlackMarketResaleSlider", "BlackMarketHeadstartToggle", "RestockBlackMarketAfterMissionsToggle", "CheapBlackMarketRestockToggle" },
        [Page.Growth] = new[] { "GuaranteedLeaderGrowthToggle", "DemotionRefundSlider", "OciRefundSlider", "LootDropChanceBonusSlider", "MinLootPctSlider", "UnlimitedLootableEnemiesToggle" }
    };

    private static Page RulePage(string key)
    {
        if (key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)) return Page.Templates;
        if (key.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal)) return Page.Resources;
        if (key.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal)) return Page.Economy;
        if (key.StartsWith(NumericRules.CampaignPrefix, StringComparison.Ordinal))
            return NumericRules.Target(NumericRules.Campaign, key[NumericRules.CampaignPrefix.Length..]) is { } rule
                ? CampaignPages.Destination(rule)
                : Page.Strategy;
        return key[(key.LastIndexOf('.') + 1)..].StartsWith("AI", StringComparison.Ordinal) ? Page.AI : Page.Rules;
    }

    private void ConfirmReset() => AskReset(
        form.T("모든 탭의 설정을 지우고 현재 난이도 기본값으로 되돌립니다. 저장하지 않은 설정은 복구할 수 없습니다.",
            "This clears the settings on every tab and restores the selected difficulty. Unsaved settings cannot be recovered."), RestoreDefaults);

    private void ConfirmTabReset()
    {
        string page = labels.PageName(form.Tab);
        AskReset(GameTerms.Format($"이 화면의 설정만 지우고 현재 난이도 기본값으로 되돌립니다. 다른 탭의 설정은 유지합니다. · {page}",
            $"This clears only the settings on this page and restores the selected difficulty. Other tabs keep their settings. · {page}"), RestoreTab);
    }

    // Every redraw clears the prompt, so leaving the page also cancels the reset.
    // 화면을 다시 그리면 확인 문구가 사라지므로 다른 페이지로 옮기면 초기화도 취소됩니다.
    private void AskReset(string message, Action reset)
    {
        resetPrompt.Clear();
        form.Text(resetPrompt, message);
        var row = EditorForm.Row(resetPrompt);
        row.Add(form.Button(form.T("취소", "Cancel"), () => resetPrompt.Clear()));
        row.Add(form.Button(form.T("초기화 확인", "Confirm reset"), reset));
        SettingsStyle.Readable(resetPrompt);
    }

    private void RestoreDefaults()
    {
        var defaults = new StartConfig();
        defaults.Language = form.Draft.Language;
        Select(defaults);
        presetSource = "";
        form.Status.text = form.T("모든 탭을 현재 난이도 기본값으로 복원했습니다.", "All tabs reset to the selected difficulty.");
    }

    // Inputs on the open page are not committed, so an invalid value there cannot block its own reset.
    // 현재 페이지의 입력은 반영하지 않으므로 잘못된 값이 있어도 그 페이지를 초기화할 수 있습니다.
    private void RestoreTab()
    {
        var page = form.Tab;
        var config = ConfigJson.Clone(form.Draft);
        string source = presetSource;
        // An invalid value on another page stops the reset, so put this page's inputs back.
        // 다른 페이지의 값이 잘못되어 초기화하지 못하면 이 페이지의 입력을 되돌립니다.
        var undo = new[] { amounts.Remember(), intelligence.Remember(), rules.Remember() };
        try
        {
            // These editors hold their values outside the draft until the settings are captured.
            // 이 편집기들은 설정을 수집할 때까지 값을 초안 밖에 보관합니다.
            switch (page)
            {
                case Page.Resources:
                    amounts.Restore(new StartConfig());
                    intelligence.Restore(null);
                    break;
                case Page.Authority:
                    config.Resources.Remove("Authority");
                    rules.ResetAuthority();
                    break;
                case Page.Leaders:
                    config.Leaders = new LeaderOptions();
                    rules.ResetLeaders();
                    break;
                case Page.Categories:
                    // The grant switch on this page also controls the quantities on the item page.
                    // 이 페이지의 지급 스위치는 개별 장비 페이지의 수량에도 적용됩니다.
                    if (config.Equipment.Items.Count == 0) config.Equipment.Enabled = false;
                    config.Equipment.Categories.Clear();
                    config.Equipment.AddCategories.Clear();
                    config.Equipment.MinRarity = config.Equipment.MaxRarity = null;
                    break;
                case Page.Items:
                    config.Equipment.Items.Clear();
                    config.Equipment.AddItems.Clear();
                    config.Equipment.Excluded.Clear();
                    break;
                case Page.Supply:
                    foreach (string slot in DifficultyOverrides.Slots)
                        config.Inputs.Remove("Slot." + slot);
                    break;
            }
            var keys = PageSettings.GetValueOrDefault(page) ?? Array.Empty<string>();
            foreach (string key in keys)
                config.Inputs.Remove(key);
            foreach (string key in config.Difficulty.Adjustments.Keys.Where(key => RulePage(key) == page).ToArray())
                config.Difficulty.Adjustments.Remove(key);
            capture(config);
            foreach (string key in keys)
                config.NativeSettings.Remove(key);
            Select(config);
        }
        catch (Exception error)
        {
            // The reset is already in place when only drawing the page failed.
            // 화면을 그리는 단계에서만 실패했다면 초기화는 이미 끝난 상태입니다.
            if (ReferenceEquals(form.Draft, config)) throw;
            foreach (var restoreInputs in undo) restoreInputs();
            if (error is not InvalidDataException) throw;
            throw new InvalidDataException(form.T("다른 탭의 값에 문제가 있어 이 탭을 초기화하지 않았습니다.",
                "This tab was not reset because a value on another tab is invalid.") + "\n" + form.Describe(error), error);
        }
        presetSource = source;
        form.Status.text = form.T("현재 탭을 난이도 기본값으로 복원했습니다. · ", "This tab was reset to the selected difficulty. · ") + labels.PageName(page);
        if (page == Page.Categories && config.Equipment.Enabled)
            form.Status.text += "\n" + form.T("개별 수량 설정이 남아 있어 시작 장비 지급은 켜 두었습니다.",
                "Starting equipment stays enabled because individual quantities are still set.");
    }

    // Checks a copy because launch preparation resolves values in the settings it receives.
    // 시작 준비 과정은 전달받은 설정의 값을 확정하므로 사본으로 검사합니다.
    private void CheckStart(Campaign.CampaignRuleValues values) => check(new Campaign.CampaignRuleValues(
        values.AuthorityReduction, values.Starting, values.Leaders, ConfigJson.Clone(values.Loadout)));

    private bool HasSettings(StartConfig config)
    {
        var equipment = config.Equipment;
        return config.HasChanges || equipment.Items.Count + equipment.Categories.Count + equipment.Excluded.Count > 0 ||
            equipment.MinRarity.HasValue || equipment.MaxRarity.HasValue ||
            config.NativeSettings.Any(setting => native.Default(setting.Key) != setting.Value);
    }

    // Closing the window must not fail because of this copy. An unchanged editor keeps the previous one.
    // 보관에 실패해도 창은 닫혀야 합니다. 바꾼 설정이 없으면 이전 보관 파일을 그대로 둡니다.
    internal void SaveDraft()
    {
        try
        {
            form.CommitValid();
            var config = ConfigJson.Clone(form.Draft);
            // Capture each part separately so that one unfinished input does not discard the others.
            // 완성되지 않은 입력 하나 때문에 다른 설정까지 빠지지 않도록 부분별로 수집합니다.
            void Keep(Action part)
            {
                try { part(); }
                catch (Exception error) { Jiangyu.Sdk.Log.Warn("Draft kept without every setting: " + error.Message); }
            }
            Campaign.StartingAmounts starting = default;
            Keep(() => starting = amounts.Capture(config));
            Keep(() => rules.Capture(config, starting));
            Keep(() => native.Capture(config));
            Keep(() => config.Resources["Intelligence"] = intelligence.Option());
            if (HasSettings(config)) store.SaveRecord(PresetStore.DraftRecord, config);
        }
        catch (Exception error)
        {
            Jiangyu.Sdk.Log.Warn("Could not keep the draft: " + error);
        }
    }

    internal void SaveStarted(StartConfig config)
    {
        try
        {
            if (HasSettings(config)) store.SaveRecord(PresetStore.StartedRecord, config);
        }
        catch (Exception error)
        {
            Jiangyu.Sdk.Log.Warn("Could not keep the started settings: " + error);
        }
    }
}
