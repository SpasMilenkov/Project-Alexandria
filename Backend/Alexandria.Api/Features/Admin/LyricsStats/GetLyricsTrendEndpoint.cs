using Alexandria.Common.Services;
using Alexandria.Dto.LyricsStats;
using Alexandria.Dto.Stats;
using FastEndpoints;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace Alexandria.Api.Features.Admin.LyricsStats;

internal sealed class GetLyricsTrendRequest
{
    /// <summary>Range start (inclusive, UTC). Defaults to 24h before <c>To</c>.</summary>
    public DateTime? From { get; set; }

    /// <summary>Range end (exclusive, UTC). Defaults to now.</summary>
    public DateTime? To { get; set; }

    /// <summary>Bucketing granularity: <c>Hour</c> or <c>Day</c>.</summary>
    public StatsBucket Bucket { get; set; } = StatsBucket.Hour;
}

sealed class GetLyricsTrendRequestValidator : Validator<GetLyricsTrendRequest>
{
    public GetLyricsTrendRequestValidator()
    {
        RuleFor(x => x.Bucket)
            .IsInEnum();

        RuleFor(x => x.To)
            .GreaterThan(x => x.From)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("'To' must be after 'From'.");

        // An open-ended To means now, so a far-off From alone can't ask for years of rows
        RuleFor(x => x)
            .Must(x => !x.From.HasValue
                       || ((x.To ?? DateTime.UtcNow).ToUniversalTime() - x.From.Value.ToUniversalTime()).TotalDays
                       <= 366)
            .WithMessage("Range must not exceed 366 days.");
    }
}

sealed class GetLyricsTrendEndpoint(ILyricsStatsService statsService)
    : Endpoint<GetLyricsTrendRequest, LyricsTrendResponse>
{
    public override void Configure()
    {
        Get("/admin/lyrics/trend");
        Policies(Common.Auth.Policies.RequireAdmin);
        ResponseCache(0, ResponseCacheLocation.None, noStore: true);
    }

    public override async Task HandleAsync(GetLyricsTrendRequest req, CancellationToken ct)
    {
        var to = (req.To ?? DateTime.UtcNow).ToUniversalTime();
        var from = (req.From ?? to.AddHours(-24)).ToUniversalTime();

        var result = await statsService.GetTrendAsync(from, to, req.Bucket, ct);
        await Send.OkAsync(result, ct);
    }
}