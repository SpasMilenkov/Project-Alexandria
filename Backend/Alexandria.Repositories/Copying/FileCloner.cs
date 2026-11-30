using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Microsoft.EntityFrameworkCore;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Repositories.Copying;

/// <summary>
/// Creates the copies behind both file copy and folder copy. A copy is a new file with one
/// version that shares the source's stored bytes; the caller owns the transaction.
/// </summary>
internal static class FileCloner
{
    /// <returns>The new file ids, in the order of <paramref name="sources"/>.</returns>
    /// <exception cref="InvalidOperationException">A source is missing, trashed, not the
    /// user's, or never finished uploading.</exception>
    public static async Task<IReadOnlyList<Guid>> CloneAsync(AlexandriaDbContext context,
        IReadOnlyList<FileCloneSource> sources, Guid userId, CancellationToken ct)
    {
        if (sources.Count == 0) return [];

        var sourceIds = sources.Select(s => s.FileId).Distinct().ToList();

        var originals = await context.Files
            .AsNoTracking()
            .Where(f => sourceIds.Contains(f.Id) && f.OwnerId == userId && f.DeletedAt == null
                        && f.CurrentVersionId != null)
            .Select(f => new
            {
                f.Id,
                CurrentVersionId = f.CurrentVersionId!.Value,
                f.MimeType,
                // Auto tags come back through the destination's backfill, and a tombstone only
                // means something on the file whose tag was removed
                UserTagIds = f.FileTags.Where(ft => ft.Source == TagSource.User).Select(ft => ft.TagId).ToList(),
                Version = new
                {
                    f.CurrentVersion.ContentObjectId,
                    f.CurrentVersion.ContentHash,
                    f.CurrentVersion.Size,
                    f.CurrentVersion.MimeType,
                    f.CurrentVersion.IsEncrypted,
                    f.CurrentVersion.EncryptionIv,
                    f.CurrentVersion.EncryptionSalt,
                    f.CurrentVersion.IntegrityTag,
                    f.CurrentVersion.EncryptionHint,
                    f.CurrentVersion.KdfVersion,
                    f.CurrentVersion.IterationCount,
                },
            })
            .ToDictionaryAsync(f => f.Id, ct);

        if (originals.Count != sourceIds.Count)
            throw new InvalidOperationException("Some files were not found or not owned by user");

        var now = DateTime.UtcNow;
        var files = new List<File>(sources.Count);
        var versions = new List<FileVersion>(sources.Count);
        var tags = new List<FileTag>();
        var clones = new List<ClonedFile>(sources.Count);

        foreach (var source in sources)
        {
            var original = originals[source.FileId];
            var fileId = Guid.NewGuid();
            var versionId = Guid.NewGuid();

            clones.Add(new ClonedFile(source.FileId, original.CurrentVersionId, fileId, versionId));

            files.Add(new File
            {
                Id = fileId,
                Name = source.Name,
                MimeType = original.MimeType,
                DirectoryId = source.DestinationId,
                OwnerId = userId,
                CreatedAt = now,
                UpdatedBy = userId,
            });

            versions.Add(new FileVersion
            {
                Id = versionId,
                FileId = fileId,
                ContentObjectId = original.Version.ContentObjectId,
                ContentHash = original.Version.ContentHash,
                Size = original.Version.Size,
                MimeType = original.Version.MimeType,
                VersionNumber = 1,
                CreatedAt = now,
                CreatedBy = userId,
                // The copy shares the source's stored bytes, so it needs the same key material
                // to decrypt them
                IsEncrypted = original.Version.IsEncrypted,
                EncryptionIv = original.Version.EncryptionIv,
                EncryptionSalt = original.Version.EncryptionSalt,
                IntegrityTag = original.Version.IntegrityTag,
                EncryptionHint = original.Version.EncryptionHint,
                KdfVersion = original.Version.KdfVersion,
                IterationCount = original.Version.IterationCount,
            });

            tags.AddRange(original.UserTagIds.Select(tagId => new FileTag
            {
                Id = Guid.NewGuid(),
                FileId = fileId,
                TagId = tagId,
                Source = TagSource.User,
                CreatedAt = now,
            }));
        }

        // Files and their versions point at each other, so a file goes in without its current
        // version and is linked once the version row exists. The folder size triggers count a
        // file when that link is set, which is what makes the copy show up in the totals.
        context.Files.AddRange(files);
        context.FileVersions.AddRange(versions);
        context.FileTags.AddRange(tags);
        await DerivedDataCloner.AddClonesAsync(context, clones, userId, ct);
        await context.SaveChangesAsync(ct);

        for (var i = 0; i < files.Count; i++)
            files[i].CurrentVersionId = versions[i].Id;

        await context.SaveChangesAsync(ct);

        return files.Select(f => f.Id).ToList();
    }
}