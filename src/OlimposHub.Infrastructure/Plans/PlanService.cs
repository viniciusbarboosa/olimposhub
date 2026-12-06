using MongoDB.Driver;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Plans;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Plans;

public sealed class PlanService(ArgosMongoContext mongo) : IPlanService
{
    // TODO(plano-pro): ler a assinatura do usuário (tabela subscriptions no Postgres / Stripe) e devolver os limites dela.
    public Task<PlanLimits> GetLimitsAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(PlanLimits.Free);

    public async Task<PlanUsageDto> GetUsageAsync(Guid userId, CancellationToken ct = default)
    {
        var limits = await GetLimitsAsync(userId, ct);
        var projects = (int)await mongo.Projects.CountDocumentsAsync(p => p.UserId == userId, cancellationToken: ct);
        var usage = await mongo.Usage.Find(u => u.Id == UsageId(userId, DateTime.UtcNow)).FirstOrDefaultAsync(ct);

        return new PlanUsageDto(
            limits.Name, projects, limits.MaxProjects,
            usage?.Executions ?? 0, limits.MaxExecutionsPerMonth,
            limits.RetentionDays, limits.MaxPayloadBytes);
    }

    /// <summary>
    /// Soma 1 execução no mês, de forma atômica, só se ainda estiver abaixo do limite.
    /// Truque: o filtro exige "executions &lt; limite"; no limite ele não acha o documento, o upsert tenta
    /// inserir outro com o mesmo _id e o Mongo recusa (chave duplicada) = limite atingido.
    /// </summary>
    internal static async Task<bool> TryConsumeExecutionAsync(ArgosMongoContext mongo, Guid userId, int limit, DateTime nowUtc, CancellationToken ct)
    {
        var id = UsageId(userId, nowUtc);
        var filter = Builders<MonthlyUsage>.Filter.Eq(u => u.Id, id) & Builders<MonthlyUsage>.Filter.Lt(u => u.Executions, limit);
        var update = Builders<MonthlyUsage>.Update
            .Inc(u => u.Executions, 1)
            .SetOnInsert(u => u.UserId, userId)
            .SetOnInsert(u => u.Month, nowUtc.ToString("yyyy-MM"));
        try
        {
            await mongo.Usage.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, ct);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    // O mês é contado em UTC (vira à meia-noite UTC do dia 1).
    private static string UsageId(Guid userId, DateTime nowUtc) => $"{userId:N}:{nowUtc:yyyy-MM}";
}
