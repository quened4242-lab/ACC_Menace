using Il2CppMenace.UI.Menu;
using UnityEngine.UIElements;

namespace CampaignCustomization.UI;

// The window keeps its original control instances for preset changes and game creation.
// 프리셋 적용과 게임 생성에 사용하도록 창의 원래 조작부 인스턴스를 유지합니다.
internal sealed class NativeOptionPages : IDisposable
{
    internal enum Page
    {
        Summary,
        Resources,
        Authority,
        Leaders,
        Categories,
        Items,
        Supply,
        Strategy,
        Enemy,
        Combat,
        Rules,
        AI,
        Economy,
        Growth,
        Templates
    }

    private readonly Il2CppMenace.UI.LabeledToggle customize;
    private readonly List<(VisualElement Parent, VisualElement Element, int Index, StyleEnum<DisplayStyle> Display)> originals = new();
    private readonly Dictionary<Page, VisualElement> sections = new();
    private readonly VisualElement hidden = new();
    private readonly Dictionary<IntPtr, VisualElement> destinations = new();

    internal NativeOptionPages(NewGameWindow window)
    {
        customize = window.m_CustomizeDifficultyToggle;
        InitialAuthority = window.m_InitialAuthoritySlider;
        Magazine = window.m_LargerMagazinesToggle;
        Armor = window.m_CheaperArmorsToggle;
        Restock = window.m_CheapBlackMarketRestockToggle;
        Loot = window.m_UnlimitedLootableEnemiesToggle;
        Rescue = window.m_SquaddieRescueDropdown;
        foreach (Page page in Enum.GetValues(typeof(Page)))
            sections.Add(page, new VisualElement());
        void Group(Page page, params VisualElement[] elements)
        {
            foreach (var element in elements)
                destinations[element.Pointer] = sections[page];
        }
        Group(Page.Resources, window.m_InitialSquaddiesSlider, window.m_InitialMaxSquaddiesSlider,
            window.m_InitialPromotionPointsSlider, window.m_InitialOciPointsSlider);
        Group(Page.Authority, window.m_InitialAuthoritySlider, window.m_BaseMaxAuthoritySlider);
        Group(Page.Economy, window.m_BlackMarketHeadstartToggle, window.m_RestockBlackMarketAfterMissionsToggle);
        Group(Page.Growth, window.m_GuaranteedLeaderGrowthToggle);
        destinations[window.m_InitialLeadersSlider.Pointer] = hidden;
        destinations[window.m_CheaperArmorsToggle.Pointer] = hidden;
        destinations[Magazine.Pointer] = hidden;
        Group(Page.Leaders, window.m_NoExhaustionToggle);
        destinations[window.m_EnemyActivityAmountDropdown.Pointer] = hidden;
        destinations[Rescue.Pointer] = destinations[Restock.Pointer] = destinations[Loot.Pointer] = hidden;
        foreach (var slider in new[] { window.m_PlayerSupplyPointsSlider, window.m_EnemySupplyPointsSlider,
            window.m_DemotionRefundSlider, window.m_OciRefundSlider, window.m_BlackMarketResaleSlider,
            window.m_LootDropChanceBonusSlider, window.m_MinLootPctSlider })
            destinations[slider.Pointer] = hidden;
        var custom = window.m_CustomDifficultySettings;
        var parents = new Dictionary<IntPtr, VisualElement>();
        for (int i = 0; i < custom.Count; i++)
        {
            var element = custom[i];
            if (element.ClassListContains("settings-warning-label")) continue;
            var parent = element.parent ?? throw new InvalidOperationException("Detached custom difficulty control: " + element.name);
            parents.TryAdd(parent.Pointer, parent);
            destinations.TryAdd(element.Pointer, element.ClassListContains("scroll-divider") ? hidden : sections[Page.Enemy]);
        }
        foreach (var parent in parents.Values)
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent[i];
                if (destinations.ContainsKey(child.Pointer))
                    originals.Add((parent, child, i, child.style.display));
            }
        try
        {
            foreach (var (_, element, _, _) in originals)
                destinations[element.Pointer].Add(element);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal VisualElement Magazine { get; }
    internal VisualElement Armor { get; }
    internal VisualElement Restock { get; }
    internal VisualElement Loot { get; }
    internal VisualElement Rescue { get; }
    internal VisualElement InitialAuthority { get; }

    internal VisualElement Section(Page page) => sections[page];

    public void Dispose()
    {
        // Restore siblings in their original order so earlier insertions recover later indices.
        // 앞쪽 요소를 먼저 삽입해야 뒤쪽 요소도 원래 인덱스로 돌아갑니다.
        if (originals.Count == 0) return;
        bool visible = customize.GetValue();
        foreach (var (host, element, index, display) in originals)
        {
            if (element.parent != null) element.RemoveFromHierarchy();
            host.Insert(Math.Min(index, host.childCount), element);
            if (visible)
                element.style.display = display;
            else
                element.style.display = DisplayStyle.None;
        }
        originals.Clear();
    }
}
