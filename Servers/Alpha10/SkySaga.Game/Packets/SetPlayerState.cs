namespace SkySaga.Game.Packets;

public static class SetPlayerState
{
    private static readonly string[] Movements = ["Idle", "TurnLeft", "TurnRight", "Walk", "Run", "Sprint", "Swim", "Dodge", "Climb", "FreeFly"];

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(CharacterStateComponent.CharacterStateMax, out var state)) return false;

        if (connection.PlayerEntity.TryGetComponent<ClientCharacterStateComponent>(out var characterState))
        {
            if (characterState.CharacterStateId != state && state < Movements.Length)
                JobChallengeProgress.Moved(connection, Movements[state]);

            characterState.CharacterStateId = (byte)state;
        }

        return true;
    }
}
