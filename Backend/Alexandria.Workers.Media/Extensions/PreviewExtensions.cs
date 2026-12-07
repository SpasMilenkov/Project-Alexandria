using Alexandria.Common.Config;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators.Monitoring;
using Alexandria.Infrastructure;
using Alexandria.Infrastructure.Messaging;
using Alexandria.Infrastructure.Workers;
using Alexandria.Services.Monitoring;
using Alexandria.Services.Preview;
using Alexandria.Services.Preview.Images;
using Alexandria.Services.Preview.Media;
using Alexandria.Workers.Media.Handlers;

namespace Alexandria.Workers.Media.Extensions;

public static class PreviewExtensions
{
    public static IServiceCollection AddWorkerServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddCoreWorkerServices();
        services.Configure<ProcessingCapabilities>(configuration.GetSection(ProcessingCapabilities.SectionName));
        services.AddRabbitMqAsync(configuration, ServiceType.MediaPreviews);

        services.AddScoped<IMediaPreviewService, MediaPreviewService>();
        services.Configure<ImagePreviewConfig>(configuration.GetSection("ImagePreview"));
        services.AddSingleton<MagickCliDecoder>();
        services.AddScoped<IImagePreviewService, ImagePreviewService>();
        services.AddScoped<ICaptureMetadataService, CaptureMetadataService>();
        services.AddHostedService<ImagePreviewRuntimeCheck>();
        services.AddScoped<ImagePreviewGenerationHandler>();
        services.AddScoped<MediaPreviewGenerationHandler>();

        services.Configure<CaptureMetadataSweepConfig>(configuration.GetSection("CaptureMetadataSweep"));
        services.AddHostedService<CaptureMetadataSweepWorker>();
        services.AddHostedService<EmbeddedGenreBackfillWorker>();

        services.AddHostedService(sp => new JobFailureThresholdChecker(
            sp.GetRequiredService<IJobOutcomeTracker>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            ServiceType.MediaPreviews,
            sp.GetRequiredService<ILogger<JobFailureThresholdChecker>>()));
        return services;
    }
}
