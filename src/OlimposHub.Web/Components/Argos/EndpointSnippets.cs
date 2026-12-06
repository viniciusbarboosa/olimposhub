namespace OlimposHub.Web.Components.Argos;

/// <summary>Exemplos de integração mostrados no EndpointsGuide ({{BASE}} e {{KEY}} são substituídos).</summary>
internal static class EndpointSnippets
{
    public static readonly KeyValuePair<string, string>[] All =
    [
        new("curl", """
            BASE="{{BASE}}"
            KEY="{{KEY}}"

            # 1. Em andamento: guarda o executionId
            ID=$(curl -s -X POST "$BASE/started" -H "X-Argos-Key: $KEY" \
              -H "Content-Type: application/json" -d '{"job":"backup-diario"}' \
              | sed -E 's/.*"executionId":"([^"]+)".*/\1/')

            # 2. Seu processo...
            if ./backup.sh; then
              curl -s -X POST "$BASE/$ID/succeeded" -H "X-Argos-Key: $KEY" -d '{"ok":true}'
            else
              curl -s -X POST "$BASE/$ID/failed" -H "X-Argos-Key: $KEY" -d '{"erro":"backup.sh falhou"}'
            fi
            """),
        new("PowerShell", """
            $base = "{{BASE}}"
            $headers = @{ "X-Argos-Key" = "{{KEY}}" }

            # 1. Em andamento
            $exec = Invoke-RestMethod -Method Post -Uri "$base/started" -Headers $headers `
              -ContentType "application/json" -Body '{"job":"backup-diario"}'

            try {
                # 2. Seu processo...
                Invoke-RestMethod -Method Post -Uri "$base/$($exec.executionId)/succeeded" -Headers $headers `
                  -ContentType "application/json" -Body '{"ok":true}'
            }
            catch {
                $body = @{ erro = $_.Exception.Message } | ConvertTo-Json
                Invoke-RestMethod -Method Post -Uri "$base/$($exec.executionId)/failed" -Headers $headers `
                  -ContentType "application/json" -Body $body
            }
            """),
        new("C#", """
            using System.Net.Http.Json;

            var http = new HttpClient { BaseAddress = new Uri("{{BASE}}/") };
            http.DefaultRequestHeaders.Add("X-Argos-Key", "{{KEY}}");

            // 1. Em andamento
            var start = await http.PostAsJsonAsync("started", new { job = "backup-diario" });
            var exec = await start.Content.ReadFromJsonAsync<ArgosExecution>();

            try
            {
                // 2. Seu processo...
                await http.PostAsJsonAsync($"{exec!.ExecutionId}/succeeded", new { ok = true });
            }
            catch (Exception ex)
            {
                await http.PostAsJsonAsync($"{exec!.ExecutionId}/failed", new { erro = ex.Message });
                throw;
            }

            record ArgosExecution(Guid ExecutionId, string Status);
            """),
    ];
}
