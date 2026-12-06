namespace OlimposHub.Domain.Argos;

/// <summary>
/// Uma execução de um projeto. Nasce em "started" (Running) e termina em "succeeded" ou "failed".
/// Também pode nascer já terminada (job que só avisa o resultado).
/// Persistida no MongoDB (coleção "executions"), removida automaticamente em ExpiresAt (índice TTL).
/// </summary>
public class Execution
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    public ExecutionStatus Status { get; set; } = ExecutionStatus.Running;

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public long? DurationMs { get; set; }

    /// <summary>JSON enviado no "started" (texto, como veio).</summary>
    public string? StartPayload { get; set; }

    /// <summary>JSON enviado no "succeeded"/"failed".</summary>
    public string? ResultPayload { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Quando o Mongo apaga o documento (retenção do plano).</summary>
    public DateTime ExpiresAt { get; set; }

    public bool IsFinished => Status != ExecutionStatus.Running;

    /// <summary>Fecha a execução com o status final e calcula a duração.</summary>
    public void Finish(ExecutionStatus status, string? payload, DateTime now)
    {
        if (status == ExecutionStatus.Running)
            throw new ArgumentException("Status final precisa ser Succeeded ou Failed.", nameof(status));
        if (IsFinished)
            throw new InvalidOperationException("Execução já finalizada.");

        Status = status;
        ResultPayload = payload;
        FinishedAt = now;
        DurationMs = (long)Math.Max(0, (now - StartedAt).TotalMilliseconds);
    }
}
