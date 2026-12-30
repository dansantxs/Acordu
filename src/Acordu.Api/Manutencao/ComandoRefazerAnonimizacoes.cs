using System.Globalization;
using Acordu.Application.AcessosPortal;
using Acordu.Application.AreaOperacao;
using Acordu.Application.Clientes;
using Acordu.Application.Common;
using Acordu.Infrastructure;
using Acordu.Infrastructure.Persistence.Clientes;
using Npgsql;

namespace Acordu.Api.Manutencao;

/// <summary>
/// <c>dotnet Acordu.Api.dll refazer-anonimizacoes [--sem-operadores]</c> (F22c; design do F22, D2; setup-infra, "Restore em
/// produção"): depois de restaurar um backup, repõe as anonimizações de contato feitas desde a cópia, lidas da entrada padrão,
/// uma linha do log por anonimização. Roda no lugar da API, antes de ela ser montada: não abre porta, não inicia serviço de
/// fundo e só precisa de duas variáveis de ambiente. Quem o roda já tem a senha do banco.
/// <para>
/// A saída só tem identificadores (F22-71). O contêiner daqui não registra provedor de log nem quem envia e-mail; de um erro,
/// sai o tipo e o código do banco, nunca a mensagem.
/// </para>
/// </summary>
internal static class ComandoRefazerAnonimizacoes
{
    public const string Nome = "refazer-anonimizacoes";
    public const string SemOperadores = "--sem-operadores";

    /// <summary>Todas refeitas, já feitas ou inexistentes na cópia.</summary>
    public const int Certo = 0;

    /// <summary>Alguma falhou, ou alguma linha não está no formato: rodar de novo é seguro.</summary>
    public const int ComFalha = 1;

    /// <summary>Uso ou configuração errados; o banco não foi mudado.</summary>
    public const int NaoRodou = 2;

    private const string ChaveConexao = "ConnectionStrings__Acordu";

    public static bool Pedido(string[] args) => args is [Nome, ..];

    /// <summary>Só as variáveis de ambiente: um <c>appsettings</c> de desenvolvimento não pode escolher o banco.</summary>
    public static Task<int> ExecutarAsync(string[] args) => ExecutarAsync(
        args, new ConfigurationBuilder().AddEnvironmentVariables().Build(), Console.In, Console.Out, Console.Error);

    public static async Task<int> ExecutarAsync(
        string[] args, IConfiguration configuracao, TextReader entrada, TextWriter saida, TextWriter erros)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentNullException.ThrowIfNull(erros);

        var opcoes = args.Skip(1).ToArray();
        if (opcoes.Any(o => o != SemOperadores))
            return await RecusarAsync($"Uso: {Nome} [{SemOperadores}] < anonimizacoes.txt");
        if (configuracao.GetConnectionString("Acordu") is not { } conexao || string.IsNullOrWhiteSpace(conexao))
            return await RecusarAsync($"Falta {ChaveConexao}, a do banco restaurado.");

        OperadoresDaOperacao operadores;
        try
        {
            operadores = OperadoresDaOperacao.DaConfiguracao(configuracao["Operacao:Operadores"]);
        }
        catch (InvalidOperationException erro)
        {
            return await RecusarAsync(erro.Message);
        }

        // A conta de um operador que também é contato não pode ser apagada, e só esta lista diz quem ele é.
        if (operadores.Vazia && opcoes.Length == 0)
            return await RecusarAsync(
                $"Falta {OperadoresDaOperacao.Chave}, com os e-mails reais dos operadores. Se não há nenhum, repita com {SemOperadores}.");
        if (!operadores.Vazia && opcoes.Length > 0)
            return await RecusarAsync($"{SemOperadores} não combina com {OperadoresDaOperacao.Chave} preenchida.");

        var (anonimizacoes, malformadas) = await LerAsync(entrada);
        if (anonimizacoes.Count == 0 && malformadas.Count == 0)
            return await RecusarAsync("Nenhuma linha na entrada padrão. No docker run, falta o -i?");

        ServiceProvider servicos;
        RefazerAnonimizacoes refazer;
        try
        {
            servicos = Compor(conexao, operadores);
            refazer = servicos.GetRequiredService<RefazerAnonimizacoes>();
        }
        catch (ArgumentException erro)
        {
            return await RecusarAsync($"{ChaveConexao} inválida ({Tipo(erro)}).");
        }

        await using var _ = servicos;
        try
        {
            if (await refazer.MigrationsPendentesAsync() is > 0 and var pendentes)
                return await RecusarAsync($"O banco não tem {pendentes} migration(s) desta versão. Aplique-as e repita.");
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            return await RecusarAsync($"Não deu para ler o banco de {ChaveConexao} ({Tipo(erro)}).");
        }

        foreach (var linha in malformadas)
            await saida.WriteLineAsync($"falhou: a linha {linha} da entrada não está no formato do registro");
        var totais = new Dictionary<DesfechoDaReposicao, int>();
        await refazer.ExecutarAsync(anonimizacoes, refeita =>
        {
            totais[refeita.Desfecho] = totais.GetValueOrDefault(refeita.Desfecho) + 1;
            saida.WriteLine(Texto(refeita));
        });

        var falhas = malformadas.Count + Total(DesfechoDaReposicao.Falhou);
        var inexistentes = Total(DesfechoDaReposicao.EmpresaNaoExiste) + Total(DesfechoDaReposicao.ClienteNaoExiste)
            + Total(DesfechoDaReposicao.ContatoNaoExiste);
        await saida.WriteLineAsync(
            $"Total: {anonimizacoes.Count + malformadas.Count}. Refeitas: {Total(DesfechoDaReposicao.Refeita)}. "
            + $"Já estavam: {Total(DesfechoDaReposicao.JaEstava)}. Não existem: {inexistentes}. Falharam: {falhas}.");
        return falhas == 0 ? Certo : ComFalha;

        int Total(DesfechoDaReposicao desfecho) => totais.GetValueOrDefault(desfecho);

        async Task<int> RecusarAsync(string motivo)
        {
            await erros.WriteLineAsync($"{motivo} Nada foi mudado.");
            return NaoRodou;
        }
    }

    private static async Task<(List<AnonimizacaoFeita> Anonimizacoes, List<int> Malformadas)> LerAsync(TextReader entrada)
    {
        var (anonimizacoes, malformadas) = (new List<AnonimizacaoFeita>(), new List<int>());
        for (var numero = 1; await entrada.ReadLineAsync() is { } linha; numero++)
        {
            if (string.IsNullOrWhiteSpace(linha.Trim('\uFEFF')))
                continue;
            if (LinhaDeAnonimizacao.Ler(linha) is { } anonimizacao)
                anonimizacoes.Add(anonimizacao);
            else
                malformadas.Add(numero);
        }

        return (anonimizacoes, malformadas);
    }

    /// <summary>A Infrastructure, o núcleo da anonimização com o que ele usa e a lista de operadores: nada da API.</summary>
    private static ServiceProvider Compor(string conexao, OperadoresDaOperacao operadores)
    {
        // Recusa aqui a conexão que o Npgsql não entende, antes de qualquer escopo.
        _ = new NpgsqlConnectionStringBuilder(conexao);
        var servicos = new ServiceCollection();
        servicos.AddInfrastructure(conexao);
        servicos.AddSingleton(operadores);
        servicos.AddContasDoContato();
        servicos.AddScoped<RelogioDoTenant>();
        servicos.AddScoped<RevogacaoAcessoPortal>();
        servicos.AddScoped<NucleoDaAnonimizacao>();
        // Só aqui: no contêiner da Api, nada resolve a reposição.
        servicos.AddSingleton<RefazerAnonimizacoes>();
        return servicos.BuildServiceProvider(validateScopes: true);
    }

    private static string Texto(AnonimizacaoRefeita refeita)
    {
        var pedida = refeita.Pedida;
        var ids = $"empresa={pedida.TenantId} cliente={pedida.ClienteId} contato={pedida.ContatoId}";
        return refeita.Desfecho switch
        {
            DesfechoDaReposicao.Refeita when refeita.Numero != pedida.Numero =>
                $"refeita com outro número: {ids} numero={Numero(refeita.Numero)} (o {Numero(pedida.Numero)} já era de outro contato)",
            DesfechoDaReposicao.Refeita => $"refeita: {ids} numero={Numero(refeita.Numero)}",
            DesfechoDaReposicao.JaEstava => $"já estava: {ids}",
            DesfechoDaReposicao.EmpresaNaoExiste => $"não existe a empresa: {ids}",
            DesfechoDaReposicao.ClienteNaoExiste => $"não existe o cliente: {ids}",
            DesfechoDaReposicao.ContatoNaoExiste => $"não existe o contato: {ids}",
            _ => $"falhou: {ids} ({Tipo(refeita.Erro!)})",
        };
    }

    private static string Numero(int? numero) => numero?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>O tipo do erro e, do banco, o código e o nome da regra violada: a mensagem pode ter o valor recusado.</summary>
    private static string Tipo(Exception erro)
    {
        for (var causa = erro; causa is not null; causa = causa.InnerException)
        {
            if (causa is PostgresException banco)
                return string.Join(' ', new[] { erro.GetType().Name, banco.SqlState, banco.ConstraintName }.Where(p => !string.IsNullOrEmpty(p)));
        }

        return erro.GetType().Name;
    }
}
