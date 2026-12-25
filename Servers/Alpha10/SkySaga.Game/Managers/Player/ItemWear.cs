using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class ItemWear
{
    private const float MaxWeaponDurabilityDamage = 20;

    private static readonly int[] ArmourSlots =
    [
        (int)ClientEquippedItemComponent.Slot.Head,
        (int)ClientEquippedItemComponent.Slot.Torso,
        (int)ClientEquippedItemComponent.Slot.Legs,
        (int)ClientEquippedItemComponent.Slot.Arms,
    ];

    public static bool IsBroken(Entity item)
        => item.TryGetComponent<ClientDurabilityComponent>(out var durability) && durability is { Indestructible: false, DurabilityMax: > 0, Durability: 0 };

    public static uint? DurabilityOf(Entity item)
        => item.TryGetComponent<ClientDurabilityComponent>(out var durability) && durability.Durability < durability.DurabilityMax ? durability.Durability : null;

    public static bool CanTake(Entity item, int amount)
        => !item.TryGetComponent<ClientDurabilityComponent>(out var durability) || durability.Indestructible || durability.Durability >= amount;

    public static void WeaponHit(Entity weapon, int damage)
        => Wear(weapon, Math.Min(damage, MaxWeaponDurabilityDamage));

    public static void ToolHit(Entity tool, float damage)
        => Wear(tool, damage);

    public static void ArmourHit(IMapEntityManager entityManager, Entity player, int damage)
    {
        if (!player.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        List<Entity> worn = [];

        foreach (var slot in ArmourSlots)
            if (slot < inventory.InventoryEntityList.Count
                && entityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
                && item.TryGetComponent<ClientDurabilityComponent>(out _)
                && !IsBroken(item))
                worn.Add(item);

        foreach (var item in worn)
            Wear(item, damage / (float)worn.Count);
    }

    private static void Wear(Entity item, float amount)
    {
        if (amount <= 0 || !item.TryGetComponent<ClientDurabilityComponent>(out var durability) || durability.Indestructible || durability.Durability == 0)
            return;

        var loss = (uint)MathF.Ceiling(amount);
        durability.Durability = durability.Durability > loss ? durability.Durability - loss : 0;

        if (durability.Durability == 0 && item.TryGetComponent<InventoryItemComponent>(out var component) && component.InventorySlotData.Name is uint crc)
            Console.WriteLine($"[Wear] {ItemTable.NameOf(ItemTable.IndexOf(crc))}#{item.Id} broke");
    }
}
