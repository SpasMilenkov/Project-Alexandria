global using Spectre.Console;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Builder.Configuration;
using Builder.Preferences;
using Builder.UI.Theming;
using Builder.Workflow;

// Before anything touches the terminal, so the release script and scripts can read it plainly
if (args is ["--version"])
{
    Console.WriteLine(BuilderVersion.SourceCommit is { } commit ? $"{BuilderVersion.Current} {commit}" : BuilderVersion.Current);

    return 0;
}

// A saved look wins; until there is one, the look follows the terminal's background
var savedLook = UiPreferencesStore.Load();

Theme.Use(savedLook is null ? Themes.DefaultFor(TerminalBackground.IsLight()) : Themes.Resolve(savedLook));

// A plain launch opens on the city; --settings repairs go straight to work
var flow = new MainFlow { ShowSplash = args.Length == 0 };

try
{
    if (!InstallerArguments.Apply(args, flow.Context))
    {
        Console.WriteLine(InstallerArguments.Usage);
        flow.Context.Cancellation.Dispose();
        return 0;
    }
}
catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException or FormatException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(ex.Message);
    flow.Context.Cancellation.Dispose();
    return 2;
}

ConsoleCancelEventHandler cancelHandler = (_, e) =>
{
    e.Cancel = true;
    flow.Cancel();
};

Console.CancelKeyPress += cancelHandler;

// A closed terminal or a shutdown cancels like Ctrl+C, so running work can still put things back.
var terminalClosed = false;
Action<PosixSignalContext> signalHandler = signal =>
{
    signal.Cancel = true;
    terminalClosed |= signal.Signal == PosixSignal.SIGHUP;
    flow.Cancel();
};
var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, signalHandler);
var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signalHandler);

try
{
    if (flow.Context.DiagnoseGpu)
    {
        try
        {
            return flow.DiagnoseVideoGpu(Console.Out);
        }
        catch (OperationCanceledException) when (flow.Context.Cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("GPU check cancelled.");

            return 130;
        }
    }

    if (flow.Context.Backup is { } backup)
    {
        try
        {
            return flow.BackUpDatabase(backup, Console.Out, Console.Error);
        }
        catch (OperationCanceledException) when (flow.Context.Cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("Backup cancelled. Nothing was saved.");

            return 130;
        }
    }

    if (flow.Context.Upgrade is { } upgrade)
    {
        try
        {
            return flow.UpgradeDatabase(upgrade, Console.Out, Console.Error);
        }
        catch (OperationCanceledException) when (flow.Context.Cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("Upgrade cancelled. The previous database is running again.");

            return 130;
        }
    }

    flow.ExecuteFlow();

    if (flow.Context.Cancellation.IsCancellationRequested)
    {
        var message = flow.Context.CancelledMessage ?? "Installation cancelled. Existing services and data were preserved.";
        AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(message)}[/]");

        return 130;
    }

    if (flow.Context.Handover is { } handover) return handover.Run(Console.Error);

    return flow.Context.Completed && !flow.Context.ShouldAbort ? 0 : 1;
}
catch (IOException error) when (terminalClosed)
{
    // The work has ended by now, and only its last message had nowhere to go.
    Trace.TraceWarning("The result could not be shown: " + error.Message);

    return 129;
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
    hangUp.Dispose();
    terminate.Dispose();
    flow.Context.Cancellation.Dispose();
}
