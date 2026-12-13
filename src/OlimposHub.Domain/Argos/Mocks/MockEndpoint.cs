using System.Text.RegularExpressions;

namespace OlimposHub.Domain.Argos.Mocks;

/// <summary>
/// Um endpoint falso (coleção "mock_endpoints"). Responde em
/// /api/v1/argos/mock/{endereço do usuário}{Path} com um dos cenários configurados.
/// </summary>
public sealed class MockEndpoint
{
    public const int NameMaxLength = 60;
    public const int DescriptionMaxLength = 200;

    /// <summary>Métodos aceitos (OPTIONS/HEAD ficam com o CORS e o servidor).</summary>
    public static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>GET, POST, PUT, PATCH ou DELETE (maiúsculo).</summary>
    public string Method { get; set; } = "GET";

    /// <summary>Caminho normalizado, ex.: "/usuarios/:id" (ver <see cref="MockPath"/>).</summary>
    public string Path { get; set; } = "/";

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public List<MockScenario> Scenarios { get; set; } = [];

    /// <summary>Cenário devolvido normalmente.</summary>
    public string ActiveScenarioId { get; set; } = string.Empty;

    /// <summary>Instabilidade simulada: em X% das chamadas responde o cenário de falha (0 = desligado).</summary>
    public int FailureRate { get; set; }
    public string? FailureScenarioId { get; set; }

    public long CallCount { get; set; }
    public DateTime? LastCalledAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public MockScenario? FindScenario(string? idOrName) => string.IsNullOrWhiteSpace(idOrName) ? null :
        Scenarios.FirstOrDefault(s => s.Id == idOrName) ??
        Scenarios.FirstOrDefault(s => string.Equals(s.Name, idOrName.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool IsValidMethod(string? method) => method is not null && Methods.Contains(method);
}

/// <summary>Uma resposta possível do endpoint (sucesso, erro, vazio...).</summary>
public sealed partial class MockScenario
{
    public const int NameMaxLength = 40;
    public const int MinStatus = 200;
    public const int MaxStatus = 599;

    /// <summary>Id fixo, ex.: "s_1a2b3c4d" (renomear não quebra a escolha do cenário padrão).</summary>
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int StatusCode { get; set; } = 200;

    /// <summary>Corpo em JSON (texto como o usuário escreveu; pode ter {{marcadores}}). Vazio = sem corpo.</summary>
    public string? Body { get; set; }

    /// <summary>Atraso antes de responder, em milissegundos (limitado pelo plano).</summary>
    public int DelayMs { get; set; }

    public bool IsError => StatusCode >= 400;

    /// <summary>204 e 304 não podem ter corpo (regra do HTTP).</summary>
    public static bool StatusForbidsBody(int status) => status is 204 or 304;

    public static string NewId() => "s_" + Guid.NewGuid().ToString("N")[..8];

    public static bool IsValidId(string? id) => id is not null && IdRegex().IsMatch(id);

    [GeneratedRegex("^s_[a-z0-9]{8}$")]
    private static partial Regex IdRegex();
}

/// <summary>Endereço público do usuário (coleção "mock_servers"): um por usuário, com slug aleatório.</summary>
public sealed class MockServer
{
    public const int SlugLength = 12;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Parte da URL: /api/v1/argos/mock/{Slug}/... (pode ser trocado se vazar).</summary>
    public string Slug { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public static string NewSlug()
    {
        const string alphabet = "abcdefghijkmnpqrstuvwxyz23456789"; // sem 0/o/1/l para não confundir
        Span<byte> bytes = stackalloc byte[SlugLength];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        var chars = new char[SlugLength];
        for (var i = 0; i < SlugLength; i++) chars[i] = alphabet[bytes[i] % alphabet.Length];
        return new string(chars);
    }
}
