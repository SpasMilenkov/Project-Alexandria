using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Trash;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Trash.RestoreTrash;

internal sealed class RestoreTrashRequest
{
    public Guid[] DirectoryIds { get; set; } = [];
    public Guid[] FileIds { get; set; } = [];
}

internal sealed class RestoreTrashRequestValidator : Validator<RestoreTrashRequest>
{
    public RestoreTrashRequestValidator()
    {
        RuleFor(x => x.DirectoryIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Distinct().Count() == ids.Length)
            .WithMessage("Folder IDs must be unique.");

        RuleFor(x => x.FileIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Distinct().Count() == ids.Length)
            .WithMessage("File IDs must be unique.");

        RuleFor(x => x)
            .Must(x => x.DirectoryIds is not { Length: 0 } || x.FileIds is not { Length: 0 })
            .WithMessage("At least one file or folder must be specified.");
    }
}

internal sealed class RestoreTrashEndpoint(IDirectoryService directoryService)
    : Endpoint<RestoreTrashRequest, IReadOnlyList<RestoredItemDto>>
{
    public override void Configure()
    {
        Post("/trash/restore");
        Description(x => x.WithTags("Trash"));
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(RestoreTrashRequest req, CancellationToken ct)
    {
        var selection = new TrashSelection { DirectoryIds = req.DirectoryIds, FileIds = req.FileIds };

        await Send.OkAsync(await directoryService.RestoreFromTrashAsync(selection, User.GetUserId(), ct), ct);
    }
}
