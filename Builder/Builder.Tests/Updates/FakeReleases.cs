using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Builder.Updates.Models;

namespace Builder.Tests.Updates;

// A made-up release on a server that answers from memory. Its Builder is a shell script.
internal sealed class FakeReleases : HttpMessageHandler
{
    public const string Commit = "0123456789abcdef0123456789abcdef01234567";
    public const string Root = "https://releases.example/latest/";

    private readonly Dictionary<string, Func<HttpContent>> _files = [];

    public FakeReleases(string version = "0.3.0", string? script = null, bool withSource = true)
    {
        var name = $"alexandria-builder-{version}-linux-x64";
        Archive = Pack(name, script ?? $"#!/bin/sh\necho '{version} {Commit}'\n", withSource);
        Release = new AvailableRelease
        {
            Label = version,
            Number = InstalledVersion.NumberOf(version)!,
            Commit = Commit,
            Archive = new Uri(Root + name + ".tar.gz"),
            Sha256 = Convert.ToHexString(SHA256.HashData(Archive)),
        };
        Serve(name + ".tar.gz", () => new ByteArrayContent(Archive));
    }

    public byte[] Archive { get; }
    public AvailableRelease Release { get; }
    public List<HttpRequestMessage> Requests { get; } = [];

    public void Serve(string file, Func<HttpContent> content) => _files[Root + file] = content;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);

        return Task.FromResult(_files.TryGetValue(request.RequestUri!.ToString(), out var content)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = content() }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static byte[] Pack(string name, string script, bool withSource)
    {
        using var packed = new MemoryStream();

        using (var gzip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, name + "/"));
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name + "/Builder")
            {
                Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(script)),
            });

            if (withSource)
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, name + "/Source/"));
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name + "/Source/VERSION") { DataStream = new MemoryStream("0.3.0"u8.ToArray()) });
            }
        }

        return packed.ToArray();
    }
}
