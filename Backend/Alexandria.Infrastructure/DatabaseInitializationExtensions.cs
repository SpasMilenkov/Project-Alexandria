using Alexandria.Data.Context;
using Alexandria.Data.Seeders;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Alexandria.Infrastructure;

public static class DatabaseInitializationExtensions
{
    // A migration can rewrite or index a large table, which takes far longer than any request may.
    private static readonly TimeSpan MigrationCommandTimeout = TimeSpan.FromHours(1);

    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<AlexandriaDbContext>>();

        db.Database.SetCommandTimeout(MigrationCommandTimeout);
        await MigrateWithRetryAsync(db, logger);
        db.Database.SetCommandTimeout((int?)null);

        var seeder = scope.ServiceProvider.GetRequiredService<AdminSeeder>();
        await seeder.SeedAsync();

        var tagSeeder = scope.ServiceProvider.GetRequiredService<TagSeeder>();
        await tagSeeder.SeedAsync();
    }

    private static async Task MigrateWithRetryAsync(AlexandriaDbContext db, ILogger logger)
    {
        const int maxRetries = 5;
        var delay = TimeSpan.FromSeconds(2);

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync();
                return;
            }
            // A migration that fails on the data itself fails the same way every time.
            catch (NpgsqlException ex) when (ex.IsTransient && attempt < maxRetries)
            {
                logger.LogWarning(ex,
                    "Database not ready (attempt {Attempt}/{Max}). Retrying in {Delay}s. Error: {Message}",
                    attempt, maxRetries, delay.TotalSeconds, ex.Message);

                await Task.Delay(delay);
                delay *= 2;
            }
        }
    }
}