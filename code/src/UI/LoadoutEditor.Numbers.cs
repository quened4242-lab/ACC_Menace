using System.Globalization;
using CampaignCustomization.Loadouts;
using Il2CppMenace.UI;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Keep difficulty inputs separate from edits applied to runtime results and template fields.
    // 난이도 입력과 런타임 계산 결과 및 템플릿 필드에 적용하는 조정을 구분합니다.
    private sealed class NumericInputs(EditorForm form, SettingLabels labels, NativeOptionPages pages,
        NativeDifficultyPreset native, Campaign.CampaignHooks hooks) : EditorPart(form)
    {
        internal void NumberOption(string key, string title, string description, VisualElement container = null)
        {
            bool bonus = key == "LootDropChanceBonusSlider";
            bool percent = bonus || title.Contains('%');
            string nativeKey = key == "Slot.InfantryArmor" ? "CheaperArmorsToggle" : key;
            var parent = container ?? Body;
            var previous = Draft.Inputs.GetValueOrDefault(key);
            var selector = Menu(title, new string[] { T("기본", "Keep"), T("지정", "Set"), T("가산", "Add") },
                previous == null ? 0 : 1 + (int)previous.Mode, true);
            parent.Add(selector);
            VisualElement original = key == "Slot.InfantryArmor" ? pages.Armor : native.Slider(key);
            if (original != null) parent.Add(original);
            var defaultValue = SettingsStyle.DefaultValue(selector);
            string inputUnit = bonus ? T("확률 보너스 (%p)", "Chance bonus (pp)")
                : percent ? T("백분율 (%)", "Percent (%)") : T("수치", "Value");
            var input = Field(parent, inputUnit, previous?.Value.ToString("R", CultureInfo.InvariantCulture) ?? "");
            var blank = SettingsStyle.BlankNotice(input, parent);
            string suffix = bonus ? T("%p", " pp") : percent ? "%" : "";

            void Show(int mode)
            {
                input.label = mode == 2
                    ? (percent ? T("증감 (%p)", "Change (pp)") : T("증감량", "Change"))
                    : inputUnit;
                defaultValue.style.display = original != null && mode == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                defaultValue.text = T("기준 ", "Base ") + native.DisplayBaseline(key).ToString("0.#######", CultureInfo.InvariantCulture) + suffix;
                string note = description;
                if (mode == 0 && original != null)
                    note = T("기본에서는 게임의 조작부를 사용합니다. 지정은 직접 입력한 값으로 바꾸고, 가산은 선택한 난이도의 기준값에 더합니다.",
                        "Keep uses the game control. Set replaces the value. Add uses the selected difficulty as its base.");
                if (mode == 2)
                    note += percent ? T("\n가산은 기준 비율에 더합니다. 예를 들어 50%에 10%p를 더하면 60%입니다.",
                        "\nAdd shifts the base rate by percentage points. For example, 50% plus 10 pp gives 60%.")
                        : T("\n가산은 표시된 난이도 기준값에 더합니다.", "\nAdd offsets the displayed difficulty baseline.");
                Help(selector, native.Extended(nativeKey, mode != 0, note, English));
                if (mode == 0) input.SetValueWithoutNotify("");
                if (original != null) original.style.display = mode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                input.style.display = mode == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                blank(mode != 0);
            }
            Show(selector.GetValueIdx());
            selector.SetOnValueChangedAction((Action<int>)Show);
            NativeUpdates.Add(() => Show(selector.GetValueIdx()));
            Edits.Add(() =>
            {
                int index = selector.GetValueIdx();
                if (index == 0 || string.IsNullOrWhiteSpace(input.value))
                {
                    if (index != 0) Form.Blank(title);
                    Draft.Inputs.Remove(key);
                }
                else
                {
                    var next = new NumericEdit { Mode = (NumericMode)(index - 1), Value = Real(input.value, title) };
                    native.ResolveInput(key, next);
                    Draft.Inputs[key] = next;
                }
            });
        }

        private string RuleDefault(string scope, string field)
        {
            if (scope != NumericRules.Campaign)
            {
                if (scope.StartsWith(NumericRules.FactionPrefix, StringComparison.Ordinal)) return T("전투 진영 규칙 상속", "Inherit tactical side");
                if (scope != NumericRules.All && Draft.Difficulty.Adjustments.TryGetValue(NumericRules.All + "." + field, out var inherited))
                    return T("전체 진영", "All factions") + " " + labels.DescribeEdit(inherited);
                return field.StartsWith("AI", StringComparison.Ordinal) ? T("행동별 계산", "Per action") : T("유닛·스킬별 계산", "Per unit or skill");
            }
            return Localized(NumericRules.Target(scope, field)?.Baseline ?? "작전별 계산 / Per operation");
        }

        internal void EditNumber(string key, string label, bool boolean = false, string help = null, VisualElement original = null, string defaultText = null, VisualElement container = null)
        {
            var parent = container ?? Body;
            var previous = Draft.Difficulty.Adjustments.GetValueOrDefault(key);
            bool template = key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal);
            var parts = template ? TemplateFields.Parse(key) : null;
            string field = template ? parts[3] : key[(key.LastIndexOf('.') + 1)..];
            bool stage = key.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal);
            if (stage) field = RuleId.RestockPrice;
            string scope = template ? parts[2] : key[..key.LastIndexOf('.')];
            string title = Localized(label);
            if (boolean)
            {
                Switch(key, title, help ?? SettingHelp.Explain(field, parts[1], English), defaultText, parent);
                return;
            }
            string unit = SettingHelp.Unit(field, English);
            if (!title.Contains('(') && unit != T("수치", "value")) title += $" ({unit})";
            bool activity = key == NumericRules.CampaignPrefix + RuleId.EnemyActivityCount;
            bool weight = NumericRules.IsWeight(key);
            bool scalable = NumericRules.CanScale(key);
            // Keep occupies index zero. All other positions must match the persisted NumericMode order.
            // 기본은 인덱스 0입니다. 나머지 위치는 저장된 NumericMode 순서와 일치해야 합니다.
            var choices = new List<string> { T("기본", "Keep"), T("지정", "Set"), T("가산", "Add") };
            if (scalable) choices.Add(T("배율 (%)", "Scale (%)"));
            if (activity) choices.Add(T("범위", "Range"));
            var mode = Menu(title, choices.ToArray(), previous == null ? 0 : 1 + (int)previous.Mode, true);
            string missing = hooks.Missing(key);
            if (missing != null && previous == null) mode.SetEnabled(false);
            string effect = help ?? SettingHelp.Explain(field, template ? parts[1] : null, English);
            if (missing != null) effect = T("연결 누락 · 기본으로 해제 ", "Missing hook · select Keep ") + missing + "\n" + effect;
            if (template || field is RuleId.PromotionCost or "SkillApCost" or RuleId.EnemyActivityCount)
                effect += "\n" + labels.TemplateOrder();
            string nativeKey = NumericRules.Control(key);
            bool whole = template ? TemplateFields.Catalog[parts[1]][field] == "System.Int32" : NumericRules.Target(scope, field)?.Integer == true;
            parent.Add(mode);
            if (original != null) parent.Add(original);
            var defaultValue = original == null ? SettingsStyle.DefaultValue(mode) : null;
            if (defaultValue != null) defaultValue.text = defaultText ?? RuleDefault(scope, field);
            if (nativeKey != null && defaultValue == null) defaultValue = SettingsStyle.DefaultValue(mode);
            bool nonNegative = template && TemplateFields.IsNonNegative(parts[1], field);
            var input = Field(parent, unit, previous?.Value.ToString("R", CultureInfo.InvariantCulture) ?? "");
            var blank = SettingsStyle.BlankNotice(input, parent);
            var maximum = activity ? Field(parent, T("최대 활동 수 ≤ 2,147,483,646", "Maximum count ≤ 2,147,483,646"), previous?.Maximum?.ToString() ?? "") : null;
            TextField lower = null, upper = null;
            VisualElement bounds = null, extra = null;
            var bands = new List<BandInput>();
            if (weight)
            {
                bounds = Row(parent);
                lower = Field(bounds, T("최소 희귀도", "Minimum rarity"), previous?.MinRarity?.ToString("R", CultureInfo.InvariantCulture) ?? "");
                upper = Field(bounds, T("최대 희귀도", "Maximum rarity"), previous?.MaxRarity?.ToString("R", CultureInfo.InvariantCulture) ?? "");
                Help(bounds, T("양 끝값을 포함합니다. 빈칸은 해당 방향에 제한이 없으며 범위 밖의 희귀도는 기존 가중치를 유지합니다.",
                    "Both endpoints are included. Leave either side blank for no limit. Other rarities keep their original weights.") + " " +
                    T("희귀도는 정수이며 기본 가중치 곡선은 0~100 구간입니다.", "Rarities are whole numbers. The default weight curves cover 0 to 100."));
                extra = new VisualElement();
                parent.Add(extra);
                Text(extra, T("구간을 여러 개 두면 위에서부터 처음 맞는 구간 하나만 적용합니다.", "With several ranges, only the first match from the top applies."));
                var rows = new VisualElement();
                extra.Add(rows);
                if (previous?.Bands != null)
                    foreach (var band in previous.Bands)
                        AddBand(rows, bands, band);
                extra.Add(Button(T("희귀도 구간 추가", "Add rarity range"), () => AddBand(rows, bands, null)));
            }
            void Update(int index)
            {
                bool range = index == 1 + (int)NumericMode.Range;
                if (range) input.label = T("최소 활동 수", "Minimum count");
                else if (index == 1 + (int)NumericMode.Percent) input.label = T("배율 (%) · 100 유지", "Scale (%) · 100 unchanged");
                else if (index == 1 + (int)NumericMode.Add) input.label = T("증감 · ", "Change · ") + unit;
                else input.label = T("지정 · ", "Set · ") + unit;
                if (whole && !range && index is (1 or 2)) input.label += T(" · 정수", " · whole number");
                if (key == NumericRules.CampaignPrefix + RuleId.SquadRescue) input.label += " ≥ 0";
                if (range || (nonNegative && index == 1)) input.label += " ≥ 0";
                if (weight)
                {
                    bounds.style.display = extra.style.display = index == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                    if (index == 0)
                    {
                        lower.SetValueWithoutNotify("");
                        upper.SetValueWithoutNotify("");
                    }
                }
                if (activity)
                {
                    maximum.style.display = range ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!range) maximum.SetValueWithoutNotify("");
                    int preset = native.ActivityPresetIndex;
                    string value = preset >= 0 && preset < native.Activity.m_Values.Count ? native.Activity.m_Values[preset] : null;
                    defaultValue.text = T("난이도 기본 · ", "Preset · ") + (string.IsNullOrWhiteSpace(value)
                        ? ((Il2CppMenace.Strategy.EnemyActivitiesAmount)preset).ToString()
                        : value);
                }
                input.style.display = index == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                blank(index != 0);
                if (original != null) original.style.display = index == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (defaultValue != null)
                {
                    bool showPreset = nativeKey != null && !activity && field != RuleId.LootableCount && index > 1;
                    if (showPreset)
                        defaultValue.text = T("난이도 기준 · ", "Difficulty · ") + native.Describe(nativeKey, native.Default(nativeKey), English);
                    defaultValue.style.display = (index == 0 && original == null) || template || stage ||
                        (activity && index > 0) || showPreset
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;
                    if (template) defaultValue.text = T("원본 ", "Base ") + defaultText;
                }
                if (index == 0) input.SetValueWithoutNotify("");
                string note = effect;
                if (index == 1 + (int)NumericMode.Percent)
                {
                    note += unit == "×" ? T("\n배율 150%는 기존 계수 0.8을 1.2로 바꿉니다. 지정 1.5는 계수 자체를 1.5로 고정합니다.",
                        "\nFor example, Scale 150% changes a factor of 0.8 to 1.2. Set 1.5 fixes the factor at 1.5.")
                        : T("\n배율 150%는 각 계산값의 1.5배입니다.", "\nScale 150% gives 1.5 times each calculated value.");
                    if (whole && field != RuleId.LootableCount) note += T(" 정수는 반올림하며 정확히 절반이면 0에서 먼 쪽을 택합니다.",
                        " Results round to the nearest integer, with ties away from zero.");
                }
                else if (template && index == 2)
                    note += T("\n표시된 원본 수치에 더합니다.", "\nAdd offsets the displayed base value.");
                Help(mode, nativeKey == null ? note : native.Extended(nativeKey, index != 0, note, English));
            }
            Update(mode.GetValueIdx());
            if (original != null) NativeUpdates.Add(() => Update(mode.GetValueIdx()));
            mode.SetOnValueChangedAction((Action<int>)Update);
            Edits.Add(() => SaveAdjustment(key, title, mode.GetValueIdx(), input, maximum, lower, upper, bands));
        }

        // The file keeps 0 and 1, so existing presets read the same way.
        // 파일에는 이전과 같이 0과 1로 저장하므로 기존 프리셋도 그대로 읽습니다.
        private void Switch(string key, string title, string help, string defaultText, VisualElement parent)
        {
            var previous = Draft.Difficulty.Adjustments.GetValueOrDefault(key);
            var mode = Menu(title, new[] { T("기본", "Keep"), T("켜짐", "On"), T("꺼짐", "Off") },
                previous == null ? 0 : previous.Value == 1 ? 1 : 2, true);
            string missing = hooks.Missing(key);
            if (missing != null)
            {
                if (previous == null) mode.SetEnabled(false);
                help = T("연결 누락 · 기본으로 해제 ", "Missing hook · select Keep ") + missing + "\n" + help;
            }
            parent.Add(mode);
            SettingsStyle.DefaultValue(mode).text = T("원본 ", "Base ") + defaultText;
            Help(mode, help + "\n" + labels.TemplateOrder());
            Edits.Add(() =>
            {
                int index = mode.GetValueIdx();
                if (index == 0) Draft.Difficulty.Adjustments.Remove(key);
                else Draft.Difficulty.Adjustments[key] = new NumericEdit { Mode = NumericMode.Set, Value = index == 1 ? 1 : 0 };
            });
        }

        private sealed class BandInput
        {
            internal LabeledDropdown Mode;
            internal TextField Value, Lower, Upper;
        }

        private void AddBand(VisualElement panel, List<BandInput> bands, NumericEdit saved)
        {
            string Number(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            var root = new VisualElement();
            panel.Add(root);
            var band = new BandInput
            {
                Mode = Menu(T("추가 희귀도 구간", "Additional rarity range"),
                    new[] { T("지정", "Set"), T("가산", "Add"), T("배율 (%)", "Scale (%)") }, (int)(saved?.Mode ?? NumericMode.Set), true)
            };
            root.Add(band.Mode);
            var row = Row(root);
            band.Value = Field(row, T("수치", "Value"), Number(saved?.Value));
            band.Lower = Field(row, T("최소 희귀도", "Minimum rarity"), saved?.MinRarity?.ToString("R", CultureInfo.InvariantCulture) ?? "");
            band.Upper = Field(row, T("최대 희귀도", "Maximum rarity"), saved?.MaxRarity?.ToString("R", CultureInfo.InvariantCulture) ?? "");
            row.Add(Button(T("구간 삭제", "Remove range"), () =>
            {
                bands.Remove(band);
                root.RemoveFromHierarchy();
            }));
            bands.Add(band);
            SettingsStyle.Readable(root);
        }

        // Returns null for a range that was added but never filled in.
        // 추가만 하고 아무것도 입력하지 않은 구간은 null을 반환합니다.
        private NumericEdit ReadBand(BandInput band, string title)
        {
            bool empty = string.IsNullOrWhiteSpace(band.Value.value);
            if (empty && string.IsNullOrWhiteSpace(band.Lower.value) && string.IsNullOrWhiteSpace(band.Upper.value)) return null;
            if (empty) throw new InvalidDataException(title + MissingWeight);
            var edit = new NumericEdit { Mode = (NumericMode)band.Mode.GetValueIdx(), Value = Real(band.Value.value, title) };
            ReadRarity(edit, title, band.Lower, band.Upper);
            return edit;
        }

        private string MissingWeight => T(" · 희귀도 구간의 수치가 비어 있습니다. 수치를 입력하거나 구간을 지우세요.",
            " · A rarity range has no value. Enter one or clear the range.");

        private void ReadRarity(NumericEdit next, string title, TextField lower, TextField upper)
        {
            if (!string.IsNullOrWhiteSpace(lower.value)) next.MinRarity = (float)Real(lower.value, title + " · " + lower.label);
            if (!string.IsNullOrWhiteSpace(upper.value)) next.MaxRarity = (float)Real(upper.value, title + " · " + upper.label);
            // Item rarities are integers. Existing presets with such a range still load.
            // 아이템 희귀도는 정수입니다. 이런 범위가 저장된 기존 프리셋은 그대로 불러옵니다.
            if (next.MinRarity <= next.MaxRarity && Math.Ceiling(next.MinRarity.Value) > Math.Floor(next.MaxRarity.Value))
                throw new InvalidDataException(title + T(" · 희귀도 범위에 정수가 없습니다.", " · The rarity range contains no whole number."));
        }

        // Only the first matching range applies, so a range covered by the ones above it would do nothing.
        // 처음 맞는 구간 하나만 적용하므로 위쪽 구간에 모두 덮인 구간은 아무 효과가 없습니다.
        private static void CheckHiddenBands(string title, NumericEdit first, NumericEdit[] bands)
        {
            // Rarities are whole numbers from zero.
            // 희귀도는 0 이상의 정수입니다.
            static (double Low, double High) Bounds(NumericEdit edit) =>
                (Math.Max(0, Math.Ceiling(edit.MinRarity ?? 0d)), Math.Floor(edit.MaxRarity ?? double.PositiveInfinity));
            var above = new List<(double Low, double High)> { Bounds(first) };
            foreach (var band in bands)
            {
                var (low, high) = Bounds(band);
                foreach (var range in above.OrderBy(entry => entry.Low))
                    if (range.Low <= low && range.High >= low) low = range.High + 1;
                if (low > high || double.IsPositiveInfinity(low))
                {
                    string hidden = (band.MinRarity?.ToString(CultureInfo.InvariantCulture) ?? "–") + " … " +
                        (band.MaxRarity?.ToString(CultureInfo.InvariantCulture) ?? "–");
                    throw new InvalidDataException(title + F($" · 희귀도 {hidden} 구간은 위쪽 구간에 모두 포함되어 적용되지 않습니다. 위쪽 구간의 범위를 줄이거나 이 구간을 삭제하세요.",
                        $" · The rarity range {hidden} is fully covered by the ranges above it and would never apply. Narrow those ranges or remove this one."));
                }
                above.Add(Bounds(band));
            }
        }

        // Blank values clear the override. An explicit zero must survive the round trip.
        // 빈 입력은 조정을 해제합니다. 명시한 0은 저장 후에도 유지해야 합니다.
        private void SaveAdjustment(string key, string title, int index, TextField input, TextField maximum, TextField lower, TextField upper, List<BandInput> bands)
        {
            bool range = index == 1 + (int)NumericMode.Range;
            bool empty = string.IsNullOrWhiteSpace(input.value);
            if (range && empty != string.IsNullOrWhiteSpace(maximum.value))
                throw new InvalidDataException(GameTerms.EnemyActivities + T(" · 최소와 최대를 모두 입력하세요.", " · Enter both bounds."));
            if (index != 0 && empty)
            {
                // Dropping the value would discard the rarity ranges with it.
                // 수치 없이 저장하면 입력한 희귀도 구간까지 함께 사라집니다.
                if (lower != null && (!string.IsNullOrWhiteSpace(lower.value) || !string.IsNullOrWhiteSpace(upper.value) ||
                    bands.Any(band => ReadBand(band, title) != null)))
                    throw new InvalidDataException(title + MissingWeight);
                Form.Blank(title);
            }
            if (index == 0 || empty)
            {
                Draft.Difficulty.Adjustments.Remove(key);
                return;
            }
            var next = new NumericEdit { Mode = (NumericMode)(index - 1),
                Value = Real(input.value, title) };
            if (range) next.Maximum = Number(maximum.value, maximum.label);
            if (lower != null)
            {
                ReadRarity(next, title, lower, upper);
                var saved = bands.Select(band => ReadBand(band, title)).Where(band => band != null).ToArray();
                CheckHiddenBands(title, next, saved);
                if (saved.Length != 0) next.Bands = saved;
            }
            // Apply the checks used for presets now, while the input is still on screen.
            // 프리셋에 적용하는 검사를 입력란이 화면에 있는 동안 미리 실행합니다.
            NumericRules.Validate(new Dictionary<string, NumericEdit> { [key] = next });
            if (key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal))
            {
                var parts = TemplateFields.Parse(key);
                string kind = TemplateFields.Catalog[parts[1]][parts[3]];
                var target = TemplateAccess.For(parts[1]).Resolve(parts[2]);
                TemplateFields.CheckInput(key, next, TemplateAccess.ReadValue(target, parts[3], kind));
            }
            Draft.Difficulty.Adjustments[key] = next;
        }
    }
}
