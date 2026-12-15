using Builder.Backups.Commands;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Restores.Services;
using Builder.Certificates;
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
        _databaseUpgrade = new DatabaseUpgrade(upgradeDocker, pgBackRestDocker,
            new DatabaseBackup(_backupDocker, _backupFolders, TimeProvider.System), _backupFolders, _backupStatus);
        _regularBackup = new RegularBackup(pgBackRestDocker);
        _backupSetup = new BackupSetup(pgBackRestDocker, _backupFolders, TimeProvider.System);
        var restoreDocker = new RestoreDocker(runner);
        _databaseRestore = new DatabaseRestore(pgBackRestDocker, restoreDocker, upgradeDocker, TimeProvider.System, _backupStatus);
        _testRestore = new TestRestore(pgBackRestDocker, restoreDocker, _regularBackup);
        _changeFileSwitch = new ChangeFileSwitch(pgBackRestDocker, _regularBackup, _backupStatus);
        _backupRecovery = new BackupRecovery(pgBackRestDocker, _backupSetup, _databaseRestore, TimeProvider.System);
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

        shell.RunAll(
        [
            ("Welcome", s => IntroScreen.Run(s, UiPreferencesStore.Save,
                open => VideoGpuScreen.Run(open, _systemChecker, _dockerService),
                open => DatabaseBackupScreen.Run(open, _systemChecker, _backupDocker, _backupFolders, TimeProvider.System, _regularBackup,
                    _backupStatus, _testRestore),
                open => DatabaseUpgradeScreen.Run(open, _systemChecker, _backupDocker, _databaseUpgrade),
                open => RegularBackupScreen.Run(open, _systemChecker, _backupDocker, _backupFolders, _backupSetup, _backupRecovery,
                    _backupSchedule, _backupStatus, _changeFileSwitch),
                open => DatabaseRestoreScreen.Run(open, _systemChecker, _backupDocker, _backupFolders, _regularBackup, _databaseRestore))),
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

    private ScreenOutcome SelectTarget(Shell shell)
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
                var inspection = InstallationConfigurationResolver.Inspect(Context);
                var source = Context.SourceRoot;
                var target = Context.InstallPath;

                Context.Config = inspection.SavedConfiguration ?? new InstallationConfig
                {
                    Features = Context.Features,
                };
                Context.SourceRoot = source;
                Context.InstallPath = target;
                Context.IsRepair = inspection.HasEnvironment;
                Context.OwnedHttpsPort = inspection.HasEnvironment
                    ? Context.Config.Ports.GetValueOrDefault("HTTPS_PORT", Context.Config.PublicEndpoint.HttpsPort)
                    : null;
                Context.OwnsHttpRedirectPort = inspection.HasEnvironment &&
                                               Context.Config.Ports.ContainsKey(PublicEndpoint.HttpRedirectPortKey);
                Context.InspectedTarget = target;
                Context.InstalledVideoGpu = inspection.ExistingEnvironment.GetValueOrDefault(VideoEncodingEnvironment.DeviceKey);

                if (string.IsNullOrEmpty(Context.Config.PublicEndpoint.Host) &&
                    Uri.TryCreate(inspection.ExistingEnvironment.GetValueOrDefault("BASE_URL"), UriKind.Absolute, out var existingOrigin) &&
                    PublicEndpoint.TryNormalizeHost(existingOrigin.Host, out var existingHost, out _))
                {
                    Context.Config.PublicEndpoint.Host = existingHost;
                    Context.Config.PublicEndpoint.HttpsPort = Context.OwnedHttpsPort ?? existingOrigin.Port;
                }

                if (inspection.HasEnvironment)
                {
                    Context.AdminAccount = new AdminAccountInput
                    {
                        Email = inspection.ExistingEnvironment.GetValueOrDefault("ADMIN_EMAIL", string.Empty),
                        Username = inspection.ExistingEnvironment.GetValueOrDefault("ADMIN_USERNAME", string.Empty),
                        Password = inspection.ExistingEnvironment.GetValueOrDefault("ADMIN_PASSWORD", string.Empty),
                    };
                    Context.AdminUsernameCustomized = true;
                }

                return outcome;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException or System.Text.Json.JsonException)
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

    private ScreenOutcome ReviewConfiguration(Shell shell)
    {
        try
        {
            var inspection = InstallationConfigurationResolver.Inspect(Context);
            LegacyInstallationIdentity? identity = null;

            if (inspection.IsLegacy)
            {
                identity = _dockerService.DiscoverLegacyIdentity(Context.InstallPath,
                    cancellationToken: Context.Cancellation.Token);
            }

            var config = InstallationConfigurationResolver.Resolve(Context, _credentialService, identity);
            new CertificateService().Validate(Context.InstallPath, config.PublicEndpoint.Host, config.Certificates);
            _dockerService.Configure(config, Context.Cancellation.Token);
            _dockerService.VerifyInstallationOwnership(Context.InstallPath, config);
            Context.ApprovedEnvironmentContent = inspection.ExistingEnvContent;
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
