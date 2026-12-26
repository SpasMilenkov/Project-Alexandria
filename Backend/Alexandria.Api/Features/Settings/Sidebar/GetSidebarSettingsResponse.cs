namespace Alexandria.Api.Features.Settings.Sidebar;

public class GetSidebarSettingsResponse
{
    /// <summary>Paths of the pinned pages, in the order they show.</summary>
    public List<string> PinnedPages { get; set; } = [];
}
