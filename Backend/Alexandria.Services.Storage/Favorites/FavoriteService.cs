using Alexandria.Common;
using Alexandria.Common.Exceptions.Directories;
using Alexandria.Common.Exceptions.Files;
using Alexandria.Common.Services;

namespace Alexandria.Services.Storage.Favorites;

public sealed class FavoriteService(IUnitOfWork unitOfWork) : IFavoriteService
{
    /// <inheritdoc/>
    public async Task SetFavoritesAsync(Guid[] fileIds, Guid[] directoryIds, Guid userId, bool isStarred,
        CancellationToken ct = default)
    {
        await unitOfWork.InTransactionAsync(async () =>
        {
            if (fileIds.Length > 0)
            {
                var files = await unitOfWork.Files.SetFavoritesAsync(fileIds, userId, isStarred, ct);

                if (files != fileIds.Length) throw new FilesNotFoundException(fileIds);
            }

            if (directoryIds.Length > 0)
            {
                var directories = await unitOfWork.Directories.SetFavoritesAsync(directoryIds, userId, isStarred, ct);

                if (directories != directoryIds.Length) throw new DirectoriesNotFoundException(directoryIds);
            }
        }, ct);
    }
}
