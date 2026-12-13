namespace Builder.UI.Shell.Sidebar;

// Right-pane content model. Screens update stats as they learn things; the
// shell renders whatever is current on every refresh.
public sealed class SidebarModel
{
    public List<SidebarStat> Stats { get; } = [];

    public string? SaveWarning { get; set; }

    // The installer's feature choices mean nothing to a tool opened from the welcome screen
    public bool ShowFeatures { get; init; } = true;
}
