using MongoDB.Bson;
using MongoDB.Driver;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Argos;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Argos;

public sealed class ProjectService(ArgosMongoContext mongo, IPlanService plans) : IProjectService
{
    public async Task<IReadOnlyList<ProjectSummaryDto>> ListAsync(Guid userId, CancellationToken ct = default)
    {
        var projects = await mongo.Projects.Find(p => p.UserId == userId)
            .SortByDescending(p => p.CreatedAt).ToListAsync(ct);
        if (projects.Count == 0) return [];

        var keys = await mongo.ApiKeys.Find(k => k.UserId == userId).ToListAsync(ct);
        var prefixByProject = keys.GroupBy(k => k.ProjectId).ToDictionary(g => g.Key, g => g.First().Prefix);

        // Números do período de retenção, por projeto, numa única agregação.
        var limits = await plans.GetLimitsAsync(userId, ct);
        var from = DateTime.UtcNow.AddDays(-limits.RetentionDays);
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument { { "userId", new BsonBinaryData(userId, GuidRepresentation.Standard) }, { "startedAt", new BsonDocument("$gte", from) } }),
            new BsonDocument("$sort", new BsonDocument("startedAt", -1)),
            new BsonDocument("$group", new BsonDocument
            {
                { "_id", "$projectId" },
                { "total", new BsonDocument("$sum", 1) },
                { "failed", new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray { new BsonDocument("$eq", new BsonArray { "$status", nameof(ExecutionStatus.Failed) }), 1, 0 })) },
                { "lastStatus", new BsonDocument("$first", "$status") },
                { "lastAt", new BsonDocument("$first", "$startedAt") },
            }),
        };
        var stats = (await mongo.Executions.Aggregate<BsonDocument>(pipeline, cancellationToken: ct).ToListAsync(ct))
            .ToDictionary(d => d["_id"].AsGuid);

        return projects.Select(p =>
        {
            stats.TryGetValue(p.Id, out var s);
            return new ProjectSummaryDto(
                p.Id, p.Name, p.Description, p.NotifyOnFailure,
                prefixByProject.GetValueOrDefault(p.Id, ProjectApiKey.KeyPrefix),
                p.CreatedAt,
                s is null ? null : Enum.Parse<ExecutionStatus>(s["lastStatus"].AsString),
                s?["lastAt"].ToUniversalTime(),
                s?["total"].AsInt32 ?? 0,
                s?["failed"].AsInt32 ?? 0);
        }).ToList();
    }

    public async Task<ProjectDto?> GetAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var project = await FindOwnedAsync(userId, projectId, ct);
        if (project is null) return null;
        var key = await mongo.ApiKeys.Find(k => k.ProjectId == projectId).FirstOrDefaultAsync(ct);
        return ToDto(project, key?.Prefix ?? ProjectApiKey.KeyPrefix);
    }

    public async Task<ProjectWithKeyDto> CreateAsync(Guid userId, CreateProjectRequest request, CancellationToken ct = default)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > Project.NameMaxLength)
            throw new ArgumentException($"O nome é obrigatório e deve ter até {Project.NameMaxLength} caracteres.");
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description?.Length > Project.DescriptionMaxLength)
            throw new ArgumentException($"A descrição deve ter até {Project.DescriptionMaxLength} caracteres.");

        var limits = await plans.GetLimitsAsync(userId, ct);
        var count = await mongo.Projects.CountDocumentsAsync(p => p.UserId == userId, cancellationToken: ct);
        if (count >= limits.MaxProjects)
            throw new PlanLimitExceededException(
                $"O plano {limits.Name} permite até {limits.MaxProjects} projetos. Apague um projeto ou aguarde o plano Pro.");

        var now = DateTime.UtcNow;
        var project = new Project
        {
            UserId = userId,
            Name = name,
            Description = description,
            NotifyOnFailure = request.NotifyOnFailure,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await mongo.Projects.InsertOneAsync(project, cancellationToken: ct);
        var plainKey = await CreateKeyAsync(project, ct);

        return new ProjectWithKeyDto(ToDto(project, plainKey[..ProjectApiKey.VisiblePrefixLength]), plainKey);
    }

    public async Task<bool> UpdateNotifyOnFailureAsync(Guid userId, Guid projectId, bool notify, CancellationToken ct = default)
    {
        var result = await mongo.Projects.UpdateOneAsync(
            p => p.Id == projectId && p.UserId == userId,
            Builders<Project>.Update.Set(p => p.NotifyOnFailure, notify).Set(p => p.UpdatedAt, DateTime.UtcNow),
            cancellationToken: ct);
        return result.MatchedCount == 1;
    }

    public async Task<string?> RegenerateApiKeyAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var project = await FindOwnedAsync(userId, projectId, ct);
        if (project is null) return null;
        await mongo.ApiKeys.DeleteManyAsync(k => k.ProjectId == projectId, ct); // a chave antiga para de funcionar na hora
        return await CreateKeyAsync(project, ct);
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var result = await mongo.Projects.DeleteOneAsync(p => p.Id == projectId && p.UserId == userId, ct);
        if (result.DeletedCount == 0) return false;
        await mongo.ApiKeys.DeleteManyAsync(k => k.ProjectId == projectId, ct);
        await mongo.Executions.DeleteManyAsync(e => e.ProjectId == projectId, ct);
        // Agendamentos que gravavam neste projeto param (não são apagados: o usuário escolhe outro projeto e reativa).
        await mongo.Schedules.UpdateManyAsync(s => s.ProjectId == projectId && s.UserId == userId,
            Builders<Domain.Argos.Scheduler.Schedule>.Update.Set(s => s.Enabled, false), cancellationToken: ct);
        return true;
    }

    private Task<Project?> FindOwnedAsync(Guid userId, Guid projectId, CancellationToken ct) =>
        mongo.Projects.Find(p => p.Id == projectId && p.UserId == userId).FirstOrDefaultAsync(ct)!;

    private async Task<string> CreateKeyAsync(Project project, CancellationToken ct)
    {
        var (plain, prefix, hash) = ApiKeyGenerator.Generate();
        await mongo.ApiKeys.InsertOneAsync(new ProjectApiKey
        {
            ProjectId = project.Id,
            UserId = project.UserId,
            Prefix = prefix,
            Hash = hash,
        }, cancellationToken: ct);
        return plain;
    }

    private static ProjectDto ToDto(Project p, string prefix) =>
        new(p.Id, p.Name, p.Description, p.NotifyOnFailure, prefix, p.CreatedAt);
}
