using Builder.Catalog;
using Builder.Configuration;
using Builder.UI.Theming;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens.Components;

// Renderable building blocks shared by every screen, so headings, notices,
// lists and facts look the same wherever they appear.
public static class Views
{
    // Two rows of block glyphs: narrow enough for an 80-column terminal,
    // unlike a figlet banner that wraps under the content cap, and drawn
    // from block elements every terminal font ships
    internal static readonly string[] Wordmark =
    [
        "▄▀█ █   █▀▀ ▀▄▀ ▄▀█ █▄ █ █▀▄ █▀█ █ ▄▀█",
        "█▀█ █▄▄ ██▄ █ █ █▀█ █ ▀█ █▄▀ █▀▄ █ █▀█",
    ];

    internal const string Tagline = "self-hosted files, media and music";
    internal static readonly string InstallerVersion = "installer v" + BuilderVersion.Current;

    private const int ChartWidth = 60;
    private const string SpinnerGlyphs = "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏";

    public static IRenderable Banner() => new ThemedView(() =>
    {
        var wordmark = string.Join("\n", Wordmark.Select(line => $"[bold {Theme.Active.Ac}]{line}[/]"));

        return new Rows(
            new Markup(wordmark),
            new Markup($"[{Theme.Active.As}]{Tagline}[/]  {Ui.Muted(InstallerVersion)}"),
            Blank());
    });

    public static IRenderable Title(string text)
    {
        return new Markup($"[bold]{Markup.Escape(text)}[/]");
    }

    // A page heading with its lead paragraph and breathing room below
    public static IRenderable Heading(string title, params string[] notes)
    {
        var rows = new List<IRenderable> { Title(title) };

        rows.AddRange(notes.Select(Note));
        rows.Add(Blank());

        return new Rows(rows);
    }

    public static IRenderable Section(string title)
    {
        return new ThemedView(() => new Rule($"[{Theme.Active.Ac}]{Markup.Escape(title)}[/]")
            .LeftJustified()
            .RuleStyle(Theme.Active.BorderStyle));
    }

    public static IRenderable Note(string text)
    {
        return new ThemedView(() => new Markup(Ui.Muted(text)));
    }

    public static IRenderable Highlight(string text)
    {
        return new ThemedView(() => new Markup($"[bold {Theme.Active.Ac}]{Markup.Escape(text)}[/]"));
    }

    public static IRenderable Blank()
    {
        return new Text(string.Empty);
    }

    public static string SpinnerFrame()
    {
        const long frameTicks = TimeSpan.TicksPerMillisecond * 120;

        // Wall-clock derived so the spinner moves on every repaint without
        // anything counting ticks
        return SpinnerFrame((int)(DateTime.UtcNow.Ticks / frameTicks));
    }

    public static string SpinnerFrame(int tick)
    {
        return SpinnerGlyphs[Math.Abs(tick) % SpinnerGlyphs.Length].ToString();
    }

    // Body arguments are markup; callers escape any value they did not write
    public static IRenderable InfoPanel(string title, string body)
    {
        return new ThemedView(() => Notice("●", Theme.Active.As, title, body));
    }

    public static IRenderable WarningPanel(string body)
    {
        return new ThemedView(() => Notice("!", Theme.Active.Wa, null, Markup.Escape(body)));
    }

    public static IRenderable ErrorPanel(string title, string body)
    {
        return new ThemedView(() => Notice("✗", Theme.Active.Er, title, body));
    }

    public static IRenderable SuccessPanel(string title, string body)
    {
        return new ThemedView(() => Notice("✓", Theme.Active.Su, title, body));
    }

    private static IRenderable Notice(string icon, string color, string? title, string body)
    {
        var rows = new List<IRenderable>();

        if (title is not null)
        {
            rows.Add(new Markup($"[bold {color}]{icon} {Markup.Escape(title)}[/]"));
            rows.Add(new Markup(body));
        }
        else
        {
            rows.Add(new Markup($"[bold {color}]{icon}[/] {body}"));
        }

        return new Rows(new Callout(new Rows(rows), Style.Parse(color)), Blank());
    }

    // A long step: its stages, with what they are doing beside them or, in one column, right below
    public static IRenderable Working(IRenderable top, IRenderable stages, IRenderable? work, params IRenderable[] notes)
    {
        var rows = new List<IRenderable> { stages };

        if (work is not null && !Shell.HasTwoColumns)
        {
            rows.Add(Blank());
            rows.Add(work);
        }

        rows.Add(Blank());
        rows.AddRange(notes);

        return new SideBySide { Top = top, Left = new Rows(rows), Right = Shell.HasTwoColumns ? work : null };
    }

    public static IRenderable CheckList(IEnumerable<(string Label, bool Ok, string? Detail)> checks)
    {
        var made = checks.ToArray();

        return new ThemedView(() => CheckGrid(made));
    }

    private static IRenderable CheckGrid(IReadOnlyList<(string Label, bool Ok, string? Detail)> checks)
    {
        var grid = new Grid()
            .AddColumn(new GridColumn().NoWrap().PadRight(1))
            .AddColumn(new GridColumn().NoWrap().PadRight(2))
            .AddColumn();

        foreach (var (label, ok, detail) in checks)
        {
            var icon = ok ? Ui.Success("✓") : Ui.Error("✗");

            grid.AddRow(new Markup(icon), new Markup(Markup.Escape(label)), new Markup(Ui.Muted(detail ?? string.Empty)));
        }

        return grid;
    }

    // Points keep a hanging indent so wrapped advice stays readable; severe
    // marks a problem setup can continue past but should not ignore
    public static IRenderable AttentionPanel(string title, IReadOnlyList<string> points, bool severe)
    {
        return new ThemedView(() => PointsCallout("!", severe ? Theme.Active.Er : Theme.Active.Wa, title, points));
    }

    public static IRenderable InfoPointsPanel(string title, IReadOnlyList<string> points)
    {
        return new ThemedView(() => PointsCallout("●", Theme.Active.As, title, points));
    }

    private static IRenderable PointsCallout(string icon, string color, string title, IReadOnlyList<string> points)
    {
        var list = new Grid()
            .AddColumn(new GridColumn().NoWrap().PadRight(1))
            .AddColumn();

        foreach (var point in points)
        {
            list.AddRow(new Markup(Ui.Muted("•")), new Markup(Markup.Escape(point)));
        }

        var content = new Rows(new Markup($"[bold {color}]{icon} {Markup.Escape(title)}[/]"), list);

        return new Rows(new Callout(content, Style.Parse(color)), Blank());
    }

    // A fixed label width lets several lists line up as one table
    public static IRenderable CheckRows(IEnumerable<CheckRow> rows, int labelWidth)
    {
        var grid = new Grid()
            .AddColumn(new GridColumn().NoWrap().PadRight(1))
            .AddColumn(new GridColumn { Width = labelWidth }.NoWrap().PadRight(2))
            .AddColumn(new GridColumn().NoWrap().PadRight(2))
            .AddColumn();

        foreach (var row in rows)
        {
            grid.AddRow(
                new Markup(CheckIcon(row.State)),
                new Markup(CheckLabel(row)),
                new Markup(CheckDetail(row)),
                new Markup(Ui.Muted(row.Requirement ?? string.Empty)));
        }

        return grid;
    }

    private static string CheckIcon(CheckState state) => state switch
    {
        CheckState.Passed => Ui.Success("✓"),
        CheckState.Warning => Ui.Warning("!"),
        CheckState.Failed => Ui.Error("✗"),
        CheckState.Running => $"[bold {Theme.Active.Ac}]{SpinnerFrame()}[/]",
        CheckState.Unknown => Ui.Muted("?"),
        _ => Ui.Muted("·"),
    };

    private static string CheckLabel(CheckRow row) => row.State switch
    {
        CheckState.Pending or CheckState.Skipped => Ui.Muted(row.Label),
        CheckState.Running => Ui.Strong(row.Label),
        _ => Markup.Escape(row.Label),
    };

    private static string CheckDetail(CheckRow row)
    {
        var detail = row.Detail ?? string.Empty;

        return row.State switch
        {
            CheckState.Passed => Markup.Escape(detail),
            CheckState.Warning => Ui.Warning(detail),
            CheckState.Failed => Ui.Error(detail),
            _ => Ui.Muted(detail),
        };
    }

    // Label/value pairs with the labels in one aligned, muted column
    public static IRenderable Facts(IEnumerable<(string Label, string Value)> facts)
    {
        var known = facts.ToArray();

        return new ThemedView(() => FactGrid(known));
    }

    private static IRenderable FactGrid(IReadOnlyList<(string Label, string Value)> facts)
    {
        var grid = new Grid()
            .AddColumn(new GridColumn().NoWrap().PadRight(3))
            .AddColumn();

        foreach (var (label, value) in facts)
        {
            grid.AddRow(new Markup(Ui.Muted(label)), new Markup(Markup.Escape(value)));
        }

        return grid;
    }

    // A small sample of a palette, drawn in the candidate's own colors rather
    // than the active theme's, so looks can be compared before choosing
    public static IRenderable ThemeSample(ThemeDefinition definition)
    {
        var swatches = string.Join(" ", new[]
        {
            definition.Ac, definition.As, definition.Su, definition.Wa, definition.Er,
        }.Select(color => $"[{color}]██[/]"));

        var content = new Rows(
            new Markup($"[bold {definition.Ac}]{Markup.Escape(definition.FullName)}[/]  [{definition.Mu}]{Markup.Escape(definition.Tagline)}[/]"),
            new Markup(swatches),
            new Markup($"[{definition.Ac}]❯ Selected item[/]  [{definition.Su}]✓ Ready[/]  [{definition.Wa}]! Close to the limit[/]"));

        return new Callout(content, new Style(definition.Accent));
    }

    public static IRenderable MemoryChart(FeatureSelection features)
    {
        var estimates = ServiceCatalog.Resolve(features).MemoryEstimates;
        var items = estimates.Select(estimate => new BarChartItem(
            estimate.Label, estimate.MemoryMb / 1024.0,
            MemoryBudget.GroupColor(estimate.Label))).ToArray();

        return new SizedView(width => new BarChart()
            .Width(Math.Min(width, ChartWidth))
            .Label(Ui.Muted("gigabytes of memory, including headroom"))
            .WithMaxValue(Math.Max(6, estimates.Max(estimate => estimate.MemoryMb / 1024.0)))
            .AddItems(items));
    }

    public static IRenderable MemoryBreakdown(FeatureSelection features)
    {
        var items = ServiceCatalog.Resolve(features).MemoryEstimates.Select(estimate =>
            new BreakdownChartItem($"{estimate.Label} ({estimate.MemoryMb / 1024.0:0.#} GB)",
                estimate.MemoryMb / 1024.0,
                MemoryBudget.GroupColor(estimate.Label))).ToArray();

        return new SizedView(width => new BreakdownChart()
            .Width(Math.Min(width, ChartWidth))
            .HideTagValues()
            .AddItems(items));
    }

    public static IRenderable FileTree(FeatureSelection features)
    {
        string Entry(string name, string description) => $"[bold]{Markup.Escape(name)}[/]  {Ui.Muted(description)}";

        var root = new Tree(Entry("./", "your Alexandria settings folder"))
            .Style(Theme.Active.BorderStyle);

        root.AddNode(Entry("docker-compose.yml", "how the services run"));
        root.AddNode(Entry(".env", "all settings and passwords, locked to your user only"));
        root.AddNode(Entry("garage.toml", "storage configuration"));
        root.AddNode(Entry("alexandria-config.json", "record of your choices"));
        root.AddNode(Entry("init-output/", "temporary storage bootstrap files"));

        if (features.IsEnabled(FeatureCatalog.Monitoring.Id))
        {
            var prometheus = root.AddNode(Entry("prometheus/", "monitoring"));

            prometheus.AddNode(Entry("prometheus.yml", "monitoring dashboard configuration"));
            prometheus.AddNode(Entry("secrets/", "its access token, kept out of the config"));
        }

        return root;
    }
}
