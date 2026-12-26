using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using OlimposHub.Domain.Argos;
using OlimposHub.Domain.Argos.Database;
using OlimposHub.Domain.Argos.Mocks;
using OlimposHub.Domain.Argos.Scheduler;
using OlimposHub.Domain.Feedback;

namespace OlimposHub.Infrastructure.Mongo;

/// <summary>
/// Acesso ao MongoDB do Argos. Registrado como Singleton (o MongoClient é thread-safe e mantém o pool de conexões).
/// Os documentos usam camelCase, enums como texto e Guid no formato padrão (UUID).
/// </summary>
public sealed class ArgosMongoContext
{
    public const string ProjectsCollection = "projects";
    public const string ApiKeysCollection = "project_api_keys";
    public const string ExecutionsCollection = "executions";
    public const string UsageCollection = "usage_monthly";
    public const string DbTablesCollection = "db_tables";
    public const string DbRowsCollection = "db_rows";
    public const string DbConnectionsCollection = "db_connections";
    public const string MockServersCollection = "mock_servers";
    public const string MockEndpointsCollection = "mock_endpoints";
    public const string SchedulesCollection = "schedules";
    public const string WorkerHeartbeatsCollection = "worker_heartbeats";
    public const string FeedbackPostsCollection = "feedback_posts";

    static ArgosMongoContext()
    {
        // Configuração global do driver: roda uma única vez por processo.
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        var conventions = new ConventionPack
        {
            new CamelCaseElementNameConvention(),
            new EnumRepresentationConvention(BsonType.String),
            new IgnoreExtraElementsConvention(true),
        };
        ConventionRegistry.Register(
            "OlimposHub",
            conventions,
            type => type.Namespace?.StartsWith("OlimposHub.", StringComparison.Ordinal) == true);

        // "Executar agora" pendente: o campo só existe enquanto há pedido (índice esparso pequeno; o Worker busca por $exists).
        if (!BsonClassMap.IsClassMapRegistered(typeof(Schedule)))
        {
            BsonClassMap.RegisterClassMap<Schedule>(map =>
            {
                map.AutoMap();
                map.GetMemberMap(s => s.RunRequestedAt).SetIgnoreIfNull(true);
            });
        }
    }

    public ArgosMongoContext(IMongoClient client, string databaseName)
    {
        Database = client.GetDatabase(databaseName);
        Projects = Database.GetCollection<Project>(ProjectsCollection);
        ApiKeys = Database.GetCollection<ProjectApiKey>(ApiKeysCollection);
        Executions = Database.GetCollection<Execution>(ExecutionsCollection);
        Usage = Database.GetCollection<MonthlyUsage>(UsageCollection);
        DbTables = Database.GetCollection<DbTable>(DbTablesCollection);
        DbRows = Database.GetCollection<DbRow>(DbRowsCollection);
        DbConnections = Database.GetCollection<DatabaseConnection>(DbConnectionsCollection);
        MockServers = Database.GetCollection<MockServer>(MockServersCollection);
        MockEndpoints = Database.GetCollection<MockEndpoint>(MockEndpointsCollection);
        Schedules = Database.GetCollection<Schedule>(SchedulesCollection);
        WorkerHeartbeats = Database.GetCollection<WorkerHeartbeat>(WorkerHeartbeatsCollection);
        FeedbackPosts = Database.GetCollection<FeedbackPost>(FeedbackPostsCollection);
    }

    public IMongoDatabase Database { get; }
    public IMongoCollection<Project> Projects { get; }
    public IMongoCollection<ProjectApiKey> ApiKeys { get; }
    public IMongoCollection<Execution> Executions { get; }
    public IMongoCollection<MonthlyUsage> Usage { get; }

    // Argos Database
    public IMongoCollection<DbTable> DbTables { get; }
    public IMongoCollection<DbRow> DbRows { get; }
    public IMongoCollection<DatabaseConnection> DbConnections { get; }

    // Argos Mocks
    public IMongoCollection<MockServer> MockServers { get; }
    public IMongoCollection<MockEndpoint> MockEndpoints { get; }

    // Argos Agendador
    public IMongoCollection<Schedule> Schedules { get; }
    public IMongoCollection<WorkerHeartbeat> WorkerHeartbeats { get; }

    // Sugestões e bugs (área do usuário + /admin)
    public IMongoCollection<FeedbackPost> FeedbackPosts { get; }

    /// <summary>Cria os índices (idempotente: pode rodar a cada inicialização).</summary>
    public async Task EnsureIndexesAsync(CancellationToken ct = default)
    {
        await Projects.Indexes.CreateOneAsync(new CreateIndexModel<Project>(
            Builders<Project>.IndexKeys.Ascending(p => p.UserId).Descending(p => p.CreatedAt)), cancellationToken: ct);

        await ApiKeys.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<ProjectApiKey>(Builders<ProjectApiKey>.IndexKeys.Ascending(k => k.Hash),
                new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<ProjectApiKey>(Builders<ProjectApiKey>.IndexKeys.Ascending(k => k.ProjectId)),
        ], ct);

        await Executions.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Execution>(Builders<Execution>.IndexKeys.Ascending(e => e.ProjectId).Descending(e => e.StartedAt)),
            new CreateIndexModel<Execution>(Builders<Execution>.IndexKeys.Ascending(e => e.UserId).Descending(e => e.StartedAt)),
            // TTL: o próprio Mongo apaga a execução quando chega em ExpiresAt (retenção do plano).
            new CreateIndexModel<Execution>(Builders<Execution>.IndexKeys.Ascending(e => e.ExpiresAt),
                new CreateIndexOptions { ExpireAfter = TimeSpan.Zero }),
        ], ct);

        // Argos Database: nome da tabela único por usuário (é o nome usado na URL da API).
        await DbTables.Indexes.CreateOneAsync(new CreateIndexModel<DbTable>(
            Builders<DbTable>.IndexKeys.Ascending(t => t.UserId).Ascending(t => t.Name),
            new CreateIndexOptions { Unique = true }), cancellationToken: ct);

        await DbRows.Indexes.CreateOneAsync(new CreateIndexModel<DbRow>(
            Builders<DbRow>.IndexKeys.Ascending(r => r.TableId).Ascending(r => r.CreatedAt)), cancellationToken: ct);

        await DbConnections.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<DatabaseConnection>(Builders<DatabaseConnection>.IndexKeys.Ascending(c => c.Hash),
                new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<DatabaseConnection>(Builders<DatabaseConnection>.IndexKeys.Ascending(c => c.UserId)),
        ], ct);

        // Argos Mocks: cada chamada pública faz slug → usuário (único) e depois usuário + método.
        await MockServers.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<MockServer>(Builders<MockServer>.IndexKeys.Ascending(s => s.Slug),
                new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<MockServer>(Builders<MockServer>.IndexKeys.Ascending(s => s.UserId),
                new CreateIndexOptions { Unique = true }),
        ], ct);

        await MockEndpoints.Indexes.CreateOneAsync(new CreateIndexModel<MockEndpoint>(
            Builders<MockEndpoint>.IndexKeys.Ascending(e => e.UserId).Ascending(e => e.Method)), cancellationToken: ct);

        // Argos Agendador: tela lista por dono; o Worker busca "ativos e vencidos" e "executar agora" pendentes.
        await Schedules.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Schedule>(Builders<Schedule>.IndexKeys.Ascending(s => s.UserId).Ascending(s => s.CreatedAt)),
            new CreateIndexModel<Schedule>(Builders<Schedule>.IndexKeys.Ascending(s => s.Enabled).Ascending(s => s.NextRunAt)),
            new CreateIndexModel<Schedule>(Builders<Schedule>.IndexKeys.Ascending(s => s.RunRequestedAt),
                new CreateIndexOptions { Sparse = true }),
            new CreateIndexModel<Schedule>(Builders<Schedule>.IndexKeys.Ascending(s => s.ProjectId)),
        ], ct);

        // Sugestões e bugs: único (userId, day) = 1 envio por dia; listas do usuário e do admin por keyset (createdAt, _id).
        var fb = Builders<FeedbackPost>.IndexKeys;
        await FeedbackPosts.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<FeedbackPost>(fb.Ascending(p => p.UserId).Ascending(p => p.Day),
                new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<FeedbackPost>(fb.Ascending(p => p.UserId).Descending(p => p.CreatedAt).Descending(p => p.Id)),
            new CreateIndexModel<FeedbackPost>(fb.Ascending(p => p.Status).Descending(p => p.CreatedAt).Descending(p => p.Id)),
            new CreateIndexModel<FeedbackPost>(fb.Descending(p => p.CreatedAt).Descending(p => p.Id)),
        ], ct);
    }
}
