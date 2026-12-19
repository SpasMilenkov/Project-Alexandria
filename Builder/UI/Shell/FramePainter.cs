using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell;

// Puts whole frames on the terminal but sends only the rows that differ from the last one, so an
// unchanged page costs the terminal nothing and a key press costs it a few rows.
internal sealed class FramePainter(IAnsiConsole console)
{
    private const string ClearWindow = "\u001b[2J";
    private const string ClearRestOfRow = "\u001b[K";

    private List<string> _painted = [];
    private (int Width, int Height) _window;
    private bool _forgotten = true;

    public bool WindowChanged => _window != (console.Profile.Width, console.Profile.Height);

    // The terminal no longer shows what was painted, so the next frame is sent in full
    public void Forget() => _forgotten = true;

    // The window is the one the lines were laid out for, which a resize may have changed since
    public void Paint(IReadOnlyList<SegmentLine> lines, (int Width, int Height) window)
    {
        if (window != _window) Forget();

        var visible = lines.Take(window.Height).ToList();
        var rows = visible.Select(Encode).ToList();
        var before = _forgotten ? [] : _painted;
        var output = new StringBuilder(_forgotten ? ClearWindow : string.Empty);

        for (var row = 0; row < Math.Max(rows.Count, before.Count); row++)
        {
            var text = row < rows.Count ? rows[row] : string.Empty;
            var old = row < before.Count ? before[row] : string.Empty;

            if (text == old) continue;

            output.Append($"\u001b[{row + 1};1H").Append(text);

            // After a full row the cursor still stands on its last cell, which some terminals would clear
            if (row >= visible.Count || visible[row].CellCount() < window.Width) output.Append(ClearRestOfRow);
        }

        _painted = rows;
        _window = window;
        _forgotten = false;

        if (output.Length > 0) Send(output.ToString(), visible);
    }

    private string Encode(SegmentLine line) => console.ToAnsi(new SegmentLines([line])).TrimEnd('\r', '\n');

    private void Send(string changes, IReadOnlyList<SegmentLine> lines)
    {
        // Without cursor movement the only way to show a change is to print the frame again
        if (!console.Profile.Capabilities.Ansi)
        {
            console.Write(new SegmentLines(lines));

            return;
        }

        var writer = console.Profile.Out.Writer;
        writer.Write(changes);
        writer.Flush();
    }
}
