using CampaignCustomization.Loadouts;
using UnityEngine.UIElements;
using Page = CampaignCustomization.UI.NativeOptionPages.Page;

namespace CampaignCustomization.UI;

internal sealed partial class LoadoutEditor
{
    // Preserve quantity overrides and exclusions across filtering, sorting and paging.
    // 필터와 정렬 및 페이지 이동 중에도 개별 수량과 제외 설정을 유지합니다.
    private sealed class EquipmentPages(EditorForm form, SettingLabels labels) : EditorPart(form)
    {
        private int page, categoryIndex, itemSort;
        private string search = "";
        private bool onlyConfigured;

        internal void FirstPage() => page = 0;

        internal void ShowMatches(string query)
        {
            search = query;
            categoryIndex = page = 0;
            onlyConfigured = false;
        }

        internal override void ResetContent() => categoryIndex = page = 0;

        private void Quantity(VisualElement parent, string key, string label, Dictionary<string, int> values,
            HashSet<string> additions, string category = null, Action changed = null)
        {
            bool set = values.TryGetValue(key, out int amount);
            var mode = Menu(label, new string[] { T("기본", "Keep"), T("지정", "Set"), T("가산", "Add") },
                !set ? 0 : additions.Contains(key) ? 2 : 1, true);
            Help(mode, category == null
                ? T("분류에 속한 각 품목에 적용합니다. 지정은 부족분만 채우고 가산은 기존 수량에 더합니다.",
                    "Applies to each item in this category. Set fills a shortfall. Add grants extra copies.")
                : T("기본은 분류 설정을 따릅니다. 지정 0은 분류 지급을 막고 기존 물품은 남깁니다. 가산은 보유량에 더합니다.",
                    "Keep inherits the category. Set to 0 blocks the category grant and leaves existing stock intact. Add grants extra copies."));
            parent.Add(mode);
            var defaultValue = SettingsStyle.DefaultValue(mode);
            defaultValue.text = category != null && Draft.Equipment.Categories.TryGetValue(category, out int inherited)
                ? (Draft.Equipment.AddCategories.Contains(category) ? T("분류 가산 ", "Category add ") : T("분류 목표 ", "Category target ")) + inherited
                : T("시작 보유량", "Starting stock");
            var input = Field(parent, T("수량", "Quantity"), set ? amount.ToString() : "");
            var blank = SettingsStyle.BlankNotice(input, parent);
            void Display(int index)
            {
                input.label = index == 2 ? T("추가 수량 ≥ 0", "Extra quantity ≥ 0") : T("목표 수량 ≥ 0", "Target quantity ≥ 0");
                defaultValue.style.display = index == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (index == 0) input.SetValueWithoutNotify("");
                input.style.display = index == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                blank(index != 0);
            }
            Display(mode.GetValueIdx());
            // Keep the last valid preview while typing. Commit reports invalid input before navigation.
            // 입력 중에는 마지막 유효한 미리보기를 유지하고 페이지 이동 전에 잘못된 입력을 알립니다.
            void Save(bool preview)
            {
                if (preview && changed == null) return;
                string text = input.value;
                int index = string.IsNullOrWhiteSpace(text) ? 0 : mode.GetValueIdx();
                if (!preview && index != mode.GetValueIdx()) Form.Blank(label);
                if (index == 0)
                    values.Remove(key);
                else
                {
                    if (!int.TryParse(text, out int quantity) || quantity < 0)
                    {
                        if (preview) return;
                        throw new InvalidDataException(label + (quantity < 0
                            ? T(" · 수량은 0 이상입니다.", " · Quantity must be nonnegative.")
                            : T(" · 정수를 입력하세요.", " · Enter a whole number.")));
                    }
                    values[key] = quantity;
                }
                if (index == 2)
                    additions.Add(key);
                else
                    additions.Remove(key);
                if (preview) changed();
            }
            mode.SetOnValueChangedAction((Action<int>)(index =>
            {
                Display(index);
                Save(preview: true);
            }));
            if (changed != null)
                input.RegisterCallback<ChangeEvent<string>>((Action<ChangeEvent<string>>)(
                    _ => Save(preview: true)));
            Edits.Add(() => Save(preview: false));
        }

        internal void Categories()
        {
            var state = new Label();
            void Grant(bool value)
            {
                Draft.Equipment.Enabled = value;
                state.text = value ? T("지급 켜짐 · 분류와 개별 수량을 함께 적용합니다.", "Enabled · Category and item settings apply together.") : T("지급 꺼짐 · 수량과 제외 설정은 보관하며 새 캠페인에 지급하지 않습니다.", "Disabled · Quantities and exclusions are kept without granting items.");
            }
            Toggle(Body, T("시작 장비 지급 활성화", "Enable starting equipment"), Draft.Equipment.Enabled, Grant,
                T("새 캠페인에 장비와 차량을 한 번 지급합니다. 저장한 캠페인을 불러와도 다시 지급하지 않습니다.",
                    "Grants equipment and vehicles once when starting a campaign. Loading a save does not repeat the grant."));
            Grant(Draft.Equipment.Enabled);
            Body.Add(state);
            Text(Body, T("지정은 부족분만 지급하고 가산은 시작 보유량에 추가합니다. 개별 수량이 분류보다 우선하며 제외와 희귀도 필터는 양쪽에 적용됩니다.", "Set tops up to a target. Add grants extra copies. Individual settings override categories. Exclusions and rarity apply to both."));
            foreach (var category in Catalog.Categories)
            {
                Quantity(Body, category, labels.CategoryName(category), Draft.Equipment.Categories, Draft.Equipment.AddCategories);
            }
            var row = Row(Body);
            var min = Field(row, T("최소 희귀도", "Min rarity"), Draft.Equipment.MinRarity?.ToString() ?? "");
            var max = Field(row, T("최대 희귀도", "Max rarity"), Draft.Equipment.MaxRarity?.ToString() ?? "");
            Help(row, T("장비 목록에 표시된 희귀도를 기준으로 양 끝값을 포함합니다. 한쪽만 비우면 그 방향으로 제한이 없습니다. 거래 가치는 사용하지 않습니다.",
                "Uses the rarity shown in the item list, including both endpoints. A blank bound is open. Trade value has no effect on this filter."));
            Edits.Add(() =>
            {
                Draft.Equipment.MinRarity = string.IsNullOrWhiteSpace(min.value) ? null : Number(min.value, min.label);
                Draft.Equipment.MaxRarity = string.IsNullOrWhiteSpace(max.value) ? null : Number(max.value, max.label);
                if (Draft.Equipment.MinRarity > Draft.Equipment.MaxRarity)
                    throw new InvalidDataException(GameTerms.Equipment + SettingError.RarityRange);
            });
            Body.Add(Button(T("개별 수량 설정 전부 지우기", "Clear all individual overrides"), () =>
            {
                Commit();
                Draft.Equipment.Items.Clear();
                Draft.Equipment.AddItems.Clear();
                Draw();
            }));
        }

        // Each card reports changes relative to its previous state, including inherited quantities.
        // 각 카드는 분류에서 상속한 수량까지 반영해 이전 상태와의 차이를 전달합니다.
        private void AddItemCard(VisualElement listRoot, CatalogItem item, ItemOptions equipment,
            Action<(int Overrides, int Excluded, long Objects, long Vehicles)> onChange)
        {
            string id = item.Id;
            var detail = Catalog.Details(id);
            var card = new VisualElement();
            card.style.borderBottomWidth = 1;
            card.style.borderBottomColor = new UnityEngine.Color(.45f, .50f, .49f, .36f);
            card.style.paddingTop = card.style.paddingBottom = 6;
            listRoot.Add(card);
            var title = WithIcon(card, GameCatalog.Resolve(item)?.Icon);
            var rarity = F($"희귀도 {detail.Rarity}", $"Rarity {detail.Rarity}");
            var crafted = item.CraftingBlueprintId == null ? "" : T("  ·  제작 장비", "  ·  Crafted gear");
            var name = new Label($"{detail.Name}  ·  {labels.CategoryName(item.Category)}  ·  {rarity}{crafted}");
            name.style.flexGrow = 1;
            title.Add(name);
            var skip = new Toggle(T("제외", "Exclude")) { value = equipment.Excluded.Contains(id) };
            Help(skip, T("분류·개별 수량을 보관하되 이 항목은 지급하지 않습니다.", "Skip this item while keeping its category and item quantities."));
            title.Add(skip);
            var state = new Label();
            card.Add(state);
            bool filtered = detail.Rarity < equipment.MinRarity || detail.Rarity > equipment.MaxRarity;
            bool hadOverride = equipment.Items.ContainsKey(id), wasExcluded = skip.value;
            int last = 0;
            void Update(bool initial)
            {
                bool individual = equipment.Items.TryGetValue(id, out int n);
                bool has = individual || equipment.Categories.TryGetValue(item.Category, out n);
                bool add = Catalog.Adds(equipment, item);
                int target = Catalog.Target(equipment, item);
                if (!initial)
                {
                    int overrideDelta = individual == hadOverride ? 0 : individual ? 1 : -1;
                    int excludedDelta = skip.value == wasExcluded ? 0 : skip.value ? 1 : -1;
                    long delta = (long)target - last;
                    onChange((overrideDelta, excludedDelta, delta, item.Category == "vehicle" ? delta : 0));
                }
                last = target;
                hadOverride = individual;
                wasExcluded = skip.value;
                string amount = has ? (individual ? T("개별 ", "Item ") : T("분류 ", "Category ")) +
                    (add ? T("가산 +", "Add +") : T("목표 ", "Target ")) + n
                    : T("시작 보유량 유지", "Starting stock");
                string reason = skip.value ? T("제외", "Excluded")
                    : filtered ? T("희귀도 범위 밖", "Outside rarity range")
                    : !equipment.Enabled ? T("지급 꺼짐", "Grants off")
                    : "";
                state.text = reason.Length == 0 ? amount : reason + "  ·  " + amount;
                name.style.opacity = reason.Length == 0 ? 1f : .68f;
            }
            Update(true);
            Quantity(card, id, T("개별 수량", "Item quantity"), equipment.Items, equipment.AddItems, item.Category, () => Update(false));
            skip.RegisterCallback<ChangeEvent<bool>>((Action<ChangeEvent<bool>>)(evt =>
            {
                if (evt.newValue)
                    equipment.Excluded.Add(id);
                else
                    equipment.Excluded.Remove(id);
                Update(false);
            }));
        }

        internal void Items()
        {
            var equipment = Draft.Equipment;
            if (!equipment.Enabled)
                Body.Add(Button(T("지급 꺼짐 · 지급 설정으로 이동", "Grants off · Open grant settings"), () => Navigate(() => Form.Tab = Page.Categories)));
            Text(Body, T("희귀도 범위 ", "Rarity range ") + (equipment.MinRarity?.ToString() ?? "–") + " … " + (equipment.MaxRarity?.ToString() ?? "–"));
            var bar = Row(Body);
            var field = Field(bar, T("이름·ID 검색", "Name or ID"), search);
            var categories = Catalog.Categories;
            var captions = new[] { T("전체 분류", "All categories") }.Concat(categories.Select(labels.CategoryName)).ToArray();
            var category = Menu(T("분류", "Category"), captions, categoryIndex, true);
            var sorting = SortMenu(itemSort, T("희귀도 낮은 순", "Lowest rarity"), T("희귀도 높은 순", "Highest rarity"),
                T("개별 설정·제외 먼저", "Overrides & exclusions first"));
            var configured = new Toggle(T("개별 수량 또는 제외 항목만", "Overrides or exclusions only")) { value = onlyConfigured };
            var info = new Label();
            var listRoot = new VisualElement();
            var pager = new VisualElement();
            var bulkBar = new VisualElement();
            var bulk = Field(bulkBar, T("검색 결과 일괄 목표 수량 ≥ 0", "Target per match ≥ 0"), "");
            Text(bulkBar, T("일괄 지정은 모든 검색 결과의 목표 수량만 바꿉니다. 제외 해제 후 부족분만 지급됩니다.", "Bulk Set keeps exclusions across pages. Clearing an exclusion tops up to the saved target."));
            var matches = Array.Empty<CatalogItem>();
            var mark = Form.Mark();
            const int size = 12;
            bool IsConfigured(CatalogItem item) => equipment.Items.ContainsKey(item.Id) || equipment.Excluded.Contains(item.Id);
            void Filter(bool resetPage = true)
            {
                search = field.value.Trim();
                categoryIndex = category.GetValueIdx();
                onlyConfigured = configured.value;
                if (resetPage) page = 0;
                itemSort = sorting.GetValueIdx();
                var filteredItems = Catalog.Items.Where(item =>
                    (categoryIndex == 0 || item.Category == categories[categoryIndex - 1]) &&
                    (!onlyConfigured || IsConfigured(item)) &&
                    (search.Length == 0 || Catalog.MatchesSearch(item, search)));
                matches = Sorted(filteredItems, itemSort, item => Catalog.Details(item.Id).Name,
                    item => Catalog.Details(item.Id).Rarity, IsConfigured).ToArray();
            }
            void Refresh(bool initialDraw = false)
            {
                Form.ReleaseAfter(mark);
                Help(bulk, T("모든 검색 결과에 개별 목표 수량을 설정합니다. 0이면 분류 지급을 막고 기존 보유품은 유지합니다.",
                    "Set an individual target for each match. A target of 0 blocks category grants while preserving existing stock."));
                listRoot.Clear();
                pager.Clear();
                int totalPages = Math.Max(1, (matches.Length + size - 1) / size);
                page = Math.Clamp(page, 0, totalPages - 1);
                var buttons = Row(pager);
                var prev = Button(T("이전", "Previous"), () =>
                {
                    Commit();
                    page--;
                    Refresh();
                });
                var next = Button(T("다음", "Next"), () =>
                {
                    Commit();
                    page++;
                    Refresh();
                });
                prev.SetEnabled(page > 0);
                next.SetEnabled(page + 1 < totalPages);
                buttons.Add(prev);
                Text(buttons, $"{page + 1} / {totalPages}");
                buttons.Add(next);
                bulkBar.SetEnabled(matches.Length != 0);
                int overrides = 0, excluded = 0;
                foreach (var match in matches)
                {
                    if (equipment.Items.ContainsKey(match.Id)) overrides++;
                    if (equipment.Excluded.Contains(match.Id)) excluded++;
                }

                // Compute the whole grant once per list refresh. A row edit updates only its contribution.
                // 목록을 갱신할 때 전체 지급량을 한 번 계산하고 행을 편집할 때는 해당 행의 차이만 반영합니다.
                var estimate = Catalog.Estimate(Draft);
                long objects = estimate.Objects, vehicles = estimate.Vehicles;
                void Stats() => info.text = F($"검색 결과 {matches.Length} · 개별 설정 {overrides} · 제외 {excluded}  |  전체 설정 수량 {objects:N0} · 차량 {vehicles:N0}",
                    $"Matches {matches.Length} · Overrides {overrides} · Excluded {excluded}  |  All quantities {objects:N0} · Vehicles {vehicles:N0}");
                Stats();
                if (matches.Length == 0) Text(listRoot, T("결과가 없습니다. 검색어나 분류를 바꿔보세요.", "No matches. Try another search or category."));
                void UpdateTotals((int Overrides, int Excluded, long Objects, long Vehicles) delta)
                {
                    overrides += delta.Overrides;
                    excluded += delta.Excluded;
                    objects += delta.Objects;
                    vehicles += delta.Vehicles;
                    Stats();
                }
                int start = page * size;
                int end = Math.Min(start + size, matches.Length);
                for (int index = start; index < end; index++)
                    AddItemCard(listRoot, matches[index], equipment, UpdateTotals);
                if (!initialDraw)
                {
                    SettingsStyle.Readable(pager);
                    SettingsStyle.Readable(listRoot);
                }
            }
            void Search()
            {
                try
                {
                    Commit();
                    Filter();
                    Refresh();
                }
                catch (Exception error)
                {
                    ShowError(error);
                }
            }
            BindListSearch(bar, field, Search);
            Body.Add(category);
            Body.Add(sorting);
            Body.Add(configured);
            Body.Add(info);
            Body.Add(pager);
            Body.Add(bulkBar);
            Body.Add(listRoot);
            category.SetOnValueChangedAction((Action<int>)(
                _ => Search()));
            sorting.SetOnValueChangedAction((Action<int>)(
                _ => Search()));
            configured.RegisterCallback<ChangeEvent<bool>>((Action<ChangeEvent<bool>>)(
                _ => Search()));
            void Bulk(int? quantity, bool exclude)
            {
                Commit();
                bool same = search == field.value.Trim() && categoryIndex == category.GetValueIdx() && onlyConfigured == configured.value;
                if (!same) Filter();
                foreach (var item in matches)
                {
                    if (quantity.HasValue)
                    {
                        equipment.Items[item.Id] = quantity.Value;
                        equipment.AddItems.Remove(item.Id);
                    }
                    else if (exclude)
                        equipment.Excluded.Add(item.Id);
                    else
                        equipment.Excluded.Remove(item.Id);
                }
                Refresh();
            }
            var actions = Row(bulkBar);
            actions.Add(Button(T("전체 결과에 지정", "Set all matches"), () =>
            {
                if (string.IsNullOrWhiteSpace(bulk.value)) return;
                int n = Number(bulk.value, bulk.label);
                if (n < 0) throw new InvalidDataException(T("수량은 0 이상입니다.", "Enter a nonnegative quantity."));
                Bulk(n, false);
            }));
            actions.Add(Button(T("전체 결과 제외", "Exclude all matches"), () => Bulk(null, true)));
            actions.Add(Button(T("전체 결과 제외 해제", "Clear matching exclusions"), () => Bulk(null, false)));
            Filter(resetPage: false);
            Refresh(initialDraw: true);
        }
    }
}
