using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Exceptions;
using Alexandria.Common.Exceptions.Policies;
using Alexandria.Common.Helpers;
using Alexandria.Common.Services;
using Alexandria.Services.Storage.Policies;
using FastEndpoints;
using Microsoft.Extensions.Options;

namespace Alexandria.Api.Features.Storage.Files.AutoTag;

public class AutoTagFileResponse
{
    public Guid FileId { get; set; }
    public bool Queued { get; set; }
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// Manual trigger for a single file's auto-tag run. Refuses with a 400 when the feature flag
/// is off, the file is not audio or it is encrypted, skips files that were already enriched successfully or are
/// being analysed, and otherwise enqueues a <c>media-metadata.enrich</c> trigger (same path as
/// the AutoTag policy rule). The file id comes from the route, so no request body is expected
/// (bodyless POST, like <c>/auth/logout</c>).
/// </summary>
public class AutoTagFileEndpoint(
    IOutbox outbox,
    IMessageBrokerStatus brokerStatus,
    IUnitOfWork unitOfWork,
    IOptions<ProcessingCapabilities> capabilities) : EndpointWithoutRequest<AutoTagFileResponse>
{
    public override void Configure()
    {
        Post("/files/{FileId}/auto-tag");
        Summary(s =>
        {
            s.Summary = "Trigger auto-tagging for a file";
            s.Description =
                "Queues an enrichment run for the file so its auto-tags are (re)derived. Idempotent when the file already has a successful enrichment.";
            s.Responses[200] = "Enrichment trigger published or skipped as already enriched";
            s.Responses[400] = "Auto-tagging is disabled, the file's MIME type is not audio, or the file is encrypted";
            s.Responses[404] = "File not found";
        });
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = User.GetUserId();

        var routeFileId = (string?)HttpContext.Request.RouteValues["FileId"];
        if (!Guid.TryParse(routeFileId, out var fileId))
        {
            ThrowError("File was not found.", 404);
            return;
        }

        var file = await unitOfWork.Files.GetFileWithOwnershipByIdAsync(fileId, userId, ct);
        if (file is null)
        {
            ThrowError($"File {fileId} was not found.", 404);
            return;
        }

        if (!AutoTagSupportedFileTypes.IsSupported(file.MimeType))
        {
            ThrowError("Auto-tagging supports audio files only.", 400);
            return;
        }

        // The trigger would skip it too, but then the reply would wrongly say it was already enriched
        if (file.CurrentVersion.isEncrypted)
        {
            ThrowError("Encrypted files can't be auto-tagged.", 400);
            return;
        }

        var autoTaggingEnabled = capabilities.Value.AutoTaggingActive;

        try
        {
            // Without a broker the trigger would be dropped, so refuse instead of reporting it queued.
            MessageBrokerUnavailableException.ThrowIfDisabled(brokerStatus);

            var queued = await AutoTagTrigger.QueueIfNeededAsync(
                outbox, unitOfWork, autoTaggingEnabled, fileId, file.MimeType, ct: ct);

            await Send.OkAsync(new AutoTagFileResponse
            {
                FileId = fileId,
                Queued = queued,
                Message = queued
                    ? "Auto-tag enrichment queued."
                    : "File already has a successful enrichment or one in progress; skipped."
            }, ct);
        }
        catch (AutoTaggingDisabledException ex)
        {
            ThrowError(ex.Message, 400);
        }
        catch (MessageBrokerUnavailableException ex)
        {
            ThrowError(ex.Message, 503);
        }
    }
}