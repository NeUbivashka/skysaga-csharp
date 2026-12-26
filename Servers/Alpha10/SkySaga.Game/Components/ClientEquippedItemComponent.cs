namespace SkySaga.Game.Components;

public class ClientEquippedItemComponent : Component
{
    public enum Slot
    {
        LeftHand,
        RightHand,
        Head,
        Torso,
        Legs,
        Arms,
        Device,
        Backpack,
        AdditionalHeadFeature,
    }

    public const uint SlotCount = 9;

    public ushort[] EquippedItems { get; set => SetIfChanged(ref field, value, "EquippedItemSpecs"); } = new ushort[SlotCount];

    public Guid?[] EquippedItemUuids { get; set => SetIfChanged(ref field, value, "EquippedItemSpecs"); } = new Guid?[SlotCount];

    public uint?[][] EquippedItemMaterials { get; set => SetIfChanged(ref field, value, "EquippedItemSpecs"); } = new uint?[SlotCount][];

    public uint?[] EquippedItemTeachItems { get; set => SetIfChanged(ref field, value, "EquippedItemSpecs"); } = new uint?[SlotCount];

    public Guid?[] EquippedItemDetails { get; set => SetIfChanged(ref field, value, "EquippedItemSpecs"); } = new Guid?[SlotCount];

    public bool AutoEquip { get; set => SetIfChanged(ref field, value); } = true;

    public string? LegActions { get; set => SetIfChanged(ref field, value); } = "Kick";

    public void SetSlot(uint slot, ushort itemIndex, Guid? itemUuid, uint?[]? materials = null, uint? teachItem = null, Guid? detail = null)
    {
        if (slot >= SlotCount)
            return;

        var items = (ushort[])EquippedItems.Clone();
        var uuids = (Guid?[])EquippedItemUuids.Clone();
        var materialLists = (uint?[][])EquippedItemMaterials.Clone();

        var teachItems = (uint?[])EquippedItemTeachItems.Clone();

        var details = (Guid?[])EquippedItemDetails.Clone();

        items[slot] = itemIndex;
        uuids[slot] = itemIndex != 0 ? itemUuid : null;
        materialLists[slot] = itemIndex != 0 ? materials ?? [] : [];
        teachItems[slot] = itemIndex != 0 ? teachItem : null;
        details[slot] = itemIndex != 0 ? detail : null;

        EquippedItemDetails = details;
        EquippedItemTeachItems = teachItems;
        EquippedItemMaterials = materialLists;
        EquippedItemUuids = uuids;
        EquippedItems = items;
    }

    public InventoryItemRef RefOf(int slot) => EquippedItems[slot] == 0 ? new InventoryItemRef() : new InventoryItemRef
    {
        Kind = EquippedItems[slot],
        Amounts = EquippedItemMaterials[slot] is { } materials ? [.. materials] : [],
        TeachItemCrc = EquippedItemTeachItems[slot],
        ItemUuid = EquippedItemUuids[slot],
        DetailUuid = EquippedItemDetails[slot],
    };

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals("EquippedItemSpecs", StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount(SlotCount, SlotCount);

            for (var i = 0; i < SlotCount; i++)
            {
                RefOf(i).Encode(bitStream);
            }

            return true;
        }

        if (parameterName.Equals(nameof(AutoEquip), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(AutoEquip);

            return true;
        }

        if (parameterName.Equals(nameof(LegActions), StringComparison.OrdinalIgnoreCase))
        {
            if (LegActions is null)
            {
                bitStream.Write0();
                return true;
            }

            bitStream.Write1();
            bitStream.WriteFullWidthUInt32(Util.ComputeCrc32(LegActions));

            return true;
        }

        return false;
    }
}
