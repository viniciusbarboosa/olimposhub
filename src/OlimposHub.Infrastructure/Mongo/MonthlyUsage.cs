namespace OlimposHub.Infrastructure.Mongo;

/// <summary>Contador de execuções do mês por usuário (coleção "usage_monthly", _id = "{userId}:{yyyy-MM}").</summary>
public sealed class MonthlyUsage
{
    public string Id { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public string Month { get; set; } = string.Empty;
    public int Executions { get; set; }
}
