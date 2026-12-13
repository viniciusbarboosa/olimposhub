namespace OlimposHub.Application.Argos.Mocks;

/// <summary>Argos Mocks pela tela (área logada). Tudo filtrado pelo dono (userId).</summary>
public interface IArgosMocksService
{
    /// <summary>Endereço público + uso do plano. Cria o endereço no primeiro acesso.</summary>
    Task<MocksOverviewDto> GetOverviewAsync(Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<MockEndpointDto>> ListAsync(Guid userId, CancellationToken ct = default);
    Task<MockEndpointDto?> GetAsync(Guid userId, Guid endpointId, CancellationToken ct = default);
    Task<MockOpResult<MockEndpointDto>> CreateAsync(Guid userId, MockEndpointInput input, CancellationToken ct = default);
    Task<MockOpResult<MockEndpointDto>> UpdateAsync(Guid userId, Guid endpointId, MockEndpointInput input, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid userId, Guid endpointId, CancellationToken ct = default);

    /// <summary>Troca o endereço público (o antigo para de responder na hora). Devolve o novo slug.</summary>
    Task<string> RegenerateSlugAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>Argos Mocks pela API pública (quem chama é o app do usuário, sem login).</summary>
public interface IMockRuntimeService
{
    /// <summary>Acha o endpoint do endereço {slug} para o método e caminho recebidos.</summary>
    Task<MockLookup> FindAsync(string slug, string method, string path, CancellationToken ct = default);

    /// <summary>Conta a chamada (atômico, $inc).</summary>
    Task RecordCallAsync(Guid endpointId, CancellationToken ct = default);
}
