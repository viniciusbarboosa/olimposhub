using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using OlimposHub.Application.Admin;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Argos.Database;
using OlimposHub.Application.Argos.Mocks;
using OlimposHub.Application.Argos.Scheduler;
using OlimposHub.Application.Security;
using OlimposHub.Application.Interfaces;
using OlimposHub.Application.Feedback;
using OlimposHub.Application.Notifications;
using OlimposHub.Application.Plans;
using OlimposHub.Infrastructure.Admin;
using OlimposHub.Infrastructure.Argos;
using OlimposHub.Infrastructure.Argos.Database;
using OlimposHub.Infrastructure.Argos.Mocks;
using OlimposHub.Infrastructure.Argos.Scheduler;
using OlimposHub.Infrastructure.Feedback;
using OlimposHub.Infrastructure.Security;
using OlimposHub.Infrastructure.Mongo;
using OlimposHub.Infrastructure.Notifications;
using OlimposHub.Infrastructure.Persistence;
using OlimposHub.Infrastructure.Plans;
using OlimposHub.Infrastructure.Services;

namespace OlimposHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // ===== PostgreSQL (usuários; planos/assinaturas depois) =====
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Postgres não configurada (use User Secrets localmente ou a variável ConnectionStrings__Postgres no Docker).");

        services.AddDbContext<OlimposDbContext>(options => options
            .UseNpgsql(postgres)
            .UseSnakeCaseNamingConvention());

        services.AddScoped<IUserSyncService, UserSyncService>();

        // ===== MongoDB (Argos: projetos, chaves, execuções) =====
        var mongo = configuration.GetConnectionString("Mongo")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Mongo não configurada (ex.: mongodb://localhost:27017; no Docker: ConnectionStrings__Mongo).");
        var mongoDatabase = configuration["Mongo:Database"] ?? "olimposhub";

        services.AddSingleton<IMongoClient>(_ => new MongoClient(mongo));
        services.AddSingleton(sp => new ArgosMongoContext(sp.GetRequiredService<IMongoClient>(), mongoDatabase));

        services.AddSingleton(new ArgosOptions
        {
            TimeZoneId = configuration["Argos:TimeZone"] ?? "America/Sao_Paulo",
            PublicApiUrl = configuration["Argos:PublicApiUrl"] ?? "http://localhost:5043",
            PublicAppUrl = configuration["Argos:PublicAppUrl"] ?? "http://localhost:5200",
        });

        services.AddScoped<IPlanService, PlanService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IExecutionIngestionService, ExecutionIngestionService>();
        services.AddScoped<IArgosAnalyticsService, ArgosAnalyticsService>();
        services.AddScoped<IFailureNotificationService, FailureNotificationService>();

        // Argos Database: uma implementação atende a tela e a API (mesma instância no escopo).
        services.AddScoped<ArgosDatabaseService>();
        services.AddScoped<IArgosDatabaseService>(sp => sp.GetRequiredService<ArgosDatabaseService>());
        services.AddScoped<IDatabaseApiService>(sp => sp.GetRequiredService<ArgosDatabaseService>());

        // Argos Mocks: tela (IArgosMocksService) e chamada pública (IMockRuntimeService).
        services.AddScoped<ArgosMocksService>();
        services.AddScoped<IArgosMocksService>(sp => sp.GetRequiredService<ArgosMocksService>());
        services.AddScoped<IMockRuntimeService>(sp => sp.GetRequiredService<ArgosMocksService>());

        // Área /admin (papel lido do banco) e Sugestões e bugs (usuário + admin na mesma implementação).
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<FeedbackService>();
        services.AddScoped<IFeedbackService>(sp => sp.GetRequiredService<FeedbackService>());
        services.AddScoped<IAdminFeedbackService>(sp => sp.GetRequiredService<FeedbackService>());

        // ===== Segredos (DataProtection) =====
        // Criptografa o cookie de login (Web) e os cabeçalhos do Agendador (Web grava, Worker lê).
        // Os dois processos PRECISAM do mesmo nome de aplicação e da mesma pasta de chaves
        // (Docker: volume dataprotection_keys em /app/keys nos dois; local: perfil do Windows, igual para ambos).
        var dataProtection = services.AddDataProtection().SetApplicationName("OlimposHub");
        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

        // Argos Agendador: tela (IArgosSchedulerService) e motor usado pelo Worker (ScheduleRunner).
        services.AddScoped<IArgosSchedulerService, ArgosSchedulerService>();
        services.AddScoped<ScheduleRunner>();
        services.AddSingleton<SafeSchedulerHttp>();

        // ===== ALERTAS POR E-MAIL (pronto, desativado) =====
        // Descomente quando configurar Email:Smtp:* e ative o bloco em FailureNotificationService.
        // services.AddSingleton(new SmtpOptions
        // {
        //     Host = configuration["Email:Smtp:Host"] ?? string.Empty,
        //     Port = int.TryParse(configuration["Email:Smtp:Port"], out var smtpPort) ? smtpPort : 587,
        //     EnableSsl = !bool.TryParse(configuration["Email:Smtp:EnableSsl"], out var ssl) || ssl,
        //     User = configuration["Email:Smtp:User"],
        //     Password = configuration["Email:Smtp:Password"],
        //     From = configuration["Email:Smtp:From"] ?? "nao-responda@olimposhub.com.br",
        // });
        // services.AddSingleton<IEmailSender, SmtpEmailSender>();

        return services;
    }

    /// <summary>
    /// Prepara os bancos ao subir a aplicação: aplica as migrations do Postgres (se pedido) e cria os índices do Mongo.
    /// Tenta algumas vezes, porque no Docker o banco pode estar terminando de iniciar.
    /// </summary>
    public static async Task InitializeInfrastructureAsync(this IServiceProvider services, bool applyMigrations, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("OlimposHub.Startup");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (applyMigrations)
                {
                    await scope.ServiceProvider.GetRequiredService<OlimposDbContext>().Database.MigrateAsync(ct);
                    logger.LogInformation("Migrations do PostgreSQL aplicadas.");
                }

                await scope.ServiceProvider.GetRequiredService<ArgosMongoContext>().EnsureIndexesAsync(ct);
                logger.LogInformation("Índices do MongoDB verificados.");
                return;
            }
            catch (Exception ex) when (attempt < 10)
            {
                logger.LogWarning(ex, "Banco ainda indisponível (tentativa {Attempt}/10). Tentando de novo em 3s...", attempt);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }
    }
}
