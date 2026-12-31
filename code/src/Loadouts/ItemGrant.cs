using Il2CppMenace.States;
using Jiangyu.Sdk;

namespace CampaignCustomization.Loadouts;

/// <summary>
/// Tops up starting stock or adds copies without removing inventory granted by the game.
/// 게임이 지급한 물품을 그대로 두고 목표 수량의 부족분을 채우거나 지정한 수량을 추가합니다.
/// </summary>
internal static class ItemGrant
{
    internal static Func<string> Plan(StrategyState state, StartConfig config)
    {
        // Materialize every target before granting anything. A failure after AddItem cannot safely be retried.
        // 지급 전에 모든 목표 수량을 확정합니다. AddItem 호출 뒤의 실패는 안전하게 재시도할 수 없습니다.
        var equipment = config.Equipment;
        var owned = state.OwnedItems;
        var plan = Catalog.GrantTargets(equipment).Select(target =>
        {
            var row = target.Item;
            var template = GameCatalog.ValidateItem(row);
            int before = owned.GetInstanceCount(template);
            if (before < 0) throw new InvalidDataException("Negative inventory count: " + row.Id);
            int quantity = Catalog.Adds(equipment, row) ? checked(before + target.Quantity) : target.Quantity;
            return (Row: row, Target: quantity, Template: template, Before: before);
        }).ToArray();
        long items = 0, vehicles = 0;
        foreach (var entry in plan)
        {
            long extra = Math.Max(0L, (long)entry.Target - entry.Before);
            items = checked(items + extra);
            if (entry.Row.Category == "vehicle") vehicles = checked(vehicles + extra);
        }
        StartLimits.CheckInventory(items, vehicles);
        return Apply;

        string Apply()
        {
            int confirmed = 0;
            for (int index = 0; index < plan.Length; index++)
            {
                var (row, target, template, before) = plan[index];
                int additions = 0;
                try
                {
                    if (owned.GetInstanceCount(template) != before)
                        throw new InvalidOperationException("Stock changed after planning");
                    for (int i = before; i < target; i++)
                    {
                        var item = owned.AddItem(template, false, false);
                        if (item == null) throw new InvalidOperationException("Item not stored");
                        if (row.Category == "vehicle" && owned.GetVehicleByItemGuid(item.GetGuid()) == null)
                            throw new InvalidOperationException("Vehicle registration unconfirmed");
                        additions++;
                    }
                    int observed = owned.GetInstanceCount(template);
                    if (observed != Math.Max(before, target))
                        throw new InvalidOperationException($"Expected {Math.Max(before, target)}, observed {observed}");
                    confirmed += additions;
                }
                catch (Exception error)
                {
                    string observed = "?";
                    try { observed = owned.GetInstanceCount(template).ToString(); }
                    catch (Exception readError) { Log.Error("Stock read: " + readError); }
                    throw new InvalidOperationException($"Inventory row {index + 1}/{plan.Length} ({row.Id}), " +
                        $"before={before}, target={target}, observed={observed}, " +
                        $"confirmed additions={confirmed + additions}, later rows not run={plan.Length - index - 1}: {error.Message}",
                        error);
                }
            }
            Log.Info($"Starting inventory: {confirmed} additions across {plan.Length} requested types.");
            return $"{GameTerms.Equipment} +{confirmed}, {GameTerms.Vehicle} +{vehicles}";
        }
    }
}
