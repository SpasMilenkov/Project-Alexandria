using Builder.UI.Shell.Screens;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Theming;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Input;

// In-frame replacements for Spectre prompts, which cannot run inside the
// persistent frame. Every control redraws the whole main pane on each
// keystroke through the shell, so the sidebar never stops being live.
public static class Widgets
{
    private static readonly KeyHint[] TextHints =
    [
        new("Enter", "accept"),
        new("Esc", "back"),
        new("Ctrl+U", "clear"),
    ];

    private static KeyHint[] SecretHints(bool revealed) => [.. TextHints, new("Ctrl+R", revealed ? "hide" : "show")];

    private static readonly KeyHint[] SelectHints =
    [
        new("↑↓", "move"),
        new("Enter", "select"),
        new("Esc", "back"),
    ];

    private static readonly KeyHint[] ToggleHints =
    [
        new("↑↓", "move"),
        new("Space", "toggle"),
        new("Enter", "confirm"),
        new("Esc", "back"),
    ];

    public static string AskText(Shell shell, IRenderable header, TextFieldSpec spec)
    {
        var editor = new TextEditor(spec.Initial, spec.Secret);
        string? error = null;
        var previousSuppression = shell.GlobalsSuppressed;

        // Printable keys, T included, belong to the text being typed
        shell.GlobalsSuppressed = true;

        try
        {
            while (true)
            {
                var rows = new List<IRenderable>
                {
                    header,
                    new Markup($"[bold]{Markup.Escape(spec.Label)}[/]"),
                    new Panel(editor)
                    {
                        Border = BoxBorder.Rounded,
                        BorderStyle = error is null ? Theme.Active.AccentStyle : Theme.Active.ErrorStyle,
                        Padding = new Padding(1, 0),
                        Expand = true,
                    },
                };

                if (error is not null)
                {
                    rows.Add(new Markup($"[{Theme.Active.Er}]✗ {Markup.Escape(error)}[/]"));
                }

                if (spec.Hint is not null)
                {
                    rows.Add(Views.Note(spec.Hint));
                }

                if (spec.Preview?.Invoke(editor.Value) is { } preview)
                {
                    rows.Add(Views.Blank());
                    rows.Add(preview);
                }

                shell.SetMain(new Rows(rows), spec.Secret ? SecretHints(editor.Revealed) : TextHints);

                var key = shell.Keys.Wait();

                if (shell.HandleGlobalKey(key))
                {
                    continue;
                }

                if (editor.HandleKey(key))
                {
                    error = null;
                }

                switch (key.Key)
                {
                    case ConsoleKey.R when spec.Secret && key.Modifiers.HasFlag(ConsoleModifiers.Control):
                        editor.Revealed = !editor.Revealed;

                        break;
                    case ConsoleKey.Enter:
                        error = spec.Validator?.Invoke(editor.Value);

                        if (error is null)
                        {
                            return editor.Value;
                        }

                        break;
                    case ConsoleKey.Escape:
                        shell.SignalEscape();

                        return editor.Value;
                }
            }
        }
        finally
        {
            shell.GlobalsSuppressed = previousSuppression;
        }
    }

    // Returns null when the user pressed Esc; callers decide whether that
    // means "go back a screen" or "re-render this menu". The detail renderable
    // describes the highlighted item, next to the list in a wide window and below it
    // otherwise, or always below it with detailBelow. The aside goes next to the
    // header, or between it and the list. A badge follows its item's name. A shortcut returns its item,
    // which need not be listed, as soon as its key is pressed. Sections group
    // neighbouring items under a heading; items canPick refuses are shown dimmed
    // and the cursor passes over them.
    public static T? AskSingleSelect<T>(
        Shell shell,
        IRenderable header,
        string title,
        IReadOnlyList<T> items,
        Func<T, string> convert,
        int initialIndex = 0,
        Func<T, IRenderable?>? detailFor = null,
        (ConsoleKey Key, string Action, T Item)? shortcut = null,
        Func<T, ChoiceSection?>? sectionFor = null,
        Func<T, bool>? canPick = null,
        IRenderable? aside = null,
        Func<T, string?>? badgeFor = null,
        bool detailBelow = false) where T : class
    {
        bool Pickable(int i) => canPick?.Invoke(items[i]) ?? true;

        var index = Math.Clamp(initialIndex, 0, items.Count - 1);

        if (!Pickable(index)) index = NextPickable(index, 1, items.Count, Pickable);

        KeyHint[] hints = shortcut is { } extra
            ? [.. SelectHints, new KeyHint(extra.Key.ToString(), extra.Action)]
            : SelectHints;

        while (true)
        {
            var list = new Grid().AddColumn();
            ChoiceSection? section = null;

            for (var i = 0; i < items.Count; i++)
            {
                var itemSection = sectionFor?.Invoke(items[i]);

                if (itemSection is not null && !ReferenceEquals(itemSection, section))
                {
                    if (section is not null) list.AddRow(new Text(string.Empty));

                    section = itemSection;
                    AddSectionHeading(list, section);
                }

                var gutter = section is null ? string.Empty : SectionBar(section);

                var line = gutter + ChoiceLine(convert(items[i]), i == index, marker: null, enabled: Pickable(i));
                var item = items[i];

                // Looked up when drawn, since what a badge tells can arrive while the list is open
                list.AddRow(badgeFor is null ? new Markup(line) : new ThemedView(() => new Markup(line + Badge(badgeFor(item)))));
            }

            shell.SetMain(Compose(header, title, list, detailFor?.Invoke(items[index]), detailFor is not null && !detailBelow, aside), hints);

            var key = shell.Keys.Wait();

            if (shell.HandleGlobalKey(key))
            {
                continue;
            }

            if (shortcut is { } pressed && key.Key == pressed.Key)
            {
                return pressed.Item;
            }

            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    index = NextPickable(index, -1, items.Count, Pickable);
                    break;
                case ConsoleKey.DownArrow:
                    index = NextPickable(index, 1, items.Count, Pickable);
                    break;
                case ConsoleKey.Escape:
                    shell.SignalEscape();

                    return null;
                case ConsoleKey.Enter:
                    return items[index];
            }
        }
    }

    // Wraps around the list; stays put when nothing else can be picked
    private static int NextPickable(int from, int step, int count, Func<int, bool> pickable)
    {
        for (var moved = 1; moved <= count; moved++)
        {
            var candidate = ((from + step * moved) % count + count) % count;

            if (pickable(candidate)) return candidate;
        }

        return from;
    }

    private static string SectionBar(ChoiceSection section) => $"[{section.Color()}]▌[/] ";

    private static void AddSectionHeading(Grid list, ChoiceSection section)
    {
        var bar = SectionBar(section);

        list.AddRow(new Markup($"{bar}[bold {section.Color()}]{Markup.Escape(section.Title)}[/]"));

        if (section.Subtitle is not null)
        {
            list.AddRow(new Markup(bar + Ui.Muted(section.Subtitle)));
        }
    }

    // Space toggles the highlighted entry; setEnabled fires immediately so the
    // caller can push fresh stats into the sidebar between keystrokes.
    public static IReadOnlyList<T> AskMultiToggle<T>(
        Shell shell,
        IRenderable header,
        string title,
        IReadOnlyList<T> items,
        Func<T, bool> isEnabled,
        Action<T, bool> setEnabled,
        Func<T, string> convert,
        Func<int, IRenderable?>? detailFor = null)
    {
        var index = 0;

        while (true)
        {
            var list = new Grid().AddColumn();

            for (var i = 0; i < items.Count; i++)
            {
                var enabled = isEnabled(items[i]);
                var marker = enabled ? Ui.Success("●") : Ui.Muted("○");

                list.AddRow(new Markup(ChoiceLine(convert(items[i]), i == index, marker, enabled)));
            }

            shell.SetMain(Compose(header, title, list, detailFor?.Invoke(index), detailFor is not null), ToggleHints);

            var key = shell.Keys.Wait();

            if (shell.HandleGlobalKey(key))
            {
                continue;
            }

            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    index = (index - 1 + items.Count) % items.Count;
                    break;
                case ConsoleKey.DownArrow:
                    index = (index + 1) % items.Count;
                    break;
                case ConsoleKey.Spacebar:
                    setEnabled(items[index], !isEnabled(items[index]));
                    break;
                case ConsoleKey.Escape:
                    shell.SignalEscape();

                    return items.Where(isEnabled).ToList();
                case ConsoleKey.Enter:
                    return items.Where(isEnabled).ToList();
            }
        }
    }

    // Shows a page until Enter (returns false) or Esc (returns true, after
    // signalling the escape so screens can step back)
    public static bool WaitForEnter(Shell shell)
    {
        while (true)
        {
            var key = shell.Keys.Wait();

            if (shell.HandleGlobalKey(key))
            {
                continue;
            }

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    return false;
                case ConsoleKey.Escape:
                    shell.SignalEscape();

                    return true;
            }
        }
    }

    private static string ChoiceLine(string label, bool highlighted, string? marker, bool enabled)
    {
        var prefix = marker is null ? string.Empty : marker + " ";

        if (highlighted)
        {
            return $"[bold {Theme.Active.Ac}]❯[/] {prefix}[bold {Theme.Active.Ac}]{Markup.Escape(label)}[/]";
        }

        return enabled
            ? $"  {prefix}{Markup.Escape(label)}"
            : $"  {prefix}{Ui.Muted(label)}";
    }

    private static string Badge(string? text) => text is null ? string.Empty : $"   [{Theme.Active.As}]● {Markup.Escape(text)}[/]";

    private static IRenderable Compose(IRenderable header, string title, IRenderable list, IRenderable? detail, bool detailBeside, IRenderable? aside = null)
    {
        var rows = new List<IRenderable> { new Markup($"[bold]{Markup.Escape(title)}[/]"), list };

        if (detail is not null && !detailBeside)
        {
            rows.Add(Views.Blank());
            rows.Add(detail);
        }

        if (!detailBeside && aside is null) return new Rows([header, .. rows]);

        return new SideBySide
        {
            Header = header,
            Aside = aside,
            Left = new Rows(rows),
            Right = detailBeside ? detail : null,
        };
    }
}
