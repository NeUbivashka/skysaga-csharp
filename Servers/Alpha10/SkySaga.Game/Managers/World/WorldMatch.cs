using SkySaga.Data.Entities;

namespace SkySaga.Game.Managers.World;

public abstract class WorldMatch
{
    public abstract int EntityId { get; }

    public abstract int MinimumPlayers { get; }

    public virtual double? CraftingSeconds => null;

    public virtual bool IsBuilding => false;

    public virtual bool FallsAreDeadly => false;

    public static WorldMatch? Create(IWorldManager world) => world.Info.Kind switch
    {
        WorldKind.BuildOff => BuildOffMatch.Create(world),
        WorldKind.TeamDeathmatch or WorldKind.CaptureTheFlag => TeamMatch.Create(world),
        WorldKind.EndGame => EndGameMatch.Create(world),
        _ => null
    };

    public abstract (Vector3 Position, float YawDegrees)? PointFor(Guid? character);

    public abstract bool IsBuildable(Vector3Int voxel);

    public abstract bool MayEdit(int entityId, Vector3Int voxel);

    public virtual bool MayDestroy(Entity device) => false;

    public abstract int ItemLimit(uint itemCrc);

    public abstract void Entered(PlayerConnection connection);

    public abstract void Tick(IEnumerable<PlayerConnection> connections);

    public virtual bool MayFight(int attackerId, int victimId) => false;

    public virtual bool MayRespawn => true;

    public virtual void Hurt(int attackerId, int victimId, uint? weaponCrc)
    {
    }

    public virtual bool PickupAssigned(PlayerConnection connection, Entity pickup) => false;

    public virtual bool PickupCollected(PlayerConnection connection, Entity pickup) => false;

    public virtual bool ItemThrown(PlayerConnection connection, uint actionListId, int itemId, Vector3 aim) => false;

    public virtual bool HandsAreBusy(PlayerConnection connection) => false;

    public virtual bool ItemDropped(PlayerConnection connection, int slot) => false;
}
