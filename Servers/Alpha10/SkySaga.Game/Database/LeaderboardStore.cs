using Microsoft.EntityFrameworkCore;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Database;

public static class LeaderboardStore
{
    public static Guid Board(Guid worldId, LeaderboardKind kind, bool published)
        => GameDatabase.Run(async context =>
        {
            if (await context.Leaderboards.AsNoTracking().SingleOrDefaultAsync(b => b.WorldId == worldId && b.Kind == kind && b.Published == published) is { } known)
                return known.Id;

            var board = new Leaderboard { Id = Guid.NewGuid(), WorldId = worldId, Kind = kind, Published = published, CreatedAt = DateTimeOffset.UtcNow };
            context.Leaderboards.Add(board);
            await context.SaveChangesAsync();
            return board.Id;
        });

    public static Guid DungeonBoard(DungeonInfo dungeon)
    {
        GameDatabase.Run(async context =>
        {
            if (await context.Worlds.AnyAsync(w => w.Id == dungeon.Board))
                return false;

            context.Worlds.Add(new World
            {
                Id = dungeon.Board,
                Kind = WorldKind.EndGame,
                Template = dungeon.Template,
                MapSpec = dungeon.MapSpec,
                Name = dungeon.Template,
                VisitAccess = WorldAccess.Owner,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await context.SaveChangesAsync();
            return true;
        });

        return Board(dungeon.Board, LeaderboardKind.EndGame, published: false);
    }

    public static void AddScore(Guid board, Guid characterId, int points)
        => GameDatabase.Enqueue(async context =>
        {
            var entry = await context.LeaderboardEntries.SingleOrDefaultAsync(e => e.LeaderboardId == board && e.CharacterId == characterId);

            if (entry is null)
                context.LeaderboardEntries.Add(entry = new LeaderboardEntry { LeaderboardId = board, CharacterId = characterId });

            entry.Score += points;
            entry.ScoredAt = DateTimeOffset.UtcNow;
            await context.SaveChangesAsync();
        });

    public static (bool First, bool Improved) SubmitTime(Guid board, Guid characterId, int milliseconds)
        => GameDatabase.Run(async context =>
        {
            var entry = await context.LeaderboardEntries.SingleOrDefaultAsync(e => e.LeaderboardId == board && e.CharacterId == characterId);
            var first = entry is null;

            if (entry is not null && entry.Score <= milliseconds)
                return (false, false);

            if (entry is null)
                context.LeaderboardEntries.Add(entry = new LeaderboardEntry { LeaderboardId = board, CharacterId = characterId });

            (entry.Score, entry.ScoredAt) = (milliseconds, DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
            return (first, true);
        });
}
