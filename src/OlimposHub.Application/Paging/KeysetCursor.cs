using System.Globalization;

namespace OlimposHub.Application.Paging;

/// <summary>Uma página da lista. <paramref name="NextCursor"/> null = não há mais itens.</summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>
/// Cursor de paginação por "keyset" (data + id do último item da página), em vez de Skip:
/// a consulta continua rápida na página 1 ou na 10.000, porque usa o índice direto a partir do ponto.
/// Formato opaco para a tela: "ticks_guid".
/// </summary>
public static class KeysetCursor
{
    public const int MaxLimit = 50;

    public static int ClampLimit(int limit) => Math.Clamp(limit, 1, MaxLimit);

    public static string Encode(DateTime createdAtUtc, Guid id) =>
        $"{createdAtUtc.Ticks.ToString(CultureInfo.InvariantCulture)}_{id:N}";

    public static bool TryDecode(string? cursor, out DateTime createdAtUtc, out Guid id)
    {
        createdAtUtc = default;
        id = default;
        if (string.IsNullOrEmpty(cursor)) return false;

        var parts = cursor.Split('_');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks
            || !Guid.TryParseExact(parts[1], "N", out id))
            return false;

        createdAtUtc = new DateTime(ticks, DateTimeKind.Utc);
        return true;
    }
}
