namespace Alexandria.Common.Settings.Values;

public class SidebarSettingsValue
{
    /// <summary>
    /// Paths of the pages pinned to the top of the sidebar, such as "/notes", in the order they
    /// show. The web app knows its own pages and skips a path it no longer has.
    /// </summary>
    public List<string> PinnedPages { get; set; } = [];
}
