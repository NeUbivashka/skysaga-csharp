namespace SkySaga.Game.Components;

public class ClientInteractionComponent : Component
{
    private const uint QuestKeyRequirementListEscape = 0x20;
    private const uint QuestKeyCount = 1;
    private const uint KeyRequirementsPaidByEscape = 0x400;

    private readonly HashSet<Guid> _paidBy = [];

    private readonly Dictionary<Guid, (InventoryItemRef Item, bool IsConsumed)> _questKeys = [];

    private bool? _enabled;

    private bool? _sealed;

    public bool Enabled { get => _enabled ?? true; set => SetIfChanged(ref _enabled, value); }

    public bool OwnerOnly { get; set => SetIfChanged(ref field, value); }

    public bool IsLootChest { get; set => SetIfChanged(ref field, value); }

    public bool HasBeenOpened { get; set => SetIfChanged(ref field, value); }

    public bool Sealed { get => _sealed ?? false; set => SetIfChanged(ref _sealed, value); }

    public bool ArbitrarilySealed { get; set => SetIfChanged(ref field, value); }

    public bool LogicConnectionPreventsManualInteraction { get; set; }

    public uint? KeyRequirementCrc { get; set => SetIfChanged(ref field, value, "keyrequirementcrc"); }

    public bool IsPaidBy(Guid character) => _paidBy.Contains(character);

    public void PaidBy(Guid character)
    {
        if (_paidBy.Add(character))
            Resend("keyrequirementspaidby");
    }

    public void RequireKey(Guid character, InventoryItemRef item, bool isConsumed)
    {
        _questKeys[character] = (item, isConsumed);
        Resend("questkeyrequirementlist");
    }

    public void ReleaseKey(Guid character)
    {
        if (_questKeys.Remove(character))
            Resend("questkeyrequirementlist");
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(OwnerOnly), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(OwnerOnly);
            return true;
        }

        if (_enabled is { } enabled && parameterName.Equals(nameof(Enabled), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(enabled);
            return true;
        }

        if (_sealed is { } isSealed && parameterName.Equals(nameof(Sealed), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(isSealed);
            return true;
        }

        if (parameterName.Equals(nameof(ArbitrarilySealed), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(ArbitrarilySealed);
            return true;
        }

        if (parameterName.Equals(nameof(IsLootChest), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(IsLootChest);
            return true;
        }

        if (parameterName.Equals(nameof(HasBeenOpened), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(HasBeenOpened);
            return true;
        }

        if (parameterName.Equals("keyrequirementcrc", StringComparison.OrdinalIgnoreCase))
        {
            if (KeyRequirementCrc is uint crc)
            {
                bitStream.Write1();
                bitStream.WriteFullWidthUInt32(crc);
            }
            else
                bitStream.Write0();

            return true;
        }

        if (parameterName.Equals("questkeyrequirementlist", StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)_questKeys.Count, QuestKeyRequirementListEscape);

            foreach (var (character, key) in _questKeys)
            {
                bitStream.WriteClientUuid(character);
                key.Item.Encode(bitStream);
                InventoryItemRef.WriteUInt32(bitStream, QuestKeyCount);
                bitStream.Write(key.IsConsumed);
            }

            return true;
        }

        if (parameterName.Equals("keyrequirementspaidby", StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)_paidBy.Count, KeyRequirementsPaidByEscape);

            foreach (var character in _paidBy)
                bitStream.WriteClientUuid(character);

            return true;
        }

        return false;
    }
}
