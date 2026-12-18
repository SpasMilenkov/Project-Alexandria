namespace Builder.Updates.Models;

// How far an update got, which decides what can be done after an interruption.
public enum UpdatePhase
{
    // The old version runs. Nothing it uses has changed.
    Preparing,

    // Alexandria is stopped. The old version can be put back.
    Switching,

    // The old version is being put back.
    GoingBack,

    // Its data and settings are back, so it only has to be started. Copying them again would lose
    // what was saved since.
    Restored,

    // The new version is open or about to be, so nothing is put back any more.
    Opening,

    Finished,
}
