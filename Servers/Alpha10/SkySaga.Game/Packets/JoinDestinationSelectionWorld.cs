using SkySaga.Game.Database;

namespace SkySaga.Game.Packets;

public static class JoinDestinationSelectionWorld
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var triggeringEntityId)) return false;

        if (connection.CharacterId is { } characterId && connection.IsPlayerInitialized
            && connection.PlayerEntity.TryGetComponent<ClientCharacterCustomisationComponent>(out var look) && !look.IsCharacterCustomised)
        {
            WorldStore.CompleteFtue(characterId);
            return WorldTravel.Request(connection, triggeringEntityId, nameof(JoinDestinationSelectionWorld),
                owner => WorldStore.Instance(SkySaga.Data.Entities.WorldKind.CharacterCreation, owner));
        }

        return WorldTravel.Request(connection, triggeringEntityId, nameof(JoinDestinationSelectionWorld), _ => WorldStore.Hub());
    }
}
