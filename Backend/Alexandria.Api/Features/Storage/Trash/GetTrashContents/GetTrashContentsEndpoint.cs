using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Files;
using Alexandria.Dto.Trash;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Storage.Trash.GetTrashContents;

internal sealed class GetTrashContentsRequest
{
    public Guid Id { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

internal sealed class GetTrashContentsRequestValidator : Validator<GetTrashContentsRequest>
{
    public GetTrashContentsRequestValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page number must be at least 1");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("Page size must be between 1 and 100");
    }
}

internal sealed class GetTrashContentsEndpoint(IDirectoryService directoryService)
    : Endpoint<GetTrashContentsRequest, PaginatedResult<TrashItemDto>>
{
    public override void Configure()
    {
        Get("/trash/directories/{id}/contents");
        Description(x => x.WithTags("Trash"));
        Policies(Common.Auth.Policies.RequireUser);
    }

    public override async Task HandleAsync(GetTrashContentsRequest req, CancellationToken ct)
    {
        var contents = await directoryService.GetTrashContentsAsync(
            req.Id, User.GetUserId(), req.Page, req.PageSize, ct);

        await Send.OkAsync(contents, ct);
    }
}
