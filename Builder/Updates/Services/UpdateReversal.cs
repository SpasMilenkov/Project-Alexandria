using System.Diagnostics;
using Builder.Deployment;
using Builder.Docker;
using Builder.Updates.Models;
using Builder.Workflow;

namespace Builder.Updates.Services;

// Puts the version back that ran before an update. Works from the record alone, so a later run of the
// Builder can do it too. Every step is tried even when one fails, and none can be cancelled.
public sealed class UpdateReversal(IDockerService docker, IUpdateDocker update, UpdateBackups backups)
{
    // For an update that had not stopped anything yet.
    public void Undo(string settingsFolder, UpdateRecord record)
    {
        var folder = new UpdateFolder(settingsFolder);
        var problems = new List<string>();

        docker.UseComposeFiles(null);
        GiveNamesBack(record, problems);

        if (record.SchedulePaused) Try(() => backups.ResumeSchedule(record.Project), problems);

        Try(() => UpdateFolder.Remove(folder.Staged), problems);

        if (problems.Count > 0)
        {
            throw new UpdateException($"{record.From} keeps running, but not everything the update prepared could be taken back: {string.Join(" ", problems)}");
        }

        Forget(folder, record);
    }

    public void GoBack(string settingsFolder, UpdateRecord record, UpdateProgress progress)
    {
        var folder = new UpdateFolder(settingsFolder);
        var problems = new List<string>();
        progress.Stage(UpdateStage.GoingBack);
        docker.UseComposeFiles(null);

        if (record.Phase != UpdatePhase.Restored) Restore(folder, settingsFolder, record, progress.Output, problems);

        // Opening it on data that was not put back completely could damage it further.
        if (problems.Count == 0)
        {
            Step($"Starting {record.From}", () => Start(settingsFolder, progress.Output), progress.Output, problems);

            if (record.SchedulePaused) Try(() => backups.ResumeSchedule(record.Project), problems);
        }

        if (problems.Count > 0)
        {
            var copies = record.Kept
                ? $" Your data from before the update is in the volumes {string.Join(" and ", record.Volumes.Select(volume => volume.KeptAs))}, " +
                  $"and the settings are in {folder.PreviousSettings}."
                : string.Empty;

            throw new UpdateException($"Going back to {record.From} did not fully work: {string.Join(" ", problems)}{copies} " +
                                      "Open the update again to repeat it.");
        }

        RemoveCopies(record, problems);
        Try(() => UpdateFolder.Remove(folder.PreviousSettings), problems);
        Try(() => UpdateFolder.Remove(folder.Staged), problems);

        if (problems.Count > 0) progress.Output("Some copies could not be removed: " + string.Join(" ", problems));

        Forget(folder, record);
    }

    // Leaves everything as the old version had it, and that on record.
    private void Restore(UpdateFolder folder, string settingsFolder, UpdateRecord record, Action<string> output, List<string> problems)
    {
        // What goes wrong without putting the old version at risk, such as a disk too full for the record.
        var harmless = new List<string>();
        Try(() => folder.Save(record with { Phase = UpdatePhase.GoingBack }), harmless);

        if (record.Kept)
        {
            Step("Stopping the new version", () => Stop(update, record.Project, CancellationToken.None), output, problems);

            // A volume must not be replaced while something could still write to it.
            if (problems.Count == 0)
            {
                foreach (var volume in record.Volumes)
                {
                    Step($"Putting {volume.Name} back", () => update.CopyVolume(record.HelperImage, volume.KeptAs, volume.Name, CancellationToken.None),
                        output, problems);
                }

                Step("Putting the settings back", () => SettingsFiles.PutBack(folder.PreviousSettings, settingsFolder), output, problems);
            }

            Step("Removing what the new version added", () => update.RemoveContainers(
                update.ReadContainers(record.Project, CancellationToken.None).Where(container => !record.Services.Contains(container.Service))
                    .Select(container => container.Id).ToArray(), CancellationToken.None), output, problems);
        }
        else
        {
            // Nothing was changed yet, and half a copy must not be put back. It goes before the old
            // version starts, because it may be what filled the disk.
            Step("Waiting for the services to stop", () => Stop(update, record.Project, CancellationToken.None), output, harmless);
            RemoveCopies(record, harmless);
        }

        GiveNamesBack(record, problems);

        // Started without this on record, the old version would lose what it saved since when the
        // step is repeated. Without a complete copy a repeat replaces nothing.
        if (problems.Count == 0) Try(() => folder.Save(record with { Phase = UpdatePhase.Restored }), record.Kept ? problems : harmless);

        if (harmless.Count > 0) output("Going on without what did not work: " + string.Join(" ", harmless));
    }

    private void RemoveCopies(UpdateRecord record, List<string> problems)
    {
        foreach (var volume in record.Volumes)
        {
            Try(() => update.RemoveVolume(volume.KeptAs, CancellationToken.None), problems);
        }
    }

    // In the order that loses nothing: visitors, then the apps, then the data.
    internal static void Stop(IUpdateDocker update, string project, CancellationToken cancellationToken)
    {
        foreach (var group in update.ReadContainers(project, cancellationToken).GroupBy(container => StackServices.StopOrder(container.Service))
                     .OrderBy(group => group.Key))
        {
            update.Stop(group.Select(container => container.Id).ToArray(), cancellationToken);
        }
    }

    private void Start(string settingsFolder, Action<string> output)
    {
        docker.Configure(InstallationLoader.ReadSaved(settingsFolder), CancellationToken.None);
        docker.UseOwnSession(true);

        try
        {
            DeploymentSteps.Require(docker.ComposeUpAsWritten(settingsFolder, output), "It could not be started.");
            DeploymentSteps.Require(docker.WaitForServices(settingsFolder, docker.GetExpectedServices(settingsFolder),
                DeploymentSteps.ReadinessTimeout, StackServices.OneShot, onOutput: output), "It was started, but not every service became ready.");
        }
        finally
        {
            docker.UseOwnSession(false);
        }
    }

    // Compose finds an image by its name, so the old files start the old version only with these back.
    private void GiveNamesBack(UpdateRecord record, List<string> problems)
    {
        foreach (var image in record.Images)
        {
            Try(() => update.TagImage(image.KeptAs, image.Name, CancellationToken.None), problems);
        }
    }

    // The record goes first: repeating this without the second names could not give the first ones back.
    private void Forget(UpdateFolder folder, UpdateRecord record)
    {
        folder.Forget();
        var problems = new List<string>();

        foreach (var image in record.Images)
        {
            Try(() => update.RemoveImageName(image.KeptAs, CancellationToken.None), problems);
        }

        if (problems.Count > 0) Trace.TraceWarning("Image names from an update that was taken back are left: " + string.Join(" ", problems));
    }

    private static void Step(string what, Action step, Action<string> output, List<string> problems)
    {
        output(what);
        Try(step, problems);
    }

    private static void Try(Action step, List<string> problems)
    {
        try
        {
            step();
        }
        catch (Exception error)
        {
            Trace.TraceWarning("A step of going back to the previous version failed: " + error);
            problems.Add(error.Message);
        }
    }
}
