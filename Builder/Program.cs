global using Spectre.Console;
using Builder.Preferences;
using Builder.UI.Theming;
using Builder.Workflow;

Theme.Use(Themes.Resolve(UiPreferencesStore.Load()));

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

    flow.ExecuteFlow();

    if (flow.Context.Cancellation.IsCancellationRequested)
    {
        AnsiConsole.MarkupLine("[yellow]Installation cancelled. Existing services and data were preserved.[/]");

        return 130;
    }

    return flow.Context.Completed && !flow.Context.ShouldAbort ? 0 : 1;
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
    flow.Context.Cancellation.Dispose();
}
