namespace SkySaga.Game.Packets;

public static class EquipmentMaterialChanged
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32((int)ClientEquippedItemComponent.SlotCount - 1, out var slot)
            || !bitStream.ReadInt32(byte.MaxValue, out var index)
            || !InventoryItemRef.ReadOptionalUInt32(bitStream, out var material))
            return false;

        var player = connection.PlayerEntity;

        if (!player.TryGetComponent<ClientCharacterCustomisationComponent>(out var customisation) || customisation.IsCharacterCustomised
            || !player.TryGetComponent<ClientInventoryComponent>(out var inventory) || slot >= inventory.InventoryEntityList.Count
            || !connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
            || !item.TryGetComponent<MaterialCompositionComponent>(out var composition) || index >= composition.MaterialList.Length
            || !player.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
        {
            Console.WriteLine($"[CharacterCreation] Material {index} of {(ClientEquippedItemComponent.Slot)slot} rejected.");
            return true;
        }

        var materials = (uint?[])composition.MaterialList.Clone();
        materials[index] = material;

        composition.MaterialList = materials;
        equipped.SetSlot((uint)slot, equipped.EquippedItems[slot], equipped.EquippedItemUuids[slot], materials);

        Console.WriteLine($"[CharacterCreation] Material {index} of {(ClientEquippedItemComponent.Slot)slot} is now {material:x8}.");
        return true;
    }
}
