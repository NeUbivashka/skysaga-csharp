namespace SkySaga.Game.Components;

public class ClientInteractionComponent : Component
{
    private const uint QuestKeyRequirementListEscape = 0x20;
    private const uint KeyRequirementsPaidByEscape = 0x400;

    public bool Enabled { get; set; } = true;

    public bool OwnerOnly { get; set => SetIfChanged(ref field, value); }

    public bool IsLootChest { get; set => SetIfChanged(ref field, value); }

    public bool HasBeenOpened { get; set => SetIfChanged(ref field, value); }

    public bool Sealed { get; set; }

    public bool ArbitrarilySealed { get; set; }

    public bool LogicConnectionPreventsManualInteraction { get; set; }

    public uint? KeyRequirementCrc { get; set => SetIfChanged(ref field, value, "keyrequirementcrc"); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(OwnerOnly), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(OwnerOnly);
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
            bitStream.WriteEscapedCount(0, QuestKeyRequirementListEscape);
            return true;
        }

        if (parameterName.Equals("keyrequirementspaidby", StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount(0, KeyRequirementsPaidByEscape);
            return true;
        }

        return false;
    }
}
