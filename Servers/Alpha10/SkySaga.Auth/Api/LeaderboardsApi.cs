using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Auth.Api;

public static class LeaderboardsApi
{
    private const string Route = "/api/leaderboards/boards";
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 100;

    private sealed record Row(Guid MemberUuid, string Name, int Score);

    public static void MapLeaderboardsApi(this WebApplication app)
    {
        app.MapPost($"{Route}/_get", BoardAsync);
        app.MapPost($"{Route}/members/_get", MemberAsync);
        app.MapPost($"{Route}/members/_query", QueryAsync);
    }

    private static async Task<IResult> BoardAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var id = SocialApi.Uuids(await SocialApi.BodyAsync(request), "boardUUID").FirstOrDefault();

        await using var db = await factory.CreateDbContextAsync();

        if (await db.Leaderboards.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id) is not { } board)
            return SocialApi.Refuse(StatusCodes.Status404NotFound, "No such leaderboard");

        return Results.Json(new
        {
            result = new { board = new { meta = new { createdInSeconds = board.CreatedAt.ToUnixTimeSeconds(), boardUUID = board.Id.ToString() } } }
        });
    }

    private static async Task<IResult> MemberAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await SocialApi.BodyAsync(request);
        var pageSize = PageSize(body);
        var member = SocialApi.Uuids(body, "memberUUID").FirstOrDefault();

        await using var db = await factory.CreateDbContextAsync();

        if (await RowsAsync(db, body) is not { } rows)
            return SocialApi.Refuse(StatusCodes.Status404NotFound, "No such leaderboard");

        var index = rows.FindIndex(row => row.MemberUuid == member);
        var first = Math.Max(0, Math.Min(index / pageSize * pageSize, rows.Count - pageSize));

        return Results.Json(new
        {
            result = new
            {
                details = new { found = index >= 0, scoreAndRank = index >= 0 ? Entry(rows, index) : null, total = Total(rows) },
                members = rows.Count,
                membersAboveMinimumThreshold = rows.Count,
                page = index >= 0 ? Page(rows, first, pageSize) : []
            }
        });
    }

    private static async Task<IResult> QueryAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await SocialApi.BodyAsync(request);
        var rank = Math.Max(1, SocialApi.Number(body, "rank") ?? 1);

        await using var db = await factory.CreateDbContextAsync();

        if (await RowsAsync(db, body) is not { } rows)
            return SocialApi.Refuse(StatusCodes.Status404NotFound, "No such leaderboard");

        return Results.Json(new
        {
            result = new
            {
                details = new { total = Total(rows) },
                members = rows.Count,
                membersAboveMinimumThreshold = rows.Count,
                page = Page(rows, rank - 1, PageSize(body))
            }
        });
    }

    private static int PageSize(JsonElement body) => Math.Clamp(SocialApi.Number(body, "pageSize") ?? DefaultPageSize, 1, MaxPageSize);

    private static int Total(List<Row> rows) => (int)Math.Min(rows.Sum(row => (long)row.Score), int.MaxValue);

    private static object[] Page(List<Row> rows, int first, int pageSize)
        => [.. Enumerable.Range(0, rows.Count).Skip(first).Take(pageSize).Select(index => Entry(rows, index))];

    private static object Entry(List<Row> rows, int index) => new
    {
        memberUUID = rows[index].MemberUuid.ToString(),
        name = rows[index].Name,
        score = rows[index].Score,
        rank = rows.FindIndex(row => row.Score == rows[index].Score) + 1,
        uniqueRank = index + 1
    };

    private static async Task<List<Row>?> RowsAsync(SkySagaDbContext db, JsonElement body)
    {
        var id = SocialApi.Uuids(body, "boardUUID").FirstOrDefault();

        if (await db.Leaderboards.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id) is not { } board)
            return null;

        var entries = db.LeaderboardEntries.AsNoTracking().Where(e => e.LeaderboardId == id);
        var ordered = board.Kind == LeaderboardKind.Race ? entries.OrderBy(e => e.Score) : entries.OrderByDescending(e => e.Score);

        return await ordered.ThenBy(e => e.ScoredAt).ThenBy(e => e.CharacterId)
            .Select(e => new Row(e.CharacterId, db.Characters.Where(c => c.Id == e.CharacterId).Select(c => c.Name).Single(), e.Score))
            .ToListAsync();
    }
}
