using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OlimposHub.Application.Interfaces;
using OlimposHub.Infrastructure.Persistence;
using OlimposHub.Infrastructure.Services;

namespace OlimposHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Postgres não configurada (use User Secrets localmente ou a variável ConnectionStrings__Postgres no Docker).");

        services.AddDbContext<OlimposDbContext>(options => options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention());

        services.AddScoped<IUserSyncService, UserSyncService>();

        return services;
    }
}
