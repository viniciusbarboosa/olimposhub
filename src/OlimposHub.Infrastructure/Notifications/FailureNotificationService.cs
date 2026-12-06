using Microsoft.Extensions.Logging;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Notifications;
using OlimposHub.Domain.Argos;

// using Microsoft.EntityFrameworkCore;     // ALERTAS POR E-MAIL: descomentar junto com o bloco abaixo
// using OlimposHub.Infrastructure.Argos;
// using OlimposHub.Infrastructure.Persistence;

namespace OlimposHub.Infrastructure.Notifications;

/// <summary>
/// Chamado pela ingestão quando uma execução termina com falha.
/// HOJE: só registra no log. O envio de e-mail está pronto e comentado.
///
/// ALERTAS POR E-MAIL — para ativar:
///   1. Configure Email:Smtp:* (User Secrets / variáveis Email__Smtp__*).
///   2. Em DependencyInjection.cs, descomente o registro de SmtpOptions e IEmailSender.
///   3. Aqui, descomente os usings, os parâmetros do construtor e o bloco em NotifyFailureAsync.
///   4. (Recomendado com volume alto) enviar em segundo plano (Channel + BackgroundService)
///      para a resposta da Api não esperar o SMTP.
/// </summary>
public sealed class FailureNotificationService : IFailureNotificationService
{
    private readonly ILogger<FailureNotificationService> _logger;
    // private readonly OlimposDbContext _db;
    // private readonly IEmailSender _emailSender;
    // private readonly ArgosOptions _options;

    public FailureNotificationService(
        ILogger<FailureNotificationService> logger
        // , OlimposDbContext db
        // , IEmailSender emailSender
        // , ArgosOptions options
        )
    {
        _logger = logger;
        // _db = db;
        // _emailSender = emailSender;
        // _options = options;
    }

    public async Task NotifyFailureAsync(ApiKeyContext project, Execution execution, CancellationToken ct = default)
    {
        if (!project.NotifyOnFailure) return;

        _logger.LogInformation(
            "Execução {ExecutionId} falhou no projeto {ProjectName} ({ProjectId}); alerta por e-mail ainda desativado.",
            execution.Id, project.ProjectName, project.ProjectId);

        // var email = await _db.UserProfiles
        //     .Where(u => u.Id == project.UserId)
        //     .Select(u => u.Email)
        //     .FirstOrDefaultAsync(ct);
        // if (string.IsNullOrWhiteSpace(email))
        // {
        //     _logger.LogWarning("Usuário {UserId} sem e-mail: alerta de falha não enviado.", project.UserId);
        //     return;
        // }
        //
        // var message = FailureEmailTemplate.Build(
        //     to: email,
        //     projectName: project.ProjectName,
        //     execution: execution,
        //     projectUrl: $"{_options.PublicAppUrl.TrimEnd('/')}/projetos/{project.ProjectId}",
        //     localTime: _options.ToLocal(execution.FinishedAt ?? DateTime.UtcNow));
        //
        // try
        // {
        //     await _emailSender.SendAsync(message, ct);
        // }
        // catch (Exception ex)
        // {
        //     // Falha no e-mail não pode derrubar a ingestão: só registra.
        //     _logger.LogError(ex, "Erro ao enviar alerta de falha do projeto {ProjectId}.", project.ProjectId);
        // }

        await Task.CompletedTask;
    }
}
