using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Queues;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data;
using Alexandria.Infrastructure.Backups;
using Alexandria.Repositories;
using Alexandria.Services.Monitoring;
using Alexandria.Services.Monitoring.Backups;
using Alexandria.Services.Preview;
using Alexandria.Services.Preview.Archives;
using Alexandria.Services.Preview.Text;
using Alexandria.Services.Storage;
using Alexandria.Services.Storage.Access;
using Alexandria.Services.Storage.AutoTagging;
using Alexandria.Services.Storage.Cleanup;
using Alexandria.Services.Storage.Content;
using Alexandria.Services.Storage.Directories;
using Alexandria.Services.Storage.Favorites;
using Alexandria.Services.Storage.Gallery;
using Alexandria.Services.Storage.Library;
using Alexandria.Services.Storage.Links;
using Alexandria.Services.Storage.Notes;
using Alexandria.Services.Storage.Policies;
using Alexandria.Services.Storage.Previews;
using Alexandria.Services.Storage.Promotions;
using Alexandria.Services.Storage.SignedUrls;
using Alexandria.Services.Storage.Static;
using Alexandria.Services.Streaming;
using Alexandria.Services.Streaming.Playlists;
using Alexandria.Services.Streaming.Shuffle;
using Alexandria.Services.Streaming.Wrapped;
using Alexandria.Services.User;
using Alexandria.Services.User.Settings;
using Alexandria.Services.User.Widgets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using IPolicyDispatcher = Alexandria.Common.Services.IPolicyDispatcher;

namespace Alexandria.Infrastructure;

public static class ServiceExtensions
{
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        services.AddOptions<ProcessingCapabilities>().BindConfiguration(ProcessingCapabilities.SectionName);

        services.AddScoped<IContentStorageService, ContentStorageService>();
        services.AddScoped<IUploadBatchService, UploadBatchService>();
        services.AddMimeDetection();
        services.AddScoped<IStaticAssetService, StaticAssetService>();
        services.AddScoped<IPreviewArtifactService, PreviewArtifactService>();
        services.AddScoped<PreviewSizeBackfillService>();
        services.AddScoped<RepresentationSizeBackfillService>();
        services.AddScoped<IFileRepository, FileRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<IMediaMetadataRepository, MediaMetadataRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IArchivePreviewService, ArchivePreviewService>();
        services.AddScoped<ITextPreviewService, TextPreviewService>();
        services.AddSingleton<InlinePreviewCache>();
        services.AddScoped<IPreviewRepository, PreviewRepository>();
        services.AddScoped<IPreviewJobRepository, PreviewJobRepository>();
        services.AddScoped<IPreviewService, PreviewService>();
        services.AddScoped<IFileTagService, FileTagService>();
        services.AddScoped<IEmbeddedGenreTagService, EmbeddedGenreTagService>();
        services.AddScoped<IDirectoryRepository, DirectoryRepository>();
        services.AddScoped<IDirectoryService, DirectoryService>();
        services.AddScoped<IFileVersionRepository, FileVersionRepository>();
        services.AddScoped<IContentObjectRepository, ContentObjectRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IUploadRepository, UploadRepository>();
        services.AddScoped<IFileService, FileService>();
        services.AddScoped<IFavoriteService, FavoriteService>();
        services.AddScoped<INoteService, NoteService>();
        services.AddScoped<IFileDraftRepository, FileDraftRepository>();
        services.AddScoped<IFileDraftService, FileDraftService>();
        services.AddScoped<ILinkTargetService, LinkTargetService>();
        services.AddScoped<INoteLinkRepository, NoteLinkRepository>();
        services.AddScoped<INoteLinkIndexService, NoteLinkIndexService>();
        services.AddHttpClient<MetricsService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAccessOverviewService, AccessOverviewService>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IUserAvatarService, UserAvatarService>();
        services.AddScoped<ITransactionLocks, TransactionLocks>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserSettingsRepository, UserSettingsRepository>();
        services.AddScoped<IHomeWidgetRepository, HomeWidgetRepository>();
        services.AddScoped<IHomeWidgetService, HomeWidgetService>();
        services.AddScoped<IAdminSettingsRepository, AdminSettingsRepository>();
        services.AddScoped<IUserSettingsService, UserSettingsService>();
        services.AddScoped<IAdminSettingsService, AdminSettingsService>();
        services.AddScoped<IStreamHistoryRepository, StreamHistoryRepository>();
        services.AddScoped<IStreamingRepresentationRepository, StreamingRepresentationRepository>();
        services.AddScoped<ITranspilationJobRepository, TranspilationJobRepository>();
        services.AddScoped<ITranspilationJobService, TranspilationJobService>();
        services.AddScoped<IStreamHistoryService, StreamHistoryService>();
        services.AddScoped<IShuffleService, ShuffleService>();
        services.AddSingleton<ShuffleSessionStore>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IListeningStatsService, ListeningStatsService>();
        services.AddScoped<IOverviewSummaryRepository, OverviewSummaryRepository>();
        services.AddScoped<IOutboxMessageRepository, OutboxMessageRepository>();
        services.AddScoped<ICaptureMetadataRepository, CaptureMetadataRepository>();
        services.AddScoped<IDocumentMetadataRepository, DocumentMetadataRepository>();
        services.AddScoped<IDocumentTextRepository, DocumentTextRepository>();
        services.AddScoped<IGalleryRepository, GalleryRepository>();
        services.AddScoped<IGalleryService, GalleryService>();
        services.AddScoped<ISummaryGenerator, WrappedSummaryGenerator>();
        services.AddScoped<IOverviewSummaryService, OverviewSummaryService>();
        services.AddScoped<IStreamingRepresentationService, StreamingRepresentationService>();
        services.AddScoped<IPlaylistService, PlaylistService>();
        services.AddScoped<IAutoPlaylistGroupingService, AutoPlaylistGroupingService>();
        services.AddScoped<IPlaylistJobResolver, PlaylistJobResolver>();
        services.AddScoped<IPlaylistRepository, PlaylistRepository>();
        services.AddScoped<IPolicyRuleRepository, PolicyRuleRepository>();
        services.AddScoped<IDirectoryPolicyRepository, DirectoryPolicyRepository>();
        services.AddScoped<IPolicyDispatcher, PolicyDispatcher>();
        services.AddScoped<IDirectoryPolicyService, DirectoryPolicyService>();
        services.AddScoped<IPolicyBackfillQueue, PolicyBackfillQueue>();
        services.AddScoped<ILibrarySetupService, LibrarySetupService>();
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddScoped<ISignedUrlRepository, SignedUrlRepository>();
        services.AddScoped<ISignedUrlService, SignedUrlService>();
        services.AddScoped<ITrackLyricsRepository, TrackLyricsRepository>();
        services.AddScoped<ITrackLyricsService, TrackLyricsService>();
        services.AddScoped<IEssentiaBatchRepository, EssentiaBatchRepository>();
        services.AddScoped<IEssentiaBatchFileRepository, EssentiaBatchFileRepository>();
        services.AddScoped<IFileEnrichmentRepository, FileEnrichmentRepository>();
        services.AddScoped<IOperationalEventRepository, OperationalEventRepository>();
        services.AddScoped<IOperationalEventService, OperationalEventService>();
        services.AddScoped<ITranspilationStatsService, TranspilationStatsService>();
        services.AddScoped<IPlaylistStatsService, PlaylistStatsService>();
        services.AddScoped<IPreviewStatsService, PreviewStatsService>();
        services.AddScoped<IAdminStorageStatsService, AdminStorageStatsService>();
        services.AddScoped<ILyricsStatsService, LyricsStatsService>();
        services.AddScoped<IDocumentTextStatsService, DocumentTextStatsService>();
        // The sweep runs in the document worker; the API reads its section for the retry limit.
        services.AddOptions<DocumentTextSweepConfig>().BindConfiguration("DocumentTextSweep");
        services.AddOptions<BackupStatusConfig>().BindConfiguration(BackupStatusConfig.SectionName);
        services.AddScoped<IDatabaseArchivingProbe, DatabaseArchivingProbe>();
        services.AddScoped<IBackupStatusService, BackupStatusService>();
        services.AddScoped<IJobRepository, JobRepository>();
        services.AddSingleton<PromotionQueueService>();
        services.AddSingleton<IPromotionQueue>(sp =>
            sp.GetRequiredService<PromotionQueueService>());
        services.AddScoped<IPromotionService, PromotionService>();

        // Background Workers
        services.AddHostedService<PromotionQueueWorker>();
        services.AddHostedService<PromotionScannerWorker>();
        services.AddHostedService<TempCleanupWorker>();
        services.AddHostedService<AuditRetentionWorker>();
        services.AddHostedService<FileDraftCheckpointWorker>();
        services.AddHostedService<NoteLinkScanWorker>();
        services.AddHostedService<OverviewSummaryFinalizeWorker>();
        services.AddHostedService<OrphanedCleanupWorker>();
        services.AddHostedService<PreviewSizeBackfillWorker>();
        services.AddHostedService<RepresentationSizeBackfillWorker>();

        services.AddMemoryCache();

        // Must stay well below the health publisher's timeout, otherwise a hung worker cancels
        // the whole publish cycle and its outage is never recorded.
        services.AddHttpClient("worker-health", client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler())
            .SetHandlerLifetime(TimeSpan.FromMinutes(5));

        services.AddResourceMonitoring();
        return services;
    }

    /// <summary>
    /// Binds the auto-tagging derivation options from the <c>Tagging</c> configuration
    /// section. Values not present in config fall back to the locked defaults.
    /// </summary>
    public static IServiceCollection AddAutoTagging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<AutoTaggingOptions>(configuration.GetSection("Tagging"));
        return services;
    }
}