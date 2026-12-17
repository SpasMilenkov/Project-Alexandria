using Alexandria.Common.Services;
using Alexandria.Dto.Enrichment;
using FastEndpoints;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace Alexandria.Api.Features.Admin.Enrichment;

internal sealed class GetFailuresRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

internal sealed class GetFailuresRequestValidator : Validator<GetFailuresRequest>
{
    public GetFailuresRequestValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

/// <summary>
/// The files whose analysis is currently failed, with the reason, attempts and next automatic
/// retry.
/// </summary>
internal sealed class GetFailuresEndpoint(IEnrichmentFailureService failureService)
    : Endpoint<GetFailuresRequest, EnrichmentFailuresResponse>
{
    public override void Configure()
    {
        Get("/admin/enrichment/failures");
        Policies(Common.Auth.Policies.RequireAdmin);
        ResponseCache(0, ResponseCacheLocation.None, noStore: true);
    }

    public override async Task HandleAsync(GetFailuresRequest req, CancellationToken ct)
    {
        var result = await failureService.GetFailuresAsync(req.Page, req.PageSize, ct);
        await Send.OkAsync(result, ct);
    }
}
