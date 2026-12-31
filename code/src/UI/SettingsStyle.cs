using UnityEngine;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

/// <summary>
/// Shares layout and input conventions across controls hosted by the native settings panel.
/// 게임 설정 패널에 배치하는 조작부의 레이아웃과 입력 방식을 통일합니다.
/// </summary>
internal static class SettingsStyle
{
    internal static Label DefaultValue(Il2CppMenace.UI.LabeledDropdown mode)
    {
        var label = new Label { pickingMode = PickingMode.Ignore };
        label.name = "CampaignCustomizationDefault";
        label.AddToClassList("slider-value-label");
        label.style.fontSize = 12;
        label.style.unityTextAlign = TextAnchor.MiddleRight;
        label.style.marginRight = 6;
        var menu = mode.m_Dropdown;
        menu.parent.Insert(menu.parent.IndexOf(menu), label);
        return label;
    }

    internal static void LocalizeMode(Il2CppMenace.UI.LabeledDropdown mode, string title, bool english)
    {
        mode.m_Label.text = SettingHelp.Select(title, english);
        int index = mode.GetValueIdx();
        if (index < 0 || index >= 3) return;
        string[] names = { GameTerms.Text("기본", "Keep"), GameTerms.Text("지정", "Set"), GameTerms.Text("가산", "Add") };
        if (mode.m_Values[0] == names[0] && mode.m_Values[1] == names[1] && mode.m_Values[2] == names[2] && mode.m_Dropdown.value == names[index]) return;
        for (int i = 0; i < names.Length; i++)
        {
            mode.m_Values[i] = names[i];
            mode.m_Dropdown.choices[i] = names[i];
        }
        mode.m_Dropdown.SetValueWithoutNotify(names[index]);
    }

    internal static Label Heading(string title)
    {
        var label = new Label(title) { pickingMode = PickingMode.Ignore };
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.marginTop = 12;
        label.style.marginBottom = 5;
        label.style.paddingBottom = 4;
        label.style.borderBottomWidth = 1;
        label.style.borderBottomColor = new Color(.52f, .58f, .57f, .52f);
        return label;
    }

    internal static void Selected(Button button, bool selected)
    {
        button.SetEnabled(!selected);
        if (!selected) return;
        button.style.opacity = 1f;
        button.style.backgroundColor = new Color(.28f, .35f, .34f, 1);
        button.style.borderBottomWidth = 2;
        button.style.borderBottomColor = new Color(.87f, .88f, .74f, 1);
    }

    /// <summary>
    /// Hides only this editor's tooltip. Detach the callbacks on disposal, not on a temporary panel removal.
    /// 이 편집기의 툴팁만 닫습니다. 패널을 일시적으로 떼어 낼 때는 콜백을 유지하고 편집기를 폐기할 때 해제합니다.
    /// </summary>
    internal static (Action Hide, Action Detach) AttachHelp(VisualElement root, Func<IntPtr, string> lookup)
    {
        string activeId = null;
        IntPtr owner = IntPtr.Zero;
        void Hide()
        {
            if (activeId == null) return;
            var manager = Il2CppMenace.UI.UIManager.Get();
            if (manager != null && manager.GetActiveTooltipId() == activeId)
                manager.RemoveActiveTooltip();
            activeId = null;
            owner = IntPtr.Zero;
        }

        // Resolve only registered owners. Children share the same popup and native hints stay native.
        // 등록한 요소만 조회합니다. 자식 요소는 팝업을 공유하고 원본 도움말은 게임이 처리합니다.
        EventCallback<PointerOverEvent> over = (Action<PointerOverEvent>)(evt =>
        {
            var element = root.panel?.Pick(new Vector2(evt.position.x, evt.position.y));
            string paragraph = null;
            while (element != null && element.Pointer != root.Pointer)
            {
                paragraph = lookup(element.Pointer);
                if (!string.IsNullOrWhiteSpace(paragraph)) break;
                element = element.parent;
            }
            if (element == null || element.Pointer == root.Pointer)
            {
                Hide();
                return;
            }
            if (owner == element.Pointer) return;
            Hide();
            var manager = Il2CppMenace.UI.UIManager.Get();
            if (manager == null) return;
            owner = element.Pointer;
            activeId = "CampaignCustomization.Help." + owner;
            // Panel coordinates already reflect UI scaling. The game anchors and positions the popup.
            // 패널 좌표에는 UI 배율이 반영되어 있습니다. 팝업의 기준점과 위치는 게임이 정합니다.
            float panelWidth = root.panel.visualTree.worldBound.width;
            int width = panelWidth > 0 ? Math.Min(380, Math.Max(1, (int)(panelWidth * .46f))) : 300;
            var data = Il2CppMenace.UI.TooltipData.NewSimpleTooltip(activeId, activeId, "", paragraph, width,
                Il2CppMenace.UI.ParagraphStyle.Description, false, TextAnchor.MiddleLeft);
            manager.AddTooltip(data, element, false, true, false);
        });
        EventCallback<PointerDownEvent> down = (Action<PointerDownEvent>)(
            _ => Hide());
        EventCallback<WheelEvent> wheel = (Action<WheelEvent>)(
            _ => Hide());
        EventCallback<PointerLeaveEvent> leave = (Action<PointerLeaveEvent>)(
            _ => Hide());
        EventCallback<DetachFromPanelEvent> removed = (Action<DetachFromPanelEvent>)(
            _ => Hide());
        root.RegisterCallback<PointerOverEvent>(over, TrickleDown.TrickleDown);
        root.RegisterCallback<PointerDownEvent>(down, TrickleDown.TrickleDown);
        root.RegisterCallback<WheelEvent>(wheel, TrickleDown.TrickleDown);
        root.RegisterCallback<PointerLeaveEvent>(leave);
        root.RegisterCallback<DetachFromPanelEvent>(removed);

        // Reuse the exact IL2CPP delegates. Converting the same Action again creates a new wrapper.
        // 동일한 Action을 다시 변환하면 새 래퍼가 생기므로 등록했던 IL2CPP 델리게이트를 재사용합니다.
        void Detach()
        {
            Hide();
            root.UnregisterCallback<PointerOverEvent>(over, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerDownEvent>(down, TrickleDown.TrickleDown);
            root.UnregisterCallback<WheelEvent>(wheel, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerLeaveEvent>(leave);
            root.UnregisterCallback<DetachFromPanelEvent>(removed);
        }
        return (Hide, Detach);
    }

    internal static Button Button(string title, Action click)
    {
        var button = new Button { focusable = true };
        button.AddToClassList("text-button");
        button.style.backgroundColor = new Color(.18f, .20f, .21f, 1f);
        button.style.height = StyleKeyword.Auto;
        button.style.minHeight = 32;
        button.style.maxWidth = Length.Percent(100);
        button.style.flexShrink = 1;
        button.style.marginBottom = button.style.marginRight = 4;
        button.style.paddingLeft = button.style.paddingRight = 10;
        var hover = new VisualElement { name = "Hover", pickingMode = PickingMode.Ignore };
        hover.AddToClassList("text-button-hover");
        hover.style.position = Position.Absolute;
        hover.style.left = hover.style.right = hover.style.top = hover.style.bottom = 0;
        hover.style.display = DisplayStyle.None;
        button.Add(hover);
        var caption = new Label(title) { name = "Text", pickingMode = PickingMode.Ignore };
        caption.AddToClassList("text-button-label");
        caption.style.whiteSpace = WhiteSpace.Normal;
        caption.style.flexShrink = 1;
        caption.style.height = StyleKeyword.Auto;
        caption.style.unityTextAlign = TextAnchor.MiddleCenter;
        button.Add(caption);
        bool pointed = false, focused = false;
        void Highlight() => hover.style.display = button.enabledInHierarchy && (pointed || focused) ? DisplayStyle.Flex : DisplayStyle.None;
        button.RegisterCallback<PointerEnterEvent>((Action<PointerEnterEvent>)(
            _ =>
            {
                pointed = true;
                Highlight();
            }));
        button.RegisterCallback<PointerLeaveEvent>((Action<PointerLeaveEvent>)(
            _ =>
            {
                pointed = false;
                Highlight();
            }));
        button.RegisterCallback<FocusEvent>((Action<FocusEvent>)(
            _ =>
            {
                focused = true;
                Highlight();
            }));
        button.RegisterCallback<BlurEvent>((Action<BlurEvent>)(
            _ =>
            {
                focused = false;
                Highlight();
            }));
        button.RegisterCallback<PointerDownEvent>((Action<PointerDownEvent>)(
            _ => caption.style.opacity = .72f));
        button.RegisterCallback<PointerUpEvent>((Action<PointerUpEvent>)(
            _ => caption.style.opacity = 1f));
        button.RegisterCallback<PointerCaptureOutEvent>((Action<PointerCaptureOutEvent>)(
            _ => caption.style.opacity = 1f));
        button.add_clicked(click);
        return button;
    }

    private static readonly Color FeedbackColor = new(1f, .93f, .66f, 1f);

    internal static Label Feedback()
    {
        var label = new Label { name = "CampaignCustomizationFeedback", enableRichText = false };
        label.style.color = FeedbackColor;
        label.style.backgroundColor = new Color(.09f, .08f, .06f, .96f);
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.maxWidth = Length.Percent(100);
        label.style.flexShrink = 0;
        return label;
    }

    // A blank field keeps the default, so say so while a mode is selected without a value.
    // 빈 입력란은 기본값을 유지하므로 방식만 고르고 값을 비워 두면 그 사실을 표시합니다.
    internal static Action<bool> BlankNotice(TextField input, VisualElement parent)
    {
        var notice = Feedback();
        parent.Add(notice);
        bool active = false;
        void Refresh()
        {
            notice.text = GameTerms.Text("값이 비어 있어 기본으로 적용됩니다. 값을 입력하세요.", "This field is blank, so the default applies. Enter a value.");
            notice.style.display = active && string.IsNullOrWhiteSpace(input.value) ? DisplayStyle.Flex : DisplayStyle.None;
        }
        input.RegisterCallback<ChangeEvent<string>>((Action<ChangeEvent<string>>)(_ => Refresh()));
        Refresh();
        return selected =>
        {
            active = selected;
            Refresh();
        };
    }

    internal static void Readable(VisualElement element)
    {
        // These controls already own their colors and scroll layout.
        if (element.name is "CampaignCustomizationFeedback" or "CampaignCustomizationSummary") return;
        if (element.ClassListContains("slider-value-label"))
        {
            if (element.name == "CampaignCustomizationDefault")
            {
                element.style.whiteSpace = WhiteSpace.Normal;
                element.style.height = StyleKeyword.Auto;
                element.style.flexShrink = 1;
                element.style.maxWidth = Length.Percent(40);
                return;
            }
            element.style.whiteSpace = WhiteSpace.NoWrap;
            element.style.flexShrink = 0;
            return;
        }
        element.style.color = Color.white;
        if (element.ClassListContains("unity-label") || element.ClassListContains("unity-base-field__label"))
        {
            element.style.whiteSpace = WhiteSpace.Normal;
            element.style.flexShrink = 1;
        }
        if (element.ClassListContains("unity-base-field__label"))
        {
            element.style.height = StyleKeyword.Auto;
            element.style.maxWidth = Length.Percent(60);
        }
        if (element.ClassListContains("unity-base-text-field__input"))
        {
            element.style.minWidth = 104;
            element.style.minHeight = 26;
            element.style.backgroundColor = new Color(.12f, .14f, .15f, 1);
        }
        for (int i = 0; i < element.childCount; i++)
            Readable(element[i]);
    }
}
