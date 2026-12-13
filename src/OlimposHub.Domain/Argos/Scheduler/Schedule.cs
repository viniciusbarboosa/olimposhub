using System.Text.RegularExpressions;

namespace OlimposHub.Domain.Argos.Scheduler;

/// <summary>
/// Um agendamento do Argos (coleção "schedules"): chama uma URL do usuário a cada N horas.
/// Quem executa é o OlimposHub.Worker; cada chamada vira uma execução do projeto escolhido (Monitoramento).
/// </summary>
public sealed class Schedule
{
    public const int NameMaxLength = 60;
    public const int UrlMaxLength = 2_000;

    /// <summary>Métodos aceitos.</summary>
    public static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Projeto do Monitoramento onde as execuções aparecem.</summary>
    public Guid ProjectId { get; set; }

    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;

    // ===== Requisição =====
    public string Method { get; set; } = "GET";
    public string Url { get; set; } = string.Empty;

    /// <summary>Cabeçalhos: o valor fica sempre criptografado (nunca volta para a tela).</summary>
    public List<ScheduleHeader> Headers { get; set; } = [];

    /// <summary>Corpo enviado em POST/PUT/PATCH/DELETE (texto como o usuário escreveu).</summary>
    public string? Body { get; set; }

    // ===== Quando roda (ver ScheduleTiming) =====
    public int IntervalHours { get; set; } = 1;

    /// <summary>Horário de início, em minutos desde 00:00 (fuso do Argos).</summary>
    public int StartMinute { get; set; }

    /// <summary>Horário de fim (minutos desde 00:00). Null = sem fim: roda o dia todo.</summary>
    public int? EndMinute { get; set; }

    /// <summary>Primeira execução "teórica" (sem horário de fim): as próximas são Anchor + k × intervalo.</summary>
    public DateTime AnchorUtc { get; set; }

    /// <summary>Próxima execução programada (o Worker busca por Enabled + NextRunAt).</summary>
    public DateTime NextRunAt { get; set; }

    /// <summary>"Executar agora" pedido pela tela e ainda não atendido pelo Worker.</summary>
    public DateTime? RunRequestedAt { get; set; }

    /// <summary>Último "Executar agora" (para limitar a 1 por minuto).</summary>
    public DateTime? LastManualRunAt { get; set; }

    /// <summary>Avisar por e-mail quando falhar (o envio ainda está desativado; a preferência já fica salva).</summary>
    public bool NotifyOnFailure { get; set; }

    // ===== Última execução (resumo; o histórico completo fica no Monitoramento) =====
    public ScheduleLastRun? LastRun { get; set; }
    public int ConsecutiveFailures { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ScheduleWindow Window => new(IntervalHours, StartMinute, EndMinute, AnchorUtc);

    public static bool IsValidMethod(string? method) => method is not null && Methods.Contains(method);

    /// <summary>GET não manda corpo.</summary>
    public static bool MethodAllowsBody(string method) => method != "GET";
}

/// <summary>Um cabeçalho do agendamento. Id fixo ("h_1a2b3c4d") para manter o valor salvo ao renomear.</summary>
public sealed partial class ScheduleHeader
{
    public const int NameMaxLength = 64;
    public const int ValueMaxLength = 4_000;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Valor criptografado (DataProtection). Só o Worker abre, na hora de chamar.</summary>
    public string ProtectedValue { get; set; } = string.Empty;

    public static string NewId() => "h_" + Guid.NewGuid().ToString("N")[..8];

    public static bool IsValidId(string? id) => id is not null && IdRegex().IsMatch(id);

    [GeneratedRegex("^h_[a-z0-9]{8}$")]
    private static partial Regex IdRegex();
}

public enum ScheduleRunStatus
{
    Succeeded,
    Failed,

    /// <summary>Não chamou a URL (limite mensal de execuções, projeto apagado...).</summary>
    Skipped,
}

public sealed class ScheduleLastRun
{
    public DateTime At { get; set; }
    public ScheduleRunStatus Status { get; set; }
    public int? HttpStatus { get; set; }
    public long? DurationMs { get; set; }
    public string? Error { get; set; }
    public Guid? ExecutionId { get; set; }

    /// <summary>Foi pelo botão "Executar agora".</summary>
    public bool Manual { get; set; }
}
