using Builder.AudioModels;
using Builder.Backups.Commands;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Restores.Services;
using Builder.Common;
using Builder.Configuration;
using Builder.Credentials;
using Builder.Diagnostics;
using Builder.Docker;
using Builder.Network;
using Builder.Preferences;
using Builder.SystemCheck;
using Builder.UI.Shell;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens;
using Builder.UI.Shell.Screens.Components;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Upgrades.Commands;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;

namespace Builder.Workflow;

public class MainFlow
{
    private readonly ISystemChecker _systemChecker;
    private readonly ICredentialService _credentialService;
    private readonly IResourceCalculator _resourceCalculator;
    private readonly IPortResolver _portResolver;
    private readonly IDockerService _dockerService;
    private readonly IConfigurationService _configService;
    private readonly IBackupDocker _backupDocker;
    private readonly BackupFolders _backupFolders = new();
    private readonly DatabaseUpgrade _databaseUpgrade;
    private readonly RegularBackup _regularBackup;
    private readonly BackupSetup _backupSetup;
    private readonly DatabaseRestore _databaseRestore;
    private readonly BackupRecovery _backupRecovery;
    private readonly BackupSchedule _backupSchedule;
    private readonly BackupStatusReporter _backupStatus;
    private readonly TestRestore _testRestore;
    private readonly ChangeFileSwitch _changeFileSwitch;
    private readonly UpdateScreen _updateScreen;
    private readonly UpdateNotice _updateNotice;
    private readonly ReleaseFolder? _release = ReleaseFolder.Current();

    // Each request has its own limit, since a download can take long on a slow connection.
    private readonly HttpClient _releases = new() { Timeout = Timeout.InfiniteTimeSpan };

    public InstallationContext Context { get; } = new();

    public bool ShowSplash { get; set; }

    public MainFlow()
    {
        var runner = new ProcessRunner();
        _systemChecker = new SystemChecker(runner, Context.Cancellation.Token);
        _credentialService = new CredentialService();
        _resourceCalculator = new ResourceCalculator();
        _portResolver = new PortResolver();
        _dockerService = new DockerService(runner);
        _configService = new ConfigurationService(new TemplateService("Local"));
        _backupDocker = new BackupDocker(runner);
        var upgradeDocker = new UpgradeDocker(runner);
        var pgBackRestDocker = new PgBackRestDocker(runner);
        _backupSchedule = new BackupSchedule(runner);
        _backupStatus = new BackupStatusReporter(pgBackRestDocker, _backupSchedule, TimeProvider.System);
        var databaseBackup = new DatabaseBackup(_backupDocker, _backupFolders, TimeProvider.System);
        _databaseUpgrade = new DatabaseUpgrade(upgradeDocker, pgBackRestDocker, databaseBackup, _backupFolders, _backupStatus);
        _regularBackup = new RegularBackup(pgBackRestDocker);
        _backupSetup = new BackupSetup(pgBackRestDocker, _backupFolders, TimeProvider.System);
        var restoreDocker = new RestoreDocker(runner);
        _databaseRestore = new DatabaseRestore(pgBackRestDocker, restoreDocker, upgradeDocker, TimeProvider.System, _backupStatus);
        _testRestore = new TestRestore(pgBackRestDocker, restoreDocker, _regularBackup);
        _changeFileSwitch = new ChangeFileSwitch(pgBackRestDocker, _regularBackup, _backupStatus);
        _backupRecovery = new BackupRecovery(pgBackRestDocker, _backupSetup, _databaseRestore, TimeProvider.System);
        var updateDocker = new UpdateDocker(runner);
        var updateBackups = new UpdateBackups(pgBackRestDocker, _regularBackup, databaseBackup, _backupFolders, _backupSchedule, _backupStatus, updateDocker);
        var update = new AlexandriaUpdate(_configService, _dockerService, updateDocker, updateBackups, _systemChecker,
            new InstallationModelPreparation(), new HttpsEndpointVerifier(), new ServerStart(updateDocker, TimeProvider.System), TimeProvider.System);
        var feed = new ReleaseFeed(_releases, ReleaseFeed.Address);
        _updateNotice = new UpdateNotice(feed.FindNewest, ReleaseFolder.CurrentNumber, IsInstalled, UiPreferencesStore.ChecksForUpdates(),
            UiPreferencesStore.SaveChecksForUpdates);
        _updateScreen = new UpdateScreen(_systemChecker, _backupDocker, _dockerService, _credentialService, _resourceCalculator,
            new UpdateCheck(_dockerService, updateDocker, pgBackRestDocker), update, _release, SettingsScreens, feed.FindNewest,
            new ReleaseDownload(_releases, runner));
    }

    internal MainFlow(IDockerService dockerService) : this()
    {
        _dockerService = dockerService;
    }

    public void ExecuteFlow()
    {
        var context = Context;

        using var shell = new Shell(context) { ShowSplash = ShowSplash };

        shell.OnAbort = () => Cleanup();

        if (context.Update is not null)
        {
            shell.RunAll([("Update", _updateScreen.RunAlone)]);

            return;
        }

        _updateNotice.Found = shell.Refresh;
        _updateNotice.Start(context.Cancellation.Token);
        shell.RunAll(
        [
            ("Welcome", s => IntroScreen.Run(s, UiPreferencesStore.Save,
                open => VideoGpuScreen.Run(open, _systemChecker, _dockerService),
                open => DatabaseBackupScreen.Run(open, _systemChecker, _backupDocker, _backupFolders, TimeProvider.System, _regularBackup,
                    _backupStatus, _testRestore),
                open => DatabaseUpgradeScreen.Run(open, _systemChecker, _backupDocker, _databaseUpgrade),
                open => RegularBackupScreen.Run(open, _systemChecker, _backupDocker, _backupFolders, _backupSetup, _backupRecovery,
                    _backupSchedule, _backupStatus, _changeFileSwitch),
                open => DatabaseRestoreScreen.Run(open, _systemChecker, _backupDocker, _backupFolders, _regularBackup, _databaseRestore),
                // One that was cut off is continued without choosing it, since its containers can be gone.
                open => _updateScreen.Run(open, InterruptedUpdate() is null ? null : SettingsFolder()),
                InterruptedUpdate,
                _updateNotice)),
            ("Where to install", SelectTarget),
            ("Features", s => FeaturesScreen.Run(s, _resourceCalculator, MachineMemoryMb())),
            ("System check", s => SystemCheckScreen.Run(s, _systemChecker, _resourceCalculator)),
            ("File storage", StorageScreen.Run),
            ("Network access", s => PortsScreen.Run(s, _portResolver, _systemChecker)),
            ("HTTPS certificate", s => CertificateScreen.Run(s)),
            ("Audio models", ModelSourceScreen.Run),
            ("Your account", s => AccountScreen.Run(s)),
            ("Summary", ReviewConfiguration),
            ("Installing", s => DeployScreen.Run(s, _configService, _dockerService, _systemChecker)),
            ("Done", s => SuccessScreen.Run(s)),
        ]);
    }

    // `--diagnose gpu`: the report on its own, as plain text and without the wizard. A missing
    // worker image is built without asking. Fails when the installation expects a GPU its worker
    // cannot use, when the image to test with cannot be built, or when the test could not run.
    public int DiagnoseVideoGpu(TextWriter output)
    {
        output.WriteLine("Testing the GPUs. Each test starts a container, so this can take a minute.");
        var report = new VideoGpuDiagnosis(_systemChecker, _dockerService).Run(Context.InstallPath,
            PathResolver.FindSourceRoot(Context.LaunchDirectory), buildMissingImage: true, output.WriteLine,
            Context.Cancellation.Token);
        output.WriteLine();
        output.Write(VideoGpuReportText.Render(report));

        return report.WiredGpuFails || report.BuildFailed || report.Incomplete ? 1 : 0;
    }

    public int BackUpDatabase(BackupRequest request, TextWriter output, TextWriter errors) =>
        new DatabaseBackupCommand(_systemChecker, _backupDocker, _backupFolders, TimeProvider.System, _regularBackup, _backupStatus, _testRestore)
            .Run(request, output, errors, Context.Cancellation.Token);

    public int UpgradeDatabase(UpgradeRequest request, TextWriter output, TextWriter errors) =>
        new DatabaseUpgradeCommand(_systemChecker, _backupDocker, _databaseUpgrade).Run(request, output, errors, Context.Cancellation.Token);

    internal ScreenOutcome SelectTarget(Shell shell)
    {
        while (true)
        {
            var outcome = TargetDirScreen.Run(shell);

            if (outcome != ScreenOutcome.Continue)
            {
                return outcome;
            }

            if (Context.InspectedTarget is not null && PathResolver.PathsEqual(Context.InspectedTarget, Context.InstallPath))
            {
                return outcome;
            }

            try
            {
                // A repair would go on with half an update, and going back later would undo what was saved since.
                if (new UpdateFolder(Context.InstallPath).Unfinished() is { } unfinished)
                {
                    if (LeadToUpdate(shell, Context.InstallPath, "The last update of this installation was not finished", UpdateText.Interrupted(unfinished)))
                    {
                        return AfterUpdate();
                    }

                    continue;
                }

                var inspection = InstallationConfigurationResolver.Inspect(Context);

                // A repair by a newer Builder would move it to the new version without a backup or a way back.
                if (ReleaseFolder.CurrentNumber is { } number &&
                    NeedsUpdate(inspection, File.Exists(Path.Combine(Context.InstallPath, InstallationSummary.FileName)), number))
                {
                    if (LeadToUpdate(shell, Context.InstallPath, "This installation is older than this Builder",
                            "It is updated instead of set up again, so there is a backup and a way back. You can change its settings on the way."))
                    {
                        return AfterUpdate();
                    }

                    continue;
                }

                InstallationLoader.Load(Context);

                return outcome;
            }
            catch (Exception ex) when (ex is IOException || UpdateException.Explains(ex))
            {
                var message = ex.Message;

                shell.SetMain(() => new Spectre.Console.Rows(
                        Views.ErrorPanel("Existing configuration needs attention", Spectre.Console.Markup.Escape(message)),
                        Views.Note("Nothing has been replaced.")),
                    [new KeyHint("Enter", "choose another folder"), new KeyHint("Esc", "back")]);

                if (Widgets.WaitForEnter(shell)) return ScreenOutcome.Back;
            }
        }
    }

    // One that never finished installing has nothing to lose, and the old layout is adopted by a repair.
    // A repair that failed leaves another stage behind, but the summary of the finished installation stays.
    internal static bool NeedsUpdate(InstallationInspection inspection, bool hasSummary, Version builder) =>
        inspection is { IsLegacy: false, HasEnvironment: true, SavedConfiguration: { } saved } &&
        (hasSummary || saved.Stage == "complete") && InstalledVersion.Of(saved).IsOlderThan(builder);

    // False to choose another folder.
    private bool LeadToUpdate(Shell shell, string folder, string title, string reason)
    {
        shell.SetMain(() => new Spectre.Console.Rows(
                Views.InfoPanel(title, reason),
                Views.Note(folder)),
            [new KeyHint("Enter", "go to the update"), new KeyHint("Esc", "choose another folder")]);

        if (Widgets.WaitForEnter(shell))
        {
            shell.TakeEscape();

            return false;
        }

        _updateScreen.Run(shell, folder);

        return true;
    }

    private ScreenOutcome AfterUpdate() => Context.Handover is null ? ScreenOutcome.Back : ScreenOutcome.Abort;

    // The settings a running installation can change, apart from its storage, which only a repair resizes.
    private IReadOnlyList<Func<Shell, ScreenOutcome>> SettingsScreens(InstalledVersion installed) =>
    [
        s => FeaturesScreen.Run(s, _resourceCalculator, MachineMemoryMb(), feature => UpdateScreen.IsNew(feature, installed)),
        s => PortsScreen.Run(s, _portResolver, _systemChecker),
        s => CertificateScreen.Run(s),
        ModelSourceScreen.Run,
    ];

    // Only looks in the folder that was chosen, or where an installation would be by default. The
    // update itself finds all of them.
    private string? InterruptedUpdate()
    {
        try
        {
            return new UpdateFolder(SettingsFolder()).Unfinished() is { } record ? UpdateText.Notice(record) : null;
        }
        catch (Exception error) when (UpdateException.Explains(error))
        {
            return error.Message;
        }
    }

    // In the folder the welcome screen looks at. Without an installation there, there may still be one elsewhere.
    private bool IsInstalled(AvailableRelease release)
    {
        var folder = SettingsFolder();

        return File.Exists(Path.Combine(folder, "alexandria-config.json")) &&
               !InstalledVersion.Of(InstallationLoader.ReadSaved(folder)).IsOlderThan(release.Number);
    }

    private string SettingsFolder() =>
        string.IsNullOrEmpty(Context.InstallPath) ? InstallerArguments.DefaultSettingsFolder(Context) : Context.InstallPath;

    private ScreenOutcome ReviewConfiguration(Shell shell)
    {
        try
        {
            var inspection = InstallationLoader.Resolve(Context, _credentialService, _dockerService);
            Context.ExistingStackReady = false;

            if (inspection.HasEnvironment && File.Exists(Path.Combine(Context.InstallPath, "docker-compose.yml")))
            {
                try
                {
                    var expected = _dockerService.GetExpectedServices(Context.InstallPath);
                    var actual = _dockerService.GetServiceStatuses(Context.InstallPath);
                    Context.ExistingStackReady = ContainerReadiness.Evaluate(expected, actual, ["rabbitmq-config", "garage-init"]).Ready;
                }
                catch (InvalidOperationException)
                {
                    // An interrupted artifact write can leave old Compose unreadable; ownership was checked independently.
                    Context.ExistingStackReady = false;
                }
            }

            var sourceError = SourceVersionCheck.Validate(Context.SourceRoot) ??
                              SourceAssetValidator.Validate(Context.SourceRoot, Context.Features);

            if (sourceError is not null) throw new InvalidOperationException(sourceError);

            return SummaryScreen.Run(shell, _resourceCalculator);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException or System.Text.Json.JsonException)
        {
            var message = ex.Message;

            shell.SetMain(() => new Spectre.Console.Rows(
                    Views.ErrorPanel("Setup cannot continue", Spectre.Console.Markup.Escape(message)),
                    Views.Note("Existing services and settings are preserved.")),
                [new KeyHint("Enter", "back to your choices")]);
            Widgets.WaitForEnter(shell);

            return ScreenOutcome.Back;
        }
    }


    // The runtime's view of physical memory: no process to start, so it is
    // cheap enough for the feature screen; System check measures Docker's own
    private static long? MachineMemoryMb()
    {
        var bytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

        return bytes > 0 ? bytes / (1024 * 1024) : null;
    }

    public void Cleanup()
    {
        Cancel();
    }

    public void Cancel()
    {
        Context.ShouldAbort = true;
        Context.Cancellation.Cancel();
    }
}
