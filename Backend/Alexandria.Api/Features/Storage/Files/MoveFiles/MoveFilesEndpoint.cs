using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Dto.Moves;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Files.MoveFiles;

internal sealed class MoveFilesRequest
{
    public required Guid[] FileIds { get; set; }
    public Guid? DestinationId { get; set; }

    /// <summary>
    /// Names to give some of the files, by id. Undoing a move sends the ones the move had to change.
    /// </summary>
    public Dictionary<Guid, string>? Names { get; set; }
}

internal sealed class MoveFilesResponse
{
    /// <summary>The files that got another name because theirs was taken.</summary>
    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}

sealed class MoveFilesRequestValidator : Validator<MoveFilesRequest>
{
    public MoveFilesRequestValidator()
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

        When(x => x.Names is not null, () =>
        {
            RuleForEach(x => x.Names!.Values)
                .NotEmpty()
                .MaximumLength(ValidationConstants.StringLengths.MediumString)
                .OverridePropertyName(nameof(MoveFilesRequest.Names))
                .WithMessage("Name must be between 1 and 255 characters.");
        });
    }
}

sealed class MoveFilesEndpoint(IFileService fileService) : Endpoint<MoveFilesRequest, MoveFilesResponse>
{
    public override void Configure()
    {
        Post("files/move");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(MoveFilesRequest r, CancellationToken ct)
    {
        var userId = User.GetUserId();

        var renamed = await fileService.MoveFilesAsync(r.FileIds, r.DestinationId, userId, r.Names, ct);

        await Send.OkAsync(new MoveFilesResponse { Renamed = renamed }, ct);
    }
}