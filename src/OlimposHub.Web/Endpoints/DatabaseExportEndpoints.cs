using System.Text;
using OlimposHub.Application.Argos.Database;
using OlimposHub.Web.Auth;

namespace OlimposHub.Web.Endpoints;

/// <summary>Download da exportação do Argos Database (cookie do usuário logado, sem chave de API).</summary>
public static class DatabaseExportEndpoints
{
    public static IEndpointRouteBuilder MapDatabaseExportEndpoints(this IEndpointRouteBuilder app)
    {
        // GET /database/exportar?formato=postgres[&tabela={id}] — sem "tabela" exporta todas.
        app.MapGet("/database/exportar", async (HttpContext http, IArgosDatabaseService db, string? formato, Guid? tabela, CancellationToken ct) =>
        {
            var format = DbExporter.Find(formato);
            if (format is null)
                return Results.BadRequest($"Formato inválido. Use: {string.Join(", ", DbExporter.Formats.Select(f => f.Key))}.");

            var data = await db.GetExportDataAsync(http.User.GetUserId(), tabela, ct);
            if (data.Count == 0)
                return Results.NotFound(tabela is null ? "Você ainda não tem tabelas." : "Tabela não encontrada.");

            var file = DbExporter.Export(data, format, DateTime.UtcNow, singleTable: tabela is not null);
            return Results.File(new UTF8Encoding(false).GetBytes(file.Content), file.ContentType + "; charset=utf-8", file.FileName);
        }).RequireAuthorization();

        return app;
    }
}
