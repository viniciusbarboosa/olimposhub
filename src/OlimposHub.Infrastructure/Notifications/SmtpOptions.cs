namespace OlimposHub.Infrastructure.Notifications;

/// <summary>
/// Configuração SMTP (seção "Email:Smtp"). Senha SEMPRE via User Secrets / variável de ambiente:
///   Email__Smtp__Host, Email__Smtp__Port, Email__Smtp__User, Email__Smtp__Password, Email__Smtp__From
/// </summary>
public sealed class SmtpOptions
{
    public string Host { get; init; } = string.Empty;
    public int Port { get; init; } = 587;
    public bool EnableSsl { get; init; } = true;
    public string? User { get; init; }
    public string? Password { get; init; }
    public string From { get; init; } = "nao-responda@olimposhub.com.br";
    public string FromName { get; init; } = "OlimposHub Argos";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}
