namespace SkySaga.Game.Components;

public class ClientDoorComponent : Component
{
    public bool DoorOpen { get; set => SetIfChanged(ref field, value); }

    public int DoorType { get; set; }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(DoorOpen), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.Write(DoorOpen);
        return true;
    }
}
