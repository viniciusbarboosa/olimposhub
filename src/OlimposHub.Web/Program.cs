using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using OlimposHub.Infrastructure;
using OlimposHub.Web.Auth;
using OlimposHub.Web.Components;
using OlimposHub.Web.Endpoints;

// Datas e números em português (ex.: 1.234, "seg, 07/12") em qualquer servidor, inclusive no container Linux.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("pt-BR");

var builder = WebApplication.CreateBuilder(args);

// ===== Serviços =====

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOlimposAuthentication(builder.Configuration, builder.Environment);

// Atrás do proxy reverso (Nginx/Traefik na VPS) a app recebe HTTP; o proxy informa o esquema/IP originais
// nos headers X-Forwarded-*. Sem isso o GitHub receberia um redirect_uri "http://" e recusaria o login.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // O proxy roda em outro container (IP desconhecido): confia nos headers vindos da rede do Docker.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// DataProtection criptografa o cookie de login. Com as chaves salvas em disco (volume do Docker),
// reiniciar/atualizar o container não desloga todo mundo. Localmente o .NET já guarda as chaves no perfil do Windows.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("OlimposHub");
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Aplica as migrations do Postgres e cria os índices do Mongo (a Web é dona das migrations; a Api só confere índices).
await app.Services.InitializeInfrastructureAsync(applyMigrations: true);

// ===== Pipeline HTTP (a ordem importa) =====

app.UseForwardedHeaders(); // primeiro: corrige esquema/IP antes de qualquer outro middleware usar

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication(); // lê o cookie e preenche HttpContext.User
app.UseAuthorization();  // bloqueia páginas com [Authorize] (redireciona para a landing)
app.UseAntiforgery();

app.MapStaticAssets();
app.MapAuthEndpoints();
app.MapDatabaseExportEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
