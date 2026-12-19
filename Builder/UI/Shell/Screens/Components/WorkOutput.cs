using System.Diagnostics;
using Builder.Docker;
using Builder.UI.Theming;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens.Components;

// What a long step is doing: a row for each image that Docker works on, and the latest lines that
// say something by themselves. The caller keeps its threads apart.
internal sealed class WorkOutput
{
    private const int WideImages = 14;
    private const int NarrowImages = 4;
    private const int WideLines = 8;
    private const int NameWidth = 26;

    private readonly Queue<string> _lines = new();
    private DockerProgress _docker = new();

    public void Clear()
    {
        _lines.Clear();
        _docker = new DockerProgress();
    }

    public void Add(string line)
    {
        // The commands themselves are for the log
        if (line.StartsWith("$ ", StringComparison.Ordinal)) return;
        if (_docker.Read(line) is not { } readable) return;

        _lines.Enqueue(readable);

        if (_lines.Count > WideLines) _lines.Dequeue();
    }

    // Null while there is nothing to show. One column has less room, so it shows only the images
    // being worked on, or else the latest line.
    public IRenderable? View(bool wide)
    {
        var images = _docker.Images;
        var lines = _lines.ToArray();
        var summary = Summary(images, _docker.Total, _docker.Downloaded);

        if (images.Count == 0 && lines.Length == 0) return null;

        if (!wide)
        {
            return images.Count == 0
                ? new Callout(new Text(Short(lines[^1], 300), Theme.Active.MutedStyle), Theme.Active.BorderStyle)
                : new SizedView(width => new Rows(new Markup(summary), Table(images.Where(image => !image.Done).Take(NarrowImages), width)));
        }

        return new SizedView(width =>
        {
            var rows = new List<IRenderable>();

            if (images.Count > 0)
            {
                // Those being worked on first, so they are never the ones left out
                var shown = images.OrderBy(image => image.Done).Take(WideImages).ToHashSet();

                rows.Add(Views.Section("Images"));
                rows.Add(Table(images.Where(shown.Contains), width));
                rows.Add(new Markup(summary));
            }

            if (lines.Length > 0)
            {
                if (rows.Count > 0) rows.Add(Views.Blank());

                rows.Add(Views.Section("Output"));
                rows.AddRange(lines.Select(line => new Text(Short(line, width), Theme.Active.MutedStyle)));
            }

            return new Rows(rows);
        });
    }

    private static string Summary(IReadOnlyList<DockerImageProgress> images, int total, string? downloaded)
    {
        var text = $"{images.Count(image => image.Done)} of {total} ready";

        return Ui.Muted(downloaded is null ? text : $"{text} · {downloaded} downloaded");
    }

    private static IRenderable Table(IEnumerable<DockerImageProgress> images, int width)
    {
        var shown = images.ToArray();

        if (shown.Length == 0) return new Rows();

        var name = Math.Min(NameWidth, shown.Max(image => image.Name.Length));
        var step = shown.Max(image => image.Step?.Length ?? 0);
        var rows = shown.Select(image =>
        {
            var state = State(image);
            var room = Math.Max(0, width - 2 - name - 2 - step - 2 - state.Length - 2);
            var activity = Short(image.Activity ?? string.Empty, room).PadRight(room);
            var icon = image.Done ? Ui.Success("✓") : $"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/]";
            var label = Markup.Escape(Short(image.Name, name).PadRight(name));

            return (IRenderable)new Markup(
                $"{icon} {(image.Done ? label : $"[bold]{label}[/]")}  {Ui.Muted((image.Step ?? string.Empty).PadRight(step))}  {Markup.Escape(activity)}  {Ui.Muted(state)}")
            {
                Overflow = Overflow.Crop,
            };
        });

        return new Rows(rows);
    }

    private static string State(DockerImageProgress image)
    {
        if (image.Done) return string.Empty;

        return image.Amount ?? $"{Stopwatch.GetElapsedTime(image.Since).TotalSeconds:0}s";
    }

    private static string Short(string text, int length)
    {
        if (text.Length <= length) return text;

        return length < 2 ? string.Empty : text[..(length - 1)] + "…";
    }
}
