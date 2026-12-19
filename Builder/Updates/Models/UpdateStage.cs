namespace Builder.Updates.Models;

public enum UpdateStage
{
    Copying,
    BackingUp,
    Building,
    Stopping,
    Keeping,
    Storage,
    Server,
    Services,
    Opening,

    // Only reached when something failed before the new version opened.
    GoingBack,
}
