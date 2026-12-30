using Alexandria.Common;
using Alexandria.Common.Repositories;
using Alexandria.Data.Context;
using Microsoft.EntityFrameworkCore.Storage;

namespace Alexandria.Data;

public sealed class UnitOfWork(
    IFileRepository files,
    IPreviewRepository previews,
    IPreviewJobRepository previewJobs,
    IMediaMetadataRepository mediaData,
    ICaptureMetadataRepository captureMetadata,
    IDocumentMetadataRepository documentMetadata,
    IDocumentTextRepository documentText,
    IFileDraftRepository fileDrafts,
    INoteLinkRepository noteLinks,
    IRefreshTokenRepository refreshTokens,
    ITagRepository tags,
    IDirectoryRepository directories,
    IFileVersionRepository fileVersions,
    IContentObjectRepository contentObjects,
    IAuditLogRepository auditLogs,
    IUploadRepository uploads,
    IUserRepository users,
    IUserSettingsRepository userSettings,
    IHomeWidgetRepository homeWidgets,
    IAdminSettingsRepository adminSettings,
    IStreamingRepresentationRepository streamingRepresentations,
    ITranspilationJobRepository transpilationJobs,
    IStreamHistoryRepository streamingHistories,
    IPolicyRuleRepository policyRules,
    IDirectoryPolicyRepository directoryPolicies,
    IPlaylistRepository playlistRepository,
    ISignedUrlRepository signedUrls,
    ITrackLyricsRepository lyrics,
    IEssentiaBatchRepository essentiaBatches,
    IEssentiaBatchFileRepository essentiaBatchFiles,
    IFileEnrichmentRepository fileEnrichments,
    IOperationalEventRepository operationalEvents,
    IJobRepository jobs,
    IOverviewSummaryRepository overviewSummaries,
    IOutboxMessageRepository outboxMessages,
    ITransactionLocks locks,
    AlexandriaDbContext dbContext) : IUnitOfWork
{
    public IFileRepository Files { get; } = files;
    public IPreviewRepository Previews { get; } = previews;
    public IPreviewJobRepository PreviewJobs { get; } = previewJobs;
    public IMediaMetadataRepository MediaMetadata { get; } = mediaData;
    public ICaptureMetadataRepository CaptureMetadata { get; } = captureMetadata;
    public IDocumentMetadataRepository DocumentMetadata { get; } = documentMetadata;
    public IDocumentTextRepository DocumentText { get; } = documentText;
    public IFileDraftRepository FileDrafts { get; } = fileDrafts;
    public INoteLinkRepository NoteLinks { get; } = noteLinks;
    public IRefreshTokenRepository RefreshTokens { get; } = refreshTokens;
    public ITagRepository Tags { get; } = tags;
    public IDirectoryRepository Directories { get; } = directories;
    public IFileVersionRepository FileVersions { get; } = fileVersions;
    public IContentObjectRepository ContentObjects { get; } = contentObjects;
    public IAuditLogRepository AuditLogs { get; } = auditLogs;
    public IUploadRepository Uploads { get; } = uploads;
    public IUserRepository Users { get; } = users;
    public IUserSettingsRepository UserSettings { get; } = userSettings;
    public IHomeWidgetRepository HomeWidgets { get; } = homeWidgets;
    public IAdminSettingsRepository AdminSettings { get; } = adminSettings;
    public IStreamingRepresentationRepository StreamingRepresentations { get; } = streamingRepresentations;
    public ITranspilationJobRepository TranspilationJobs { get; } = transpilationJobs;
    public IStreamHistoryRepository StreamingHistories { get; } = streamingHistories;
    public IPolicyRuleRepository PolicyRules { get; } = policyRules;
    public IDirectoryPolicyRepository DirectoryPolicies { get; } = directoryPolicies;
    public IPlaylistRepository Playlists { get; } = playlistRepository;
    public ISignedUrlRepository SignedUrls { get; } = signedUrls;
    public ITrackLyricsRepository Lyrics { get; } = lyrics;
    public IEssentiaBatchRepository EssentiaBatches { get; } = essentiaBatches;
    public IEssentiaBatchFileRepository EssentiaBatchFiles { get; } = essentiaBatchFiles;
    public IFileEnrichmentRepository FileEnrichments { get; } = fileEnrichments;
    public IOperationalEventRepository OperationalEvents { get; } = operationalEvents;
    public IJobRepository Jobs { get; } = jobs;
    public IOverviewSummaryRepository OverviewSummaries { get; } = overviewSummaries;
    public IOutboxMessageRepository OutboxMessages { get; } = outboxMessages;
    public ITransactionLocks Locks { get; } = locks;
    private IDbContextTransaction? _transaction;
    private readonly List<Action> _afterCommit = [];

    public bool HasActiveTransaction => _transaction is not null;

    public void AfterCommit(Action action) => _afterCommit.Add(action);

    private bool _disposed;

    private int _transactionCount;

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        // If this is the first transaction request, create a new transaction
        if (_transactionCount == 0)
        {
            _transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        // Increment the transaction counter
        _transactionCount++;
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        // Decrement the transaction counter
        _transactionCount--;

        // Only commit when all nested transactions are complete
        if (_transactionCount == 0)
        {
            // Taken before committing so a failed commit drops the callbacks with the transaction.
            var afterCommit = _afterCommit.ToList();
            _afterCommit.Clear();

            try
            {
                await SaveChangesAsync(cancellationToken);
                await _transaction!.CommitAsync(cancellationToken);
            }
            finally
            {
                await _transaction!.DisposeAsync();
                _transaction = null;
            }

            foreach (var action in afterCommit)
                action();
        }
    }


    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        // Rolling back the database leaves whatever the failed work staged in the context, and the
        // next save on the same context would write it after all. This runs before the early
        // return because a failed CommitAsync has already disposed the transaction by now.
        dbContext.ChangeTracker.Clear();
        _afterCommit.Clear();

        if (_transaction is null) return;

        // Reset the counter since we're rolling back
        _transactionCount = 0;

        try
        {
            await _transaction.RollbackAsync(cancellationToken);
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public void Dispose()
    {
        Dispose(true);
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeAsyncCore();
        Dispose(false);
    }

    private void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            dbContext.Dispose();
            _transaction?.Dispose();
        }

        _disposed = true;
    }

    private async ValueTask DisposeAsyncCore()
    {
        if (_disposed) return;

        await dbContext.DisposeAsync();
        if (_transaction is not null)
            await _transaction.DisposeAsync();

        _disposed = true;
    }
}