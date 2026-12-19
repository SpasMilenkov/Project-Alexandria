using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens.Components;

// Part of a log, wrapped by its screen so it can scroll by rows. Copying lays the page out in a very
// wide window to find out which rows are one line, so there it shows the lines as they were logged.
internal sealed class LogText(IReadOnlyList<string> rows, IReadOnlyList<string> lines) : Renderable
{
    protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        // No window gives a log page more than this
        var shown = maxWidth > Shell.MaxContentMeasure ? lines : rows;

        return ((IRenderable)new Text(string.Join("\n", shown))).Render(options, maxWidth);
    }
}
