using Builder.Backups.PgBackRest;
using Builder.Updates.Models;

namespace Builder.Updates;

public static class UpdateText
{
    public const string NoRelease =
        "This Builder cannot update, because it was not downloaded as a release or its Source folder is missing. " +
        "Download the newest release, unpack it and run the update from there.";

    public const string NothingChanged = "Nothing was changed.";

    // Messages from the system end with a full stop or without one.
    public static string Sentence(string message) => message.TrimEnd('.', ' ') + ".";

    public const string NotABuilderInstallation =
        "This Alexandria was not set up with the Builder, so the Builder cannot update it.";

    public const string SettleFirst =
        "The last update of this Alexandria was cut off. Choose \"Update Alexandria\" on the welcome screen first, to finish it or to put the previous version back.";

    // Shown before the copies from the update replace the data.
    public static IReadOnlyList<string> LostByGoingBack(UpdateRecord record) =>
    [
        $"The database comes back as it was when the update of {PgBackRestText.When(record.StartedAt)} closed Alexandria.",
        "If Alexandria was started by hand and used since then, everything saved after that is lost. In that case choose \"Go back\" here and back up the database first.",
    ];

    public static string Describe(UpdateStage stage) => stage switch
    {
        UpdateStage.Copying => "Copy the new version",
        UpdateStage.BackingUp => "Back up the database",
        UpdateStage.Building => "Build the new version",
        UpdateStage.Stopping => "Stop Alexandria",
        UpdateStage.Keeping => "Keep a copy of the data and settings",
        UpdateStage.Storage => "Start storage and messaging",
        UpdateStage.Server => "Start the server and prepare the database",
        UpdateStage.Services => "Start and check the other services",
        UpdateStage.Opening => "Open Alexandria",
        _ => "Go back to the previous version",
    };

    public static string Interrupted(UpdateRecord record) => record.Phase switch
    {
        UpdatePhase.Preparing => $"The update to {record.To} was cut off before anything was stopped. {record.From} is still installed.",
        UpdatePhase.Opening => $"The update to {record.To} was cut off while it was opening. It only has to be finished.",
        UpdatePhase.Restored => $"{record.From} has its data and settings back, but it was not started completely.",
        _ => $"The update to {record.To} was cut off. {record.From} can be put back with its data from before the update.",
    };

    public static string Notice(UpdateRecord record) => Interrupted(record) + " Choose \"Update Alexandria\" to continue.";

    public static string Databases(int changes) => changes switch
    {
        0 => "Its structure stays the same",
        1 => "1 change to its structure",
        _ => $"{changes} changes to its structure",
    };
}
