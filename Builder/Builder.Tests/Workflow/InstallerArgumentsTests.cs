using System.Text.Json;
using AwesomeAssertions;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Configuration;
using Builder.Workflow;

namespace Builder.Tests.Workflow;

public class InstallerArgumentsTests
{
    [Fact]
    public void Apply_existingSettings_selectsSavedSourceBeforeDirectoryScreen()
    {
        var root = Path.Combine(Path.GetTempPath(), "builder arguments " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var saved = new InstallationConfig
            {
                ProjectName = "alexandria-existing",
                InstallPath = root,
                SourceRoot = Path.Combine(root, "permanent source"),
            };
            File.WriteAllText(Path.Combine(root, "alexandria-config.json"),
                JsonSerializer.Serialize(saved, AlexandriaJsonContext.Default.InstallationConfig));
            var context = new InstallationContext { LaunchDirectory = Path.GetTempPath() };

            InstallerArguments.Apply(["--settings", Path.GetFileName(root)], context).Should().BeTrue();

            context.InstallPath.Should().Be(root);
            context.SourceRoot.Should().Be(saved.SourceRoot);
            context.InspectedTarget.Should().BeNull();
            context.DeploymentStarted.Should().BeFalse();
            context.Cancellation.Dispose();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("--settings")]
    [InlineData("--unexpected")]
    public void Apply_invalidArguments_stopsBeforeWizard(string argument)
    {
        var context = new InstallationContext();
        var action = () => InstallerArguments.Apply([argument], context);

        action.Should().Throw<ArgumentException>();
        context.DeploymentStarted.Should().BeFalse();
        context.Cancellation.Dispose();
    }

    // Diagnosis reads the folder itself, so unreadable settings become part of its report
    // instead of stopping at the arguments.
    [Fact]
    public void Apply_diagnoseGpuWithSettings_selectsTheFolderWithoutInspectingIt()
    {
        var root = Directory.CreateTempSubdirectory("builder diagnose ").FullName;

        try
        {
            File.WriteAllText(Path.Combine(root, "alexandria-config.json"), "not json");
            var context = new InstallationContext { LaunchDirectory = Path.GetTempPath() };

            InstallerArguments.Apply(["--diagnose", "gpu", "--settings", Path.GetFileName(root)], context).Should().BeTrue();

            context.DiagnoseGpu.Should().BeTrue();
            context.InstallPath.Should().Be(root);
            context.Cancellation.Dispose();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Apply_diagnoseGpuInAnInstallationFolder_usesIt()
    {
        var root = Directory.CreateTempSubdirectory("builder diagnose ").FullName;

        try
        {
            File.WriteAllText(Path.Combine(root, "alexandria-config.json"), "{}");
            var context = new InstallationContext { LaunchDirectory = root };

            InstallerArguments.Apply(["--diagnose", "gpu"], context).Should().BeTrue();

            context.InstallPath.Should().Be(root);
            context.Cancellation.Dispose();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("--diagnose")]
    [InlineData("--diagnose", "network")]
    [InlineData("--diagnose", "gpu", "--settings")]
    public void Apply_unknownDiagnosis_isRefused(params string[] arguments)
    {
        var context = new InstallationContext();
        var action = () => InstallerArguments.Apply(arguments, context);

        action.Should().Throw<ArgumentException>();
        context.DiagnoseGpu.Should().BeFalse();
        context.Cancellation.Dispose();
    }

    [Fact]
    public void Apply_backupDatabase_readsItsOptionsInAnyOrder()
    {
        var context = new InstallationContext { LaunchDirectory = Path.GetTempPath() };

        InstallerArguments.Apply(["--backup", "database", "--to", "saved here", "--name", "Before Postgres 18", "--project", "alexandria-local"], context)
            .Should().BeTrue();

        context.Backup.Should().Be(new BackupRequest
        {
            Project = "alexandria-local",
            Name = "Before Postgres 18",
            Folder = Path.Combine(Path.GetTempPath(), "saved here"),
        });
        context.Cancellation.Dispose();
    }

    [Theory]
    [InlineData("full", BackupKind.Full)]
    [InlineData("incremental", BackupKind.Incremental)]
    public void Apply_backupDatabaseType_asksForARegularBackup(string type, BackupKind kind)
    {
        var context = new InstallationContext();

        InstallerArguments.Apply(["--backup", "database", "--type", type, "--project", "alexandria-local"], context).Should().BeTrue();

        context.Backup.Should().Be(new BackupRequest { Project = "alexandria-local", Kind = kind });
        context.Cancellation.Dispose();
    }

    [Fact]
    public void Apply_backupDatabaseTypeAuto_leavesTheKindToTheSchedule()
    {
        var context = new InstallationContext();

        InstallerArguments.Apply(["--backup", "database", "--type", "auto", "--project", "alexandria-local"], context).Should().BeTrue();

        context.Backup.Should().Be(new BackupRequest { Project = "alexandria-local", Automatic = true });
        context.Cancellation.Dispose();
    }

    [Theory]
    [InlineData("--backup")]
    [InlineData("--backup", "files")]
    [InlineData("--backup", "database", "--name")]
    [InlineData("--backup", "database", "--name", "!!!")]
    [InlineData("--backup", "database", "--name", "one", "--name", "two")]
    [InlineData("--backup", "database", "--settings", "folder")]
    [InlineData("--backup", "database", "--type", "differential")]
    [InlineData("--backup", "database", "--type", "full", "--to", "folder")]
    [InlineData("--backup", "database", "--type", "full", "--name", "weekly")]
    public void Apply_unusableBackupOptions_areRefused(params string[] arguments)
    {
        var context = new InstallationContext();
        var action = () => InstallerArguments.Apply(arguments, context);

        action.Should().Throw<ArgumentException>();
        context.Backup.Should().BeNull();
        context.Cancellation.Dispose();
    }

    [Fact]
    public void Apply_upgradeDatabase_takesAnOptionalProjectOnly()
    {
        var context = new InstallationContext();

        InstallerArguments.Apply(["--upgrade", "database", "--project", "alexandria-dev"], context).Should().BeTrue();
        context.Upgrade!.Project.Should().Be("alexandria-dev");
        context.Backup.Should().BeNull();

        var unsupported = () => InstallerArguments.Apply(["--upgrade", "database", "--name", "x"], context);
        unsupported.Should().Throw<ArgumentException>();
        context.Cancellation.Dispose();
    }

    [Fact]
    public void Apply_help_doesNotSelectOrCreateSettings()
    {
        var context = new InstallationContext();

        InstallerArguments.Apply(["--help"], context).Should().BeFalse();
        context.InstallPath.Should().BeEmpty();
        context.Cancellation.Dispose();
    }

    [Fact]
    public void Apply_update_opensTheUpdateForTheGivenFolder()
    {
        var context = new InstallationContext { LaunchDirectory = "/srv" };

        InstallerArguments.Apply(["--update", "--settings", "alexandria"], context).Should().BeTrue();

        context.Update!.SettingsFolder.Should().Be("/srv/alexandria");
        InstallerArguments.Apply(["--update"], context).Should().BeTrue();
        context.Update.SettingsFolder.Should().BeNull();
        ((Action)(() => InstallerArguments.Apply(["--update", "--project", "x"], context))).Should().Throw<ArgumentException>();
    }
}
