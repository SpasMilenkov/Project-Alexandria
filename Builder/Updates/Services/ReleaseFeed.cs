using System.Text.Json;
using System.Text.RegularExpressions;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

// Finds the newest release. Everything comes from one address, so releases can move without other changes.
// The request says nothing about the machine or its installation.
public sealed partial class ReleaseFeed(HttpClient client, string address)
{
    // Takes the place of the address, such as for a copy of the releases on the local network.
    public const string AddressVariable = "ALEXANDRIA_RELEASES_URL";

    private const string DefaultAddress = "https://github.com/SpasMilenkov/Project-Alexandria/releases/latest/download/";
    private const string ManifestName = "release-manifest.json";
    private const int MaximumBytes = 64 * 1024;

    internal TimeSpan LookupTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public static string Address =>
        Environment.GetEnvironmentVariable(AddressVariable) is { Length: > 0 } other ? other : DefaultAddress;

    public AvailableRelease FindNewest(CancellationToken cancellationToken) => FindAsync(cancellationToken).GetAwaiter().GetResult();

    private async Task<AvailableRelease> FindAsync(CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(address.TrimEnd('/') + "/", UriKind.Absolute, out var root) || !IsProtected(root))
        {
            throw new UpdateException($"The address for releases, {address}, has to start with https://.");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(LookupTimeout);

        try
        {
            using var response = await client.GetAsync(new Uri(root, ManifestName), HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(MaximumBytes, deadline.Token).ConfigureAwait(false);
            var content = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);

            return Read(content, root);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException($"{root.Host} did not answer in time.");
        }
        catch (HttpRequestException error)
        {
            throw new UpdateException($"{root.Host} could not be asked for the newest release: {UpdateText.Sentence(error.Message)}");
        }
    }

    internal static AvailableRelease Read(string content, Uri root)
    {
        ReleaseManifest? manifest;

        try
        {
            manifest = JsonSerializer.Deserialize(content, UpdateJsonContext.Default.ReleaseManifest);
        }
        catch (JsonException error)
        {
            throw new UpdateException($"{root.Host} did not answer with a release: {UpdateText.Sentence(error.Message)}");
        }

        if (manifest is not { Version: { } label, Commit: { } commit, Builder: { File: { } file, Sha256: { } sha256 } } ||
            !Label().IsMatch(label) || InstalledVersion.NumberOf(label) is not { } number ||
            !Commit().IsMatch(commit) || !FileName().IsMatch(file) || !Checksum().IsMatch(sha256))
        {
            throw new UpdateException($"{root.Host} did not answer with a release this Builder understands.");
        }

        return new AvailableRelease
        {
            Label = label,
            Number = number,
            Commit = commit,
            Archive = new Uri(root, file),
            Sha256 = sha256,
            Notes = Uri.TryCreate(manifest.Notes, UriKind.Absolute, out var notes) && notes.Scheme == Uri.UriSchemeHttps ? notes : null,
        };
    }

    // The checksum travels the same way as the archive, so only the connection protects both. A server
    // on this machine needs no protection.
    private static bool IsProtected(Uri uri) => uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    [GeneratedRegex(@"\A\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?\z")]
    private static partial Regex Label();

    [GeneratedRegex(@"\A[0-9a-f]{40}\z")]
    private static partial Regex Commit();

    [GeneratedRegex(@"\A[0-9A-Za-z][0-9A-Za-z._-]*\.tar\.gz\z")]
    private static partial Regex FileName();

    [GeneratedRegex(@"\A[0-9A-Fa-f]{64}\z")]
    private static partial Regex Checksum();
}
