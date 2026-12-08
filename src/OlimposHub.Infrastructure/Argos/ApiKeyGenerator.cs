using System.Security.Cryptography;
using System.Text;
using System.Buffers.Text;
using OlimposHub.Domain.Argos;

namespace OlimposHub.Infrastructure.Argos;

/// <summary>Gera chaves "argos_xxxxxxxx…" (256 bits aleatórios) e calcula o hash que vai para o banco.</summary>
public static class ApiKeyGenerator
{
    public static (string PlainKey, string Prefix, string Hash) Generate() =>
        Generate(ProjectApiKey.KeyPrefix, ProjectApiKey.VisiblePrefixLength);

    /// <summary>Gera uma chave com outro prefixo (ex.: "argosdb_" das conexões do Argos Database).</summary>
    public static (string PlainKey, string Prefix, string Hash) Generate(string keyPrefix, int visiblePrefixLength)
    {
        var random = RandomNumberGenerator.GetBytes(32);
        var plain = keyPrefix + Base64Url.EncodeToString(random);
        return (plain, plain[..visiblePrefixLength], ComputeHash(plain));
    }

    public static string ComputeHash(string plainKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plainKey)));

    public static bool LooksValid(string? key) =>
        key is { Length: > 20 and < 100 } && key.StartsWith(ProjectApiKey.KeyPrefix, StringComparison.Ordinal);
}
