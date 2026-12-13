using System.Text;
using System.Text.Json;
using MongoDB.Driver;
using OlimposHub.Application.Argos.Scheduler;
using OlimposHub.Application.Plans;
using OlimposHub.Application.Security;
using OlimposHub.Domain.Argos.Scheduler;
using OlimposHub.Domain.Plans;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Argos.Scheduler;

/// <summary>
/// Argos Agendador pela tela: cria/edita/ativa/apaga agendamentos. Quem chama as URLs é o Worker (ScheduleRunner).
/// Os valores dos cabeçalhos são criptografados aqui e nunca voltam para a tela.
/// </summary>
public sealed class ArgosSchedulerService(
    ArgosMongoContext mongo,
    IPlanService plans,
    ISecretProtector secrets,
    ArgosOptions options) : IArgosSchedulerService
{
    /// <summary>Teto de segurança da listagem (o plano Free tem 1).</summary>
    private const int MaxListed = 100;

    private static readonly TimeSpan ManualCooldown = TimeSpan.FromMinutes(1);

    public async Task<SchedulerOverviewDto> GetOverviewAsync(Guid userId, CancellationToken ct = default)
    {
        var limits = await plans.GetLimitsAsync(userId, ct);
        var count = (int)await mongo.Schedules.CountDocumentsAsync(s => s.UserId == userId, cancellationToken: ct);
        var projects = await mongo.Projects.Find(p => p.UserId == userId)
            .SortBy(p => p.Name).Limit(MaxListed)
            .Project(p => new ScheduleProjectOption(p.Id, p.Name)).ToListAsync(ct);
        var heartbeat = await mongo.WorkerHeartbeats.Find(h => h.Id == WorkerHeartbeat.SchedulerId).FirstOrDefaultAsync(ct);

        return new SchedulerOverviewDto(limits.Name, count, limits.MaxSchedules,
            limits.MinScheduleIntervalHours, limits.MaxScheduleIntervalHours, limits.MaxScheduleHeaders,
            limits.ScheduleTimeoutSeconds, limits.MaxPayloadBytes, projects, heartbeat?.LastSeenAt);
    }

    public async Task<IReadOnlyList<ScheduleDto>> ListAsync(Guid userId, CancellationToken ct = default)
    {
        var schedules = await mongo.Schedules.Find(s => s.UserId == userId)
            .SortBy(s => s.CreatedAt).Limit(MaxListed).ToListAsync(ct);
        if (schedules.Count == 0) return [];

        var names = await ProjectNamesAsync(userId, schedules.Select(s => s.ProjectId).Distinct().ToList(), ct);
        return schedules.Select(s => ToDto(s, names.GetValueOrDefault(s.ProjectId))).ToList();
    }

    public async Task<ScheduleDto?> GetAsync(Guid userId, Guid scheduleId, CancellationToken ct = default)
    {
        var schedule = await FindAsync(userId, scheduleId, ct);
        if (schedule is null) return null;
        var names = await ProjectNamesAsync(userId, [schedule.ProjectId], ct);
        return ToDto(schedule, names.GetValueOrDefault(schedule.ProjectId));
    }

    public async Task<SchedulerOpResult<ScheduleDto>> CreateAsync(Guid userId, ScheduleInput input, CancellationToken ct = default)
    {
        var limits = await plans.GetLimitsAsync(userId, ct);
        var count = await mongo.Schedules.CountDocumentsAsync(s => s.UserId == userId, cancellationToken: ct);
        if (count >= limits.MaxSchedules)
            return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.LimitReached,
                $"O plano {limits.Name} permite {limits.MaxSchedules} agendamento(s). Apague um para criar outro.");

        var now = DateTime.UtcNow;
        var schedule = new Schedule { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        var (error, projectName) = await ApplyAsync(schedule, input, limits, isNew: true, now, ct);
        if (error is not null) return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.Invalid, error);

        schedule.UpdatedAt = now;
        await mongo.Schedules.InsertOneAsync(schedule, cancellationToken: ct);
        return SchedulerOpResult<ScheduleDto>.Success(ToDto(schedule, projectName));
    }

    public async Task<SchedulerOpResult<ScheduleDto>> UpdateAsync(Guid userId, Guid scheduleId, ScheduleInput input, CancellationToken ct = default)
    {
        var schedule = await FindAsync(userId, scheduleId, ct);
        if (schedule is null) return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.NotFound, "Agendamento não encontrado.");

        var limits = await plans.GetLimitsAsync(userId, ct);
        var now = DateTime.UtcNow;
        var (error, projectName) = await ApplyAsync(schedule, input, limits, isNew: false, now, ct);
        if (error is not null) return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.Invalid, error);

        schedule.UpdatedAt = now;
        // Só a configuração: o resumo da última execução é escrito pelo Worker e pode ter mudado.
        var update = Builders<Schedule>.Update
            .Set(s => s.ProjectId, schedule.ProjectId)
            .Set(s => s.Name, schedule.Name)
            .Set(s => s.Enabled, schedule.Enabled)
            .Set(s => s.Method, schedule.Method)
            .Set(s => s.Url, schedule.Url)
            .Set(s => s.Headers, schedule.Headers)
            .Set(s => s.Body, schedule.Body)
            .Set(s => s.IntervalHours, schedule.IntervalHours)
            .Set(s => s.StartMinute, schedule.StartMinute)
            .Set(s => s.EndMinute, schedule.EndMinute)
            .Set(s => s.AnchorUtc, schedule.AnchorUtc)
            .Set(s => s.NextRunAt, schedule.NextRunAt)
            .Set(s => s.NotifyOnFailure, schedule.NotifyOnFailure)
            .Set(s => s.UpdatedAt, schedule.UpdatedAt);
        await mongo.Schedules.UpdateOneAsync(s => s.Id == scheduleId && s.UserId == userId, update, cancellationToken: ct);
        return SchedulerOpResult<ScheduleDto>.Success(ToDto(schedule, projectName));
    }

    public async Task<SchedulerOpResult<ScheduleDto>> SetEnabledAsync(Guid userId, Guid scheduleId, bool enabled, CancellationToken ct = default)
    {
        var schedule = await FindAsync(userId, scheduleId, ct);
        if (schedule is null) return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.NotFound, "Agendamento não encontrado.");

        var now = DateTime.UtcNow;
        var update = Builders<Schedule>.Update.Set(s => s.Enabled, enabled).Set(s => s.UpdatedAt, now);
        if (enabled)
        {
            // Ao reativar, segue a agenda a partir de agora (não tenta "repor" o que passou desligado).
            schedule.NextRunAt = ScheduleTiming.NextRunUtc(schedule.Window, now, options.TimeZone);
            update = update.Set(s => s.NextRunAt, schedule.NextRunAt).Set(s => s.ConsecutiveFailures, 0);
            schedule.ConsecutiveFailures = 0;
        }
        await mongo.Schedules.UpdateOneAsync(s => s.Id == scheduleId && s.UserId == userId, update, cancellationToken: ct);

        schedule.Enabled = enabled;
        schedule.UpdatedAt = now;
        var names = await ProjectNamesAsync(userId, [schedule.ProjectId], ct);
        return SchedulerOpResult<ScheduleDto>.Success(ToDto(schedule, names.GetValueOrDefault(schedule.ProjectId)));
    }

    public async Task<SchedulerOpResult<ScheduleDto>> RunNowAsync(Guid userId, Guid scheduleId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var cooldownStart = now - ManualCooldown;
        // Atômico: só marca se não há pedido pendente e o último foi há mais de 1 minuto.
        var filter = Builders<Schedule>.Filter.Where(s => s.Id == scheduleId && s.UserId == userId && s.RunRequestedAt == null)
            & Builders<Schedule>.Filter.Or(
                Builders<Schedule>.Filter.Eq(s => s.LastManualRunAt, null),
                Builders<Schedule>.Filter.Lt(s => s.LastManualRunAt, cooldownStart));
        var update = Builders<Schedule>.Update.Set(s => s.RunRequestedAt, now).Set(s => s.LastManualRunAt, now);
        var updated = await mongo.Schedules.FindOneAndUpdateAsync(filter, update,
            new FindOneAndUpdateOptions<Schedule> { ReturnDocument = ReturnDocument.After }, ct);

        if (updated is null)
        {
            var current = await FindAsync(userId, scheduleId, ct);
            if (current is null) return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.NotFound, "Agendamento não encontrado.");
            if (current.RunRequestedAt is not null)
                return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.TooSoon, "Já existe uma execução na fila. Aguarde alguns segundos.");
            var wait = (int)Math.Ceiling((current.LastManualRunAt!.Value + ManualCooldown - now).TotalSeconds);
            return SchedulerOpResult<ScheduleDto>.Fail(SchedulerOpStatus.TooSoon, $"Aguarde {Math.Max(1, wait)} s para executar de novo.");
        }

        var names = await ProjectNamesAsync(userId, [updated.ProjectId], ct);
        return SchedulerOpResult<ScheduleDto>.Success(ToDto(updated, names.GetValueOrDefault(updated.ProjectId)));
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid scheduleId, CancellationToken ct = default)
    {
        var result = await mongo.Schedules.DeleteOneAsync(s => s.Id == scheduleId && s.UserId == userId, ct);
        return result.DeletedCount > 0;
    }

    // =====================================================================
    // Validação
    // =====================================================================

    /// <summary>Valida a entrada e copia para o agendamento. Devolve o erro (ou null) e o nome do projeto.</summary>
    private async Task<(string? Error, string? ProjectName)> ApplyAsync(
        Schedule schedule, ScheduleInput input, PlanLimits limits, bool isNew, DateTime now, CancellationToken ct)
    {
        // Projeto (onde as execuções aparecem no Monitoramento)
        var project = await mongo.Projects.Find(p => p.Id == input.ProjectId && p.UserId == schedule.UserId)
            .Project(p => new { p.Id, p.Name }).FirstOrDefaultAsync(ct);
        if (project is null) return ("Escolha o projeto do Monitoramento onde as execuções vão aparecer.", null);

        // Requisição
        var method = input.Method?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!Schedule.IsValidMethod(method)) return ($"Método inválido. Use {string.Join(", ", Schedule.Methods)}.", null);
        if (ScheduleRequestRules.ValidateUrl(input.Url, out var uri) is { } urlError) return (urlError, null);

        var (headers, headersError) = BuildHeaders(schedule.Headers, input.Headers ?? [], limits.MaxScheduleHeaders);
        if (headersError is not null) return (headersError, null);

        string? body = null;
        if (Schedule.MethodAllowsBody(method) && !string.IsNullOrWhiteSpace(input.Body))
        {
            body = input.Body.Trim();
            if (Encoding.UTF8.GetByteCount(body) > limits.MaxPayloadBytes)
                return ($"O corpo deve ter até {limits.MaxPayloadBytes / 1024} KB.", null);
            var hasContentType = headers.Any(h => h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase));
            if (!hasContentType && !IsJson(body))
                return ("O corpo não é um JSON válido. Para enviar outro formato, adicione o cabeçalho Content-Type.", null);
        }

        // Horários
        if (input.IntervalHours < limits.MinScheduleIntervalHours || input.IntervalHours > limits.MaxScheduleIntervalHours)
            return ($"O intervalo no plano {limits.Name} vai de {limits.MinScheduleIntervalHours} a {limits.MaxScheduleIntervalHours} horas.", null);
        if (!ScheduleTiming.IsValidMinute(input.StartMinute)) return ("Horário de início inválido.", null);
        if (input.EndMinute is { } end && !ScheduleTiming.IsValidMinute(end)) return ("Horário de fim inválido.", null);

        var name = string.IsNullOrWhiteSpace(input.Name) ? DefaultName(method, uri!) : input.Name.Trim();
        if (name.Length > Schedule.NameMaxLength) return ($"O nome deve ter até {Schedule.NameMaxLength} caracteres.", null);

        var timingChanged = isNew
            || schedule.IntervalHours != input.IntervalHours
            || schedule.StartMinute != input.StartMinute
            || schedule.EndMinute != input.EndMinute;

        schedule.ProjectId = project.Id;
        schedule.Name = name;
        schedule.Enabled = input.Enabled;
        schedule.Method = method;
        schedule.Url = uri!.AbsoluteUri;
        schedule.Headers = headers;
        schedule.Body = body;
        schedule.IntervalHours = input.IntervalHours;
        schedule.StartMinute = input.StartMinute;
        schedule.EndMinute = input.EndMinute;
        schedule.NotifyOnFailure = input.NotifyOnFailure;
        // Mudou o horário: a contagem recomeça hoje, no novo início. Senão mantém a agenda que já existia.
        if (timingChanged) schedule.AnchorUtc = ScheduleTiming.AnchorFor(input.StartMinute, now, options.TimeZone);
        schedule.NextRunAt = ScheduleTiming.NextRunUtc(schedule.Window, now, options.TimeZone);
        return (null, project.Name);
    }

    /// <summary>Monta os cabeçalhos: valor novo é criptografado; sem valor novo, mantém o salvo (pelo Id).</summary>
    private (List<ScheduleHeader> Headers, string? Error) BuildHeaders(
        IReadOnlyList<ScheduleHeader> existing, IReadOnlyList<ScheduleHeaderInput> input, int max)
    {
        var rows = input.Where(h => !string.IsNullOrWhiteSpace(h.Name) || !string.IsNullOrEmpty(h.NewValue)).ToList();
        if (rows.Count > max) return ([], $"Máximo de {max} cabeçalhos.");

        var result = new List<ScheduleHeader>(rows.Count);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var name = row.Name?.Trim() ?? string.Empty;
            if (ScheduleRequestRules.ValidateHeaderName(name) is { } nameError) return ([], nameError);
            if (!names.Add(name)) return ([], $"O cabeçalho {name} aparece duas vezes.");

            var saved = ScheduleHeader.IsValidId(row.Id) ? existing.FirstOrDefault(h => h.Id == row.Id) : null;
            string protectedValue;
            if (row.NewValue is null && saved is not null)
            {
                protectedValue = saved.ProtectedValue;
            }
            else
            {
                if (ScheduleRequestRules.ValidateHeaderValue(name, row.NewValue) is { } valueError) return ([], valueError);
                protectedValue = secrets.Protect(row.NewValue!);
            }

            result.Add(new ScheduleHeader
            {
                Id = saved?.Id ?? (ScheduleHeader.IsValidId(row.Id) ? row.Id : ScheduleHeader.NewId()),
                Name = name,
                ProtectedValue = protectedValue,
            });
        }
        return (result, null);
    }

    private static bool IsJson(string text)
    {
        try
        {
            using var _ = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string DefaultName(string method, Uri uri)
    {
        var name = $"{method} {uri.Host}{uri.AbsolutePath.TrimEnd('/')}";
        return name.Length <= Schedule.NameMaxLength ? name : name[..(Schedule.NameMaxLength - 1)] + "…";
    }

    // =====================================================================
    // Apoio
    // =====================================================================

    private Task<Schedule?> FindAsync(Guid userId, Guid scheduleId, CancellationToken ct) =>
        mongo.Schedules.Find(s => s.Id == scheduleId && s.UserId == userId).FirstOrDefaultAsync(ct)!;

    private async Task<Dictionary<Guid, string>> ProjectNamesAsync(Guid userId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var projects = await mongo.Projects.Find(p => p.UserId == userId && ids.Contains(p.Id))
            .Project(p => new { p.Id, p.Name }).ToListAsync(ct);
        return projects.ToDictionary(p => p.Id, p => p.Name);
    }

    private static ScheduleDto ToDto(Schedule s, string? projectName) => new(
        s.Id, s.Name, s.ProjectId, projectName, s.Enabled, s.Method, s.Url,
        s.Headers.Select(h => new ScheduleHeaderDto(h.Id, h.Name)).ToList(),
        s.Body, s.IntervalHours, s.StartMinute, s.EndMinute, s.AnchorUtc, s.NotifyOnFailure,
        s.NextRunAt, s.RunRequestedAt is not null,
        s.LastRun is { } r ? new ScheduleLastRunDto(r.At, r.Status, r.HttpStatus, r.DurationMs, r.Error, r.ExecutionId, r.Manual) : null,
        s.ConsecutiveFailures, s.CreatedAt, s.UpdatedAt);
}
