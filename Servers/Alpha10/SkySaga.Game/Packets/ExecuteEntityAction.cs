namespace SkySaga.Game.Packets;

public static class ExecuteEntityAction
{
    public static bool CanPickUp(PlayerConnection connection, Entity device)
    {
        var kind = connection.WorldManager.Info.Kind;

        if (kind == SkySaga.Data.Entities.WorldKind.Adventure || connection.WorldManager.Info.IsCopy || connection.WorldManager.Match is { IsBuilding: false })
            return false;

        if (device.TryGetComponent<ClientOwnerComponent>(out var owner) && owner.Owner is not null && owner.Owner == connection.CharacterId)
            return true;

        return kind is SkySaga.Data.Entities.WorldKind.Island or SkySaga.Data.Entities.WorldKind.GuildIsland
            && connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects)
            && aspects.CanEditMap;
    }

    private static Dictionary<uint, string> _actions = new()
    {
        { Util.ComputeCrc32("PlaceVoxelAction"), "PlaceVoxelAction" },
        { Util.ComputeCrc32("DigAction"), "DigAction" },
        { Util.ComputeCrc32("ActivatePortalAction"), "ActivatePortalAction" },
        { Util.ComputeCrc32("ThrowPickupAction"), "ThrowPickupAction" },
        { Util.ComputeCrc32("AttackAction"), "AttackAction" },
        { Util.ComputeCrc32("CreateDeviceAction"), "CreateDeviceAction" },
        { Util.ComputeCrc32("CreateEntityAction"), "CreateEntityAction" },
        { Util.ComputeCrc32("CreatePickupEntityAction"), "CreatePickupEntityAction" },
        { Util.ComputeCrc32("PickupAction"), "PickupAction" },
        { Util.ComputeCrc32("InteractAction"), "InteractAction" },
        { Util.ComputeCrc32("LaunchProjectileAction"), "LaunchProjectileAction" },
        { Util.ComputeCrc32("EatAction"), "EatAction" },
        { Util.ComputeCrc32("LearnEmoteAction"), "LearnEmoteAction" },
        { Util.ComputeCrc32("LearnRecipeAction"), "LearnRecipeAction" },
        { Util.ComputeCrc32("LearnPlayerSigilAction"), "LearnPlayerSigilAction" },
        { Util.ComputeCrc32("GainJobXPAction"), "GainJobXPAction" },
        { Util.ComputeCrc32("LearnHomeIslandTitleAction"), "LearnHomeIslandTitleAction" },
        { Util.ComputeCrc32("UnlockJobChallengeAction"), "UnlockJobChallengeAction" },
        { Util.ComputeCrc32("BlockAction"), "BlockAction" },
        { Util.ComputeCrc32("BlastRadiusAction"), "BlastRadiusAction" },
        { Util.ComputeCrc32("ResourcePickupAction"), "ResourcePickupAction" },
    };

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var srcEntityId))
            return false;

        if (!bitStream.ReadFullWidthUInt32(out var targetEntityId))
            return false;

        uint actionCrc = 0;

        if (bitStream.ReadBit() && !bitStream.ReadFullWidthUInt32(out actionCrc))
            return false;

        _actions.TryGetValue(actionCrc, out var actionName);

        Console.WriteLine($"[ExecuteEntityAction] entity {srcEntityId} target {targetEntityId} action {actionName ?? $"0x{actionCrc:X8}"}");

        if (actionName == "ResourcePickupAction" && srcEntityId == connection.PlayerEntity.Id)
            ResourcePickups.Assign(connection, (int)targetEntityId);

        if (actionName == "PickupAction"
            && srcEntityId == connection.PlayerEntity.Id
            && connection.WorldManager.EntityManager.TryGetEntity((int)targetEntityId, out var device)
            && CanPickUp(connection, device)
            && ResourcePickups.RemoveDevice(connection, device, placedOnly: true))
        {
            connection.SaveState();
            Console.WriteLine($"[Device] {device.Name}#{device.Id} picked up by player {srcEntityId}");
        }

        if (actionName == "InteractAction"
            && srcEntityId == connection.PlayerEntity.Id
            && connection.WorldManager.EntityManager.TryGetEntity((int)targetEntityId, out var target))
        {
            JobChallengeProgress.Interacted(connection, target.Name);

            if (target.TryGetComponent<ClientDoorComponent>(out var door))
            {
                if (connection.WorldManager.CanUseDoor(target, connection.CharacterId)
                    && connection.WorldManager.SetDoorOpen(target, !door.DoorOpen))
                {
                    Console.WriteLine($"[Door] {target.Name}#{target.Id} {(door.DoorOpen ? "opened" : "closed")} by player {srcEntityId}");
                }

                return true;
            }

            if (connection.WorldManager.Logic.IsSwitch(target))
            {
                if (connection.WorldManager.CanInteract(target, connection.CharacterId))
                    connection.WorldManager.Logic.Toggle(target);

                return true;
            }

            if (LootChests.IsLootChest(target))
            {
                LootChests.Open(connection, target);
                return true;
            }

            if (connection.PlayerEntity.TryGetComponent<ClientUseEntityComponent>(out var useEntity))
                useEntity.UsingEntityId = target.Id;

            if (connection.CharacterId is Guid character && target.TryGetComponent<ClientCampfireComponent>(out _))
                connection.WorldManager.SetCheckpoint(character, target);
        }

        return true;
    }
}