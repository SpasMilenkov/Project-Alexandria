using Builder.Certificates;
using Builder.Configuration;
using Builder.Credentials;
using Builder.Docker;
using Builder.Network;

namespace Builder.Workflow;

// Brings an existing settings folder into the session, for a repair as well as for an update.
public static class InstallationLoader
{
    // Fills the screens with what is saved in the install path. Changes nothing on disk.
    public static InstallationInspection Load(InstallationContext context)
    {
        var inspection = InstallationConfigurationResolver.Inspect(context);
        var source = ChooseSource(context.SourceRoot, inspection.SavedConfiguration?.SourceRoot, SourceVersionCheck.Validate);
        var target = context.InstallPath;

        context.Config = inspection.SavedConfiguration ?? new InstallationConfig
        {
            Features = context.Features,
        };
        context.SourceRoot = source;
        context.InstallPath = target;
        context.IsRepair = inspection.HasEnvironment;
        context.OwnedHttpsPort = inspection.HasEnvironment
            ? context.Config.Ports.GetValueOrDefault("HTTPS_PORT", context.Config.PublicEndpoint.HttpsPort)
            : null;
        context.OwnsHttpRedirectPort = inspection.HasEnvironment &&
                                       context.Config.Ports.ContainsKey(PublicEndpoint.HttpRedirectPortKey);
        context.InspectedTarget = target;
        context.InstalledVideoGpu = inspection.ExistingEnvironment.GetValueOrDefault(VideoEncodingEnvironment.DeviceKey);

        if (string.IsNullOrEmpty(context.Config.PublicEndpoint.Host) &&
            Uri.TryCreate(inspection.ExistingEnvironment.GetValueOrDefault("BASE_URL"), UriKind.Absolute, out var existingOrigin) &&
            PublicEndpoint.TryNormalizeHost(existingOrigin.Host, out var existingHost, out _))
        {
            context.Config.PublicEndpoint.Host = existingHost;
            context.Config.PublicEndpoint.HttpsPort = context.OwnedHttpsPort ?? existingOrigin.Port;
        }

        if (inspection.HasEnvironment)
        {
            context.AdminAccount = new AdminAccountInput
            {
                Email = inspection.ExistingEnvironment.GetValueOrDefault("ADMIN_EMAIL", string.Empty),
                Username = inspection.ExistingEnvironment.GetValueOrDefault("ADMIN_USERNAME", string.Empty),
                Password = inspection.ExistingEnvironment.GetValueOrDefault("ADMIN_PASSWORD", string.Empty),
            };
            context.AdminUsernameCustomized = true;
        }

        return inspection;
    }

    // An update moves an installation to a source of its own, while the folder screen still offers the
    // checkout it was set up from. That one is only replaced when this Builder could not use it.
    internal static string ChooseSource(string chosen, string? saved, Func<string, string?> findProblem)
    {
        if (string.IsNullOrEmpty(saved) || findProblem(chosen) is null || findProblem(saved) is not null) return chosen;

        return saved;
    }

    // Settles every value for the reviewed choices and points Docker at this installation.
    public static InstallationInspection Resolve(InstallationContext context, ICredentialService credentials, IDockerService docker)
    {
        var inspection = InstallationConfigurationResolver.Inspect(context);
        LegacyInstallationIdentity? identity = null;

        if (inspection.IsLegacy)
        {
            identity = docker.DiscoverLegacyIdentity(context.InstallPath, cancellationToken: context.Cancellation.Token);
        }

        var config = InstallationConfigurationResolver.Resolve(context, credentials, identity);
        new CertificateService().Validate(context.InstallPath, config.PublicEndpoint.Host, config.Certificates);
        docker.Configure(config, context.Cancellation.Token);
        docker.VerifyInstallationOwnership(context.InstallPath, config);
        context.ApprovedEnvironmentContent = inspection.ExistingEnvContent;

        return inspection;
    }

    // The settings exactly as the folder holds them, for running what is installed without changing it.
    public static InstallationConfig ReadSaved(string folder)
    {
        var config = InstallationConfigurationResolver.ReadMetadataFile(Path.Combine(folder, "alexandria-config.json"));
        config.InstallPath = folder;
        config.EnvironmentValues = EnvGenerator.Parse(File.ReadAllText(Path.Combine(folder, ".env")));
        config.Credentials = new Dictionary<string, string>(config.EnvironmentValues);

        return config;
    }
}
