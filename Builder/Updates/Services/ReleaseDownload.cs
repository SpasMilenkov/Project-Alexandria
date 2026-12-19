using System.ComponentModel;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Common;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

// Brings a release into the folder where the installation keeps its versions. Until the whole release
// is there and its Builder has run once, nothing else in that folder changes.
public sealed class ReleaseDownload(HttpClient client, IProcessRunner runner)
{
    private const string ArchiveSuffix = ".tar.gz";
    private const int BufferBytes = 128 * 1024;

    // Between two pieces, so a slow connection can take as long as it needs.
    internal TimeSpan StallTimeout { get; init; } = TimeSpan.FromMinutes(1);
    internal TimeSpan TrialTimeout { get; init; } = TimeSpan.FromSeconds(30);

    // Returns the folder with the release.
    public string Run(AvailableRelease release, string settingsFolder, Action<string> tell, CancellationToken cancellationToken) =>
        RunAsync(release, settingsFolder, tell, cancellationToken).GetAwaiter().GetResult();

    private async Task<string> RunAsync(AvailableRelease release, string settingsFolder, Action<string> tell, CancellationToken cancellationToken)
    {
        var versions = new UpdateFolder(settingsFolder);
        using var held = versions.Lock();

        if (versions.Unfinished() is not null) throw new UpdateException(UpdateText.SettleFirst);

        var destination = versions.ForVersion(release.Label);
        var unpacked = versions.Download;
        var archive = unpacked + ArchiveSuffix;

        try
        {
            // Left behind when the last download was cut off.
            File.Delete(archive);
            UpdateFolder.Remove(unpacked);

            await FetchAsync(release, archive, tell, cancellationToken).ConfigureAwait(false);

            tell($"Unpacking Alexandria {release.Label}…");
            PrivateStorage.CreateFolder(unpacked);
            await UnpackAsync(archive, unpacked, cancellationToken).ConfigureAwait(false);
            var folder = Path.Combine(unpacked, Path.GetFileName(release.Archive.LocalPath)[..^ArchiveSuffix.Length]);

            tell("Checking that the new Builder runs here…");
            TryOut(release, folder, cancellationToken);

            UpdateFolder.Remove(destination);
            Directory.Move(folder, destination);

            return destination;
        }
        catch (Exception error) when (error is InvalidDataException || BackupException.Explains(error))
        {
            throw new UpdateException($"Alexandria {release.Label} could not be saved in {destination}: {UpdateText.Sentence(error.Message)} {UpdateText.NothingChanged}");
        }
        finally
        {
            CleanUp(archive, unpacked);
        }
    }

    private async Task FetchAsync(AvailableRelease release, string archive, Action<string> tell, CancellationToken cancellationToken)
    {
        using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        stalled.CancelAfter(StallTimeout);

        await using (var file = PrivateStorage.CreateFile(archive))
        {
            using var response = await Transfer(release, cancellationToken, async () =>
            {
                var answer = await client.GetAsync(release.Archive, HttpCompletionOption.ResponseHeadersRead, stalled.Token).ConfigureAwait(false);

                return answer.EnsureSuccessStatusCode();
            }).ConfigureAwait(false);
            await using var content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var total = response.Content.Headers.ContentLength;
            var buffer = new byte[BufferBytes];
            long received = 0;

            while (true)
            {
                stalled.CancelAfter(StallTimeout);
                var count = await Transfer(release, cancellationToken, () => content.ReadAsync(buffer, stalled.Token).AsTask()).ConfigureAwait(false);

                if (count == 0) break;

                hash.AppendData(buffer, 0, count);
                await file.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                received += count;
                tell($"Downloading Alexandria {release.Label}… {BackupText.Size(received)}" + (total is { } size ? $" of {BackupText.Size(size)}" : string.Empty));
            }
        }

        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException($"The download of Alexandria {release.Label} is damaged: its checksum is not the one of the release. " +
                                      $"{UpdateText.NothingChanged} Try it again.");
        }
    }

    // Told apart from a problem with the disk, which the same kind of exception reports.
    private static async Task<T> Transfer<T>(AvailableRelease release, CancellationToken cancellationToken, Func<Task<T>> step)
    {
        try
        {
            return await step().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException($"{release.Archive.Host} stopped sending Alexandria {release.Label}. {UpdateText.NothingChanged} Try it again.");
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            throw new UpdateException($"Alexandria {release.Label} could not be downloaded from {release.Archive.Host}: {UpdateText.Sentence(error.Message)} {UpdateText.NothingChanged}");
        }
    }

    private static async Task UnpackAsync(string archive, string destination, CancellationToken cancellationToken)
    {
        await using var file = File.OpenRead(archive);
        await using var content = new GZipStream(file, CompressionMode.Decompress);
        await TarFile.ExtractToDirectoryAsync(content, destination, overwriteFiles: false, cancellationToken).ConfigureAwait(false);
    }

    // Also finds out here, rather than once it has taken over, when the machine is too old for it.
    private void TryOut(AvailableRelease release, string folder, CancellationToken cancellationToken)
    {
        var copy = new ReleaseFolder { Folder = folder, Label = release.Label, Number = release.Number, Commit = release.Commit };

        if (!File.Exists(copy.Executable) || !Directory.Exists(copy.Source))
        {
            throw new UpdateException($"The download of Alexandria {release.Label} is not complete. {UpdateText.NothingChanged}");
        }

        var start = new ProcessStartInfo(copy.Executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("--version");
        ProcessResult answer;

        try
        {
            answer = runner.Run(start, TrialTimeout, cancellationToken);
        }
        catch (Win32Exception error)
        {
            throw new UpdateException($"The Builder of Alexandria {release.Label} cannot be started here: {UpdateText.Sentence(error.Message)} {UpdateText.NothingChanged}");
        }

        if (!answer.Succeeded)
        {
            var reason = answer.TimedOut ? "It did not answer." : UpdateText.Sentence(answer.StandardError.Trim());

            throw new UpdateException($"The Builder of Alexandria {release.Label} does not run on this machine, which may be too old for it. " +
                                      $"{reason} {UpdateText.NothingChanged}");
        }

        if (answer.StandardOutput.Trim() != $"{release.Label} {release.Commit}")
        {
            throw new UpdateException($"The download says it is Alexandria {answer.StandardOutput.Trim()} instead of {release.Label}. {UpdateText.NothingChanged}");
        }
    }

    private static void CleanUp(string archive, string unpacked)
    {
        try
        {
            File.Delete(archive);
            UpdateFolder.Remove(unpacked);
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            Trace.TraceWarning("What is left of a download could not be removed: " + error.Message);
        }
    }
}
