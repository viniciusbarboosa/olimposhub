using System.Globalization;
using System.Text;
using OlimposHub.Domain.Argos.Database;

namespace OlimposHub.Application.Argos.Database;

/// <summary>
/// Gera registros de teste (fictícios) para uma tabela, escolhendo o valor pelo tipo e pelo NOME do campo:
/// "nome" vira nome de pessoa, "email" um e-mail, "preco" um valor em reais, "prazo" uma data futura etc.
/// Devolve texto no mesmo formato dos inputs da tela (o serviço converte e valida normalmente).
/// </summary>
public static class DbFakeData
{
    public static List<Dictionary<string, string?>> Generate(string tableName, IReadOnlyList<DbColumnDto> columns, int count, int? seed = null)
    {
        var random = seed is { } s ? new Random(s) : new Random();
        var productTable = Has(tableName, "produto", "product", "item", "estoque", "catalogo", "loja");
        var rows = new List<Dictionary<string, string?>>(count);
        for (var i = 0; i < count; i++)
        {
            var person = new Person(Pick(random, FirstNames), Pick(random, LastNames), random.Next(1, 99));
            rows.Add(columns.ToDictionary(c => c.Id, c => (string?)Value(c, person, productTable, random)));
        }
        return rows;
    }

    private sealed record Person(string First, string Last, int Number)
    {
        public string Full => $"{First} {Last}";
        public string Email => $"{Ascii(First)}.{Ascii(Last)}{Number}@exemplo.com";
    }

    private static string Value(DbColumnDto column, Person person, bool productTable, Random r)
    {
        var n = column.Name.ToLowerInvariant();
        return column.Type switch
        {
            DbColumnType.Email => person.Email,
            DbColumnType.Number => Number(n, r),
            DbColumnType.Boolean => (r.NextDouble() < (Has(n, "ativ", "disponi", "public", "habilit", "pago") ? 0.75 : 0.5)) ? "true" : "false",
            DbColumnType.Date => Date(n, r),
            _ => Text(n, person, productTable, r),
        };
    }

    private static string Text(string n, Person p, bool productTable, Random r)
    {
        if (Has(n, "email", "e_mail")) return p.Email;
        if (Has(n, "sobrenome", "last_name")) return p.Last;
        if (Has(n, "primeiro_nome", "first_name")) return p.First;
        if (Has(n, "produto", "product")) return Pick(r, Products);
        if (Has(n, "nome", "name") && productTable) return Pick(r, Products);
        if (Has(n, "nome", "name", "cliente", "autor", "responsavel", "usuario", "contato", "aluno", "funcionario", "pessoa")) return p.Full;
        if (Has(n, "telefone", "celular", "fone", "whatsapp", "phone")) return $"({Pick(r, Ddds)}) 9{r.Next(1000, 9999)}-{r.Next(1000, 9999)}";
        if (Has(n, "cpf")) return Cpf(r);
        if (Has(n, "cep")) return $"{r.Next(10000, 99999)}-{r.Next(100, 999)}";
        if (Has(n, "cidade", "city", "municipio")) return Pick(r, Cities);
        if (Has(n, "estado", "uf")) return Pick(r, States);
        if (Has(n, "bairro")) return Pick(r, Neighborhoods);
        if (Has(n, "endereco", "rua", "logradouro", "address")) return $"{Pick(r, Streets)}, {r.Next(10, 2000)}";
        if (Has(n, "empresa", "company", "fornecedor", "loja")) return Pick(r, Companies);
        if (Has(n, "cargo", "profissao", "funcao", "ocupacao")) return Pick(r, Jobs);
        if (Has(n, "titulo", "title", "tarefa", "assunto", "task")) return Pick(r, Tasks);
        if (Has(n, "categoria", "category", "tipo", "genero")) return Pick(r, Categories);
        if (Has(n, "status", "situacao", "etapa")) return Pick(r, Statuses);
        if (Has(n, "cor", "color")) return Pick(r, Colors);
        if (Has(n, "url", "site", "link")) return $"https://exemplo.com/{Ascii(p.First)}-{r.Next(100, 999)}";
        if (Has(n, "codigo", "sku", "code", "ref")) return $"SKU-{r.Next(10000, 99999)}";
        if (Has(n, "senha", "password", "token")) return Convert.ToHexString(BitConverter.GetBytes(r.NextInt64())).ToLowerInvariant();
        if (Has(n, "descricao", "obs", "comentario", "mensagem", "texto", "bio", "nota", "detalhe", "description"))
            return Pick(r, Sentences);
        return $"{Pick(r, Words)} {r.Next(1, 999)}";
    }

    private static string Number(string n, Random r)
    {
        double value =
            Has(n, "salario") ? Math.Round(1500 + r.NextDouble() * 13500, 2) :
            Has(n, "preco", "valor", "price", "custo", "total", "montante") ? Math.Round(5 + r.NextDouble() * 495, 2) :
            Has(n, "idade", "age") ? r.Next(18, 81) :
            Has(n, "estoque", "quantidade", "qtd", "qty", "unidades") ? r.Next(0, 201) :
            Has(n, "nota", "avaliacao", "rating", "estrelas", "prioridade", "nivel") ? r.Next(1, 6) :
            Has(n, "ano", "year") ? r.Next(1990, DateTime.UtcNow.Year + 1) :
            Has(n, "desconto", "percent", "porcent") ? r.Next(0, 51) :
            Has(n, "peso", "altura", "largura", "comprimento") ? Math.Round(0.1 + r.NextDouble() * 99.9, 1) :
            r.Next(1, 1001);
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string Date(string n, Random r)
    {
        var today = DateTime.UtcNow.Date;
        var date =
            Has(n, "nasc", "aniversario", "birth") ? new DateTime(1960, 1, 1).AddDays(r.Next(0, 46 * 365)) :
            Has(n, "prazo", "vencimento", "entrega", "agend", "fim", "due", "validade") ? today.AddDays(r.Next(1, 91)) :
            today.AddDays(-r.Next(0, 366));
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>CPF com dígitos verificadores válidos (fictício, só para testar validações).</summary>
    private static string Cpf(Random r)
    {
        var d = new int[11];
        for (var i = 0; i < 9; i++) d[i] = r.Next(10);
        for (var k = 9; k < 11; k++)
        {
            var sum = 0;
            for (var j = 0; j < k; j++) sum += d[j] * (k + 1 - j);
            var rest = sum * 10 % 11;
            d[k] = rest == 10 ? 0 : rest;
        }
        var s = string.Concat(d);
        return $"{s[..3]}.{s[3..6]}.{s[6..9]}-{s[9..]}";
    }

    private static bool Has(string name, params string[] parts) => parts.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase));

    private static T Pick<T>(Random r, IReadOnlyList<T> items) => items[r.Next(items.Count)];

    private static string Ascii(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(ch)) sb.Append(ch);
        return sb.ToString();
    }

    private static readonly string[] FirstNames =
        ["Ana", "Bruno", "Carla", "Diego", "Eduarda", "Felipe", "Gabriela", "Henrique", "Isabela", "João", "Larissa", "Lucas",
         "Mariana", "Mateus", "Natália", "Otávio", "Paula", "Rafael", "Sofia", "Thiago", "Vitória", "Gustavo", "Beatriz", "Caio"];
    private static readonly string[] LastNames =
        ["Silva", "Santos", "Oliveira", "Souza", "Lima", "Pereira", "Costa", "Rodrigues", "Almeida", "Nascimento",
         "Carvalho", "Ribeiro", "Martins", "Araújo", "Barbosa", "Gomes", "Rocha", "Moreira", "Teixeira", "Mendes"];
    private static readonly string[] Ddds = ["11", "21", "31", "41", "47", "51", "61", "71", "81", "85", "62", "27"];
    private static readonly string[] Cities =
        ["São Paulo", "Rio de Janeiro", "Belo Horizonte", "Curitiba", "Porto Alegre", "Salvador", "Recife", "Fortaleza",
         "Brasília", "Goiânia", "Florianópolis", "Campinas", "Joinville", "Vitória", "Manaus", "Belém"];
    private static readonly string[] States = ["SP", "RJ", "MG", "PR", "RS", "SC", "BA", "PE", "CE", "DF", "GO", "ES", "AM", "PA"];
    private static readonly string[] Neighborhoods = ["Centro", "Jardim América", "Vila Nova", "Boa Vista", "Santa Cruz", "Bela Vista", "Liberdade"];
    private static readonly string[] Streets =
        ["Rua das Flores", "Av. Brasil", "Rua XV de Novembro", "Av. Paulista", "Rua São João", "Rua do Comércio", "Av. Getúlio Vargas"];
    private static readonly string[] Companies =
        ["Padaria Bom Sabor", "Tech Norte", "Mercado Central", "Estúdio Criativo", "Oficina Rápida", "Café do Bairro", "Agência Pixel", "Loja Aurora"];
    private static readonly string[] Jobs =
        ["Desenvolvedor(a)", "Designer", "Analista de dados", "Gerente de projetos", "Vendedor(a)", "Suporte técnico", "Professor(a)", "Contador(a)"];
    private static readonly string[] Tasks =
        ["Revisar o relatório mensal", "Responder e-mails de clientes", "Atualizar a documentação", "Corrigir bug do login",
         "Preparar apresentação", "Fazer backup do servidor", "Planejar a sprint", "Testar o checkout", "Ligar para o fornecedor",
         "Organizar o estoque", "Publicar post no blog", "Revisar pull request"];
    private static readonly string[] Products =
        ["Camiseta básica", "Caneca de cerâmica", "Fone bluetooth", "Mochila notebook", "Garrafa térmica", "Teclado mecânico",
         "Mouse sem fio", "Caderno pontilhado", "Luminária LED", "Tênis de corrida", "Cafeteira elétrica", "Carregador USB-C"];
    private static readonly string[] Categories = ["Eletrônicos", "Casa", "Vestuário", "Papelaria", "Esportes", "Alimentos", "Serviços"];
    private static readonly string[] Statuses = ["pendente", "em andamento", "concluído", "cancelado"];
    private static readonly string[] Colors = ["azul", "verde", "vermelho", "preto", "branco", "amarelo", "roxo"];
    private static readonly string[] Words = ["Exemplo", "Teste", "Amostra", "Registro", "Item", "Demo"];
    private static readonly string[] Sentences =
        ["Cliente pediu retorno na próxima semana.", "Item conferido e aprovado.", "Aguardando confirmação do pagamento.",
         "Entrega combinada para o período da tarde.", "Precisa de revisão antes de publicar.", "Tudo certo, sem pendências.",
         "Primeiro contato feito pelo site.", "Prioridade alta para este mês."];
}
