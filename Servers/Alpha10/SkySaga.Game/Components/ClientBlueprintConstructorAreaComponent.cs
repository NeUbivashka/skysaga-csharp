namespace SkySaga.Game.Components;

public class ClientBlueprintConstructorAreaComponent : Component
{
    public int ScannedRevision { get; set; } = -1;
    public bool WorldEmpty { get; set; }

    public bool AreaEmpty { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(AreaEmpty), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.Write(AreaEmpty);
        return true;
    }
}
