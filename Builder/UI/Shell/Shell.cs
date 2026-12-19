using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Builder.Preferences;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens;
using Builder.UI.Shell.Sidebar;
using Builder.UI.Shell.Splash;
using Builder.UI.Theming;
using Builder.Workflow;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell;

// The persistent frame. One painter spans the entire wizard; screens swap
// the main pane and mutate the sidebar without ever tearing chrome down.
//
// Global keys are handled before screens see anything:
//   T          cycle the look, apply instantly, persist per press
//   PgUp/PgDn  scroll the main pane when its content is taller than the window,
//              as the mouse wheel does
//   Ctrl+C     graceful abort routed to the cleanup hook
// Dragging the mouse over the main pane copies the text under it.
public sealed class Shell : IDisposable
{
    public const int MinFullWidth = 100;
    public const int SidebarWidth = 34;

    // On wide terminals the main pane's text is capped to a readable measure
    internal const int MaxContentMeasure = 78;

    // Constant content inset, so every screen starts in the same column
    internal const int MainContentInset = 2;

    private const int MainPadding = 2;
    private const int SidebarPadding = 1;

    // How long the splash takes to fold away after a full build
    private const double SplashUnwindSeconds = 0.7;

    // The blank row and the border above the main pane's content
    private const int RowsAboveContent = 2;

    private const int WheelStep = 3;

    // Wide enough that nothing on a page wraps
    private const int UnwrappedWidth = 10_000;

    // Reports presses, drags and the wheel, with positions past column 223
    private const string MouseOn = "\u001b[?1002h\u001b[?1006h";
    private const string MouseOff = "\u001b[?1006l\u001b[?1002l";

    private static readonly TimeSpan CopiedNotice = TimeSpan.FromSeconds(3);

    private const string InstallerTitle = "Alexandria setup";

    private static readonly KeyHint[] DefaultHints = [new("Enter", "continue"), new("Esc", "back")];

    private readonly object _frameGate = new();
    private readonly MouseKeySource _keys;
    private FramePainter? _painter;
    private SidebarModel _sidebar = new();
    private string _frameTitle = InstallerTitle;
    private IRenderable _mainContent = new Text(string.Empty);
    private Func<IRenderable>? _mainBuilder;
    private IReadOnlyList<KeyHint> _hints = DefaultHints;
    private IRenderable _mainPanel = new Text(string.Empty);
    private IRenderable? _sidePanel;
    private (int Width, int Height) _window;
    private bool _readFromTop;
    private bool _animateMain;
    private int _scroll;
    private int _scrollPage;
    private bool _mainOverflows;
    private bool _escapeRequested;
    private CancellationTokenSource? _frameTimerCts;
    private Task? _frameTask;

    // A change was left unpainted because more keys were waiting
    private bool _stale;
    private bool _resizing;
    private long? _refreshAt;

    private TextSelection? _selection;
    private long? _copiedAt;

    // The page as last laid out: all its lines, which of them the window shows and in how many rows
    private List<SegmentLine> _lines = [];
    private int _firstLine;
    private int _contentRows;

    public Shell(InstallationContext context, IKeySource? keys = null)
    {
        Context = context;
        _keys = new MouseKeySource(new CancellableKeySource(keys ?? ConsoleKeySource.Instance, context.Cancellation.Token), OnMouse);
    }

    public InstallationContext Context { get; }

    public IKeySource Keys => _keys;

    public Action? OnAbort { get; set; }

    // Test seam: redirects look persistence to a scratch store
    internal Func<string, bool>? ThemeSaver { get; set; }

    // Test seam: TestConsole reports interactive, but a live frame is painted
    // only inside RunAll; harnesses disable it to assert rendered content
    public bool EnableLive { get; set; } = true;

    // Plays the opening city before the first screen; off for repair runs
    // and tests, which should land on the wizard straight away
    public bool ShowSplash { get; init; }

    // While a widget captures raw text, printable keys (including T) must
    // reach the buffer; only Ctrl+C stays global
    public bool GlobalsSuppressed { get; set; }

    public bool AbortRequested { get; private set; }

    // How many times text was copied with the mouse
    public int MouseCopies { get; private set; }

    public int StepIndex { get; private set; }

    public int TotalSteps { get; private set; }

    public string ScreenTitle { get; private set; } = string.Empty;

    internal IReadOnlyList<string> StepTitles { get; set; } = [];

    internal SidebarModel CurrentSidebar => _sidebar;

    // Width the main pane gives its content, for screens that wrap text
    // themselves (log viewers)
    public static int MainContentWidth
    {
        get
        {
            var width = AnsiConsole.Profile.Width;
            var column = width < MinFullWidth ? width : width - SidebarWidth - 1;

            return Math.Max(12, Math.Min(MaxContentMeasure, column - 2 - 2 * MainPadding - MainContentInset));
        }
    }

    // Whether a page with two columns has room for both, for screens that show less in one
    public static bool HasTwoColumns
    {
        get
        {
            var width = AnsiConsole.Profile.Width;

            return width >= MinFullWidth && SideBySide.Fits(width - SidebarWidth - 1 - 2 - 2 * MainPadding - MainContentInset);
        }
    }

    private bool UseLive => EnableLive && AnsiConsole.Profile.Capabilities.Interactive;

    public void RunAll(IReadOnlyList<(string Title, Func<Shell, ScreenOutcome> Screen)> screens)
    {
        StepTitles = screens.Select(screen => screen.Title).ToArray();

        try
        {
            if (!UseLive)
            {
                WalkScreens(screens);
            }
            else if (AnsiConsole.Profile.Capabilities.AlternateBuffer)
            {
                // The alternate screen gives the frame the whole canvas: resizes
                // cannot corrupt scrollback and exit restores the terminal
                AnsiConsole.AlternateScreen(() => RunLive(screens));
            }
            else
            {
                RunLive(screens);
            }
        }
        catch (ShellAbortException)
        {
            // Graceful unwind; cleanup already ran through OnAbort
        }
        catch (OperationCanceledException) when (Context.Cancellation.IsCancellationRequested)
        {
            Context.ShouldAbort = true;
        }
        finally
        {
            StopFrameTimer();
        }
    }

    private void RunLive(IReadOnlyList<(string Title, Func<Shell, ScreenOutcome> Screen)> screens)
    {
        var painter = new FramePainter(AnsiConsole.Console);

        AnsiConsole.Cursor.Hide();

        try
        {
            PlaySplash(painter);

            // Only now, so nothing that is found during the splash draws a page over it
            lock (_frameGate) _painter = painter;

            _keys.Enabled = AnsiConsole.Profile.Capabilities.Ansi;
            AnsiConsole.Console.WriteAnsi(MouseOn);
            using var suspension = new Suspension(Suspend, Resume);
            StartFrameTimer();
            WalkScreens(screens);
        }
        finally
        {
            // Stopping the timer hands on an error from drawing, which must not keep the terminal as it is
            try
            {
                StopFrameTimer();
            }
            finally
            {
                lock (_frameGate) _painter = null;
                _keys.Enabled = false;
                AnsiConsole.Console.WriteAnsi(MouseOff);
                AnsiConsole.Cursor.Show();
            }
        }
    }

    // Ctrl+Z: the shell the user gets back must not receive mouse reports
    private void Suspend()
    {
        lock (_frameGate) AnsiConsole.Console.WriteAnsi(MouseOff);
    }

    // Back from Ctrl+Z, with whatever was typed in the meantime on the screen
    private void Resume()
    {
        lock (_frameGate)
        {
            if (_painter is null) return;

            AnsiConsole.Console.WriteAnsi(MouseOn);
            _painter.Forget();
            Draw();
        }
    }

    // The splash owns the whole window until a key is pressed. A key then
    // plays the build backwards, quicker than it was built, from wherever it
    // had got to, so the map folds away into the wizard instead of being cut
    // off. A second key skips the rest. It is left out where it could not
    // look right: small, colorless or non-Unicode terminals.
    private void PlaySplash(FramePainter painter)
    {
        if (!ShowSplash || !SplashFits()) return;

        var clock = Stopwatch.StartNew();
        var painted = (Width: 0, Height: 0, Settled: false);

        while (SplashFits())
        {
            var elapsed = clock.Elapsed.TotalSeconds;
            var frame = (Width: AnsiConsole.Profile.Width, Height: AnsiConsole.Profile.Height, Settled: elapsed >= CityScene.Duration);

            // A settled scene is repainted only when the window changes size
            if (frame != painted)
            {
                PaintSplash(painter, elapsed);
                painted = frame.Settled ? frame : default;
            }

            if (Keys.Poll() is { } key)
            {
                AbortOnCtrlC(key);
                UnwindSplash(painter, Math.Min(elapsed, CityScene.Duration));

                return;
            }

            Thread.Sleep(elapsed < CityScene.Duration ? 33 : 120);
        }
    }

    private void UnwindSplash(FramePainter painter, double from)
    {
        var duration = SplashUnwindSeconds * from / CityScene.Duration;
        var clock = Stopwatch.StartNew();

        while (SplashFits())
        {
            var progress = Math.Min(1, clock.Elapsed.TotalSeconds / Math.Max(0.001, duration));

            // Eased at both ends so the fold starts and lands gently
            var eased = progress * progress * (3 - 2 * progress);

            PaintSplash(painter, from * (1 - eased));

            if (progress >= 1) return;

            if (Keys.Poll() is { } key)
            {
                AbortOnCtrlC(key);

                return;
            }

            Thread.Sleep(33);
        }
    }

    private static void PaintSplash(FramePainter painter, double elapsed)
    {
        var window = (AnsiConsole.Profile.Width, AnsiConsole.Profile.Height);
        var splash = new Rows(
            new CityScene { Height = window.Height - 2, Splash = true, Elapsed = elapsed },
            SplashPrompt(elapsed));

        painter.Paint(SegmentLines.Render(splash, window.Width), window);
    }

    // Ctrl+C keeps its meaning during the splash: it aborts and never returns
    private void AbortOnCtrlC(ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
        {
            HandleGlobalKey(key);
        }
    }

    private static bool SplashFits()
    {
        var profile = AnsiConsole.Profile;

        return profile.Capabilities.Unicode &&
               profile.Capabilities.ColorSystem != ColorSystem.NoColors &&
               profile.Width >= CityPlan.MinSplashWidth &&
               profile.Height - 2 >= CityPlan.MinSplashHeight;
    }

    private static IRenderable SplashPrompt(double elapsed)
    {
        if (elapsed < CityScene.Duration) return new Text(string.Empty);

        return new Markup($"{Ui.Muted("press")} [bold {Theme.Active.Ac}]any key[/] {Ui.Muted("to begin")}").Centered();
    }

    // Back steps to the previous screen; at the first screen it re-renders.
    // Abort leaves the walk immediately.
    private void WalkScreens(IReadOnlyList<(string Title, Func<Shell, ScreenOutcome> Screen)> screens)
    {
        TotalSteps = screens.Count;

        var movingBack = false;

        for (var i = 0; i < screens.Count;)
        {
            var (title, screen) = screens[i];

            lock (_frameGate)
            {
                StepIndex = i + 1;
                ScreenTitle = title;
                _scroll = 0;
            }

            // An Esc a screen left unconsumed must not send the next one back
            _escapeRequested = false;

            SetMain(new Text(string.Empty));

            switch (screen(this))
            {
                case ScreenOutcome.Abort:
                    Context.ShouldAbort = true;
                    return;
                case ScreenOutcome.Back when i > 0:
                    movingBack = true;
                    i -= 1;
                    break;
                case ScreenOutcome.Skip when movingBack && i > 0:
                    i -= 1;
                    break;
                case ScreenOutcome.Skip:
                    i += 1;
                    break;
                default:
                    movingBack = false;
                    i += 1;
                    break;
            }
        }

        Context.Completed = true;
    }

    // Replaces the main pane. Hints describe the keys the screen listens to;
    // null means the usual Enter/Esc pair. Content taller than the window is
    // anchored to its end (where inputs live) unless readFromTop is set.
    public void SetMain(IRenderable renderable, IReadOnlyList<KeyHint>? hints = null, bool readFromTop = false)
    {
        SetMain(() => renderable, hints, readFromTop);
    }

    // Builder form: the page is rebuilt when the look changes, so colors baked
    // into its markup follow the new theme while the screen waits for a key
    // An animated page is rebuilt on every frame tick, so wall-clock glyphs
    // keep moving while the screen's thread is blocked on slow work. Its
    // builder runs off that thread and must only read captured snapshots.
    public void SetMain(Func<IRenderable> build, IReadOnlyList<KeyHint>? hints = null, bool readFromTop = false,
        bool animated = false)
    {
        lock (_frameGate)
        {
            if (readFromTop != _readFromTop)
            {
                _scroll = 0;
            }

            _mainBuilder = build;
            _mainContent = build();
            _animateMain = animated;
            _hints = hints ?? DefaultHints;
            _readFromTop = readFromTop;
            Refresh();

            if (!UseLive)
            {
                // Dry mode: emit the composed frame so output is observable
                AnsiConsole.Write(_mainPanel);
            }
        }
    }

    public void SetSidebar(SidebarModel model)
    {
        lock (_frameGate)
        {
            _sidebar = model;
            Refresh();
        }
    }

    public void UpdateSidebarStats(Action<List<SidebarStat>> mutate)
    {
        lock (_frameGate)
        {
            mutate(_sidebar.Stats);
            Refresh();
        }
    }

    // Hands the header and the sidebar to a tool until the returned task is disposed
    public ShellTask BeginTask(string title, IReadOnlyList<string> steps) => new(this, title, steps);

    internal ShellProgress CaptureProgress()
    {
        lock (_frameGate)
        {
            return new ShellProgress
            {
                Steps = StepTitles,
                StepIndex = StepIndex,
                ScreenTitle = ScreenTitle,
                FrameTitle = _frameTitle,
                Sidebar = _sidebar,
            };
        }
    }

    internal void ShowProgress(ShellProgress progress)
    {
        lock (_frameGate)
        {
            // A look that could not be saved is still worth knowing after the switch
            progress.Sidebar.SaveWarning = _sidebar.SaveWarning;

            StepTitles = progress.Steps;
            TotalSteps = progress.Steps.Count;
            StepIndex = progress.StepIndex;
            ScreenTitle = progress.ScreenTitle;
            _frameTitle = progress.FrameTitle;
            _sidebar = progress.Sidebar;
            Refresh();
        }
    }

    // Shows the current state. While more keys are waiting the frame would be
    // outdated at once, so it is left to the last key or the frame timer.
    public void Refresh()
    {
        lock (_frameGate)
        {
            if (_painter is not null && _keys.Waiting)
            {
                _stale = true;

                return;
            }

            Draw();
        }
    }

    // For something on the page that changes by itself once, after this long
    public void RefreshAfter(TimeSpan delay)
    {
        lock (_frameGate)
        {
            _refreshAt = Stopwatch.GetTimestamp() + (long)(delay.TotalSeconds * Stopwatch.Frequency);
        }
    }

    private void Draw()
    {
        ComposeFrame();
        _painter?.Paint(FrameLines(), _window);
    }

    // Returns true when the key was consumed as a global command; the caller
    // then redraws its page so the change shows
    public bool HandleGlobalKey(ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
        {
            AbortRequested = true;
            Context.ShouldAbort = true;
            Context.Cancellation.Cancel();
            OnAbort?.Invoke();
            throw ShellAbortException.Instance;
        }

        ClearSelection();

        if (key.Key is ConsoleKey.PageUp or ConsoleKey.PageDown && Scroll(key.Key == ConsoleKey.PageDown))
        {
            return true;
        }

        if (GlobalsSuppressed)
        {
            return false;
        }

        if (key.Key == ConsoleKey.T)
        {
            CycleTheme();

            return true;
        }

        return false;
    }

    public T RunResponsive<T>(Func<T> operation, Action? onTick = null)
    {
        var work = Task.Run(operation);
        ExceptionDispatchInfo? inputFailure = null;

        try
        {
            while (!work.IsCompleted)
            {
                var key = Keys.Poll();

                if (key.HasValue) HandleGlobalKey(key.Value);

                onTick?.Invoke();
                Task.WaitAny([work], 50);
            }
        }
        catch (Exception error)
        {
            inputFailure = ExceptionDispatchInfo.Capture(error);
            Context.Cancellation.Cancel();
        }

        T result = default!;

        try
        {
            result = work.GetAwaiter().GetResult();
        }
        catch when (inputFailure is not null)
        {
            // Drain the worker before the input exception unwinds the terminal.
        }

        inputFailure?.Throw();
        Context.Cancellation.Token.ThrowIfCancellationRequested();
        onTick?.Invoke();

        return result;
    }

    // Widgets signal Esc; screens consume it to step back one screen
    public void SignalEscape() => _escapeRequested = true;

    public bool TakeEscape()
    {
        var taken = _escapeRequested;

        _escapeRequested = false;

        return taken;
    }

    // Content starts at a constant inset derived from the geometry alone, so
    // it is identical on every screen. The right padding enforces the measure.
    internal static (IRenderable Renderable, int LeftPad, int RightPad) FixedInset(
        IRenderable content,
        int availableWidth,
        int inset,
        int maxMeasure)
    {
        var rightPad = Math.Max(0, availableWidth - inset - maxMeasure);
        var renderable = new Padder(content, new Padding(inset, 0, rightPad, 0));

        return (renderable, inset, rightPad);
    }

    // Returns the key that a turn of the wheel stands for on a page with nothing to scroll, as
    // terminals themselves do for full-screen programs
    private ConsoleKeyInfo? OnMouse(MouseInput mouse)
    {
        lock (_frameGate)
        {
            switch (mouse.Kind)
            {
                case MouseKind.WheelUp or MouseKind.WheelDown:
                    var down = mouse.Kind == MouseKind.WheelDown;

                    if (Scroll(down, WheelStep)) return null;

                    return new ConsoleKeyInfo('\0', down ? ConsoleKey.DownArrow : ConsoleKey.UpArrow, false, false, false);
                case MouseKind.Press:
                    ClearSelection();

                    if (IsOnContent(mouse)) _selection = StartSelection(mouse);

                    break;
                case MouseKind.Drag when _selection is not null:
                    _selection = _selection with { Focus = PositionOf(mouse, _selection.Area) };
                    Refresh();

                    break;
                case MouseKind.Release when _selection is not null:
                    CopySelection();

                    break;
            }

            return null;
        }
    }

    private bool IsOnContent(MouseInput mouse)
    {
        var width = _sidePanel is null ? _window.Width : _window.Width - SidebarWidth - 1;
        var row = mouse.Row - RowsAboveContent;

        return mouse.Column > 0 && mouse.Column < width - 1 && row >= 0 && row < _contentRows;
    }

    private TextSelection StartSelection(MouseInput mouse)
    {
        var innerWidth = _window.Width - (_sidePanel is null ? 0 : SidebarWidth + 1) - 2 - 2 * MainPadding;
        var contentWidth = Math.Min(innerWidth - MainContentInset, Measure(innerWidth));
        var areas = _mainContent is SideBySide page ? page.Areas(contentWidth, MainContentInset) : [TextArea.Page];
        var (line, column) = PositionOf(mouse, TextArea.Page);

        // The last one that starts before the mouse, so the gap between two columns belongs to the left one
        var area = areas.Last(area => line >= area.FirstLine && (column >= area.FirstColumn || area.FirstColumn == MainContentInset));

        return new TextSelection { Anchor = PositionOf(mouse, area), Area = area };
    }

    // The place in the page's text, kept within the area and what the window shows of it
    private (int Line, int Column) PositionOf(MouseInput mouse, TextArea area)
    {
        var line = _firstLine + mouse.Row - RowsAboveContent;
        var first = Math.Max(_firstLine, area.FirstLine);
        var last = Math.Min(Math.Min(_firstLine + _contentRows, _lines.Count), area.EndLine) - 1;

        if (line < first) return (first, area.FirstColumn);
        if (line > last) return (last, int.MaxValue - 1);

        return (line, Math.Max(area.FirstColumn, mouse.Column - 1 - MainPadding));
    }

    private void CopySelection()
    {
        if (_selection?.Focus is null)
        {
            _selection = null;

            return;
        }

        var (unwrapped, _, _) = FixedInset(_mainContent, UnwrappedWidth, MainContentInset, UnwrappedWidth);
        var text = _selection.Text(_lines, SegmentLines.Render(unwrapped, UnwrappedWidth));

        if (text.Length == 0)
        {
            ClearSelection();

            return;
        }

        TerminalClipboard.Copy(text);
        MouseCopies++;
        _copiedAt = Stopwatch.GetTimestamp();
        Refresh();
    }

    private void ClearSelection()
    {
        lock (_frameGate)
        {
            if (_selection?.Focus is not null) _stale = true;

            _selection = null;
            _copiedAt = null;
        }
    }

    // False when the page fits and there is nothing to scroll
    private bool Scroll(bool forward, int? rows = null)
    {
        lock (_frameGate)
        {
            // What can be scrolled is only known for a page that was laid out
            var unpainted = _stale;

            if (unpainted) ComposeFrame();

            if (!_mainOverflows)
            {
                // Laying the page out did not show it
                _stale = unpainted;

                return false;
            }

            var step = rows ?? Math.Max(1, _scrollPage - 1);

            // The offset counts away from the anchor, so "forward" means
            // toward it only when reading from the bottom
            _scroll += forward == _readFromTop ? step : -step;
            _scroll = Math.Max(0, _scroll);
            Refresh();

            return true;
        }
    }

    private void CycleTheme()
    {
        lock (_frameGate)
        {
            var next = Themes.After(Theme.Active);

            Theme.Use(next);

            var saved = ThemeSaver?.Invoke(next.Id) ?? UiPreferencesStore.Save(next.Id);

            _sidebar.SaveWarning = saved ? null : "Look not saved; resets on next start";

            if (_mainBuilder is not null)
            {
                _mainContent = _mainBuilder();
            }

            Refresh();
        }
    }

    // Frames are painted on explicit Refresh() and ReadKey never sees resizes;
    // this timer covers what happens without a key. Screens stay stateless:
    // animated glyphs derive from wall-clock time, not from ticks raised here.
    private void StartFrameTimer()
    {
        if (_frameTimerCts is not null) return;

        _frameTimerCts = new CancellationTokenSource();

        var token = _frameTimerCts.Token;

        _frameTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(120));

            try
            {
                while (await timer.WaitForNextTickAsync(token))
                {
                    lock (_frameGate) RefreshIfNeeded();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The timer stops when the frame closes
            }
        }, token);
    }

    private void StopFrameTimer()
    {
        var cancellation = _frameTimerCts;
        var frameTask = _frameTask;
        _frameTimerCts = null;
        _frameTask = null;
        cancellation?.Cancel();

        try
        {
            frameTask?.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // Cancelled before the loop started; nothing was painted
        }
        finally
        {
            cancellation?.Dispose();
        }
    }

    // Draws only with a reason to. A page that changes without a key has to
    // say so: SetMain's animated, RefreshAfter() or its own Refresh().
    private void RefreshIfNeeded()
    {
        if (_painter is null) return;

        var resized = _painter.WindowChanged;
        var due = _refreshAt is { } at && Stopwatch.GetTimestamp() >= at;

        // The highlight and the notice go together, a moment after copying
        if (_copiedAt is { } copied && Stopwatch.GetElapsedTime(copied) >= CopiedNotice) ClearSelection();

        // A window dragged smaller and back between two ticks has lost cells
        // without its size showing it, so the tick after a resize paints again
        if (resized || _resizing) _painter.Forget();

        if (!resized && !_resizing && !due && !_animateMain && !_stale) return;

        _resizing = resized;

        if (due) _refreshAt = null;

        if (_animateMain && _mainBuilder is not null) _mainContent = _mainBuilder();

        Draw();
    }

    // Pure layout update; repainting happens only through Refresh() or
    // SetMain(), never here
    private void ComposeFrame()
    {
        var width = AnsiConsole.Profile.Width;
        var height = AnsiConsole.Profile.Height;
        // One row stays blank above the frame
        var rows = Math.Max(8, height - 1);
        var narrow = width < MinFullWidth;
        var mainWidth = narrow ? width : width - SidebarWidth - 1;

        _stale = false;
        _window = (width, height);
        _mainPanel = BuildMainPanel(mainWidth, rows);
        _sidePanel = null;

        if (!narrow)
        {
            var sidebarInner = SidebarWidth - 2 - 2 * SidebarPadding;
            var sidebar = SidebarView.Build(_sidebar, Context, StepTitles, StepIndex, sidebarInner, rows - 2);

            var frameTitle = $"[bold]{Markup.Escape(_frameTitle)}[/]";

            _sidePanel = Frame(sidebar, frameTitle, SidebarWidth, SidebarPadding);
        }
    }

    // Both panes have a fixed width, so their lines are joined directly; a
    // Spectre layout would draw each of them again only to measure it
    private List<SegmentLine> FrameLines()
    {
        var mainWidth = _sidePanel is null ? _window.Width : _window.Width - SidebarWidth - 1;
        var main = SegmentLines.Render(_mainPanel, mainWidth);
        var side = _sidePanel is null ? [] : SegmentLines.Render(_sidePanel, SidebarWidth);
        var lines = new List<SegmentLine> { new() };

        for (var row = 0; row < Math.Max(main.Count, side.Count); row++)
        {
            var line = new SegmentLine();

            if (row < main.Count) line.AddRange(main[row]);

            if (row < side.Count)
            {
                line.Add(new Segment(new string(' ', mainWidth + 1 - line.CellCount())));
                line.AddRange(side[row]);
            }

            lines.Add(line);
        }

        return lines;
    }

    private IRenderable BuildMainPanel(int columnWidth, int totalRows)
    {
        var innerWidth = Math.Max(8, columnWidth - 2 - 2 * MainPadding);
        var innerRows = Math.Max(3, totalRows - 2);
        var (content, _, _) = FixedInset(_mainContent, innerWidth, MainContentInset, Measure(innerWidth));
        var lines = SegmentLines.Render(content, innerWidth);
        var hints = new List<KeyHint>(_hints);
        var footer = Footer(hints, innerWidth);
        var available = innerRows - footer.Count;

        // Only a live window has a height to respect; dry output prints the
        // whole page so nothing is lost when stdout is not a terminal
        _mainOverflows = UseLive && lines.Count > available;
        _lines = lines;

        if (_selection is not null) lines = _selection.Highlight(lines, Theme.Active.FilledStyle);

        if (_mainOverflows)
        {
            hints.Add(new KeyHint("PgUp/PgDn", "scroll"));
            footer = Footer(hints, innerWidth);
            available = innerRows - footer.Count;
            available = Math.Max(3, available);
            lines = Viewport(lines, available, innerWidth);
        }
        else
        {
            _firstLine = 0;
        }

        _contentRows = available;

        var parts = new List<IRenderable> { new SegmentLines(lines) };

        for (var i = lines.Count + footer.Count; i < innerRows; i++)
        {
            parts.Add(new Text(string.Empty));
        }

        parts.Add(new SegmentLines(footer));

        return Frame(new Rows(parts), Header(), columnWidth, MainPadding);
    }

    // Only a page with two columns goes past the readable width of one
    private int Measure(int innerWidth) =>
        _mainContent is SideBySide && SideBySide.Fits(innerWidth - MainContentInset) ? SideBySide.MaxWidth : MaxContentMeasure;

    private List<SegmentLine> Viewport(List<SegmentLine> lines, int rows, int width)
    {
        // A tiny window keeps three rows even for a page that has fewer
        var lastFirst = Math.Max(0, lines.Count - rows);
        _scroll = Math.Clamp(_scroll, 0, lastFirst);
        _scrollPage = rows;

        var first = _readFromTop ? _scroll : lastFirst - _scroll;
        var view = lines.Skip(first).Take(rows).ToList();
        _firstLine = first;

        if (first > 0)
        {
            view[0] = Marker("↑ more above", width);
        }

        if (first + rows < lines.Count)
        {
            view[^1] = Marker("↓ more below", width);
        }

        return view;
    }

    private static SegmentLine Marker(string text, int width)
    {
        var (line, _, _) = FixedInset(new Markup(Ui.Muted(text)), width, MainContentInset, MaxContentMeasure);

        return SegmentLines.Render(line, width)[0];
    }

    private List<SegmentLine> Footer(IEnumerable<KeyHint> hints, int width)
    {
        var all = hints.ToList();

        if (!GlobalsSuppressed)
        {
            all.Add(new KeyHint("T", "look"));
        }

        all.Add(new KeyHint("Ctrl+C", "quit"));

        // Wrapped by hand so a key never lands on a different line than its action
        var lines = new List<string> { string.Empty };
        var lineWidth = 0;

        foreach (var hint in all)
        {
            var cells = hint.Key.GetCellWidth() + 1 + hint.Action.GetCellWidth();
            var markup = $"[bold {Theme.Active.Ac}]{Markup.Escape(hint.Key)}[/] {Ui.Muted(hint.Action)}";

            if (lineWidth > 0 && lineWidth + 3 + cells > width)
            {
                lines.Add(string.Empty);
                lineWidth = 0;
            }

            if (lineWidth > 0)
            {
                lines[^1] += "   ";
                lineWidth += 3;
            }

            lines[^1] += markup;
            lineWidth += cells;
        }

        return SegmentLines.Render(new Rows(new Rule().RuleStyle(Theme.Active.BorderStyle), new Markup(string.Join("\n", lines))), width);
    }

    private string Header()
    {
        // In the frame, so nothing on the page moves. A terminal that does not take the text says nothing.
        var copied = _copiedAt is null ? string.Empty : $"  {Ui.Success("✓ Copied")} {Ui.Muted("· nothing to paste? use Shift+drag")}";

        // The terminal's own text color, which suits its background whether it is dark or light
        var title = $"[bold]{Markup.Escape(ScreenTitle)}[/]";

        if (TotalSteps == 0)
        {
            return title + copied;
        }

        var done = new string('█', StepIndex);
        var left = new string('░', TotalSteps - StepIndex);

        return $"[{Theme.Active.Ac}]{done}[/][{Theme.Active.Bo}]{left}[/]  {title}  {Ui.Muted($"{StepIndex}/{TotalSteps}")}{copied}";
    }

    private static Panel Frame(IRenderable content, string header, int width, int padding)
    {
        return new Panel(content)
        {
            Header = new PanelHeader($" {header} "),
            Border = BoxBorder.Rounded,
            BorderStyle = Theme.Active.BorderStyle,
            Padding = new Padding(padding, 0, padding, 0),
            Expand = true,
            Width = width,
        };
    }

    public void Dispose()
    {
        StopFrameTimer();
    }
}
