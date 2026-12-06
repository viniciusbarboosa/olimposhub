using System.Net;
using OlimposHub.Application.Notifications;
using OlimposHub.Domain.Argos;

namespace OlimposHub.Infrastructure.Notifications;

/// <summary>Monta o e-mail de "execução falhou".</summary>
public static class FailureEmailTemplate
{
    public static EmailMessage Build(string to, string projectName, Execution execution, string projectUrl, DateTime localTime)
    {
        var subject = $"[Argos] Falha em \"{projectName}\"";
        var payload = string.IsNullOrWhiteSpace(execution.ResultPayload) ? "(sem detalhes)" : execution.ResultPayload;
        var duration = execution.DurationMs is { } ms ? $"{ms / 1000.0:0.#}s" : "-";

        var text =
            $"""
            A execução {execution.Id} do projeto "{projectName}" falhou em {localTime:dd/MM/yyyy HH:mm:ss}.
            Duração: {duration}

            Detalhes enviados:
            {payload}

            Ver no painel: {projectUrl}
            """;

        var html =
            $"""
            <div style="font-family:Arial,sans-serif;max-width:560px">
              <h2 style="color:#d92d20">Falha em "{WebUtility.HtmlEncode(projectName)}"</h2>
              <p>A execução <code>{execution.Id}</code> falhou em <b>{localTime:dd/MM/yyyy HH:mm:ss}</b> (duração: {duration}).</p>
              <p><b>Detalhes enviados:</b></p>
              <pre style="background:#f2f4f7;padding:12px;border-radius:8px;white-space:pre-wrap">{WebUtility.HtmlEncode(payload)}</pre>
              <p><a href="{projectUrl}" style="background:#465fff;color:#fff;padding:10px 16px;border-radius:8px;text-decoration:none">Ver no painel</a></p>
              <p style="color:#98a2b3;font-size:12px">Você recebe este e-mail porque ativou "Notificar quando falhar" neste projeto.</p>
            </div>
            """;

        return new EmailMessage(to, subject, html, text);
    }
}
