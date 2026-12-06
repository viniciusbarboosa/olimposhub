namespace OlimposHub.Application.Notifications;

public sealed record EmailMessage(string To, string Subject, string HtmlBody, string TextBody);

/// <summary>Envio de e-mail. Implementação SMTP em Infrastructure/Notifications (ainda não registrada).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}
