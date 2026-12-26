namespace SkySaga.Game.Components;

public class ClientPerUserInventoryStoreComponent : Component
{
    private const uint StateListEscape = 0x20;

    private readonly Dictionary<Guid, bool> _emptyFor = [];

    public bool IsLootFountain { get; set => SetIfChanged(ref field, value); }

    public bool IsEmptyFor(Guid character) => _emptyFor.GetValueOrDefault(character);

    public void SetEmptyFor(Guid character)
    {
        _emptyFor[character] = true;
        Resend("UserInventoryStateList");
    }

    public bool IsKnownTo(Guid character) => _emptyFor.ContainsKey(character);

    public void SetFullFor(Guid character)
    {
        if (!IsEmptyFor(character))
            return;

        _emptyFor[character] = false;
        Resend("UserInventoryStateList");
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(IsLootFountain), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(IsLootFountain);

            return true;
        }

        if (parameterName.Equals("UserInventoryStateList", StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)_emptyFor.Count, StateListEscape);

            foreach (var (character, empty) in _emptyFor)
            {
                bitStream.WriteClientUuid(character);
                bitStream.Write(empty);
            }

            return true;
        }

        return false;
    }
}
