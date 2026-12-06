using MongoDB.Driver;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Notifications;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Argos;
using OlimposHub.Infrastructure.Mongo;
using OlimposHub.Infrastructure.Plans;

namespace OlimposHub.Infrastructure.Argos;

public sealed class ExecutionIngestionService(
    ArgosMongoContext mongo,
    IPlanService plans,
    IFailureNotificationService failureNotifications) : IExecutionIngestionService
{
    public async Task<ApiKeyContext?> AuthenticateAsync(string apiKey, CancellationToken ct = default)
    {
        if (!ApiKeyGenerator.LooksValid(apiKey)) return null;

        var hash = ApiKeyGenerator.ComputeHash(apiKey);
        var key = await mongo.ApiKeys.Find(k => k.Hash == hash).FirstOrDefaultAsync(ct);
        if (key is null) return null;

        var project = await mongo.Projects.Find(p => p.Id == key.ProjectId).FirstOrDefaultAsync(ct);
        if (project is null) return null;

        // "Último uso" gravado no máximo 1x por minuto (evita uma escrita extra a cada chamada).
        var now = DateTime.UtcNow;
        if (key.LastUsedAt is null || now - key.LastUsedAt > TimeSpan.FromMinutes(1))
        {
            await mongo.ApiKeys.UpdateOneAsync(k => k.Id == key.Id,
                Builders<ProjectApiKey>.Update.Set(k => k.LastUsedAt, now), cancellationToken: ct);
        }

        return new ApiKeyContext(project.Id, project.UserId, project.Name, project.NotifyOnFailure);
    }

    public async Task<IngestResult> StartAsync(ApiKeyContext context, string? payload, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var limits = await plans.GetLimitsAsync(context.UserId, ct);
        if (!await PlanService.TryConsumeExecutionAsync(mongo, context.UserId, limits.MaxExecutionsPerMonth, now, ct))
            return new IngestResult(IngestOutcome.MonthlyLimitReached);

        var execution = new Execution
        {
            ProjectId = context.ProjectId,
            UserId = context.UserId,
            Status = ExecutionStatus.Running,
            StartedAt = now,
            StartPayload = payload,
            CreatedAt = now,
            ExpiresAt = now.AddDays(limits.RetentionDays),
        };
        await mongo.Executions.InsertOneAsync(execution, cancellationToken: ct);
        return new IngestResult(IngestOutcome.Ok, execution.Id, execution.Status);
    }

    public async Task<IngestResult> FinishAsync(
        ApiKeyContext context, Guid? executionId, ExecutionStatus status, string? payload, CancellationToken ct = default)
    {
        if (status == ExecutionStatus.Running)
            throw new ArgumentException("Use StartAsync para execuções em andamento.", nameof(status));

        var now = DateTime.UtcNow;
        Execution execution;

        if (executionId is { } id)
        {
            // Fecha uma execução aberta por "started".
            var found = await mongo.Executions.Find(e => e.Id == id && e.ProjectId == context.ProjectId).FirstOrDefaultAsync(ct);
            if (found is null) return new IngestResult(IngestOutcome.NotFound);
            if (found.IsFinished) return new IngestResult(IngestOutcome.AlreadyFinished, found.Id, found.Status, found.DurationMs);

            found.Finish(status, payload, now);
            // O filtro "ainda Running" impede que duas chamadas simultâneas fechem a mesma execução.
            var result = await mongo.Executions.ReplaceOneAsync(
                e => e.Id == id && e.Status == ExecutionStatus.Running, found, cancellationToken: ct);
            if (result.ModifiedCount == 0) return new IngestResult(IngestOutcome.AlreadyFinished, found.Id);
            execution = found;
        }
        else
        {
            // Job que só avisa o resultado: cria a execução já finalizada (sem duração conhecida).
            var limits = await plans.GetLimitsAsync(context.UserId, ct);
            if (!await PlanService.TryConsumeExecutionAsync(mongo, context.UserId, limits.MaxExecutionsPerMonth, now, ct))
                return new IngestResult(IngestOutcome.MonthlyLimitReached);

            execution = new Execution
            {
                ProjectId = context.ProjectId,
                UserId = context.UserId,
                Status = status,
                StartedAt = now,
                FinishedAt = now,
                ResultPayload = payload,
                CreatedAt = now,
                ExpiresAt = now.AddDays(limits.RetentionDays),
            };
            await mongo.Executions.InsertOneAsync(execution, cancellationToken: ct);
        }

        if (execution.Status == ExecutionStatus.Failed)
            await failureNotifications.NotifyFailureAsync(context, execution, ct);

        return new IngestResult(IngestOutcome.Ok, execution.Id, execution.Status, execution.DurationMs);
    }
}
