using System.Linq;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public sealed class IslandPvP(IWorldManager world)
{
    private static readonly TimeSpan AssistWindow = TimeSpan.FromSeconds(20);

    private readonly Dictionary<Guid, Dictionary<Guid, DateTime>> _hits = [];

    public bool IsActive { get; } = world.Info.IsCopy && PublishStore.Load(world.Info.PublicId)?.Settings.Activity == (int)IslandActivity.PVP;

    public Guid Board => LeaderboardStore.Board(world.Info.PublicId, LeaderboardKind.PvP, published: true);

    public void Struck(PlayerConnection attacker, Entity target, uint? weaponCrc)
    {
        if (!IsActive || attacker.CharacterId is not { } character
            || attacker.PlayerConnectionManager.GetAllConnections().FirstOrDefault(connection => connection.PlayerEntity.Id == target.Id) is not { CharacterId: { } victimId } victim)
            return;

        var now = DateTime.UtcNow;

        if (!_hits.TryGetValue(victimId, out var hits))
            _hits[victimId] = hits = [];

        hits[character] = now;

        if (!victim.IsDown)
            return;

        _hits.Remove(victimId);
        LeaderboardStore.AddScore(Board, character, 1);
        Console.WriteLine($"[IslandPvP] {attacker.CharacterName} kills {victim.CharacterName} on {world.Info.PublicId}.");

        foreach (var connection in attacker.PlayerConnectionManager.GetAllConnections()
            .Where(connection => connection.CharacterId is { } other && hits.TryGetValue(other, out var at) && now - at <= AssistWindow).ToList())
            JobChallengeProgress.Killed(connection, target, connection == attacker ? weaponCrc : null, false);
    }
}
