using System.Linq;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Database;

public static class PhotoStore
{
    public static Photo Create(Guid ownerCharacterId, Guid worldId, bool isAvatar, bool captureOption,
        float[] cameraPosition, float[] playerPosition, float[] facingDirection, float[] cameraDirection, long[] entityIds)
    {
        var photo = new Photo
        {
            Id = Guid.NewGuid(),
            UploadToken = Guid.NewGuid(),
            OwnerCharacterId = ownerCharacterId,
            WorldId = worldId,
            IsAvatar = isAvatar,
            CaptureOption = captureOption,
            CameraPosition = cameraPosition,
            PlayerPosition = playerPosition,
            FacingDirection = facingDirection,
            CameraDirection = cameraDirection,
            EntityIds = entityIds,
            CreatedAt = DateTimeOffset.UtcNow
        };

        using var context = GameDatabase.Context();
        context.Photos.Add(photo);
        context.SaveChanges();

        return photo;
    }

    public static int TakeUnseenLikes(Guid ownerCharacterId)
        => GameDatabase.Run(async context =>
        {
            var photos = await context.Photos.Where(p => p.OwnerCharacterId == ownerCharacterId && p.UnseenLikes != 0).Select(p => new { p.Id, p.UnseenLikes }).ToListAsync();

            foreach (var photo in photos)
                await context.Photos.Where(p => p.Id == photo.Id).ExecuteUpdateAsync(update => update.SetProperty(p => p.UnseenLikes, p => p.UnseenLikes - photo.UnseenLikes));

            return photos.Sum(photo => photo.UnseenLikes);
        });

    public static int TotalLikes(Guid ownerCharacterId)
    {
        using var context = GameDatabase.Context();
        return context.Photos.Where(p => p.OwnerCharacterId == ownerCharacterId).Sum(p => p.Likes);
    }

    public static bool Delete(Guid photoId, Guid ownerCharacterId)
    {
        using var context = GameDatabase.Context();
        return context.Photos.Where(p => p.Id == photoId && p.OwnerCharacterId == ownerCharacterId).ExecuteDelete() > 0;
    }
}
