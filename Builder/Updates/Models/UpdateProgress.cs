using System.Diagnostics;

namespace Builder.Updates.Models;

// Where an update tells what it is doing.
public sealed class UpdateProgress
{
    public Action<UpdateStage>? OnStage { get; init; }
    public Action<string>? OnOutput { get; init; }

    public void Stage(UpdateStage stage) => Tell(() => OnStage?.Invoke(stage));

    public void Output(string line) => Tell(() => OnOutput?.Invoke(line));

    // A closed terminal or a full disk for the log must not end the update halfway.
    private static void Tell(Action tell)
    {
        try
        {
            tell();
        }
        catch (IOException error)
        {
            Trace.TraceWarning("The update's progress could not be shown: " + error.Message);
        }
    }
}
