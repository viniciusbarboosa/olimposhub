namespace OlimposHub.Domain.Plans;

/// <summary>
/// Limites de um plano. Por enquanto só existe o Free (fixo em código);
/// o Pro e a tabela "plans"/"subscriptions" no Postgres entram na próxima etapa.
/// </summary>
public sealed record PlanLimits(
    string Name,
    int MaxProjects,
    int MaxExecutionsPerMonth,
    int RetentionDays,
    int MaxPayloadBytes,
    int MaxDbTables,
    int MaxDbRowsPerTable,
    int MaxDbColumnsPerTable,
    int MaxDbConnections,
    int MaxMockEndpoints,
    int MaxMockScenariosPerEndpoint,
    int MaxMockDelayMs,
    int MaxMockBodyBytes)
{
    public static readonly PlanLimits Free = new(
        Name: "Free",
        MaxProjects: 3,
        MaxExecutionsPerMonth: 5_000,
        RetentionDays: 7,
        MaxPayloadBytes: 16 * 1024,
        // Argos Database
        MaxDbTables: 3,
        MaxDbRowsPerTable: 50,
        MaxDbColumnsPerTable: 12,
        MaxDbConnections: 2,
        // Argos Mocks (atraso baixo de propósito: segura a conexão aberta enquanto espera)
        MaxMockEndpoints: 10,
        MaxMockScenariosPerEndpoint: 5,
        MaxMockDelayMs: 3_000,
        MaxMockBodyBytes: 16 * 1024);
}
