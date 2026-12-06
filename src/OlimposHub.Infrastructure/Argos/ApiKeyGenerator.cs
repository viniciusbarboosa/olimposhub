using System.Security.Cryptography;
using System.Text;
using System.Buffers.Text;
using OlimposHub.Domain.Argos;

namespace OlimposHub.Infrastructure.Argos;

/// <summary>Gera chaves "argos_xxxxxxxx…" (256 bits aleatórios) e calcula o hash que vai para o banco.</summary>
public static class ApiKeyGenerator
{
    public static (string PlainKey, string Prefix, string Hash) Generate()
    {
        var random = RandomNumberGenerator.GetBytes(32);
        var plain = ProjectApiKey.KeyPrefix + Base64Url.EncodeToString(random);
        return (plain, plain[..ProjectApiKey.VisiblePrefixLength], ComputeHash(plain));
    }

    public static string ComputeHash(string plainKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plainKey)));

    public static bool LooksValid(string? key) =>
        key is { Length: > 20 and < 100 } && key.StartsWith(ProjectApiKey.KeyPrefix, StringComparison.Ordinal);
}
