namespace OlimposHub.Application.Security;

/// <summary>
/// Criptografa segredos do usuário guardados no banco (ex.: cabeçalhos do Agendador).
/// Implementado com ASP.NET DataProtection: Web e Worker compartilham as mesmas chaves
/// (mesmo SetApplicationName e mesma pasta DataProtection:KeysPath).
/// </summary>
public interface ISecretProtector
{
    string Protect(string plainText);

    /// <summary>Null quando não dá para abrir (chaves perdidas/trocadas ou texto adulterado).</summary>
    string? TryUnprotect(string protectedText);
}
