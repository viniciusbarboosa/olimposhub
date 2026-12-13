using MongoDB.Driver;
using OlimposHub.Application.Argos.Mocks;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Argos.Mocks;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Argos.Mocks;

/// <summary>
/// Argos Mocks: endpoints falsos configurados na tela e servidos pela Api.
/// Atende a tela (IArgosMocksService, por userId) e a chamada pública (IMockRuntimeService, pelo slug).
/// </summary>
public sealed class ArgosMocksService(ArgosMongoContext mongo, IPlanService plans)
    : IArgosMocksService, IMockRuntimeService
{
    // =====================================================================
    // Tela
    // =====================================================================

    public async Task<MocksOverviewDto> GetOverviewAsync(Guid userId, CancellationToken ct = default)
    {
        var limits = await plans.GetLimitsAsync(userId, ct);
        var server = await EnsureServerAsync(userId, ct);
        var count = (int)await mongo.MockEndpoints.CountDocumentsAsync(e => e.UserId == userId, cancellationToken: ct);
        return new MocksOverviewDto(limits.Name, server.Slug, count, limits.MaxMockEndpoints,
            limits.MaxMockScenariosPerEndpoint, limits.MaxMockDelayMs, limits.MaxMockBodyBytes);
    }

    public async Task<IReadOnlyList<MockEndpointDto>> ListAsync(Guid userId, CancellationToken ct = default)
    {
        // Limitado pelo plano (10 no Free); o teto protege se um plano maior chegar sem paginação na tela.
        var endpoints = await mongo.MockEndpoints.Find(e => e.UserId == userId)
            .SortBy(e => e.Path).ThenBy(e => e.Method).Limit(500).ToListAsync(ct);
        return endpoints.Select(ToDto).ToList();
    }

    public async Task<MockEndpointDto?> GetAsync(Guid userId, Guid endpointId, CancellationToken ct = default)
    {
        var endpoint = await FindAsync(userId, endpointId, ct);
        return endpoint is null ? null : ToDto(endpoint);
    }

    public async Task<MockOpResult<MockEndpointDto>> CreateAsync(Guid userId, MockEndpointInput input, CancellationToken ct = default)
    {
        var limits = await plans.GetLimitsAsync(userId, ct);
        var count = await mongo.MockEndpoints.CountDocumentsAsync(e => e.UserId == userId, cancellationToken: ct);
        if (count >= limits.MaxMockEndpoints)
            return MockOpResult<MockEndpointDto>.Fail(MockOpStatus.LimitReached,
                $"O plano {limits.Name} permite {limits.MaxMockEndpoints} endpoints. Apague um para criar outro.");

        var now = DateTime.UtcNow;
        var endpoint = new MockEndpoint { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        if (await ApplyAsync(endpoint, input, limits, ct) is { } error)
            return MockOpResult<MockEndpointDto>.Fail(MockOpStatus.Invalid, error);

        endpoint.UpdatedAt = now;
        await EnsureServerAsync(userId, ct);
        await mongo.MockEndpoints.InsertOneAsync(endpoint, cancellationToken: ct);
        return MockOpResult<MockEndpointDto>.Success(ToDto(endpoint));
    }

    public async Task<MockOpResult<MockEndpointDto>> UpdateAsync(Guid userId, Guid endpointId, MockEndpointInput input, CancellationToken ct = default)
    {
        var endpoint = await FindAsync(userId, endpointId, ct);
        if (endpoint is null) return MockOpResult<MockEndpointDto>.Fail(MockOpStatus.NotFound, "Endpoint não encontrado.");

        var limits = await plans.GetLimitsAsync(userId, ct);
        if (await ApplyAsync(endpoint, input, limits, ct) is { } error)
            return MockOpResult<MockEndpointDto>.Fail(MockOpStatus.Invalid, error);

        endpoint.UpdatedAt = DateTime.UtcNow;
        // Só a configuração: o contador de chamadas pode ter mudado enquanto a tela estava aberta.
        var update = Builders<MockEndpoint>.Update
            .Set(e => e.Method, endpoint.Method)
            .Set(e => e.Path, endpoint.Path)
            .Set(e => e.Name, endpoint.Name)
            .Set(e => e.Description, endpoint.Description)
            .Set(e => e.Scenarios, endpoint.Scenarios)
            .Set(e => e.ActiveScenarioId, endpoint.ActiveScenarioId)
            .Set(e => e.FailureRate, endpoint.FailureRate)
            .Set(e => e.FailureScenarioId, endpoint.FailureScenarioId)
            .Set(e => e.UpdatedAt, endpoint.UpdatedAt);
        await mongo.MockEndpoints.UpdateOneAsync(e => e.Id == endpointId && e.UserId == userId, update, cancellationToken: ct);
        return MockOpResult<MockEndpointDto>.Success(ToDto(endpoint));
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid endpointId, CancellationToken ct = default)
    {
        var result = await mongo.MockEndpoints.DeleteOneAsync(e => e.Id == endpointId && e.UserId == userId, ct);
        return result.DeletedCount > 0;
    }

    public async Task<string> RegenerateSlugAsync(Guid userId, CancellationToken ct = default)
    {
        await EnsureServerAsync(userId, ct);
        for (var attempt = 0; ; attempt++)
        {
            var slug = MockServer.NewSlug();
            try
            {
                await mongo.MockServers.UpdateOneAsync(s => s.UserId == userId,
                    Builders<MockServer>.Update.Set(s => s.Slug, slug), cancellationToken: ct);
                return slug;
            }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey && attempt < 3)
            {
                // Colisão de slug (32^12 combinações: praticamente impossível). Tenta outro.
            }
        }
    }

    // =====================================================================
    // Chamada pública (Api)
    // =====================================================================

    public async Task<MockLookup> FindAsync(string slug, string method, string path, CancellationToken ct = default)
    {
        var server = await mongo.MockServers.Find(s => s.Slug == slug).FirstOrDefaultAsync(ct);
        if (server is null) return new MockLookup(false, null, []);

        // Índice (userId, method): só os endpoints desse método.
        var candidates = await mongo.MockEndpoints.Find(e => e.UserId == server.UserId && e.Method == method).ToListAsync(ct);
        var best = candidates
            .Select(e => (Endpoint: e, Params: MockPath.Match(e.Path, path, out var score), Score: score))
            .Where(x => x.Params is not null)
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();

        if (best.Endpoint is not null)
            return new MockLookup(true, new MockMatch(server.UserId, best.Endpoint, best.Params!), []);

        // Ajuda no 404: o caminho existe com outro método? (ex.: mandou GET num endpoint POST)
        var others = await mongo.MockEndpoints.Find(e => e.UserId == server.UserId && e.Method != method)
            .Project(e => new { e.Method, e.Path }).Limit(500).ToListAsync(ct);
        var otherMethods = others.Where(o => MockPath.Match(o.Path, path, out _) is not null)
            .Select(o => o.Method).Distinct().ToList();
        return new MockLookup(true, null, otherMethods);
    }

    public Task RecordCallAsync(Guid endpointId, CancellationToken ct = default) =>
        mongo.MockEndpoints.UpdateOneAsync(e => e.Id == endpointId,
            Builders<MockEndpoint>.Update.Inc(e => e.CallCount, 1).Set(e => e.LastCalledAt, DateTime.UtcNow),
            cancellationToken: ct);

    // =====================================================================
    // Auxiliares
    // =====================================================================

    /// <summary>Valida a entrada e copia para o endpoint. Devolve a mensagem de erro (ou null).</summary>
    private async Task<string?> ApplyAsync(MockEndpoint endpoint, MockEndpointInput input, Domain.Plans.PlanLimits limits, CancellationToken ct)
    {
        var method = input.Method?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!MockEndpoint.IsValidMethod(method))
            return "Escolha o método: GET, POST, PUT, PATCH ou DELETE.";

        var path = MockPath.Normalize(input.Path, out var pathError);
        if (path is null) return pathError;

        var name = input.Name?.Trim();
        if (name?.Length > MockEndpoint.NameMaxLength) return $"Nome: máximo de {MockEndpoint.NameMaxLength} caracteres.";
        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (description?.Length > MockEndpoint.DescriptionMaxLength) return $"Descrição: máximo de {MockEndpoint.DescriptionMaxLength} caracteres.";

        if (input.Scenarios is not { Count: > 0 }) return "Crie pelo menos uma resposta.";
        if (input.Scenarios.Count > limits.MaxMockScenariosPerEndpoint)
            return $"Máximo de {limits.MaxMockScenariosPerEndpoint} respostas por endpoint no plano {limits.Name}.";

        var scenarios = new List<MockScenario>(input.Scenarios.Count);
        foreach (var s in input.Scenarios)
        {
            var label = string.IsNullOrWhiteSpace(s.Name) ? $"Resposta {scenarios.Count + 1}" : s.Name.Trim();
            if (!MockScenario.IsValidId(s.Id)) return $"Resposta \"{label}\": identificador inválido. Recarregue a página.";
            if (scenarios.Any(x => x.Id == s.Id)) return "Há respostas repetidas. Recarregue a página.";
            if (label.Length > MockScenario.NameMaxLength) return $"Nome da resposta: máximo de {MockScenario.NameMaxLength} caracteres.";
            if (scenarios.Any(x => string.Equals(x.Name, label, StringComparison.OrdinalIgnoreCase)))
                return $"Já existe uma resposta chamada \"{label}\". Os nomes precisam ser diferentes (são usados em {MockRuntime.ScenarioHeader}).";
            if (s.StatusCode is < MockScenario.MinStatus or > MockScenario.MaxStatus)
                return $"\"{label}\": status HTTP entre {MockScenario.MinStatus} e {MockScenario.MaxStatus}.";
            if (s.DelayMs < 0 || s.DelayMs > limits.MaxMockDelayMs)
                return $"\"{label}\": atraso entre 0 e {limits.MaxMockDelayMs} ms ({limits.MaxMockDelayMs / 1000} s).";

            var body = string.IsNullOrWhiteSpace(s.Body) ? null : s.Body.Trim();
            if (body is not null && MockScenario.StatusForbidsBody(s.StatusCode))
                return $"\"{label}\": o status {s.StatusCode} não pode ter corpo. Apague o JSON ou use outro status (ex.: 200).";
            if (MockRuntime.Utf8Length(body) > limits.MaxMockBodyBytes)
                return $"\"{label}\": corpo maior que {limits.MaxMockBodyBytes / 1024} KB.";
            if (MockRuntime.ValidateBody(body) is { } bodyError)
                return $"\"{label}\": {bodyError}";

            scenarios.Add(new MockScenario { Id = s.Id, Name = label, StatusCode = s.StatusCode, Body = body, DelayMs = s.DelayMs });
        }

        if (scenarios.All(x => x.Id != input.ActiveScenarioId)) return "Escolha qual resposta é a padrão.";
        if (input.FailureRate is < 0 or > 100) return "Instabilidade: porcentagem entre 0 e 100.";
        if (input.FailureRate > 0)
        {
            if (scenarios.All(x => x.Id != input.FailureScenarioId)) return "Instabilidade: escolha qual resposta sai nas falhas.";
            if (input.FailureScenarioId == input.ActiveScenarioId) return "Instabilidade: a resposta de falha precisa ser diferente da padrão.";
        }

        // Dois endpoints com o mesmo método e o mesmo formato de caminho seriam ambíguos.
        var shape = MockPath.Shape(path);
        var sameMethod = await mongo.MockEndpoints.Find(e => e.UserId == endpoint.UserId && e.Method == method && e.Id != endpoint.Id)
            .Project(e => e.Path).ToListAsync(ct);
        if (sameMethod.Any(p => MockPath.Shape(p) == shape))
            return $"Já existe um endpoint {method} {path}. Mude o caminho ou o método.";

        endpoint.Method = method;
        endpoint.Path = path;
        endpoint.Name = string.IsNullOrEmpty(name) ? $"{method} {path}" : name;
        endpoint.Description = description;
        endpoint.Scenarios = scenarios;
        endpoint.ActiveScenarioId = input.ActiveScenarioId;
        endpoint.FailureRate = input.FailureRate;
        endpoint.FailureScenarioId = input.FailureRate > 0 ? input.FailureScenarioId : null;
        return null;
    }

    /// <summary>Devolve o endereço do usuário, criando no primeiro acesso (upsert: duas abas ao mesmo tempo não duplicam).</summary>
    private async Task<MockServer> EnsureServerAsync(Guid userId, CancellationToken ct)
    {
        var existing = await mongo.MockServers.Find(s => s.UserId == userId).FirstOrDefaultAsync(ct);
        if (existing is not null) return existing;

        try
        {
            return await mongo.MockServers.FindOneAndUpdateAsync<MockServer>(
                s => s.UserId == userId,
                Builders<MockServer>.Update
                    .SetOnInsert(s => s.Id, Guid.NewGuid())
                    .SetOnInsert(s => s.Slug, MockServer.NewSlug())
                    .SetOnInsert(s => s.CreatedAt, DateTime.UtcNow),
                new FindOneAndUpdateOptions<MockServer> { IsUpsert = true, ReturnDocument = ReturnDocument.After },
                ct);
        }
        catch (MongoCommandException ex) when (ex.Code == 11000)
        {
            return await mongo.MockServers.Find(s => s.UserId == userId).FirstAsync(ct);
        }
    }

    private Task<MockEndpoint?> FindAsync(Guid userId, Guid endpointId, CancellationToken ct) =>
        mongo.MockEndpoints.Find(e => e.Id == endpointId && e.UserId == userId).FirstOrDefaultAsync(ct)!;

    private static MockEndpointDto ToDto(MockEndpoint e) => new(
        e.Id, e.Method, e.Path, e.Name, e.Description,
        e.Scenarios.Select(s => new MockScenarioDto(s.Id, s.Name, s.StatusCode, s.Body, s.DelayMs)).ToList(),
        e.ActiveScenarioId, e.FailureRate, e.FailureScenarioId, e.CallCount, e.LastCalledAt, e.CreatedAt, e.UpdatedAt);
}
