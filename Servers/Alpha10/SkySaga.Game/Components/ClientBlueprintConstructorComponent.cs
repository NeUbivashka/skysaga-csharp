namespace SkySaga.Game.Components;

public class ClientBlueprintConstructorComponent : Component
{
    public int BlueprintAreaEntity { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(BlueprintAreaEntity), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteFullWidthUInt32((uint)BlueprintAreaEntity);
        return true;
    }
}
