using MongoDB.Bson;
using MongoDB.Driver;
using OlimposHub.Application.Argos;
using OlimposHub.Domain.Argos;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Argos;

public sealed class ArgosAnalyticsService(ArgosMongoContext mongo, ArgosOptions options) : IArgosAnalyticsService
{
    public async Task<ExecutionStatsDto> GetStatsAsync(Guid userId, Guid? projectId, int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 1, 90);

        // Período: do início do dia (no fuso configurado) de "days - 1" dias atrás até agora.
        var todayLocal = DateOnly.FromDateTime(options.ToLocal(DateTime.UtcNow));
        var firstDay = todayLocal.AddDays(-(days - 1));
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(firstDay.ToDateTime(TimeOnly.MinValue), options.TimeZone);

        var match = new BsonDocument
        {
            { "userId", new BsonBinaryData(userId, GuidRepresentation.Standard) },
            { "startedAt", new BsonDocument("$gte", fromUtc) },
        };
        if (projectId is { } pid) match.Add("projectId", new BsonBinaryData(pid, GuidRepresentation.Standard));

        // Uma ida ao banco: $facet calcula a contagem por dia/status e as durações em paralelo.
        var pipeline = new[]
        {
            new BsonDocument("$match", match),
            new BsonDocument("$facet", new BsonDocument
            {
                { "daily", new BsonArray
                    {
                        new BsonDocument("$group", new BsonDocument
                        {
                            { "_id", new BsonDocument
                                {
                                    { "day", new BsonDocument("$dateToString", new BsonDocument { { "format", "%Y-%m-%d" }, { "date", "$startedAt" }, { "timezone", options.TimeZoneId } }) },
                                    { "status", "$status" },
                                } },
                            { "count", new BsonDocument("$sum", 1) },
                            { "durSum", new BsonDocument("$sum", "$durationMs") },
                            { "durCount", new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray { new BsonDocument("$isNumber", "$durationMs"), 1, 0 })) },
                        }),
                    } },
                { "durations", new BsonArray
                    {
                        new BsonDocument("$match", new BsonDocument("durationMs", new BsonDocument("$ne", BsonNull.Value))),
                        new BsonDocument("$group", new BsonDocument
                        {
                            { "_id", BsonNull.Value },
                            { "avg", new BsonDocument("$avg", "$durationMs") },
                            { "p95", new BsonDocument("$percentile", new BsonDocument { { "input", "$durationMs" }, { "p", new BsonArray { 0.95 } }, { "method", "approximate" } }) },
                        }),
                    } },
            }),
        };

        var facet = await mongo.Executions.Aggregate<BsonDocument>(pipeline, cancellationToken: ct).FirstOrDefaultAsync(ct);

        var counts = new Dictionary<(DateOnly Day, ExecutionStatus Status), int>();
        var durations = new Dictionary<DateOnly, (double Sum, int Count)>();
        foreach (var row in facet?["daily"].AsBsonArray ?? [])
        {
            var key = row["_id"].AsBsonDocument;
            var day = DateOnly.Parse(key["day"].AsString);
            counts[(day, Enum.Parse<ExecutionStatus>(key["status"].AsString))] = row["count"].AsInt32;

            var current = durations.GetValueOrDefault(day);
            durations[day] = (current.Sum + row["durSum"].ToDouble(), current.Count + row["durCount"].AsInt32);
        }

        // Preenche dias sem execução com zero (o gráfico precisa de todos os dias).
        var daily = Enumerable.Range(0, days).Select(i =>
        {
            var day = firstDay.AddDays(i);
            return new DailyExecutionsDto(day,
                counts.GetValueOrDefault((day, ExecutionStatus.Succeeded)),
                counts.GetValueOrDefault((day, ExecutionStatus.Failed)),
                counts.GetValueOrDefault((day, ExecutionStatus.Running)),
                durations.TryGetValue(day, out var d) && d.Count > 0 ? d.Sum / d.Count : null);
        }).ToList();

        double? avg = null, p95 = null;
        if (facet?["durations"].AsBsonArray is { Count: > 0 } overall)
        {
            avg = overall[0]["avg"].ToDouble();
            p95 = overall[0]["p95"].AsBsonArray[0].ToDouble();
        }

        return new ExecutionStatsDto(
            days,
            daily.Sum(d => d.Total),
            daily.Sum(d => d.Succeeded),
            daily.Sum(d => d.Failed),
            daily.Sum(d => d.Running),
            avg, p95, daily);
    }

    public async Task<IReadOnlyList<ExecutionDto>> GetRecentExecutionsAsync(
        Guid userId, Guid? projectId, ExecutionStatus? status, int limit, CancellationToken ct = default)
    {
        var filter = Builders<Execution>.Filter.Eq(e => e.UserId, userId);
        if (projectId is { } pid) filter &= Builders<Execution>.Filter.Eq(e => e.ProjectId, pid);
        if (status is { } st) filter &= Builders<Execution>.Filter.Eq(e => e.Status, st);

        var executions = await mongo.Executions.Find(filter)
            .SortByDescending(e => e.StartedAt)
            .Limit(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        var names = (await mongo.Projects.Find(p => p.UserId == userId).Project(p => new { p.Id, p.Name }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => p.Name);

        return executions.Select(e => new ExecutionDto(
            e.Id, e.ProjectId, names.GetValueOrDefault(e.ProjectId, "(projeto removido)"),
            e.Status, e.StartedAt, e.FinishedAt, e.DurationMs, e.StartPayload, e.ResultPayload)).ToList();
    }
}
