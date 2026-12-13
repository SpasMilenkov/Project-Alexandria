using Builder.UI.Shell.Sidebar;

namespace Builder.UI.Shell;

// What the header and the sidebar show, kept whole so a tool can hand the frame back as it found it.
internal sealed record ShellProgress
{
    public required IReadOnlyList<string> Steps { get; init; }
    public required int StepIndex { get; init; }
    public required string ScreenTitle { get; init; }
    public required string FrameTitle { get; init; }
    public required SidebarModel Sidebar { get; init; }
}
