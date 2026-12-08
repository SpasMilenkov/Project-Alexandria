using System.Net.Http.Headers;
using Alexandria.Data.Context;
using Alexandria.Tests.Common.Builders;
using AwesomeAssertions;
using Blake3;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Common.Fixtures;

[Collection("FullStack")]
public abstract class FullStackTestBase : IAsyncLifetime
{
    protected readonly AlexandriaFixture Fixture;
    protected AlexandriaWebFactory Factory = null!;
    protected HttpClient Anon = null!;
    protected HttpClient Auth = null!;
    protected readonly Guid UserId = Guid.NewGuid();

    protected FullStackTestBase(AlexandriaFixture fixture)
    {
        Fixture = fixture;
    }

    public async ValueTask InitializeAsync()
    {
        Factory = new AlexandriaWebFactory(Fixture);
    
        try
        {
            Anon = Factory.CreateClient();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"WebApplicationFactory failed to start. Inner: {ex}", ex);
        }

        // Access Services first so startup exceptions surface with the real message
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
    
        Anon = Factory.CreateClient();
        Auth = Factory.CreateAuthenticatedClient(UserId);

        db.Users.Add(new UserBuilder().WithId(UserId).Build());
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Anon.Dispose();
        Auth.Dispose();
        await Factory.DisposeAsync();
        await Fixture.ResetAsync();
    }

    /// <summary>
    /// Returns an authenticated HttpClient for a user other than the primary test user.
    /// Also seeds that user in the database.
    /// </summary>
    protected async Task<(HttpClient Client, Guid OtherUserId)> CreateOtherUserAsync()
    {
        var otherId = Guid.NewGuid();
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        db.Users.Add(new UserBuilder().WithId(otherId).Build());
        await db.SaveChangesAsync();
        return (Factory.CreateAuthenticatedClient(otherId), otherId);
    }

    /// <summary>
    /// Seeds a File with a linked FileVersion and ContentObject, handling the
    /// circular FK (File.CurrentVersionId ↔ FileVersion.FileId) via two SaveChanges passes.
    /// The file is owned by <see cref="UserId"/> by default; pass a configure delegate to override.
    /// </summary>
    protected async Task<File> SeedFileWithVersionAsync(
        Action<FileBuilder>? configure = null,
        Action<FileVersionBuilder>? configureVersion = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        var co = new ContentObjectBuilder().Build();

        var fvb = new FileVersionBuilder()
            .WithContentObject(co)
            .WithCreatedBy(UserId);
        configureVersion?.Invoke(fvb);
        var fv = fvb.Build();

        var fb = new FileBuilder().WithOwner(UserId);
        configure?.Invoke(fb);
        var file = fb.Build();

        // Link FileVersion to File before first save to satisfy FK constraint
        fv.File = file;

        db.ContentObjects.Add(co);
        db.FileVersions.Add(fv);
        db.Files.Add(file);
        await db.SaveChangesAsync();

        // Second pass: wire up the remaining circular FK
        file.CurrentVersionId = fv.Id;
        db.Files.Update(file);
        await db.SaveChangesAsync();

        return file;
    }

    /// <summary>
    /// Seeds a Directory owned by <see cref="UserId"/>. Pass a configure delegate to override defaults.
    /// </summary>
    protected async Task<Directory> SeedDirectoryAsync(
        Guid? parentId = null,
        Action<DirectoryBuilder>? configure = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        var builder = new DirectoryBuilder().WithOwner(UserId).WithParent(parentId);
        configure?.Invoke(builder);
        var dir = builder.Build();

        db.Directories.Add(dir);
        await db.SaveChangesAsync();

        return dir;
    }

    /// <summary>
    /// The digest the server recomputes on finalize, so uploads have to declare this one.
    /// </summary>
    protected static byte[] Blake3Digest(byte[] bytes)
    {
        using var hasher = Hasher.New();
        hasher.Update(bytes);
        return hasher.Finalize().AsSpan().ToArray();
    }

    /// <summary>
    /// Uploads bytes to a signed URL. The content type is part of the signature, so it has to be
    /// the one the upload was initiated with.
    /// </summary>
    protected static async Task PutToUploadUrlAsync(
        string uploadUrl,
        byte[] bytes,
        string contentType,
        CancellationToken ct)
    {
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        using var http = new HttpClient();

        // Signed URLs are always https, but the test Garage only speaks plain http. The signature
        // covers the host rather than the scheme, so this keeps the URL valid.
        using var response = await http.PutAsync(uploadUrl.Replace("https://", "http://"), content, ct);

        var body = await response.Content.ReadAsStringAsync(ct);
        response.IsSuccessStatusCode.Should().BeTrue("Garage answered {0}: {1}", response.StatusCode, body);
    }
}