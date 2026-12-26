using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkySaga.Auth.Services;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Auth.Api;

public static class PhotosApi
{
    private const string Route = "/api/binary-storage/photos";
    private const string SessionHeader = "X-RWPVT";
    private const string UploadTokenHeader = "X-RWPVTP";
    private const string UploadField = "photo";
    private const int MaxImageBytes = 8 * 1024 * 1024;
    private const int DefaultPageSize = 24;

    public static void MapPhotosApi(this WebApplication app)
    {
        app.MapPost(Route + "/{id:guid}/_upload", UploadAsync);
        app.MapGet(Route + "/{id:guid}", GetMetadataAsync);
        app.MapGet(Route + "/{id:guid}/file", GetFileAsync);
        app.MapPost(Route + "/{id:guid}/access", SetAccessAsync);
        app.MapPost(Route + "/_searchByCharacterAndWorldId", SearchByCharacterAndWorldAsync);
        app.MapPost(Route + "/_searchAvatarByCharacterId", SearchAvatarAsync);
        app.MapPost(Route + "/_searchByName", EmptySearch);
        app.MapPost(Route + "/_searchRandomByWorldId", SearchRandomByWorldAsync);
        app.MapPost(Route + "/_searchByMapSpec", EmptySearch);
        app.MapPost(Route + "/_multiLikeGet", LikeCountsAsync);
        app.MapPost(Route + "/_like", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => LikeAsync(request, accounts, factory, true));
        app.MapPost(Route + "/_unlike", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => LikeAsync(request, accounts, factory, false));
        app.MapPost(Route + "/_report", ReportAsync);
        app.MapPost("/api/persistent-record/likes/_multiIsLiked", LikedByCharacterAsync);
        app.MapPost("/api/persistent-record/curatedcontent/ugcbrowserphotocontent/_search", BrowseAsync);
        app.MapPost(Route + "/_whichIsCooler", () => Results.Text(""));
    }

    private static async Task<IResult> UploadAsync(Guid id, HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.Photos.SingleOrDefaultAsync(p => p.Id == id) is not { } photo)
            return NotFound();

        if (!Guid.TryParse(request.Headers[UploadTokenHeader].ToString(), out var token) || token != photo.UploadToken)
        {
            Console.WriteLine($"[Photo] upload of {id} refused: the {UploadTokenHeader} header does not carry its upload token");
            return Results.Json(new { errorCode = 10005 }, statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!request.HasFormContentType)
            return Results.BadRequest();

        var form = await request.ReadFormAsync();
        var file = form.Files.GetFile(UploadField) ?? form.Files.FirstOrDefault();

        if (file is null || file.Length == 0 || file.Length > MaxImageBytes)
            return Results.BadRequest();

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);

        photo.Image = buffer.ToArray();
        photo.Md5 = Convert.ToHexStringLower(MD5.HashData(photo.Image));
        photo.UploadedAt = DateTimeOffset.UtcNow;

        if (photo.IsAvatar)
            await db.Photos.Where(p => p.OwnerCharacterId == photo.OwnerCharacterId && p.IsAvatar && p.Id != photo.Id).ExecuteDeleteAsync();

        await db.SaveChangesAsync();

        Console.WriteLine($"[Photo] {(photo.IsAvatar ? "avatar " : "")}photo {id} uploaded, {photo.Image.Length} bytes");

        return Results.Json(new { result = await RecordAsync(db, photo, request) });
    }

    private static async Task<IResult> GetMetadataAsync(Guid id, HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.Photos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.UploadedAt != null) is not { } photo)
            return NotFound();

        return Results.Json(new { result = await RecordAsync(db, photo, request) });
    }

    private static async Task<IResult> GetFileAsync(Guid id, IDbContextFactory<SkySagaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var image = await db.Photos.Where(p => p.Id == id).Select(p => p.Image).SingleOrDefaultAsync();

        return image is null ? Results.NotFound() : Results.File(image, "image/jpeg");
    }

    private static async Task<IResult> SetAccessAsync(Guid id, HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var requester = await RequesterAsync(request, accounts);
        var parameters = await ParametersAsync(request);

        await using var db = await factory.CreateDbContextAsync();

        if (await db.Photos.SingleOrDefaultAsync(p => p.Id == id) is not { } photo)
            return NotFound();

        if (requester != photo.OwnerCharacterId)
            return Results.Json(new { errorCode = 10005 }, statusCode: StatusCodes.Status403Forbidden);

        photo.VisiblePublic = Flag(parameters, "visiblePublic") ?? photo.VisiblePublic;
        photo.VisibleFriends = Flag(parameters, "visibleFriends") ?? photo.VisibleFriends;
        await db.SaveChangesAsync();

        Console.WriteLine($"[Photo] access of {id}: public {photo.VisiblePublic}, friends {photo.VisibleFriends}");

        return Results.Json(new { result = await RecordAsync(db, photo, request) });
    }

    private static async Task<IResult> SearchByCharacterAndWorldAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var requester = await RequesterAsync(request, accounts);
        var parameters = await ParametersAsync(request);
        var characterId = Uuid(parameters, "characterId");
        var worldId = Uuid(parameters, "worldId");
        var pageStart = Math.Max(0, Number(parameters, "pageStart") ?? 0);
        var pageSize = Math.Clamp(Number(parameters, "pageSize") ?? DefaultPageSize, 1, 100);

        await using var db = await factory.CreateDbContextAsync();

        var query = db.Photos.AsNoTracking()
            .Where(p => p.UploadedAt != null && !p.IsAvatar && p.OwnerCharacterId == characterId)
            .Where(p => worldId == null || p.WorldId == worldId)
            .Where(p => p.OwnerCharacterId == requester || p.VisiblePublic);

        var totalHits = await query.CountAsync();
        Console.WriteLine($"[Photo] search by {requester}: character {characterId}, world {worldId} -> {totalHits}");
        var page = await query.OrderByDescending(p => p.CreatedAt).Skip(pageStart).Take(pageSize).ToListAsync();
        var results = new List<object>();

        foreach (var photo in page)
            results.Add(await RecordAsync(db, photo, request));

        return Results.Json(new { result = new { totalHits, results } });
    }

    private static IQueryable<Photo> Visible(SkySagaDbContext db) => db.Photos.Where(p => p.UploadedAt != null && !p.IsAvatar && p.VisiblePublic);

    private static async Task<IResult> BrowseAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var parameters = await ParametersAsync(request);
        var first = Math.Max(0, Number(parameters, "first") ?? 0);
        var pageSize = Math.Clamp(Number(parameters, "pageSize") ?? DefaultPageSize, 0, 100);
        var sort = SocialApi.Text(parameters, "sort") ?? "hotness";
        var now = DateTimeOffset.UtcNow;
        var since = sort.StartsWith("oneDay", StringComparison.OrdinalIgnoreCase) ? now.AddDays(-1)
            : sort.StartsWith("sevenDay", StringComparison.OrdinalIgnoreCase) || sort.Equals("hotness", StringComparison.OrdinalIgnoreCase) ? now.AddDays(-7)
            : DateTimeOffset.MinValue;

        await using var db = await factory.CreateDbContextAsync();
        var photos = Visible(db).AsNoTracking();
        var total = await photos.CountAsync();
        var page = await photos.OrderByDescending(p => db.PhotoLikes.Count(l => l.PhotoId == p.Id && l.LikedAt >= since))
            .ThenByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Skip(first).Take(pageSize).ToListAsync();
        var results = new List<object>();

        foreach (var photo in page)
            results.Add(await RecordAsync(db, photo, request));

        Console.WriteLine($"[Photo] browser sort {sort}, from {first}: {results.Count} of {total}");
        return Results.Json(new { result = new { totalHotPhotoCount = total, hotUgcPhotos = results, promotedUgcPhotos = Array.Empty<object>() } });
    }

    private static async Task<IResult> LikeAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, bool liked)
    {
        var id = Uuid(await ParametersAsync(request), "id");

        if (await RequesterAsync(request, accounts) is not { } me)
            return SocialApi.Refuse(StatusCodes.Status401Unauthorized, "No game session");

        await using var db = await factory.CreateDbContextAsync();

        if (await Visible(db).AsNoTracking().Where(p => p.Id == id).Select(p => new { p.Id, p.OwnerCharacterId }).SingleOrDefaultAsync() is not { } photo)
            return NotFound();

        await using var transaction = await db.Database.BeginTransactionAsync();
        var now = DateTimeOffset.UtcNow;
        var changed = liked
            ? await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO photo_likes (photo_id, character_id, liked_at) VALUES ({photo.Id}, {me}, {now}) ON CONFLICT DO NOTHING")
            : -await db.PhotoLikes.Where(l => l.PhotoId == photo.Id && l.CharacterId == me).ExecuteDeleteAsync();
        var unseen = photo.OwnerCharacterId == me ? 0 : changed;

        await db.Photos.Where(p => p.Id == photo.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(p => p.Likes, p => p.Likes + changed).SetProperty(p => p.UnseenLikes, p => p.UnseenLikes + unseen));
        await transaction.CommitAsync();

        var total = await db.Photos.Where(p => p.Id == photo.Id).Select(p => p.Likes).SingleAsync();
        Console.WriteLine($"[Photo] {me} {(liked ? "likes" : "unlikes")} {photo.Id}, {total} in total");

        return Results.Json(new { result = new { id = photo.Id.ToString(), total } });
    }

    private static async Task<IResult> LikeCountsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = SocialApi.Uuids(await ParametersAsync(request), "ids");

        await using var db = await factory.CreateDbContextAsync();
        var likes = await db.Photos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id.ToString(), p => p.Likes);

        return Results.Json(new { result = new { likes } });
    }

    private static async Task<IResult> LikedByCharacterAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = SocialApi.Uuids(await ParametersAsync(request), "ids");
        var me = await RequesterAsync(request, accounts);

        await using var db = await factory.CreateDbContextAsync();
        var liked = await db.PhotoLikes.Where(l => l.CharacterId == me && ids.Contains(l.PhotoId)).Select(l => l.PhotoId).ToHashSetAsync();

        return Results.Json(new { result = new { likes = ids.Distinct().ToDictionary(id => id.ToString(), liked.Contains) } });
    }

    private static async Task<IResult> ReportAsync(HttpRequest request, AccountService accounts)
    {
        var parameters = await ParametersAsync(request);
        Console.WriteLine($"[Photo] {await RequesterAsync(request, accounts)} reports {Uuid(parameters, "photoUUID")}: {Flag(parameters, "report") ?? true}");
        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> SearchRandomByWorldAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var worldId = Uuid(await ParametersAsync(request), "id");

        await using var db = await factory.CreateDbContextAsync();

        var photo = await db.Photos.AsNoTracking()
            .Where(p => p.WorldId == worldId && worldId != null && p.UploadedAt != null && !p.IsAvatar && p.VisiblePublic)
            .OrderBy(_ => EF.Functions.Random())
            .FirstOrDefaultAsync();

        var results = photo is null ? [] : new[] { await RecordAsync(db, photo, request) };

        return Results.Json(new { result = new { totalHits = results.Length, results } });
    }

    private static async Task<IResult> SearchAvatarAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var parameters = await ParametersAsync(request);
        var characterId = Uuid(parameters, "id");

        await using var db = await factory.CreateDbContextAsync();

        var avatar = await db.Photos.AsNoTracking()
            .Where(p => p.OwnerCharacterId == characterId && p.IsAvatar && p.UploadedAt != null)
            .OrderByDescending(p => p.UploadedAt)
            .FirstOrDefaultAsync();

        var results = avatar is null ? [] : new[] { await RecordAsync(db, avatar, request) };

        return Results.Json(new { result = new { results } });
    }

    public static string FileUrl(Guid id) => $"{Route}/{id}/file";

    private static IResult EmptySearch() => Results.Json(new { result = new { totalHits = 0, results = Array.Empty<object>() } });

    private static IResult NotFound() => Results.Json(new { error = new { errorCode = 404, message = "Photo not found" } }, statusCode: StatusCodes.Status404NotFound);

    public static async Task<object> RecordAsync(SkySagaDbContext db, Photo photo, HttpRequest request)
    {
        var ownerName = await db.Characters.Where(c => c.Id == photo.OwnerCharacterId).Select(c => c.Name).SingleOrDefaultAsync();
        var created = photo.CreatedAt.ToUnixTimeMilliseconds();
        var image = new { url = $"http://{PublicHost(request)}{FileUrl(photo.Id)}", hash = photo.Md5 ?? "", created };

        var game = new Dictionary<string, object?>
        {
            ["won"] = 0,
            ["lost"] = 0,
            ["thumbsTotal"] = photo.Likes,
            ["worldUUID"] = photo.WorldId?.ToString(),
            ["position"] = photo.PlayerPosition,
            ["facingDirection"] = photo.FacingDirection,
            ["avatarPhoto"] = photo.IsAvatar,
            ["tags"] = Array.Empty<string>(),
            ["metaData"] = new { cameraposition = photo.CameraPosition, cameradirection = photo.CameraDirection }
        };

        if (photo.Caption is { } caption)
            game["caption"] = caption;

        return new
        {
            uuid = photo.Id.ToString(),
            name = photo.Caption ?? "",
            thumbnail = image,
            scaled = image,
            file = image,
            likes = photo.Likes,
            creationDate = created,
            ownerName = ownerName ?? "",
            access = new { visiblePublic = photo.VisiblePublic, visibleFriends = photo.VisibleFriends },
            game,
            privateData = new { owner = photo.OwnerCharacterId.ToString(), ownerName = ownerName ?? "" }
        };
    }

    private static async Task<Guid?> RequesterAsync(HttpRequest request, AccountService accounts)
        => await accounts.FindSessionAsync(request.Headers[SessionHeader].ToString(), SessionKind.Game) is { } session
           && await accounts.GetCharacterAsync(session.AccountId) is { } character
            ? character.Id
            : null;

    private static async Task<JsonElement> ParametersAsync(HttpRequest request)
    {
        try
        {
            using var body = await JsonDocument.ParseAsync(request.Body);
            var root = body.RootElement;

            return (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("params", out var parameters) ? parameters : root).Clone();
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static Guid? Uuid(JsonElement parameters, string name)
        => parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var parsed)
            ? parsed
            : null;

    private static int? Number(JsonElement parameters, string name)
        => parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static bool? Flag(JsonElement parameters, string name)
        => parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) ? parsed : null,
                _ => null
            }
            : null;

    private static string PublicHost(HttpRequest request)
    {
        var forwarded = request.Headers["X-Forwarded-Host"].ToString();
        return forwarded.Length > 0 ? forwarded : request.Host.Value ?? "127.0.0.1";
    }
}
