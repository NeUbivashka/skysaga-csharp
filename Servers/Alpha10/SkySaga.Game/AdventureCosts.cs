using System.Linq;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public static class AdventureCosts
{
    private sealed record CostItem(uint Item, int Quantity, uint?[] Materials);

    private static readonly Lazy<ILookup<uint, CostItem>> Costs = new(Load);

    private static ILookup<uint, CostItem> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "AdventureCosts.txt");

        if (!File.Exists(path))
            Console.WriteLine($"[AdventureCosts] {path} is missing, adventures are free.");

        return (File.Exists(path) ? File.ReadLines(path) : [])
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 7)
            .ToLookup(parts => uint.Parse(parts[0]), parts => new CostItem(Util.ComputeCrc32(parts[1]), int.Parse(parts[2]),
                [.. parts[3..].Select(name => name == "-" ? null : (uint?)Util.ComputeCrc32(name))]));
    }

    public static bool TryPay(PlayerConnection connection, uint cost)
    {
        if (!Costs.Value.Contains(cost))
            return true;

        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return false;

        var takes = new List<(int Slot, int Quantity)>();

        foreach (var item in Costs.Value[cost])
        {
            var left = item.Quantity;

            for (var slot = 0; slot < inventory.InventoryEntityList.Count && left > 0; slot++)
            {
                var available = Available(connection, inventory.InventoryEntityList[slot], item);

                if (available == 0)
                    continue;

                takes.Add((slot, Math.Min(left, available)));
                left -= Math.Min(left, available);
            }

            if (left > 0)
                return false;
        }

        foreach (var (slot, quantity) in takes)
            InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, quantity);

        return true;
    }

    private static int Available(PlayerConnection connection, int entityId, CostItem cost)
    {
        if (entityId == 0 || !connection.WorldManager.EntityManager.TryGetEntity(entityId, out var entity)
            || !entity.TryGetComponent<InventoryItemComponent>(out var item) || item.InventorySlotData.Name != cost.Item
            || !string.IsNullOrEmpty(item.InventorySlotData.ItemUUID))
            return 0;

        uint?[] materials = entity.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];

        return cost.Materials.Select((material, index) => material == materials.ElementAtOrDefault(index)).All(same => same) ? item.InventorySlotData.Count : 0;
    }
}
