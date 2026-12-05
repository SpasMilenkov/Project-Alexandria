using Alexandria.Common.Audit;
using Alexandria.Data.Audit;
using Alexandria.Data.Context;
using Alexandria.Infrastructure.Audit;
using Alexandria.Data.Seeders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Infrastructure;

public static class DatabaseExtensions
{
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration config)
    {
        services.AddScoped<AuditContext>();
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditActorAccessor, AuditActorAccessor>();
        services.AddScoped<IAuditWriter, AuditWriter>();

        services.AddDbContext<AlexandriaDbContext>((sp, opt) =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            opt.UseNpgsql(configuration.GetConnectionString("AlexandriaPostgres"));
        });
        services.AddScoped<AdminSeeder>();
        services.AddScoped<TagSeeder>();
        return services;
    }
}