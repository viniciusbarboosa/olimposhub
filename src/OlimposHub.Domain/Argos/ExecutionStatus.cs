namespace OlimposHub.Domain.Argos;

public enum ExecutionStatus
{
    /// <summary>Em andamento: recebeu "started" e ainda não terminou.</summary>
    Running = 0,

    /// <summary>Concluída com sucesso.</summary>
    Succeeded = 1,

    /// <summary>Terminou com erro.</summary>
    Failed = 2
}
