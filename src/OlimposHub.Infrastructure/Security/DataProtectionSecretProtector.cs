using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using OlimposHub.Application.Security;

namespace OlimposHub.Infrastructure.Security;

/// <summary>
/// Segredos do usuário criptografados com ASP.NET DataProtection (AES-256-CBC + HMACSHA256, chaves com rotação).
/// O "purpose" separa este uso do cookie de login: um texto protegido aqui não abre em outro contexto.
/// </summary>
public sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private const string Purpose = "OlimposHub.Secrets.v1";
    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string plainText) => _protector.Protect(plainText);

    public string? TryUnprotect(string protectedText)
    {
        try
        {
            return _protector.Unprotect(protectedText);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
