using System.Text;
using System.Text.Json;
using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Policies;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Infrastructure.Messaging;
using Alexandria.Workers.MediaMetadata.Config;
using Alexandria.Workers.MediaMetadata.Messages;
using Alexandria.Workers.MediaMetadata.Queueing;
using Alexandria.Workers.MediaMetadata.Services;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using File = System.IO.File;
using Directory = System.IO.Directory;

namespace Alexandria.Workers.MediaMetadata.Workers;

/// <summary>
/// Consumes <c>media-metadata-results-queue</c> (completion messages), reads the
/// per-file JSON outputs, upserts <c>essentia-genre-{backbone}</c> + <c>essentia-mood</c>
/// enrichment rows (idempotent on <c>(FileId, Analyzer, Version)</c>), marks the batch
/// <c>Completed</c> and cleans up staged/output files. Acks only after the batch is
/// fully persisted.
/// </summary>
public partial class ResultsConsumerWorker(
    ILogger<ResultsConsumerWorker> logger,
    MessageBrokerConnection broker,
    IServiceProvider serviceProvider,
    IOptions<RabbitMqConsumerConfig> rabbitOptions,
    IOptions<EssentiaConfig> essentiaOptions,
    IOptions<ProcessingCapabilities> capabilities,
    IAutoTagQueue autoTagQueue,
    DeliveryRetry deliveryRetry) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private IChannel? _channel;
    private bool _autoTagEnabled;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ConsumerStartup.RunAsync(broker, StartConsumingAsync, logger, ct: stoppingToken);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task StartConsumingAsync(IConnection connection, CancellationToken stoppingToken)
    {
        var config = rabbitOptions.Value;
        var exchangeName = config.ExchangeName;
        var queueName = config.ResultsQueueName;

        _autoTagEnabled = capabilities.Value.AutoTaggingActive;

        _channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await _channel.BasicQosAsync(0, config.PrefetchCount, false, stoppingToken);

        await _channel.ExchangeDeclareAsync(
            exchange: exchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: stoppingToken);

        await _channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await _channel.QueueBindAsync(
            queue: queueName,
            exchange: exchangeName,
            routingKey: "media-metadata.completed.#",
            arguments: null,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);

        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            var body = eventArgs.Body.ToArray();

            try
            {
                var completion = Deserialize(body);
                if (completion is null || completion.BatchId == Guid.Empty)
                {
                    LogMalformedMessage(logger, Encoding.UTF8.GetString(body));
                    await _channel.BasicNackAsync(eventArgs.DeliveryTag, false, requeue: false, stoppingToken);
                    return;
                }

                await HandleCompletionAsync(completion, stoppingToken);
                await DeliverySettlement.AckAsync(_channel, eventArgs.DeliveryTag, logger, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogProcessError(logger, ex);
                await ConsumerRetry.HandleFailureAsync(deliveryRetry, _channel, eventArgs, ex, serviceProvider,
                    logger, stoppingToken);
            }
        };

        await _channel.BasicConsumeAsync(
            queue: queueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        LogConsumerStarted(logger, queueName, exchangeName);
    }

    internal async Task HandleCompletionAsync(CompletionMessage completion, CancellationToken ct)
    {
        using var scope = serviceProvider.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // GetWithFilesAsync now needs .Include(f => f.Job) alongside .Include(b => b.Files)
        var batch = await unitOfWork.EssentiaBatches.GetWithFilesAsync(completion.BatchId, ct);
        if (batch is null)
        {
            LogBatchNotFound(logger, completion.BatchId);
            return;
        }

        if (batch.Status == EssentiaBatchStatus.Completed)
        {
            LogBatchAlreadyCompleted(logger, completion.BatchId);
            return;
        }

        var config = essentiaOptions.Value;
        var localOutputDir = completion.OutputDir is null ? null : config.ToLocalPath(completion.OutputDir);
        var outputDirMissing = localOutputDir is null || !Directory.Exists(localOutputDir);
        var succeededFileIds = new List<Guid>();

        // The timeout sweep already failed this batch's pending files and deleted its inputs, so
        // a late completion only contributes the files that did finish. Its failures add nothing
        // the timeout did not record, and would replace the job's real reason with a symptom.
        var lateCompletion = batch.Status == EssentiaBatchStatus.TimedOut;

        foreach (var batchFile in batch.Files)
        {
            if (outputDirMissing)
            {
                if (!lateCompletion)
                {
                    MarkFailed(batchFile, EnrichmentErrors.OutputDirectoryMissing);
                    LogMissingOutput(logger, batchFile.FileId, completion.BatchId);
                }

                continue;
            }

            var jsonPath = Path.Combine(localOutputDir!, $"{batchFile.FileId}.json");
            if (!File.Exists(jsonPath))
            {
                if (!lateCompletion)
                {
                    MarkFailed(batchFile, EnrichmentErrors.OutputFileMissing);
                    LogMissingOutput(logger, batchFile.FileId, completion.BatchId);
                }

                continue;
            }

            PerFileOutput? output;
            try
            {
                output = JsonSerializer.Deserialize<PerFileOutput>(await File.ReadAllTextAsync(jsonPath, ct),
                    JsonOptions);
            }
            catch (JsonException)
            {
                output = null;
            }

            if (output is null)
            {
                if (!lateCompletion)
                {
                    MarkFailed(batchFile, EnrichmentErrors.MalformedOutput);
                    LogMalformedPerFile(logger, batchFile.FileId, completion.BatchId);
                }

                continue;
            }

            var backbone = !string.IsNullOrWhiteSpace(output.Backbone)
                ? output.Backbone
                : completion.Backbone ?? batch.Backbone.ToString().ToLowerInvariant();

            if (output.Success)
            {
                await UpsertSuccessAsync(unitOfWork, batchFile.FileId, backbone, output, ct);
                batchFile.Job.Status = JobStatus.Ready;
                batchFile.Job.ProgressPercent = 100;
                batchFile.Job.CompletedAt = DateTime.UtcNow;
                // A late completion rescues a job the timeout sweep already failed; its reason no
                // longer applies once the file has a result.
                batchFile.Job.ErrorDetail = null;
                succeededFileIds.Add(batchFile.FileId);
                LogFileSucceeded(logger, batchFile.FileId, completion.BatchId);
            }
            else if (!lateCompletion)
            {
                var error = string.IsNullOrWhiteSpace(output.Error) ? "unknown error" : output.Error;
                await UpsertFailureAsync(unitOfWork, batchFile.FileId, backbone, output, error, ct);
                MarkFailed(batchFile, error);
                LogFileFailed(logger, batchFile.FileId, completion.BatchId, error);
            }
        }

        // A timed-out batch stays TimedOut, so the dashboards keep showing why it failed.
        if (!lateCompletion)
        {
            batch.Status = EssentiaBatchStatus.Completed;
            batch.CompletedAt = DateTime.UtcNow;
        }

        batch.UpdatedAt = DateTime.UtcNow;
        batch.UpdatedBy = SystemConfig.SystemId;

        await unitOfWork.SaveChangesAsync(ct);

        if (_autoTagEnabled)
        {
            foreach (var fileId in succeededFileIds)
            {
                try
                {
                    await autoTagQueue.QueueFileAsync(fileId, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    LogEnqueueError(logger, ex, fileId);
                }
            }
        }

        Cleanup(batch, config, localOutputDir);

        if (lateCompletion)
            LogLateCompletion(logger, completion.BatchId, succeededFileIds.Count, batch.Files.Count);
        else
            LogBatchCompleted(logger, completion.BatchId, batch.Files.Count);

        return;

        static void MarkFailed(EssentiaBatchFile batchFile, string error)
        {
            batchFile.Job.Status = JobStatus.Failed;
            batchFile.Job.ErrorDetail = error;
            batchFile.Job.CompletedAt = DateTime.UtcNow;
        }
    }

    private static async Task UpsertSuccessAsync(
        IUnitOfWork unitOfWork,
        Guid fileId,
        string backbone,
        PerFileOutput output,
        CancellationToken ct)
    {
        if (output.Genre is not null && !string.IsNullOrWhiteSpace(output.ModelVersions?.Genre))
        {
            await unitOfWork.FileEnrichments.UpsertAsync(new FileEnrichment
            {
                Id = Guid.NewGuid(),
                FileId = fileId,
                Analyzer = $"essentia-genre-{backbone.ToLowerInvariant()}",
                Version = output.ModelVersions.Genre,
                PayloadJson = JsonSerializer.Serialize(output.Genre, JsonOptions),
                UpdatedBy = SystemConfig.SystemId,
            }, ct);
        }

        if (output.Mood is not null && !string.IsNullOrWhiteSpace(output.ModelVersions?.Mood))
        {
            await unitOfWork.FileEnrichments.UpsertAsync(new FileEnrichment
            {
                Id = Guid.NewGuid(),
                FileId = fileId,
                Analyzer = "essentia-mood",
                Version = output.ModelVersions.Mood,
                PayloadJson = JsonSerializer.Serialize(output.Mood, JsonOptions),
                UpdatedBy = SystemConfig.SystemId,
            }, ct);
        }
    }

    private static async Task UpsertFailureAsync(
        IUnitOfWork unitOfWork,
        Guid fileId,
        string backbone,
        PerFileOutput output,
        string error,
        CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { success = false, error }, JsonOptions);

        var genreVersion = !string.IsNullOrWhiteSpace(output.ModelVersions?.Genre)
            ? output.ModelVersions.Genre
            : "unknown";
        await unitOfWork.FileEnrichments.UpsertFailureAsync(new FileEnrichment
        {
            Id = Guid.NewGuid(),
            FileId = fileId,
            Analyzer = $"essentia-genre-{backbone.ToLowerInvariant()}",
            Version = genreVersion,
            PayloadJson = payload,
            UpdatedBy = SystemConfig.SystemId,
        }, ct);

        var moodVersion = !string.IsNullOrWhiteSpace(output.ModelVersions?.Mood)
            ? output.ModelVersions.Mood
            : "unknown";
        await unitOfWork.FileEnrichments.UpsertFailureAsync(new FileEnrichment
        {
            Id = Guid.NewGuid(),
            FileId = fileId,
            Analyzer = "essentia-mood",
            Version = moodVersion,
            PayloadJson = payload,
            UpdatedBy = SystemConfig.SystemId,
        }, ct);
    }

    private void Cleanup(EssentiaBatch batch, EssentiaConfig config, string? localOutputDir)
    {
        // Only this batch's own inputs: another batch for the same file may still be reading its copy.
        var stagedBatchDir = StagingPaths.BatchDirectory(config.StagedDir, batch.Id);
        if (!StagingPaths.TryDeleteDirectory(stagedBatchDir, out var stagedError))
            LogCleanupError(logger, stagedError, stagedBatchDir);

        if (localOutputDir is not null && !StagingPaths.TryDeleteDirectory(localOutputDir, out var outputError))
            LogCleanupError(logger, outputError, localOutputDir);
    }

    private static CompletionMessage? Deserialize(byte[] body)
    {
        try
        {
            return JsonSerializer.Deserialize<CompletionMessage>(body, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        LogWorkerStopping(logger);

        // Handlers have to be told to stop first: closing the channel waits for the running one.
        await base.StopAsync(cancellationToken);

        if (_channel is not null)
        {
            await _channel.CloseAsync(cancellationToken);
            await _channel.DisposeAsync();
        }
    }
}