using Builder.UI.Shell.Sidebar;

namespace Builder.UI.Shell;

// A tool opened from the welcome screen. While it is open the header and the sidebar follow the
// tool's own steps and facts instead of the installer's; disposing it hands the frame back.
public sealed class ShellTask : IDisposable
{
    private readonly Shell _shell;
    private readonly ShellProgress _before;
    private readonly string _title;
    private readonly SidebarModel _sidebar = new() { ShowFeatures = false };
    private IReadOnlyList<string> _steps;
    private int _index;
    private bool _disposed;

    internal ShellTask(Shell shell, string title, IReadOnlyList<string> steps)
    {
        _shell = shell;
        _before = shell.CaptureProgress();
        _title = title;
        _steps = steps;
        _index = steps.Count > 0 ? 1 : 0;
        Show();
    }

    public string Current => _index > 0 ? _steps[_index - 1] : _title;

    // The path through a tool often depends on an answer, so the list can change on the way. The
    // current step stays current when the new list has it too.
    public void Steps(IReadOnlyList<string> steps)
    {
        var current = _index > 0 ? _steps[_index - 1] : null;
        var kept = current is null ? -1 : IndexOf(steps, current);

        _steps = steps;
        _index = kept >= 0 ? kept + 1 : Math.Min(1, steps.Count);
        Show();
    }

    public void Step(string step)
    {
        var index = IndexOf(_steps, step);

        if (index < 0) throw new InvalidOperationException($"{_title} has no step named {step}.");

        _index = index + 1;
        Show();
    }

    public void Fact(string label, string value, StatTone tone = StatTone.Normal)
    {
        var stat = new SidebarStat { Label = label, Value = value, Tone = tone };

        _shell.UpdateSidebarStats(stats =>
        {
            var at = stats.FindIndex(existing => existing.Label == label);

            if (at >= 0)
            {
                stats[at] = stat;
            }
            else
            {
                stats.Add(stat);
            }
        });
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _shell.ShowProgress(_before);
    }

    private void Show()
    {
        _shell.ShowProgress(new ShellProgress
        {
            Steps = _steps,
            StepIndex = _index,
            ScreenTitle = Current,
            FrameTitle = _title,
            Sidebar = _sidebar,
        });
    }

    private static int IndexOf(IReadOnlyList<string> steps, string step)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i] == step) return i;
        }

        return -1;
    }
}
