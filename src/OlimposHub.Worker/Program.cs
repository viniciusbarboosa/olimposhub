using OlimposHub.Infrastructure;
using OlimposHub.Worker.Scheduler;

// OlimposHub.Worker: tarefas em segundo plano (sem HTTP, sem porta exposta).
// Hoje: Argos Agendador. Usa a mesma Infrastructure da Web/Api (Mongo, planos, ingestão de execuções)
// e as MESMAS chaves de DataProtection da Web, para abrir os cabeçalhos criptografados.
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<SchedulerWorker>();

// Ao desligar (deploy), dá tempo para as chamadas em andamento terminarem (tempo limite do plano: 30 s).
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(40));

var host = builder.Build();

// A Web aplica as migrations; o Worker só garante os índices do Mongo.
await host.Services.InitializeInfrastructureAsync(applyMigrations: false);

await host.RunAsync();
