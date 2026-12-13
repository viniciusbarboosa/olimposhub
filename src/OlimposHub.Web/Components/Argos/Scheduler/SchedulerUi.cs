using OlimposHub.Infrastructure.Argos;

namespace OlimposHub.Web.Components.Argos.Scheduler;

/// <summary>Textos e formatação do Agendador na tela (horários no fuso do Argos).</summary>
public static class SchedulerUi
{
    /// <summary>"hoje 14:00", "amanhã 08:00", "seg, 15/12 08:00".</summary>
    public static string When(DateTime utc, ArgosOptions options)
    {
        var local = options.ToLocal(utc);
        var today = options.ToLocal(DateTime.UtcNow).Date;
        var day = (local.Date - today).Days switch
        {
            0 => "hoje",
            1 => "amanhã",
            -1 => "ontem",
            _ => local.ToString("ddd, dd/MM"),
        };
        return $"{day} {local:HH:mm}";
    }

    /// <summary>"em 25 min", "em 3 h", "agora".</summary>
    public static string In(DateTime utc)
    {
        var diff = utc - DateTime.UtcNow;
        return diff.TotalMinutes switch
        {
            < 1 => "em instantes",
            < 60 => $"em {(int)Math.Ceiling(diff.TotalMinutes)} min",
            < 1_440 => $"em {(int)diff.TotalHours} h {(int)diff.Minutes:00} min",
            _ => $"em {(int)diff.TotalDays} {((int)diff.TotalDays == 1 ? "dia" : "dias")}",
        };
    }

    public static string Interval(int hours) => hours == 1 ? "A cada 1 hora" : $"A cada {hours} horas";

    /// <summary>Cabeçalhos comuns para adicionar com um clique.</summary>
    public static readonly (string Name, string Placeholder)[] HeaderPresets =
    [
        ("Authorization", "Bearer seu-token"),
        ("X-Api-Key", "sua-chave"),
        ("Content-Type", "application/json"),
        ("Accept", "application/json"),
    ];
}
