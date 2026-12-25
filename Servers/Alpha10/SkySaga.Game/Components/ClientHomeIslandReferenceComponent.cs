namespace SkySaga.Game.Components;

public class ClientHomeIslandReferenceComponent : Component
{
    public Guid? IslandUuid { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(IslandUuid), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteClientUuid(IslandUuid);
        return true;
    }
}