namespace SkySaga.Game.Components;

public class ClientLogicNodeDelayComponent : Component
{
    public float CountdownTime { get; set; }

    public override bool TrySync(string parameterName, BitStream bitStream) => false;
}
