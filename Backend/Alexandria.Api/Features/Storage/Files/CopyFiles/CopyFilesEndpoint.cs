using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Moves;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Files.CopyFiles;

internal sealed class CopyFilesRequest
{
    public required Guid[] FileIds { get; set; }
    public Guid? DestinationId { get; set; }
}

internal sealed class CopyFilesResponse
{
    /// <summary>The copies that got another name because their original's was taken.</summary>
    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}

sealed class CopyFilesRequestValidator : Validator<CopyFilesRequest>
{
    public CopyFilesRequestValidator()
    {
        RuleFor(x => x.FileIds)
            .NotNull()
            .NotEmpty()
            .WithMessage("At least one file must be specified.");

        RuleForEach(x => x.FileIds)
            .NotEmpty()
            .WithMessage("File ID cannot be empty.");

        RuleFor(x => x.FileIds)
            .Must(ids => ids.Distinct().Count() == ids.Length)
            .WithMessage("File IDs must be unique.");
    }
}

sealed class CopyDirectoryEndpoint(IFileService fileService) : Endpoint<CopyFilesRequest, CopyFilesResponse>
{
    public override void Configure()
    {
        Post("/files/copy");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(CopyFilesRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var renamed = await fileService.CopyFilesAsync(req.FileIds, req.DestinationId, userId, ct);

        await Send.OkAsync(new CopyFilesResponse { Renamed = renamed }, ct);
    }
}