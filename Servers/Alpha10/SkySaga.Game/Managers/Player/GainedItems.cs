using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class GainedItems
{
    public static Dictionary<uint, int> Count(PlayerConnection connection)
        => Items(connection).GroupBy(item => item.Crc).ToDictionary(group => group.Key, group => group.Sum(item => item.Count));

    private static List<(int Slot, uint Crc, int Count)> Items(PlayerConnection connection)
        => !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory) ? []
            : [.. inventory.InventoryEntityList.Select((id, slot) => connection.WorldManager.EntityManager.TryGetEntity(id, out var entity)
                    && entity.TryGetComponent<InventoryItemComponent>(out var item) && item.InventorySlotData.Name is { } crc ? (slot, crc, item.InventorySlotData.Count) : (slot, 0u, 0))
                .Where(item => item.Item3 > 0)];

    public static void Lose(PlayerConnection connection, Dictionary<uint, int> brought)
    {
        foreach (var kind in Items(connection).GroupBy(item => item.Crc))
        {
            var surplus = kind.Sum(item => item.Count) - brought.GetValueOrDefault(kind.Key);

            foreach (var (slot, _, count) in kind.Reverse().TakeWhile(_ => surplus > 0))
                if (InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, Math.Min(surplus, count)) is { } taken)
                    surplus -= taken.Count;
        }
    }
}
