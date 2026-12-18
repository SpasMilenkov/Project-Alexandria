using Builder.Catalog;
using Builder.Configuration;
using Builder.Network;

namespace Builder.Updates.Services;

// Which choices differ between the saved settings and the reviewed ones, worded for the summary.
internal static class SettingsChanges
{
    public static IReadOnlyList<(string Label, string Value)> Describe(InstallationConfig before, InstallationConfig after)
    {
        var changes = new List<(string Label, string Value)>();

        foreach (var feature in FeatureCatalog.ToggleFeatures.Where(feature => before.Features.IsEnabled(feature.Id) != after.Features.IsEnabled(feature.Id)))
        {
            changes.Add((feature.Label, after.Features.IsEnabled(feature.Id) ? "On, was off" : "Off, was on"));
        }

        Compare("Audio analysis model", Model(before), Model(after));
        Compare("Address", before.PublicEndpoint.Origin, after.PublicEndpoint.Origin);
        Compare("Redirect from http://", Redirects(before), Redirects(after));
        Compare("Certificate", before.Certificates.Mode, after.Certificates.Mode);

        return changes;

        void Compare(string label, string was, string now)
        {
            if (was != now) changes.Add((label, $"{now}, was {was}"));
        }
    }

    private static string Model(InstallationConfig config) => config.Features.AudioBackbone switch
    {
        "effnet" => "Effnet",
        "maest" => "MAEST",
        _ => "Off",
    };

    private static string Redirects(InstallationConfig config) => config.Ports.ContainsKey(PublicEndpoint.HttpRedirectPortKey) ? "On" : "Off";
}
