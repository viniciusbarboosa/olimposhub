using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Plans;
using OlimposHub.Application.Security;
using OlimposHub.Domain.Argos;
using OlimposHub.Domain.Argos.Scheduler;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Argos.Scheduler;

/// <summary>Um agendamento reservado para rodar agora (pela agenda ou pelo botão "Executar agora").</summary>
public sealed record ClaimedRun(Schedule Schedule, bool Manual);

/// <summary>
/// Motor do Agendador, usado pelo OlimposHub.Worker:
/// 1. <see cref="ClaimDueAsync"/> reserva os agendamentos vencidos de forma atômica (avança o NextRunAt na mesma
///    operação), então nada roda duas vezes, mesmo com mais de um Worker.
/// 2. <see cref="RunAsync"/> abre uma execução no Monitoramento (conta no limite mensal), chama a URL e fecha a execução.
/// Worker parado? Ao voltar roda uma vez e segue a agenda (não tenta repor o que perdeu).
/// </summary>
public sealed class ScheduleRunner(
    ArgosMongoContext mongo,
    IExecutionIngestionService ingestion,
    IPlanService plans,
    ISecretProtector secrets,
    SafeSchedulerHttp http,
    ArgosOptions options,
    ILogger<ScheduleRunner> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Sinal de vida (a tela avisa quando o Worker está parado).</summary>
    public Task BeatAsync(CancellationToken ct) =>
        mongo.WorkerHeartbeats.UpdateOneAsync(h => h.Id == WorkerHeartbeat.SchedulerId,
            Builders<WorkerHeartbeat>.Update.Set(h => h.LastSeenAt, DateTime.UtcNow).Set(h => h.Host, Environment.MachineName),
            new UpdateOptions { IsUpsert = true }, ct);

    /// <summary>Reserva até <paramref name="max"/> agendamentos vencidos (ou com "executar agora" pendente).</summary>
    public async Task<IReadOnlyList<ClaimedRun>> ClaimDueAsync(DateTime nowUtc, int max, CancellationToken ct)
    {
        var f = Builders<Schedule>.Filter;
        var due = f.Or(
            f.Eq(s => s.Enabled, true) & f.Lte(s => s.NextRunAt, nowUtc), // índice enabled + nextRunAt
            f.Exists(s => s.RunRequestedAt));                              // índice esparso runRequestedAt
        var candidates = await mongo.Schedules.Find(due).SortBy(s => s.NextRunAt).Limit(max).ToListAsync(ct);

        var claimed = new List<ClaimedRun>(candidates.Count);
        foreach (var schedule in candidates)
        {
            var scheduledDue = schedule.Enabled && schedule.NextRunAt <= nowUtc;
            UpdateResult result;
            if (scheduledDue)
            {
                // Pela agenda: só quem conseguir trocar o NextRunAt antigo pelo próximo fica com a execução.
                var next = ScheduleTiming.NextRunUtc(schedule.Window, nowUtc, options.TimeZone);
                result = await mongo.Schedules.UpdateOneAsync(
                    s => s.Id == schedule.Id && s.Enabled && s.NextRunAt == schedule.NextRunAt,
                    Builders<Schedule>.Update.Set(s => s.NextRunAt, next).Unset(s => s.RunRequestedAt), // um pedido manual junto vira a mesma execução
                    cancellationToken: ct);
                schedule.NextRunAt = next;
            }
            else
            {
                result = await mongo.Schedules.UpdateOneAsync(
                    s => s.Id == schedule.Id && s.RunRequestedAt == schedule.RunRequestedAt,
                    Builders<Schedule>.Update.Unset(s => s.RunRequestedAt),
                    cancellationToken: ct);
            }
            if (result.ModifiedCount == 1) claimed.Add(new ClaimedRun(schedule, Manual: !scheduledDue));
        }
        return claimed;
    }

    /// <summary>Executa um agendamento reservado. Nunca lança (exceto cancelamento do Worker).</summary>
    public async Task RunAsync(ClaimedRun run, CancellationToken ct)
    {
        var schedule = run.Schedule;
        var project = await mongo.Projects.Find(p => p.Id == schedule.ProjectId && p.UserId == schedule.UserId)
            .Project(p => new { p.Id, p.Name }).FirstOrDefaultAsync(ct);
        if (project is null)
        {
            await mongo.Schedules.UpdateOneAsync(s => s.Id == schedule.Id,
                Builders<Schedule>.Update.Set(s => s.Enabled, false), cancellationToken: ct);
            await RecordAsync(schedule.Id, Skipped(run, "O projeto do Monitoramento foi apagado. Edite o agendamento, escolha outro projeto e ative de novo."), ct);
            logger.LogWarning("Agendamento {ScheduleId} não executou: projeto {ProjectId} não existe mais (agendamento desativado).",
                schedule.Id, schedule.ProjectId);
            return;
        }

        // A execução usa a preferência de alerta do agendamento (o envio por e-mail ainda está desativado).
        var context = new ApiKeyContext(project.Id, schedule.UserId, project.Name, schedule.NotifyOnFailure);
        var started = await ingestion.StartAsync(context, StartPayload(schedule, run.Manual), ct);
        if (started.Outcome == IngestOutcome.MonthlyLimitReached)
        {
            await RecordAsync(schedule.Id, Skipped(run, "Limite mensal de execuções do plano atingido: a URL não foi chamada."), ct);
            logger.LogWarning("Agendamento {ScheduleId} não executou: limite mensal de execuções do usuário {UserId} atingido.",
                schedule.Id, schedule.UserId);
            return;
        }

        SchedulerHttpResult result;
        var headers = OpenHeaders(schedule, out var headerError);
        if (headerError is not null)
        {
            result = new SchedulerHttpResult(false, null, 0, null, false, headerError);
            // Quase sempre: Web e Worker com chaves de DataProtection diferentes (DataProtection:KeysPath / volume).
            logger.LogWarning("Agendamento {ScheduleId}: não foi possível abrir um cabeçalho salvo (chaves de DataProtection diferentes?).", schedule.Id);
        }
        else
        {
            var limits = await plans.GetLimitsAsync(schedule.UserId, ct);
            result = await http.SendAsync(schedule.Method, schedule.Url, headers!, schedule.Body,
                TimeSpan.FromSeconds(limits.ScheduleTimeoutSeconds), ct);
        }

        var status = result.Success ? ExecutionStatus.Succeeded : ExecutionStatus.Failed;
        await ingestion.FinishAsync(context, started.ExecutionId, status, ResultPayload(result), ct);

        await RecordAsync(schedule.Id, new ScheduleLastRun
        {
            At = DateTime.UtcNow,
            Status = result.Success ? ScheduleRunStatus.Succeeded : ScheduleRunStatus.Failed,
            HttpStatus = result.StatusCode,
            DurationMs = result.DurationMs,
            Error = result.Error,
            ExecutionId = started.ExecutionId,
            Manual = run.Manual,
        }, ct);

        // Sem cabeçalhos, corpo nem resposta no log (podem ter segredos); o erro é sempre uma mensagem nossa.
        logger.LogInformation("Agendamento {ScheduleId} executado: {Status} (HTTP {HttpStatus}, {DurationMs} ms){Manual}{Error}.",
            schedule.Id, status, result.StatusCode, result.DurationMs, run.Manual ? " [manual]" : "",
            result.Error is null ? "" : " | " + result.Error);
    }

    /// <summary>Abre os valores dos cabeçalhos (texto puro só em memória, nunca em log).</summary>
    private List<PlainHeader>? OpenHeaders(Schedule schedule, out string? error)
    {
        error = null;
        var list = new List<PlainHeader>(schedule.Headers.Count);
        foreach (var header in schedule.Headers)
        {
            var value = secrets.TryUnprotect(header.ProtectedValue);
            if (value is null)
            {
                error = $"Não foi possível abrir o valor salvo do cabeçalho {header.Name} (chave de criptografia trocada). " +
                        "Edite o agendamento e informe o valor de novo.";
                return null;
            }
            list.Add(new PlainHeader(header.Name, value));
        }
        return list;
    }

    private Task RecordAsync(Guid scheduleId, ScheduleLastRun lastRun, CancellationToken ct)
    {
        var update = Builders<Schedule>.Update.Set(s => s.LastRun, lastRun);
        update = lastRun.Status switch
        {
            ScheduleRunStatus.Succeeded => update.Set(s => s.ConsecutiveFailures, 0),
            ScheduleRunStatus.Failed => update.Inc(s => s.ConsecutiveFailures, 1),
            _ => update,
        };
        return mongo.Schedules.UpdateOneAsync(s => s.Id == scheduleId, update, cancellationToken: ct);
    }

    private static ScheduleLastRun Skipped(ClaimedRun run, string reason) => new()
    {
        At = DateTime.UtcNow,
        Status = ScheduleRunStatus.Skipped,
        Error = reason,
        Manual = run.Manual,
    };

    /// <summary>O que aparece como "corpo do started" no Monitoramento. Sem cabeçalhos e sem a query da URL (podem ter tokens).</summary>
    private static string StartPayload(Schedule schedule, bool manual)
    {
        var url = Uri.TryCreate(schedule.Url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Path) : schedule.Url;
        var payload = new JsonObject
        {
            ["origem"] = "agendador",
            ["agendamento"] = schedule.Name,
            ["agendamentoId"] = schedule.Id.ToString(),
            ["disparo"] = manual ? "manual" : "agenda",
            ["metodo"] = schedule.Method,
            ["url"] = url,
        };
        return payload.ToJsonString(JsonOptions);
    }

    /// <summary>"Corpo do succeeded/failed": status, duração e o começo da resposta (JSON quando der).</summary>
    private static string ResultPayload(SchedulerHttpResult result)
    {
        var payload = new JsonObject
        {
            ["status"] = result.StatusCode,
            ["duracaoMs"] = result.DurationMs,
        };
        if (result.Error is not null) payload["erro"] = result.Error;
        if (result.ResponseSnippet is { } snippet)
        {
            payload["resposta"] = !result.ResponseTruncated && TryParseJson(snippet) is { } json ? json : snippet;
            if (result.ResponseTruncated) payload["respostaCortada"] = $"mostrando só os primeiros {SafeSchedulerHttp.MaxSnippetBytes / 1024} KB";
        }
        return payload.ToJsonString(JsonOptions);
    }

    private static JsonNode? TryParseJson(string text)
    {
        try { return JsonNode.Parse(text); }
        catch (JsonException) { return null; }
    }
}
