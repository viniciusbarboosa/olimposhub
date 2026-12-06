using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using OlimposHub.Domain.Argos;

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
    }

    public ArgosMongoContext(IMongoClient client, string databaseName)
    {
        Database = client.GetDatabase(databaseName);
        Projects = Database.GetCollection<Project>(ProjectsCollection);
        ApiKeys = Database.GetCollection<ProjectApiKey>(ApiKeysCollection);
        Executions = Database.GetCollection<Execution>(ExecutionsCollection);
        Usage = Database.GetCollection<MonthlyUsage>(UsageCollection);
    }

    public IMongoDatabase Database { get; }
    public IMongoCollection<Project> Projects { get; }
    public IMongoCollection<ProjectApiKey> ApiKeys { get; }
    public IMongoCollection<Execution> Executions { get; }
    public IMongoCollection<MonthlyUsage> Usage { get; }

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
    }
}
