using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Files;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Files.SetFileFavorite;

public sealed class SetFileFavoriteRequest
{
    public Guid FileId { get; set; }
    public bool? IsStarred { get; set; }
}

public sealed class SetFileFavoriteValidator : Validator<SetFileFavoriteRequest>
{
    public SetFileFavoriteValidator()
    {
        RuleFor(x => x.FileId).NotEmpty();
        RuleFor(x => x.IsStarred).NotNull();
    }
}

public sealed class SetFileFavoriteEndpoint(IFileService fileService)
    : Endpoint<SetFileFavoriteRequest, FileFavoriteResponse>
{
    public override void Configure()
    {
        Patch("/files/{FileId}/favorite");
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(SetFileFavoriteRequest req, CancellationToken ct)
    {
        var isStarred = req.IsStarred!.Value;

        await fileService.SetFileFavoriteAsync(req.FileId, User.GetUserId(), isStarred, ct);

        await Send.OkAsync(new FileFavoriteResponse(req.FileId, isStarred), ct);
    }
}
