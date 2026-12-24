namespace SkySaga.Game.Packets;

public static class SetFullBodyAnimationData
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(ClientFullBodyAnimationComponent.AnimationMax, out var animation)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var entityId)) return false;
        if (!bitStream.ReadInt32(ClientFullBodyAnimationComponent.ModeMax, out var mode)) return false;
        var flag = bitStream.ReadBit();

        if (animation <= ClientFullBodyAnimationComponent.AnimationMax && mode <= ClientFullBodyAnimationComponent.ModeMax
            && connection.PlayerEntity.TryGetComponent<ClientFullBodyAnimationComponent>(out var component))
            component.Play(new FullBodyAnimation((byte)animation, entityId, (byte)mode, flag));

        Console.WriteLine($"[FullBodyAnimation] {connection.CharacterName} animation {animation} entity {entityId} mode {mode} flag {flag}");
        return true;
    }
}
