using Builder.Catalog;
using Builder.Configuration;
using Builder.Docker;
using Builder.Network;
using Builder.Storage;
using Builder.SystemCheck;
using Builder.Workflow;

namespace Builder.Deployment;

// The parts of a deployment that a fresh installation, a repair and an update do the same way.
internal static class DeploymentSteps
{
    public static readonly TimeSpan ReadinessTimeout = TimeSpan.FromMinutes(5);

    public static void CheckPlatform(ISystemChecker checker, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var hostError = checker.GetHostPlatformError();

        if (!string.IsNullOrWhiteSpace(hostError)) throw new InvalidOperationException(hostError);

        var contextError = checker.GetDockerContextError();

        if (!string.IsNullOrWhiteSpace(contextError)) throw new InvalidOperationException(contextError);

        var daemonError = checker.GetDockerPlatformError();

        if (!string.IsNullOrWhiteSpace(daemonError)) throw new InvalidOperationException(daemonError);
    }

    public static void WriteConfiguration(InstallationContext context, IConfigurationService configuration, IDockerService docker)
    {
        context.Cancellation.Token.ThrowIfCancellationRequested();
        var config = context.Config;
        var target = context.InstallPath;
        var pathError = PathResolver.ValidateTarget(target, probeWritable: false);
        if (pathError is not null) throw new InvalidOperationException(pathError);
        docker.VerifyInstallationOwnership(target, config);

        var environmentPath = Path.Combine(target, ".env");
        var currentEnvironment = File.Exists(environmentPath) ? File.ReadAllText(environmentPath) : null;

        if (currentEnvironment != context.ApprovedEnvironmentContent)
        {
            throw new InvalidOperationException("The environment file changed after review. Return to the summary and review the current settings before replacing any files.");
        }

        config.Stage = "configuration";
        configuration.BeginGeneration(config, target);
        EnvGenerator.WriteFile(environmentPath, config.EnvironmentValues);
        configuration.WriteAllConfigFiles(config, target);
    }

    public static void Validate(string target, ResolvedCapabilities capabilities, IDockerService docker, Action<string> output)
    {
        Require(docker.ValidateConfiguration(target, output), "Compose rejected the generated configuration.");
        var actual = docker.GetExpectedServices(target, output);
        var missing = capabilities.ServiceIds.Except(actual, StringComparer.Ordinal).ToArray();
        var unexpected = actual.Except(capabilities.ServiceIds, StringComparer.Ordinal).ToArray();

        if (missing.Length > 0) throw new InvalidOperationException("Deployment is missing required services: " + string.Join(", ", missing));
        if (unexpected.Length > 0) throw new InvalidOperationException("Deployment includes services outside the reviewed selection: " + string.Join(", ", unexpected));
    }

    public static void StartInfrastructure(InstallationContext context, ResolvedCapabilities capabilities, IDockerService docker,
        Action<string> output, Action? poll)
    {
        var target = context.InstallPath;
        context.DeploymentStarted = true;
        Require(docker.ComposeUpCore(target, output), "Infrastructure could not start.");
        Require(docker.WaitForServices(target, capabilities.InfrastructureServiceIds, ReadinessTimeout, capabilities.OneShotServiceIds,
            _ => poll?.Invoke(), output), "Infrastructure initialization did not complete successfully.");
        var actualCapacity = StorageCapacityReceipt.Commit(context);
        output($"Garage layout capacity: {actualCapacity / 1_000_000_000.0:0.###} GB; existing data preserved.");
    }

    // Ports can be taken between the review and this moment.
    public static void RequirePorts(InstallationContext context, ISystemChecker checker, IDockerService docker)
    {
        var config = context.Config;
        var target = context.InstallPath;

        if (!checker.IsPortAvailable(config.PublicEndpoint.HttpsPort) &&
            !docker.IsHttpsPortOwned(target, config.PublicEndpoint.HttpsPort))
        {
            throw new InvalidOperationException($"HTTPS port {config.PublicEndpoint.HttpsPort} became occupied by another service. " +
                "Existing services were preserved. Return to network access and choose a free port before retrying.");
        }

        if (config.Ports.TryGetValue(PublicEndpoint.HttpRedirectPortKey, out var redirectPort) &&
            !checker.IsPortAvailable(redirectPort) && !docker.IsHttpRedirectPortOwned(target, redirectPort))
        {
            throw new InvalidOperationException($"Port {redirectPort} for the http:// redirect became occupied by another service. " +
                "Existing services were preserved. Return to network access so the installer can skip the redirect, then retry.");
        }
    }

    public static void Require(bool succeeded, string error)
    {
        if (!succeeded) throw new InvalidOperationException(error);
    }
}
