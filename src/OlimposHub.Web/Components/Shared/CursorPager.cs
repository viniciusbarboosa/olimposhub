namespace OlimposHub.Web.Components.Shared;

/// <summary>
/// Guarda os cursores das páginas já vistas para "Anterior/Próxima" numa lista paginada por keyset.
/// Memória constante: só uma string por página visitada, nunca os itens.
/// </summary>
public sealed class CursorPager
{
    private readonly List<string?> cursors = [null];

    /// <summary>Cursor da página atual (null = primeira).</summary>
    public string? Current => cursors[^1];
    public int PageNumber => cursors.Count;
    public string? NextCursor { get; private set; }
    public bool HasPrevious => cursors.Count > 1;
    public bool HasNext => NextCursor is not null;

    /// <summary>Chame depois de carregar a página atual, com o NextCursor que o serviço devolveu.</summary>
    public void Loaded(string? nextCursor) => NextCursor = nextCursor;

    public void GoNext()
    {
        if (NextCursor is null) return;
        cursors.Add(NextCursor);
        NextCursor = null;
    }

    public void GoPrevious()
    {
        if (cursors.Count > 1) cursors.RemoveAt(cursors.Count - 1);
    }

    public void Reset()
    {
        cursors.Clear();
        cursors.Add(null);
        NextCursor = null;
    }
}
