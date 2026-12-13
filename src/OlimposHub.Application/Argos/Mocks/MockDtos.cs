using OlimposHub.Domain.Argos.Mocks;

namespace OlimposHub.Application.Argos.Mocks;

public sealed record MockScenarioDto(string Id, string Name, int StatusCode, string? Body, int DelayMs);

public sealed record MockEndpointDto(
    Guid Id,
    string Method,
    string Path,
    string Name,
    string? Description,
    IReadOnlyList<MockScenarioDto> Scenarios,
    string ActiveScenarioId,
    int FailureRate,
    string? FailureScenarioId,
    long CallCount,
    DateTime? LastCalledAt,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    public MockScenarioDto? Active => Scenarios.FirstOrDefault(s => s.Id == ActiveScenarioId) ?? Scenarios.FirstOrDefault();
    public MockScenarioDto? Failure => FailureRate > 0 ? Scenarios.FirstOrDefault(s => s.Id == FailureScenarioId) : null;
}

/// <summary>Visão geral da tela /mocks: endereço público, uso e limites do plano.</summary>
public sealed record MocksOverviewDto(
    string PlanName, string Slug, int Endpoints, int MaxEndpoints, int MaxScenarios, int MaxDelayMs, int MaxBodyBytes)
{
    public bool CanCreate => Endpoints < MaxEndpoints;
}

/// <summary>O que a tela manda ao criar/salvar. Os Ids dos cenários vêm da tela (MockScenario.NewId()).</summary>
public sealed record MockEndpointInput(
    string Method,
    string Path,
    string? Name,
    string? Description,
    IReadOnlyList<MockScenarioDto> Scenarios,
    string ActiveScenarioId,
    int FailureRate,
    string? FailureScenarioId);

public enum MockOpStatus { Ok, NotFound, Invalid, LimitReached }

public sealed record MockOpResult<T>(MockOpStatus Status, T? Value = default, string? Error = null)
{
    public bool Ok => Status == MockOpStatus.Ok;
    public static MockOpResult<T> Success(T value) => new(MockOpStatus.Ok, value);
    public static MockOpResult<T> Fail(MockOpStatus status, string error) => new(status, default, error);
}

/// <summary>Endpoint encontrado para uma chamada pública (API).</summary>
public sealed record MockMatch(Guid UserId, MockEndpoint Endpoint, IReadOnlyDictionary<string, string> Params);

/// <summary>Resultado da busca de uma chamada: endereço inexistente, sem endpoint, ou encontrado.</summary>
public sealed record MockLookup(bool ServerFound, MockMatch? Match, IReadOnlyList<string> OtherMethods);
