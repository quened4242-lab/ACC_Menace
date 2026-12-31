using CampaignCustomization.Loadouts;
using Il2CppMenace.UI;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

/// <summary>
/// Gives each page the shared form. Search terms, selections and other view state stay private to the page.
/// 각 페이지에 공용 폼을 제공합니다. 검색어와 선택 항목 같은 화면 상태는 해당 페이지 안에만 둡니다.
/// </summary>
internal abstract class EditorPart(EditorForm form)
{
    protected EditorForm Form { get; } = form;
    protected StartConfig Draft => Form.Draft;
    protected VisualElement Body => Form.Body;
    protected Label Status => Form.Status;
    protected List<Action> Edits => Form.Edits;
    protected List<Action> NativeUpdates => Form.NativeUpdates;
    protected bool English => Form.English;

    // Drops catalog data and native references when the content reloads or the editor closes.
    // 콘텐츠를 다시 읽거나 편집기를 닫을 때 목록 데이터와 게임 객체 참조를 해제합니다.
    internal virtual void ResetContent()
    {
    }

    protected string T(string ko, string en) => Form.T(ko, en);
    protected static string F(FormattableString ko, FormattableString en) => GameTerms.Format(ko, en);
    protected string Localized(string text) => Form.Localized(text);
    protected void Help(VisualElement element, string text) => Form.Help(element, text);
    protected LabeledDropdown Menu(string label, string[] options, int index, bool enabled) => Form.Menu(label, options, index, enabled);
    protected static VisualElement Row(VisualElement parent) => EditorForm.Row(parent);
    protected void Heading(string title) => Form.Heading(title);
    protected void Text(VisualElement parent, string text) => Form.Text(parent, text);
    protected Button Button(string title, Action click) => Form.Button(title, click);
    protected TextField Field(VisualElement parent, string title, string value) => Form.Field(parent, title, value);
    protected Toggle Toggle(VisualElement parent, string label, bool value, Action<bool> set, string help = null) =>
        Form.Toggle(parent, label, value, set, help);
    protected void SearchActions(VisualElement parent, TextField field, Action<string> apply) => Form.SearchActions(parent, field, apply);
    protected void BindListSearch(VisualElement row, TextField field, Action searchList) => Form.BindListSearch(row, field, searchList);
    protected int PageControls(int requested, int count, Action<int> select, string prefix = "") =>
        Form.PageControls(requested, count, select, prefix);
    protected int Number(string text, string name) => Form.Number(text, name);
    protected double Real(string text, string name) => Form.Real(text, name);
    protected void Commit() => Form.Commit();
    protected void Navigate(Action change) => Form.Navigate(change);
    protected void Draw() => Form.Draw();
    protected void ShowError(Exception error) => Form.ShowError(error);

    protected LabeledDropdown SortMenu(int index, string first, string second, string priority)
    {
        var menu = Menu(T("정렬", "Sort"), new[] { T("기본 순서", "Default order"), T("이름 오름차순", "Name A–Z"), T("이름 내림차순", "Name Z–A"), first, second, priority }, index, true);
        return menu;
    }

    protected static IEnumerable<TItem> Sorted<TItem, TKey>(IEnumerable<TItem> rows, int index,
        Func<TItem, string> name, Func<TItem, TKey> key, Func<TItem, bool> priority)
    {
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        return index switch {
            1 => rows.OrderBy(name, comparer),
            2 => rows.OrderByDescending(name, comparer),
            3 => rows.OrderBy(key).ThenBy(name, comparer),
            4 => rows.OrderByDescending(key).ThenBy(name, comparer),
            5 => rows.OrderByDescending(priority).ThenBy(name, comparer),
            _ => rows
        };
    }

    protected static VisualElement WithIcon(VisualElement parent, UnityEngine.Sprite icon)
    {
        if (icon == null) return parent;
        var row = Row(parent);
        var image = new Image { sprite = icon, pickingMode = PickingMode.Ignore };
        image.style.width = image.style.height = 36;
        row.Add(image);
        return row;
    }
}
