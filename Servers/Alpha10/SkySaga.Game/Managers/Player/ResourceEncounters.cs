using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class ResourceEncounters
{
    public static void InventoryChanged(PlayerConnection connection)
    {
        if (!connection.HasEnteredGameplay
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || ReferenceEquals(inventory.InventoryEntityList, connection.InventoryCheckedForResources))
            return;

        connection.InventoryCheckedForResources = inventory.InventoryEntityList;

        foreach (var item in Learn(connection.WorldManager.EntityManager, connection.PlayerEntity))
        {
            connection.Send(new NewResourceEncountered { Item = item });
            Console.WriteLine($"[ResourceEncounters] {ItemTable.NameOf(item.Kind)} is new to the player.");

            if (AutoEquipTable.OnFirstCollect((ushort)item.Kind))
                Packets.RequestEquipInventoryItem.EquipInFreeHand(connection, (ushort)item.Kind);
        }
    }

    public static List<InventoryItemRef> Learn(IMapEntityManager entityManager, Entity player)
    {
        List<InventoryItemRef> encountered = [];

        if (!player.TryGetComponent<ClientKnowledgeComponent>(out var knowledge)
            || !player.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return encountered;

        var known = knowledge.ResourceKnowledgeList.ToDictionary(entry => entry.Resource);
        var changed = false;

        foreach (var id in inventory.InventoryEntityList)
        {
            if (id == 0
                || !entityManager.TryGetEntity(id, out var item)
                || !item.TryGetComponent<InventoryItemComponent>(out var component)
                || component.InventorySlotData.Name is not uint resource)
                continue;

            var materials = ResourcePickups.MaterialsOf(item);
            var isKnown = known.TryGetValue(resource, out var entry);
            List<uint> added = [.. materials.OfType<uint>().Distinct().Where(material => entry?.Materials.Contains(material) != true)];

            if (isKnown && added.Count == 0)
                continue;

            known[resource] = new ResourceKnowledge(resource, [.. entry?.Materials ?? [], .. added]);
            changed = true;

            if (!isKnown)
                encountered.Add(new InventoryItemRef { Kind = ItemTable.IndexOf(resource), Amounts = [.. materials] });
        }

        if (changed)
            knowledge.ResourceKnowledgeList = [.. known.Values];

        return encountered;
    }
}
