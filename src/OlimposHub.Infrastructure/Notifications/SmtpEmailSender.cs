using System.Net;
using System.Net.Mail;
using OlimposHub.Application.Notifications;

namespace OlimposHub.Infrastructure.Notifications;

/// <summary>
/// Envio de e-mail via SMTP (Hostinger Mail, Gmail, SES, Resend SMTP...). PRONTO, mas AINDA NÃO REGISTRADO na DI:
/// para ativar, veja os passos "ALERTAS POR E-MAIL" em DependencyInjection.cs e FailureNotificationService.cs.
/// </summary>
public sealed class SmtpEmailSender(SmtpOptions options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (!options.IsConfigured)
            throw new InvalidOperationException("SMTP não configurado (Email:Smtp:Host).");

        using var mail = new MailMessage
        {
            From = new MailAddress(options.From, options.FromName),
            Subject = message.Subject,
            Body = message.TextBody,
        };
        mail.To.Add(message.To);
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, null, "text/html"));

        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.EnableSsl,
            Credentials = string.IsNullOrEmpty(options.User) ? null : new NetworkCredential(options.User, options.Password),
        };
        await client.SendMailAsync(mail, ct);
    }
}
