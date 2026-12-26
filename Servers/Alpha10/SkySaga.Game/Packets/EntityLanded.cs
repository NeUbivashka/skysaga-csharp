using System.Linq;
using SkySaga.Game.Database;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Packets;

public static class EntityLanded
{
    private const uint HeightMax = 0xEA0;
    private const float HeightScale = 1f / 16;
    private const float SafeFallHeight = 5f;
    private const float DamagePerVoxel = 66f;
    private const string NoFallDamagePerk = "Perk_Settler_NoFallDamage";

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(HeightMax, out var fallStart)) return false;
        if (!bitStream.ReadInt32(HeightMax, out var landing)) return false;

        var fallHeight = (fallStart - landing) * HeightScale;
        var damage = (int)((fallHeight - SafeFallHeight) * DamagePerVoxel);

        if (damage > 0 && FallsSafely(connection))
            damage = 0;

        if (damage > 0 && connection.PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var transform))
        {
            var position = new Vector3(transform.Position.X, landing * HeightScale, transform.Position.Z);

            damage = (int)(damage * connection.WorldManager.FallDamageScale(position));
        }

        connection.Ai.Hear(connection.PlayerEntity, "Land");

        Console.WriteLine($"[EntityLanded] fell {fallHeight:0.##} voxels, damage {Math.Max(damage, 0)}");

        if (damage > 0)
            connection.FallDamage(damage);

        return true;
    }

    private static bool FallsSafely(PlayerConnection connection)
        => connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped)
            && equipped.EquippedItems.Any(item => PerkTable.ItemHas(item, NoFallDamagePerk))
            && InSettlerMode(connection);

    private static bool InSettlerMode(PlayerConnection connection) => connection.WorldManager.Info.Kind switch
    {
        WorldKind.Hub or WorldKind.BlueprintStudio or WorldKind.BuildOff => true,
        WorldKind.Island or WorldKind.GuildIsland => connection.CharacterId is { } character && WorldStore.CanBuild(connection.WorldManager.Info, character),
        _ => false
    };
}
