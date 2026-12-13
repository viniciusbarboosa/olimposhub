using System.Net;
using System.Text.RegularExpressions;

namespace OlimposHub.Domain.Argos.Scheduler;

/// <summary>
/// Regras da requisição de um agendamento (conferidas ao salvar).
/// A proteção contra rede interna (SSRF) também roda de novo na hora de conectar, pelo IP resolvido,
/// porque o DNS de um domínio pode mudar depois de salvo (ver SafeSchedulerHttp na Infrastructure).
/// </summary>
public static partial class ScheduleRequestRules
{
    /// <summary>Cabeçalhos que o próprio HTTP controla (ou que permitiriam enganar o servidor de destino).</summary>
    private static readonly HashSet<string> ForbiddenHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Content-Length", "Transfer-Encoding", "Connection", "Keep-Alive", "Upgrade",
        "TE", "Trailer", "Expect", "Proxy-Authorization", "Proxy-Connection",
    };

    /// <summary>Confere a URL. Devolve a mensagem de erro (ou null se ok) e a URL normalizada.</summary>
    public static string? ValidateUrl(string? text, out Uri? uri)
    {
        uri = null;
        var value = text?.Trim() ?? string.Empty;
        if (value.Length == 0) return "Informe a URL que será chamada.";
        if (value.Length > Schedule.UrlMaxLength) return $"A URL deve ter até {Schedule.UrlMaxLength} caracteres.";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed)) return "URL inválida. Exemplo: https://minha-api.com/tarefas/rodar";
        if (parsed.Scheme != Uri.UriSchemeHttps)
            return "Use https:// (os cabeçalhos podem levar tokens e não devem trafegar sem criptografia).";
        if (!string.IsNullOrEmpty(parsed.UserInfo)) return "Não coloque usuário/senha na URL: use um cabeçalho (ex.: Authorization).";

        var host = parsed.IdnHost.TrimEnd('.');
        if (IPAddress.TryParse(host.Trim('[', ']'), out var ip))
        {
            if (!IsPublicAddress(ip)) return "Esse endereço é de rede interna/privada e não pode ser chamado.";
        }
        else if (!host.Contains('.') || IsInternalHostName(host))
        {
            return "Use um domínio público (ex.: api.meusite.com). Endereços internos não podem ser chamados.";
        }

        uri = parsed;
        return null;
    }

    public static string? ValidateHeaderName(string? name)
    {
        var value = name?.Trim() ?? string.Empty;
        if (value.Length == 0) return "Informe o nome do cabeçalho.";
        if (value.Length > ScheduleHeader.NameMaxLength) return $"Nome do cabeçalho com até {ScheduleHeader.NameMaxLength} caracteres.";
        if (!HeaderNameRegex().IsMatch(value)) return $"\"{value}\" não é um nome de cabeçalho válido (use letras, números e hífen).";
        if (ForbiddenHeaders.Contains(value)) return $"O cabeçalho {value} é controlado automaticamente.";
        return null;
    }

    public static string? ValidateHeaderValue(string name, string? value)
    {
        if (string.IsNullOrEmpty(value)) return $"Informe o valor do cabeçalho {name}.";
        if (value.Length > ScheduleHeader.ValueMaxLength) return $"O valor de {name} deve ter até {ScheduleHeader.ValueMaxLength} caracteres.";
        if (value.Contains('\r') || value.Contains('\n')) return $"O valor de {name} não pode ter quebra de linha.";
        return null;
    }

    /// <summary>
    /// IP que pode ser chamado: nada de loopback, redes privadas, link-local (metadados de nuvem: 169.254.169.254),
    /// CGNAT, multicast, reservados ou faixas de tradução IPv6 que escondem um IPv4 interno.
    /// </summary>
    public static bool IsPublicAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return false;

        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return !(b[0] == 0                                   // 0.0.0.0/8
                || b[0] == 10                                    // 10/8
                || b[0] == 127                                   // loopback
                || (b[0] == 100 && (b[1] & 0xC0) == 64)          // 100.64/10 (CGNAT)
                || (b[0] == 169 && b[1] == 254)                  // link-local / metadados de nuvem
                || (b[0] == 172 && (b[1] & 0xF0) == 16)          // 172.16/12 (inclui a rede do Docker)
                || (b[0] == 192 && b[1] == 168)                  // 192.168/16
                || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)  // 192.0.0/24, 192.0.2/24
                || (b[0] == 198 && (b[1] & 0xFE) == 18)          // 198.18/15
                || (b[0] == 198 && b[1] == 51 && b[2] == 100)    // documentação
                || (b[0] == 203 && b[1] == 0 && b[2] == 113)     // documentação
                || b[0] >= 224);                                 // multicast, reservado, broadcast
        }

        if (ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None)) return false;
        if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return false;
        if ((b[0] & 0xFE) == 0xFC) return false;                            // fc00::/7 (rede privada IPv6)
        if (b[0] == 0x20 && b[1] == 0x02) return false;                      // 2002::/16 (6to4)
        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b) return false; // 64:ff9b::/96 (NAT64)
        if (b.Take(12).All(x => x == 0)) return false;                       // ::a.b.c.d (IPv4 compatível, obsoleto)
        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8) return false; // 2001:db8::/32 documentação
        return true;
    }

    private static bool IsInternalHostName(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".lan", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^[A-Za-z0-9!#$%&'*+.^_`|~-]+$")]
    private static partial Regex HeaderNameRegex();
}
