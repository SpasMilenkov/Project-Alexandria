using System.Diagnostics;
using Builder.AudioModels;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Catalog;
using Builder.Configuration;
using Builder.Deployment;
using Builder.Docker;
using Builder.Network;
using Builder.SystemCheck;
using Builder.Updates.Models;
using Builder.Workflow;

namespace Builder.Updates.Services;

// Moves an installation to the release this Builder belongs to. Everything slow happens while the
// old version keeps running. Until the new one is opened to users, any failure puts the old one back
// with its data from just before the switch; after that, going back would lose what users did.
public sealed class AlexandriaUpdate(IConfigurationService configuration, IDockerService docker, IUpdateDocker update, UpdateBackups backups,
    ISystemChecker checker, IInstallationModelPreparation models, IHttpsEndpointVerifier https, ServerStart server, TimeProvider time)
{
    private const string MovedOn = "This installation was updated in another window since this page was opened. Nothing was changed. Open the update again.";

    private readonly UpdateReversal _reversal = new(docker, update, backups);

    // The context holds the reviewed settings, resolved for the release's source.
    public UpdateResult Run(InstallationContext context, UpdatePlan plan, UpdateProgress progress)
    {
        var token = context.Cancellation.Token;
        var target = context.InstallPath;
        var folder = new UpdateFolder(target);
        using var held = folder.Lock();

        if (folder.Unfinished() is not null) throw new UpdateException("The last update was cut off. Open the update again to finish it or to go back.");

        // Another Builder can have finished an update between the review and now.
        if (InstalledVersion.Of(InstallationLoader.ReadSaved(target)).Label != plan.Installed.Label) throw new UpdateException(MovedOn);

        RequireSpace(plan.NeededBytes, plan.FreeBytes);
        docker.Configure(context.Config, token);
        DeploymentSteps.CheckPlatform(checker, token);

        var warnings = new List<string>();
        var project = context.Config.ProjectName;
        var previousSource = InstallationLoader.ReadSaved(target).SourceRoot;
        var release = Prepare(context, plan, folder, previousSource, progress, token);

        // Saved before anything needs taking back, and again with every step that does.
        var record = folder.Save(new UpdateRecord
        {
            Phase = UpdatePhase.Preparing,
            Project = project,
            From = plan.Installed.Label,
            To = plan.Release.Label,
            StartedAt = time.GetUtcNow(),
            Services = plan.Containers.Select(container => container.Service).Distinct(StringComparer.Ordinal).ToArray(),
            HelperImage = plan.Containers.First(container => container.Service == StackServices.Database).ImageId,
        });
        string backup;

        try
        {
            progress.Stage(UpdateStage.BackingUp);

            if (backups.PauseSchedule(project, token)) record = folder.Save(record with { SchedulePaused = true });

            backup = backups.BackUp(plan.Database, plan.Release.Label, warnings, token);
            record = Build(context, plan, folder, record, progress, token);
            record = Switch(context, plan, folder, record, progress, token);
        }
        catch (Exception error)
        {
            throw PutBack(target, record, progress, error);
        }

        Open(context, folder, record, release, warnings, progress);

        return Result(record, warnings, backup);
    }

    // For an update that was cut off after the new version started opening.
    public UpdateResult Finish(InstallationContext context, UpdateRecord shown, UpdateProgress progress)
    {
        var target = context.InstallPath;
        var folder = new UpdateFolder(target);
        using var held = folder.Lock();
        var record = Latest(folder, shown);

        if (record.To != BuilderVersion.Current) throw new UpdateException($"Only the Builder of {record.To} can finish this update. This one is {BuilderVersion.Current}.");

        var warnings = new List<string>();
        context.Config = InstallationLoader.ReadSaved(target);
        context.IsRepair = true;
        docker.Configure(context.Config, CancellationToken.None);
        Open(context, folder, record, folder.ForVersion(record.To), warnings, progress);

        return Result(record, warnings, null);
    }

    // For an update that was cut off earlier.
    public void GoBack(string target, UpdateRecord shown, UpdateProgress progress)
    {
        var folder = new UpdateFolder(target);
        using var held = folder.Lock();
        var record = Latest(folder, shown);

        if (record.Phase == UpdatePhase.Preparing)
        {
            _reversal.Undo(target, record);
        }
        else
        {
            _reversal.GoBack(target, record, progress);
        }
    }

    // The record as it is now. Another Builder can have finished the update while the page with the
    // choice was open, and going back then would replace what users have saved since.
    private static UpdateRecord Latest(UpdateFolder folder, UpdateRecord shown)
    {
        if (folder.Unfinished() is { } latest && latest.StartedAt == shown.StartedAt && latest.Phase == shown.Phase) return latest;

        throw new UpdateException(MovedOn);
    }

    // Returns the folder the installation keeps the release in.
    private string Prepare(InstallationContext context, UpdatePlan plan, UpdateFolder folder, string previousSource, UpdateProgress progress,
        CancellationToken token)
    {
        progress.Stage(UpdateStage.Copying);
        RemovePrevious(folder, token);

        var copy = plan.Release.CopyTo(folder.ForVersion(plan.Release.Label), token);

        // The release can have been unpacked in there too, and this Builder still reads its templates.
        folder.RemoveVersionsExcept([previousSource, copy.Folder, plan.Release.Folder]);
        context.SourceRoot = copy.Source;
        context.Config.SourceVersion = copy.Commit;

        return copy.Folder;
    }

    // What the update before this one kept, now that its version turned out to stay.
    private void RemovePrevious(UpdateFolder folder, CancellationToken token)
    {
        if (folder.Read() is not { } previous) return;

        foreach (var volume in previous.Volumes)
        {
            update.RemoveVolume(volume.KeptAs, token);
        }

        foreach (var image in previous.Images)
        {
            update.RemoveImageName(image.KeptAs, token);
        }

        UpdateFolder.Remove(folder.PreviousSettings);
        folder.Forget();
    }

    // From files of their own, so a restart of the machine meanwhile starts the old version as it was.
    private UpdateRecord Build(InstallationContext context, UpdatePlan plan, UpdateFolder folder, UpdateRecord record, UpdateProgress progress,
        CancellationToken token)
    {
        progress.Stage(UpdateStage.Building);
        var target = context.InstallPath;
        var capabilities = ServiceCatalog.Resolve(context.Config.Features);

        var images = UpdateCheck.BuiltImages(record.Project, plan.Containers).DistinctBy(container => container.ImageName)
            .Select(container => new KeptImage
            {
                Name = container.ImageName,
                KeptAs = $"{container.ImageName.Split(':')[0]}:before-{record.To}",
                Id = container.ImageId,
            })
            .ToArray();

        foreach (var image in images)
        {
            update.TagImage(image.Id, image.KeptAs, token);
        }

        record = folder.Save(record with { Images = images });
        Stage();
        docker.UseComposeFiles(folder.Staged);

        try
        {
            DeploymentSteps.Validate(target, capabilities, docker, progress.Output);

            if (capabilities.AudioAnalysisEnabled) models.Prepare(context.Config, progress.Output, token);

            DeploymentSteps.Require(docker.ComposeBuild(target, progress.Output), "The new version could not be built.");
            DeploymentSteps.Require(docker.ComposePullImages(target, progress.Output), "The images that are not built here could not be downloaded.");

            if (VideoEncodingEnvironment.UsesGpu(context.Config.EnvironmentValues))
            {
                VideoGpuTest.Run(context, capabilities, configuration, docker, progress.Output, Stage);
            }
        }
        finally
        {
            docker.UseComposeFiles(null);
            UpdateFolder.Remove(folder.Staged);
        }

        token.ThrowIfCancellationRequested();

        return record;

        void Stage()
        {
            PrivateStorage.CreateFolder(folder.Staged);
            File.WriteAllText(Path.Combine(folder.Staged, "docker-compose.yml"), configuration.GenerateDockerCompose(context.Config));
            EnvGenerator.WriteFile(Path.Combine(folder.Staged, ".env"), context.Config.EnvironmentValues);
        }
    }

    // Everything between closing the old version and opening the new one.
    private UpdateRecord Switch(InstallationContext context, UpdatePlan plan, UpdateFolder folder, UpdateRecord record, UpdateProgress progress,
        CancellationToken token)
    {
        var target = context.InstallPath;
        var config = context.Config;
        var capabilities = ServiceCatalog.Resolve(config.Features);

        // The build took room on the same disk, and the data may have grown since the check.
        var (used, free) = update.Measure(record.HelperImage, plan.Volumes, token);
        RequireSpace(used + used / 10, free);
        var (stack, settings) = backups.Find(plan.Database, token);

        progress.Stage(UpdateStage.Stopping);
        record = folder.Save(record with { Phase = UpdatePhase.Switching });
        UpdateReversal.Stop(update, record.Project, token);

        progress.Stage(UpdateStage.Keeping);
        var volumes = plan.Volumes.Select(volume => new KeptVolume { Name = volume, KeptAs = $"{volume}-before-{record.To}" }).ToArray();
        record = folder.Save(record with { Volumes = volumes });

        foreach (var volume in volumes)
        {
            update.CopyVolume(record.HelperImage, volume.Name, volume.KeptAs, token);
        }

        SettingsFiles.Keep(target, folder.PreviousSettings);
        record = folder.Save(record with { Kept = true });

        if (backups.Hold(stack, settings, token) is { } stanza) record = folder.Save(record with { HeldStanza = stanza });

        progress.Stage(UpdateStage.Storage);
        DeploymentSteps.WriteConfiguration(context, configuration, docker);
        DeploymentSteps.Validate(target, capabilities, docker, progress.Output);
        DeploymentSteps.StartInfrastructure(context, capabilities, docker, progress.Output, null);
        SaveStage("infrastructure-started");
        InstallationOrchestrator.PersistStorageKeys(context, progress.Output);
        SaveStage("storage-ready");

        progress.Stage(UpdateStage.Server);
        DeploymentSteps.Require(docker.ComposeUpApi(target, progress.Output), "Alexandria's server could not start.");
        server.Wait(record.Project, progress.Output, token);

        progress.Stage(UpdateStage.Services);
        DeploymentSteps.RequirePorts(context, checker, docker);
        DeploymentSteps.Require(docker.ComposeUpWithout(target, StackServices.WebServer, progress.Output), "The services could not start.");
        DeploymentSteps.Require(docker.WaitForServices(target, capabilities.ServiceIds.Where(service => service != StackServices.WebServer).ToArray(),
            DeploymentSteps.ReadinessTimeout, capabilities.OneShotServiceIds, onOutput: progress.Output), "Not every service became ready.");

        if (capabilities.MonitoringEnabled)
        {
            DeploymentSteps.Require(docker.WaitForMonitoring(target, DeploymentSteps.ReadinessTimeout, progress.Output), "Monitoring did not become ready.");
        }

        DeploymentSteps.Require(docker.CheckWebServer(target, progress.Output), "The web server does not accept its new settings.");
        token.ThrowIfCancellationRequested();

        return folder.Save(record with { Phase = UpdatePhase.Opening });

        void SaveStage(string stage)
        {
            config.Stage = stage;
            configuration.SaveConfiguration(config, target);
        }
    }

    // Nothing here is cancelled or taken back. What can be repeated is, by opening the update again.
    private void Open(InstallationContext context, UpdateFolder folder, UpdateRecord record, string release, List<string> warnings,
        UpdateProgress progress)
    {
        progress.Stage(UpdateStage.Opening);
        var target = context.InstallPath;
        var config = context.Config;
        var capabilities = ServiceCatalog.Resolve(config.Features);

        try
        {
            docker.Configure(config, CancellationToken.None);
            docker.UseOwnSession(true);
            var database = FindDatabase(record.Project);

            // Finishing an update that was cut off can find everything stopped, or its containers removed.
            if (database is not { Running: true }) database = StartDatabase(target, record.Project, capabilities, progress.Output);

            if (record.HeldStanza is { } held) backups.Release(database.ContainerId, held);

            DeploymentSteps.Require(docker.ComposeUpAll(target, progress.Output), "The web server could not start.");
            DeploymentSteps.Require(docker.WaitForServices(target, capabilities.ServiceIds, DeploymentSteps.ReadinessTimeout,
                capabilities.OneShotServiceIds, onOutput: progress.Output), "Not every service is ready.");
            CheckAddress(config, warnings);

            if (record.HeldStanza is { } stanza && backups.Check(database, stanza) is { } problem) warnings.Add(problem);

            config.Stage = "complete";
            configuration.SaveConfiguration(config, target);
            InstallationSummary.Write(context);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Opening the updated Alexandria failed: " + error);
            var schedule = new List<string>();

            // Users may work with it already, and the update may not be opened again soon.
            if (record.SchedulePaused) MoveSchedule(record.Project, Path.Combine(release, "Builder"), schedule);

            throw new UpdateException(string.Join(" ", [$"{record.To} is installed, but opening it did not work: {error.Message}",
                "Your data is in the new version, so nothing was put back. Open the update again to repeat this step.", .. schedule]));
        }
        finally
        {
            docker.UseOwnSession(false);
        }

        if (record.SchedulePaused) MoveSchedule(record.Project, Path.Combine(release, "Builder"), warnings);

        folder.Save(record with { Phase = UpdatePhase.Finished });
    }

    // Only a warning: the services are ready, and an address that stopped working, such as after the
    // machine got another one, can only be corrected once the update counts as finished.
    private void CheckAddress(InstallationConfig config, List<string> warnings)
    {
        try
        {
            https.Verify(config, CancellationToken.None);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("The address of the updated Alexandria could not be checked: " + error);
            warnings.Add($"{error.Message} If this machine's address changed, run this Builder's setup on the same settings folder to enter the new one.");
        }
    }

    private void MoveSchedule(string project, string builder, List<string> warnings)
    {
        try
        {
            warnings.AddRange(backups.MoveSchedule(project, builder));
        }
        catch (Exception error) when (UpdateException.Explains(error))
        {
            Trace.TraceWarning("The backup timer was not moved to the new Builder: " + error);
            warnings.Add($"The daily backup was not set up for the new version: {error.Message} Set it up again in the Builder.");
        }
    }

    // With the rest of the storage, and without the web server.
    private AlexandriaDatabase StartDatabase(string target, string project, ResolvedCapabilities capabilities, Action<string> output)
    {
        DeploymentSteps.Require(docker.ComposeUpCore(target, output), "The database could not start.");
        DeploymentSteps.Require(docker.WaitForServices(target, capabilities.InfrastructureServiceIds, DeploymentSteps.ReadinessTimeout,
            capabilities.OneShotServiceIds, onOutput: output), "The database did not become ready.");

        return FindDatabase(project) ?? throw new UpdateException("The database's container is missing.");
    }

    private AlexandriaDatabase? FindDatabase(string project)
    {
        if (update.ReadContainers(project, CancellationToken.None).FirstOrDefault(container => container.Service == StackServices.Database) is not { } container)
        {
            return null;
        }

        return new AlexandriaDatabase { ContainerId = container.Id, ContainerName = container.Id, Project = project, Running = container.Running };
    }

    private Exception PutBack(string target, UpdateRecord record, UpdateProgress progress, Exception cause)
    {
        Trace.TraceWarning("The update failed and is taken back: " + cause);
        var reason = cause is OperationCanceledException ? "The update was cancelled." : cause.Message;

        try
        {
            // The steps that failed had saved more than what they could still return.
            var latest = new UpdateFolder(target).Unfinished() ?? record;

            if (latest.Phase == UpdatePhase.Preparing)
            {
                _reversal.Undo(target, latest);

                return new UpdateException($"{reason} {record.From} was not stopped and keeps running.");
            }

            _reversal.GoBack(target, latest, progress);

            return new UpdateException($"{reason} {record.From} runs again with its data from before the update.");
        }
        catch (Exception error)
        {
            return new UpdateException($"{reason} {error.Message}");
        }
    }

    private UpdateResult Result(UpdateRecord record, List<string> warnings, string? backup)
    {
        var volumes = record.Volumes.Select(volume => volume.KeptAs).ToArray();
        var images = record.Images.Select(image => image.Id).Distinct().ToArray();
        long kept = 0;

        try
        {
            kept = update.Measure(record.HelperImage, volumes, CancellationToken.None).Used + update.MeasureImages(images, CancellationToken.None);
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            Trace.TraceWarning("The size of what is kept of the previous version is unknown: " + error.Message);
        }

        return new UpdateResult { From = record.From, To = record.To, Backup = backup, KeptBytes = kept, Warnings = warnings };
    }

    private static void RequireSpace(long needed, long free)
    {
        if (free >= needed) return;

        throw new UpdateException($"Not enough free space on Docker's disk: {BackupText.Size(needed)} needed, {BackupText.Size(free)} free. " +
                                  "Running \"docker builder prune\" frees the leftovers of earlier builds.");
    }
}
