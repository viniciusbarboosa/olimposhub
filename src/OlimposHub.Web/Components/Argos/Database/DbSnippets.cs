using System.Text.Json;
using OlimposHub.Application.Argos.Database;
using OlimposHub.Domain.Argos.Database;

namespace OlimposHub.Web.Components.Argos.Database;

/// <summary>Monta os exemplos de CRUD do Argos Database com os campos reais da tabela.</summary>
internal static class DbSnippets
{
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Corpo de exemplo com um valor plausível para cada tipo de campo.</summary>
    public static string SampleBody(IReadOnlyList<DbColumnDto> columns, bool indented = true)
    {
        var body = columns.Take(4).ToDictionary(c => c.Name, c => (object)(c.Type switch
        {
            DbColumnType.Number => 10,
            DbColumnType.Boolean => true,
            DbColumnType.Date => "2026-01-15",
            DbColumnType.Email => "ana@exemplo.com",
            _ => "Exemplo",
        }));
        if (body.Count == 0) body["campo"] = "valor";
        return JsonSerializer.Serialize(body, indented ? Indented : new JsonSerializerOptions { Encoder = Indented.Encoder });
    }

    public static IReadOnlyList<KeyValuePair<string, string>> Build(string baseUrl, string key, string table, IReadOnlyList<DbColumnDto> columns, bool readOnly)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/v1/argos/db/tables/{table}/rows";
        var body = SampleBody(columns);
        var bodyInline = SampleBody(columns, indented: false);
        var firstText = columns.FirstOrDefault(c => c.Type is DbColumnType.Text or DbColumnType.Email)?.Name ?? columns.FirstOrDefault()?.Name ?? "campo";

        var js = readOnly
            ? $$"""
              // Conexão SÓ LEITURA: pode ficar no código do seu site.
              const API = "{{url}}";
              const KEY = "{{key}}";

              const resposta = await fetch(API, { headers: { "X-Argos-Key": KEY } });
              const { rows, total } = await resposta.json();

              console.log(`${total} registros`);
              rows.forEach(r => console.log(r.{{firstText}}));
              """
            : $$"""
              // Conexão LEITURA E ESCRITA: use no servidor (nunca exponha no navegador).
              const API = "{{url}}";
              const headers = { "X-Argos-Key": "{{key}}", "Content-Type": "application/json" };

              // Criar
              const novo = await fetch(API, {
                method: "POST", headers,
                body: JSON.stringify({{body.Replace("\n", "\n  ")}}),
              }).then(r => r.json());

              // Listar
              const { rows } = await fetch(API, { headers }).then(r => r.json());

              // Alterar (só os campos enviados)
              await fetch(`${API}/${novo.id}`, { method: "PATCH", headers, body: JSON.stringify({ {{firstText}}: "Novo valor" }) });

              // Apagar
              await fetch(`${API}/${novo.id}`, { method: "DELETE", headers });
              """;

        var curl = readOnly
            ? $"""
              # Listar (até 100 por página)
              curl "{url}?limit=50&offset=0" -H "X-Argos-Key: {key}"

              # Um registro
              curl "{url}/ID_DO_REGISTRO" -H "X-Argos-Key: {key}"
              """
            : $"""
              # Criar
              curl -X POST "{url}" -H "X-Argos-Key: {key}" \
                -H "Content-Type: application/json" -d '{bodyInline}'

              # Listar
              curl "{url}" -H "X-Argos-Key: {key}"

              # Alterar (só os campos enviados)
              curl -X PATCH "{url}/ID_DO_REGISTRO" -H "X-Argos-Key: {key}" \
                -H "Content-Type: application/json" -d '{"{"}"{firstText}": "Novo valor"{"}"}'

              # Apagar
              curl -X DELETE "{url}/ID_DO_REGISTRO" -H "X-Argos-Key: {key}"
              """;

        var python = $$"""
            import requests

            API = "{{url}}"
            HEADERS = {"X-Argos-Key": "{{key}}"}

            {{(readOnly ? "" : $"novo = requests.post(API, headers=HEADERS, json={bodyInline}).json()\nprint(\"criado:\", novo[\"id\"])\n\n")}}dados = requests.get(API, headers=HEADERS).json()
            for registro in dados["rows"]:
                print(registro["{{firstText}}"])
            """;

        var csharp = $$"""
            using System.Net.Http.Json;

            var http = new HttpClient();
            http.DefaultRequestHeaders.Add("X-Argos-Key", "{{key}}");
            var api = "{{url}}";

            {{(readOnly ? "" : $"var criado = await http.PostAsJsonAsync(api, new Dictionary<string, object> {{ [\"{firstText}\"] = \"Exemplo\" }});\nConsole.WriteLine(await criado.Content.ReadAsStringAsync());\n\n")}}var lista = await http.GetFromJsonAsync<System.Text.Json.JsonElement>(api);
            foreach (var registro in lista.GetProperty("rows").EnumerateArray())
                Console.WriteLine(registro.GetProperty("{{firstText}}"));
            """;

        return [new("JavaScript", js), new("curl", curl), new("Python", python), new("C#", csharp)];
    }
}
