using OlimposHub.Application.Argos.Mocks;
using OlimposHub.Domain.Argos.Mocks;

namespace OlimposHub.Web.Components.Argos.Mocks;

/// <summary>Textos, cores e modelos prontos da tela de Mocks.</summary>
internal static class MockUi
{
    public static string Reason(int status) => status switch
    {
        200 => "OK",
        201 => "Criado",
        202 => "Aceito",
        204 => "Sem conteúdo",
        301 => "Movido",
        302 => "Redirecionado",
        304 => "Não modificado",
        400 => "Requisição inválida",
        401 => "Não autenticado",
        403 => "Sem permissão",
        404 => "Não encontrado",
        405 => "Método não permitido",
        409 => "Conflito",
        410 => "Removido",
        422 => "Dados inválidos",
        429 => "Muitas requisições",
        500 => "Erro no servidor",
        502 => "Gateway inválido",
        503 => "Indisponível",
        504 => "Tempo esgotado",
        >= 200 and < 300 => "Sucesso",
        >= 300 and < 400 => "Redirecionamento",
        >= 400 and < 500 => "Erro do cliente",
        _ => "Erro do servidor",
    };

    /// <summary>Faixa do status com ícone (nunca só cor).</summary>
    public static (string Icon, string Classes) Tone(int status) => status switch
    {
        < 300 => ("✓", "bg-status-succeeded/10 text-gray-800 ring-1 ring-status-succeeded/40 dark:text-gray-200"),
        < 400 => ("↪", "bg-gray-100 text-gray-700 ring-1 ring-gray-300 dark:bg-white/5 dark:text-gray-300 dark:ring-gray-700"),
        < 500 => ("!", "bg-amber-50 text-gray-800 ring-1 ring-amber-400/60 dark:bg-amber-500/10 dark:text-gray-200"),
        _ => ("✕", "bg-status-failed/10 text-gray-800 ring-1 ring-status-failed/40 dark:text-gray-200"),
    };

    public static string Delay(int ms) => ms switch
    {
        0 => "sem atraso",
        < 1000 => $"{ms} ms",
        _ => $"{ms / 1000.0:0.#} s",
    };

    public static string MethodClasses(string method) => method switch
    {
        "GET" => "bg-brand-50 text-brand-600 dark:bg-brand-500/15 dark:text-brand-400",
        "POST" => "bg-gray-900 text-white dark:bg-white dark:text-gray-900",
        "DELETE" => "bg-gray-100 text-gray-700 ring-1 ring-status-failed/40 dark:bg-white/5 dark:text-gray-300",
        _ => "bg-gray-100 text-gray-700 dark:bg-white/10 dark:text-gray-300",
    };

    /// <summary>Respostas prontas para o botão "+ Adicionar resposta".</summary>
    public static readonly (string Name, int Status, string? Body)[] Presets =
    [
        ("Sucesso", 200, """{ "ok": true }"""),
        ("Criado", 201, """{ "id": "{{uuid}}", "criado_em": "{{now}}" }"""),
        ("Sem conteúdo", 204, null),
        ("Dados inválidos", 422, """{ "error": "Dados inválidos", "campos": { "email": "Informe um e-mail válido" } }"""),
        ("Não autenticado", 401, """{ "error": "Faça login para continuar" }"""),
        ("Não encontrado", 404, """{ "error": "Não encontrado" }"""),
        ("Erro no servidor", 500, """{ "error": "Erro inesperado. Tente de novo." }"""),
        ("Lento", 200, """{ "ok": true, "obs": "resposta demorada" }"""),
    ];

    public sealed record Template(string Emoji, string Title, string Method, string Path, string Description, MockScenarioDto[] Scenarios);

    /// <summary>Modelos para quem está começando (cada um já com um cenário de erro).</summary>
    public static Template[] Templates() =>
    [
        new("📋", "Listar usuários", "GET", "/usuarios", "Lista para preencher uma tabela no front",
        [
            Scenario("Sucesso", 200, """
                [
                  { "id": 1, "nome": "Ana Souza", "email": "ana@exemplo.com", "ativo": true },
                  { "id": 2, "nome": "Bruno Lima", "email": "bruno@exemplo.com", "ativo": false },
                  { "id": 3, "nome": "Carla Dias", "email": "carla@exemplo.com", "ativo": true }
                ]
                """),
            Scenario("Lista vazia", 200, "[]"),
            Scenario("Erro no servidor", 500, """{ "error": "Erro inesperado. Tente de novo." }"""),
        ]),
        new("🔎", "Buscar por id", "GET", "/usuarios/:id", "Detalhe de um registro usando o id da URL",
        [
            Scenario("Sucesso", 200, """{ "id": {{params.id}}, "nome": "Ana Souza", "email": "ana@exemplo.com" }"""),
            Scenario("Não encontrado", 404, """{ "error": "Usuário {{params.id}} não encontrado" }"""),
        ]),
        new("➕", "Criar registro", "POST", "/usuarios", "Devolve o que foi enviado, com id novo",
        [
            Scenario("Criado", 201, """{ "id": "{{uuid}}", "nome": "{{body.nome}}", "email": "{{body.email}}", "criado_em": "{{now}}" }"""),
            Scenario("Dados inválidos", 422, """{ "error": "Dados inválidos", "campos": { "email": "Informe um e-mail válido" } }"""),
        ]),
        new("🔐", "Login", "POST", "/login", "Token de acesso ou senha errada",
        [
            Scenario("Sucesso", 200, """{ "token": "token-de-teste-{{uuid}}", "usuario": { "email": "{{body.email}}" } }"""),
            Scenario("Senha errada", 401, """{ "error": "E-mail ou senha incorretos" }"""),
        ]),
    ];

    private static MockScenarioDto Scenario(string name, int status, string body) =>
        new(MockScenario.NewId(), name, status, MockRuntime.Pretty(body) is { Length: > 0 } pretty && !body.Contains("{{") ? pretty : body.Trim(), 0);
}
