namespace OlimposHub.Infrastructure.Mongo;

/// <summary>Sinal de vida de um processo do Worker (coleção "worker_heartbeats", _id = nome da tarefa, ex.: "scheduler").</summary>
public sealed class WorkerHeartbeat
{
    public const string SchedulerId = "scheduler";

    public string Id { get; set; } = string.Empty;
    public DateTime LastSeenAt { get; set; }
    public string? Host { get; set; }
}
