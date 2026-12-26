using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Common.Settings.Values;
using FastEndpoints;
using FluentValidation;

namespace Alexandria.Api.Features.Settings.Sidebar.UpdateSidebarSettings;

public class UpdateSidebarSettingsRequest
{
    /// <summary>Paths of the pinned pages, in the order they show. Replaces the saved list.</summary>
    // No default, so a request that leaves it out is refused instead of removing every pin.
    public List<string> PinnedPages { get; set; } = null!;
}

internal sealed class UpdateSidebarSettingsRequestValidator : Validator<UpdateSidebarSettingsRequest>
{
    // Far above the number of pages the sidebar has. They only keep the stored list small.
    public const int MaxPinnedPages = 100;
    public const int MaxPathLength = 200;

    public UpdateSidebarSettingsRequestValidator()
    {
        RuleFor(x => x.PinnedPages)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("The list of pinned pages is missing.")
            .Must(pages => pages.Count <= MaxPinnedPages)
            .WithMessage($"At most {MaxPinnedPages} pages can be pinned.")
            .Must(pages => pages.Distinct().Count() == pages.Count)
            .WithMessage("A page can only be pinned once.");

        RuleForEach(x => x.PinnedPages)
            .Must(path => path is not null && path.StartsWith('/') && path.Length <= MaxPathLength)
            .WithMessage($"A pinned page must be a path of at most {MaxPathLength} characters that starts with a slash.");
    }
}

public class UpdateSidebarSettingsEndpoint(IUserSettingsService settingsService)
    : Endpoint<UpdateSidebarSettingsRequest, GetSidebarSettingsResponse>
{
    public override void Configure()
    {
        Put("/settings/sidebar");

        Summary(s =>
        {
            s.Summary = "Update sidebar settings";
            s.Responses[200] = "Saved settings";
            s.Responses[400] = "Too many pages, a page listed twice, or something that isn't a path";
        });
    }

    public override async Task HandleAsync(UpdateSidebarSettingsRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        await settingsService.SetSidebarAsync(userId, new SidebarSettingsValue
        {
            PinnedPages = req.PinnedPages
        }, userId, ct);

        var saved = await settingsService.GetSidebarAsync(userId, ct);

        await Send.OkAsync(new GetSidebarSettingsResponse
        {
            PinnedPages = saved.PinnedPages
        }, ct);
    }
}
