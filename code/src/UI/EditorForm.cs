using CampaignCustomization.Loadouts;
using Il2CppMenace.UI;
using UnityEngine.UIElements;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

/// <summary>
/// Holds the draft and the page being drawn. Inputs register an edit that Commit writes back to the draft.
/// 초안과 현재 그리는 페이지를 보관합니다. 입력란은 Commit에서 초안에 반영할 편집 동작을 등록합니다.
/// </summary>
internal sealed class EditorForm : IDisposable
{
    internal const int RulesPerPage = 8;

    private readonly Dictionary<IntPtr, string> helpText = new();
    private readonly List<LabeledDropdown> pageMenus = new();
    private readonly Action hideHelp;
    private readonly Action detachHelp;
    private readonly List<string> blanks = new();
    private string focusSearch;

    internal EditorForm(NativeDifficultyPreset native, Action draw)
    {
        Draw = draw;
        (hideHelp, detachHelp) = SettingsStyle.AttachHelp(Body, pointer => helpText.GetValueOrDefault(pointer) ?? native.FallbackHelp(pointer, English));
    }

    internal StartConfig Draft { get; set; } = new();
    internal Page Tab { get; set; }
    internal VisualElement Body { get; } = new();
    internal Label Status { get; } = SettingsStyle.Feedback();
    internal List<Action> Edits { get; } = new();
    internal List<Action> NativeUpdates { get; } = new();
    internal Action Draw { get; }
    internal bool English => GameTerms.English;

    // Row refreshes retain the search controls and their callbacks. A full redraw releases everything.
    // 목록을 갱신할 때는 검색 조작부와 콜백을 유지하고 전체를 다시 그릴 때는 모두 해제합니다.
    internal (int Menus, int Edits) Mark() => (pageMenus.Count, Edits.Count);

    internal void ReleaseAfter((int Menus, int Edits) mark)
    {
        HideHelp();
        helpText.Clear();
        for (int index = mark.Menus; index < pageMenus.Count; index++)
            pageMenus[index].SetOnValueChangedAction(null);
        pageMenus.RemoveRange(mark.Menus, pageMenus.Count - mark.Menus);
        Edits.RemoveRange(mark.Edits, Edits.Count - mark.Edits);
    }

    internal void Clear()
    {
        ReleaseAfter(default);
        Body.Clear();
        NativeUpdates.Clear();
    }

    public void Dispose()
    {
        Clear();
        detachHelp();
    }

    internal void HideHelp() => hideHelp();

    internal void Help(VisualElement element, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (helpText.TryGetValue(element.Pointer, out var previous) && previous != text) hideHelp();
        helpText[element.Pointer] = text;
    }

    internal LabeledDropdown Menu(string label, string[] options, int index, bool enabled)
    {
        var menu = new LabeledDropdown(label, options, index, enabled, null);
        pageMenus.Add(menu);
        return menu;
    }

    internal string T(string ko, string en) => GameTerms.Text(ko, en);

    internal static VisualElement Row(VisualElement parent)
    {
        var row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        row.style.flexWrap = Wrap.Wrap;
        row.style.alignItems = Align.Center;
        row.style.marginBottom = 4;
        parent.Add(row);
        return row;
    }

    internal string Localized(string text)
    {
        int split = text.IndexOf(" / ", StringComparison.Ordinal);
        // A slash can separate values too. Split only a Korean label followed by a translation.
        // 값 사이에도 슬래시가 쓰이므로 한국어 이름 뒤에 번역이 오는 경우에만 분리합니다.
        if (split < 0 || !HasHangul(text.AsSpan(0, split)) || HasHangul(text.AsSpan(split + 3)))
            return text;
        string translation = text[(split + 3)..];
        string korean = text[..split];
        int range = translation.LastIndexOf(" (", StringComparison.Ordinal);
        if (range >= 0 && translation.EndsWith(")") && translation[range..].Any(char.IsDigit))
            return T(korean, translation[..range]) + translation[range..];
        return T(korean, translation);
    }

    private static bool HasHangul(ReadOnlySpan<char> text)
    {
        foreach (char ch in text)
            if (ch is >= '가' and <= '힣') return true;
        return false;
    }

    internal void Text(VisualElement parent, string text) => parent.Add(new Label(Localized(text)));

    internal Button Button(string title, Action click)
    {
        return SettingsStyle.Button(Localized(title), () =>
        {
            try
            {
                Status.text = "";
                click();
            }
            catch (Exception error)
            {
                ShowError(error);
            }
        });
    }

    internal TextField Field(VisualElement parent, string title, string value)
    {
        var field = new TextField(Localized(title)) { value = value };
        field.style.flexGrow = 1;
        field.style.flexShrink = 1;
        field.style.minWidth = 162;
        field.style.maxWidth = Length.Percent(100);
        field.style.marginBottom = 4;
        parent.Add(field);
        if (focusSearch == title)
        {
            focusSearch = null;
            field.Focus();
        }
        return field;
    }

    internal void SearchActions(VisualElement parent, TextField field, Action<string> apply)
    {
        void Search(string value)
        {
            Navigate(() =>
            {
                focusSearch = field.label;
                apply(value.Trim());
            });
            focusSearch = null;
        }
        var bar = Row(parent);
        bar.Add(Button(T("검색", "Search"), () => Search(field.value)));
        bar.Add(Button(T("검색 해제", "Clear search"), () => Search("")));
        Enter(field, () => Search(field.value));
    }

    // In-place searches keep their input alive, so clearing must also update the visible field.
    // 목록만 갱신하는 검색은 입력란을 유지하므로 검색 해제 시 표시 중인 값도 지웁니다.
    internal void BindListSearch(VisualElement row, TextField field, Action searchList)
    {
        row.Add(Button(T("검색", "Search"), searchList));
        row.Add(Button(T("검색 해제", "Clear search"), () =>
        {
            field.SetValueWithoutNotify("");
            searchList();
        }));
        Enter(field, searchList);
    }

    private void Enter(TextField field, Action action)
    {
        field.RegisterCallback<KeyDownEvent>((Action<KeyDownEvent>)(evt =>
        {
            if (evt.keyCode != UnityEngine.KeyCode.Return && evt.keyCode != UnityEngine.KeyCode.KeypadEnter) return;
            evt.StopPropagation();
            try
            {
                action();
            }
            catch (Exception error)
            {
                ShowError(error);
            }
        }));
    }

    internal Toggle Toggle(VisualElement parent, string label, bool value, Action<bool> set, string help = null)
    {
        var toggle = new Toggle(label) { value = value };
        Help(toggle, help);
        parent.Add(toggle);
        toggle.RegisterCallback<ChangeEvent<bool>>((Action<ChangeEvent<bool>>)(evt => set(evt.newValue)));
        return toggle;
    }

    internal int Number(string text, string name) => int.TryParse(text, out int value)
        ? value
        : throw new InvalidDataException(name + SettingError.WholeNumber);

    internal double Real(string text, string name) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)
            ? value
            : throw new InvalidDataException(name + T(" · 숫자를 입력하세요.", " · Enter a number."));

    internal void Commit()
    {
        blanks.Clear();
        foreach (var edit in Edits)
            edit();
    }

    // Keeps every valid input of the open page when one of them cannot be saved.
    // 저장할 수 없는 입력이 있어도 현재 페이지의 나머지 유효한 입력은 초안에 반영합니다.
    internal void CommitValid()
    {
        foreach (var edit in Edits)
        {
            try { edit(); }
            catch (Exception error) { Jiangyu.Sdk.Log.Warn("Input not kept: " + error.Message); }
        }
    }

    // Inputs report here when a mode is selected without a value.
    // 방식만 고르고 값을 비워 둔 입력란을 기록합니다.
    internal void Blank(string title) => blanks.Add(title);

    internal void Navigate(Action change)
    {
        try
        {
            Commit();
            string reverted = string.Join(", ", blanks);
            change();
            Draw();
            if (reverted.Length != 0)
                Status.text = (string.IsNullOrEmpty(Status.text) ? "" : Status.text + "\n") +
                    T("값이 비어 기본으로 되돌린 설정 · ", "Left blank and returned to default · ") + reverted;
        }
        catch (Exception error)
        {
            ShowError(error);
        }
    }

    internal void Heading(string title) => Body.Add(SettingsStyle.Heading(title));

    internal int PageControls(int requested, int count, Action<int> select, string prefix = "")
    {
        int last = (count - 1) / RulesPerPage;
        int current = Math.Clamp(requested, 0, last);
        var row = Row(Body);
        void Move(int step)
        {
            Commit();
            select(Math.Clamp(current + step, 0, last));
            Draw();
        }
        row.Add(Button("<", () => Move(-1)));
        Text(row, $"{prefix}{current + 1}/{last + 1}");
        row.Add(Button(">", () => Move(1)));
        return current;
    }

    // Set once the labels exist. Errors carry a setting key and the editor shows its name.
    // 이름표를 만든 뒤 한 번 지정합니다. 오류에는 설정 키가 들어 있으며 편집기에서 이름으로 바꿔 표시합니다.
    internal Func<string, string> SettingTitle { get; set; } = key => key;

    internal string Describe(Exception error) => SettingError.Describe(error, SettingTitle) ??
        string.Join("\n", (error.Message ?? "").Split('\n').Select(Localized));

    internal void ShowError(Exception error)
    {
        hideHelp();
        Status.text = Describe(error);
        // The message sits above the page, out of view when the error comes from a control further down.
        // 안내는 페이지 위쪽에 있어 아래쪽 조작부에서 오류가 나면 보이지 않으므로 그 위치로 스크롤합니다.
        try
        {
            for (var parent = Status.parent; parent != null; parent = parent.parent)
                if (parent.TryCast<ScrollView>() is { } view)
                {
                    view.ScrollTo(Status);
                    return;
                }
        }
        catch (Exception scrolling)
        {
            Jiangyu.Sdk.Log.Warn("Could not scroll to the message: " + scrolling.Message);
        }
    }
}
