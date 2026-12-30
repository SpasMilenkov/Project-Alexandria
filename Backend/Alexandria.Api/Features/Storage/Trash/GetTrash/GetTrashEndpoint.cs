using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Files;
using Alexandria.Dto.Trash;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Trash.GetTrash;

internal sealed class GetTrashRequest
{
    public string? NameContains { get; set; }
    public DateOnly? DeletedAfter { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

internal sealed class GetTrashRequestValidator : Validator<GetTrashRequest>
{
    public GetTrashRequestValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page number must be at least 1");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("Page size must be between 1 and 100");

        RuleFor(x => x.NameContains)
            .MaximumLength(200)
            .WithMessage("Search term cannot exceed 200 characters");
    }
}

internal sealed class GetTrashEndpoint(IDirectoryService directoryService)
    : Endpoint<GetTrashRequest, PaginatedResult<TrashItemDto>>
{
    public override void Configure()
    {
        Get("/trash");
        Description(x => x.WithTags("Trash"));
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(GetTrashRequest req, CancellationToken ct)
    {
        var query = new TrashQuery
        {
            NameContains = req.NameContains,
            DeletedAfter = req.DeletedAfter,
            Page = req.Page,
            PageSize = req.PageSize
        };

        await Send.OkAsync(await directoryService.GetTrashAsync(User.GetUserId(), query, ct), ct);
    }
}
