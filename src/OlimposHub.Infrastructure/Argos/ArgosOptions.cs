namespace OlimposHub.Infrastructure.Argos;

/// <summary>Configurações do Argos (seção "Argos" do appsettings / variáveis Argos__*).</summary>
public sealed class ArgosOptions
{
    /// <summary>Fuso usado para agrupar execuções por dia e mostrar horários.</summary>
    public string TimeZoneId { get; init; } = "America/Sao_Paulo";

    /// <summary>URL pública da Api de ingestão, mostrada nos exemplos (ex.: https://olimposhub.com.br).</summary>
    public string PublicApiUrl { get; init; } = "http://localhost:5043";

    /// <summary>URL pública do painel (links nos e-mails).</summary>
    public string PublicAppUrl { get; init; } = "http://localhost:5200";

    private TimeZoneInfo? _timeZone;
    public TimeZoneInfo TimeZone => _timeZone ??= FindTimeZone(TimeZoneId);

    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone);

    private static TimeZoneInfo FindTimeZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
    }
}
