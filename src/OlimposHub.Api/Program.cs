using Microsoft.AspNetCore.HttpOverrides;
using OlimposHub.Api.Endpoints;
using OlimposHub.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Corpo máximo aceito pelo servidor (o limite real por plano é verificado no endpoint).
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1024 * 1024);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddArgosRateLimiting();
builder.Services.AddArgosDatabaseCors();
builder.Services.AddArgosMockCors();
builder.Services.AddOpenApi();

// Atrás do Traefik (proxy reverso): confia nos headers X-Forwarded-* da rede do Docker.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

// A Web aplica as migrations do Postgres; a Api só garante os índices do Mongo.
await app.Services.InitializeInfrastructureAsync(applyMigrations: false);

app.UseForwardedHeaders();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
app.UseCors();
app.UseRateLimiter();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapArgosEndpoints();
app.MapArgosDatabaseEndpoints();
app.MapArgosMockEndpoints();

app.Run();
