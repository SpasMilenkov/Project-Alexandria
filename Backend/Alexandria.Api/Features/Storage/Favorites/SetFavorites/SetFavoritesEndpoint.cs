using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Favorites.SetFavorites;

public sealed class SetFavoritesRequest
{
    public Guid[] FileIds { get; set; } = [];
    public Guid[] DirectoryIds { get; set; } = [];
    public bool? IsStarred { get; set; }
}

public sealed class SetFavoritesValidator : Validator<SetFavoritesRequest>
{
    public SetFavoritesValidator()
    {
        RuleFor(x => x.IsStarred).NotNull();

        RuleFor(x => x.FileIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Distinct().Count() == ids.Length)
            .WithMessage("File IDs must be unique.");

        RuleFor(x => x.DirectoryIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Distinct().Count() == ids.Length)
            .WithMessage("Folder IDs must be unique.");

        RuleFor(x => x)
            .Must(x => x.FileIds is { Length: > 0 } || x.DirectoryIds is { Length: > 0 })
            .WithMessage("At least one file or folder must be specified.");
    }
}

public sealed class SetFavoritesEndpoint(IFavoriteService favoriteService) : Endpoint<SetFavoritesRequest>
{
    public override void Configure()
    {
        Patch("/favorites/bulk");
        Description(x => x.WithTags("Favorites"));
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(SetFavoritesRequest req, CancellationToken ct)
    {
        await favoriteService.SetFavoritesAsync(req.FileIds, req.DirectoryIds, User.GetUserId(),
            req.IsStarred!.Value, ct);

        await Send.NoContentAsync(ct);
    }
}
