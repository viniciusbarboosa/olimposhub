using System.Threading.RateLimiting;

namespace OlimposHub.Api.Endpoints;

/// <summary>Proteção contra excesso de chamadas: 120 requisições por minuto por chave (ou por IP sem chave).</summary>
public static class RateLimiting
{
    public const string ApiKeyPolicy = "argos-api-key";

    public static IServiceCollection AddArgosRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { error = "Muitas requisições. Limite: 120 por minuto por chave." }, ct);

            options.AddPolicy(ApiKeyPolicy, http =>
            {
                var key = http.Request.Headers[ArgosEndpoints.ApiKeyHeader].ToString();
                var partition = string.IsNullOrEmpty(key) ? $"ip:{http.Connection.RemoteIpAddress}" : $"key:{key}";
                return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                });
            });
        });
}
