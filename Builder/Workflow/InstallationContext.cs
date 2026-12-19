using Builder.Backups.Models;
using Builder.Catalog;
using Builder.Configuration;
using Builder.Credentials;
using Builder.Network;
using Builder.SystemCheck;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Upgrades.Models;

namespace Builder.Workflow;

public class InstallationContext
{
    public InstallationConfig Config { get; set; } = new()
    {
        Features = FeatureSelection.FromDefaults(),
    };

    public string LaunchDirectory { get; init; } = Path.GetFullPath(Environment.CurrentDirectory);
    public string? SourcePathDraft { get; set; }
    public string? TargetPathDraft { get; set; }
    public string? PublicHostDraft { get; set; }
    public int? OwnedHttpsPort { get; set; }
    public bool OwnsHttpRedirectPort { get; set; }
    public bool AdminUsernameCustomized { get; set; }
    public bool IsRepair { get; set; }
    public bool ExistingStackReady { get; set; }
    public string? ApprovedEnvironmentContent { get; set; }
    public bool DeploymentStarted { get; set; }
    public bool Completed { get; set; }
    public bool DeploymentVerified { get; set; }
    public bool AdminLoginVerified { get; set; }
    public string? DeploymentLogPath { get; set; }
    public string? InspectedTarget { get; set; }

    // Started as `--diagnose gpu`: report on the installation instead of running the wizard.
    public bool DiagnoseGpu { get; set; }

    // Started as `--backup database`: make one backup instead of running the wizard.
    public BackupRequest? Backup { get; set; }

    // Started as `--upgrade database`: move the database to a newer Postgres instead.
    public UpgradeRequest? Upgrade { get; set; }

    // Started as `--update`: move an installation to this Builder's release instead.
    public UpdateRequest? Update { get; set; }

    // Another version's Builder that goes on from here, once this one has given the terminal back.
    public BuilderHandover? Handover { get; set; }

    // Said on the way out after Ctrl+C, when the usual message about the installation does not fit.
    public string? CancelledMessage { get; set; }

    // The render node picked on the GPU screen, and the one the existing installation is wired
    // to. Setup tries them first, in that order, so a choice survives later repairs.
    public string? ChosenVideoGpu { get; set; }
    public string? InstalledVideoGpu { get; set; }

    // Where video ends up being encoded, once the GPU test after the build has settled it.
    public string? VideoEncodingOutcome { get; set; }
    public CancellationTokenSource Cancellation { get; } = new();

    public FeatureSelection Features
    {
        get => Config.Features;
        set => Config.Features = value;
    }
    public SystemResources Resources { get; set; } = new();
    public List<PortMapping> PortMappings { get; set; } = [];
    public bool ShouldAbort { get; set; }
    public string InstallPath
    {
        get => Config.InstallPath;
        set => Config.InstallPath = value;
    }

    public string SourceRoot
    {
        get => Config.SourceRoot;
        set => Config.SourceRoot = value;
    }

    public bool UsingExternalTarget =>
        !string.IsNullOrWhiteSpace(InstallPath) &&
        !string.IsNullOrWhiteSpace(SourceRoot) &&
        !PathResolver.PathsEqual(InstallPath, SourceRoot);

    // Filled after phase-1 boot when garage-init output has been merged
    public GarageCredentialSet? GarageCredentials { get; set; }

    // Admin login chosen by the user (D8); flows into .env only, never into
    // the persisted configuration file
    public AdminAccountInput AdminAccount { get; set; } = new();

    // Set once the user has visited the feature selection screen; gates the
    // sidebar's per-feature indicator block (D47)
    public bool FeaturesSelected { get; set; }
}
