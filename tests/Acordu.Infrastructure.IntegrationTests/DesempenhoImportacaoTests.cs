using System.Diagnostics;
using System.Globalization;
using System.Text;
using Acordu.Application.Anexos;
using Acordu.Application.Clientes.Importacao;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.ValueObjects;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// F21-58 (design do F21, §1.5 R1; convenções §6): a prévia e a confirmação das duas importações com o arquivo no limite de
/// 1.000 linhas, todas novas, numa empresa com 10.000 clientes ao lado de outra igual, do arquivo recebido ao resultado, até
/// 10 s cada uma. E a fila da trava: cinco confirmações no limite ao mesmo tempo, com a última longe dos 30 s do tempo-limite
/// de comando, que vale para a espera. Mede tempo real: só roda com <c>ACORDU_DESEMPENHO=1</c>
/// (<see cref="FatoDeDesempenhoAttribute"/>): <c>ACORDU_DESEMPENHO=1 dotnet test --filter Categoria=Desempenho</c>.
/// </summary>
public sealed class DesempenhoImportacaoTests(ITestOutputHelper saida)
{
    private const int Clientes = 10_000;
    private const int Linhas = 1_000;
    private const int Medicoes = 5;
    private const int Aquecimento = 1;
    private const int NaFila = 5;
    private const string CabecalhoDeContatos = "Documento do cliente;Cliente;Nome do contato;E-mail;Telefone;Cargo\r\n";
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _usuario = Guid.NewGuid();

    /// <summary>Roda uma etapa num escopo novo, como numa requisição, e devolve quantas linhas novas ela achou.</summary>
    private delegate Task<int> Etapa(IServiceProvider servicos, byte[] arquivo);

    [FatoDeDesempenho] // F21-58
    public async Task Importar_MilLinhasNovasCom10MilClientes_CadaEtapaEmAte10s()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17").Build();
        await postgres.StartAsync();
        var conexao = postgres.GetConnectionString();
        await using (var db = Contexto(conexao, Quem.Sistema()))
            await db.Database.MigrateAsync();
        await SemearAsync(conexao, _tenant);
        await SemearAsync(conexao, Guid.NewGuid());
        await using (var db = Contexto(conexao, Quem.Sistema()))
        {
            await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE clientes");
            await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE contatos");
        }

        await using var servicos = Servicos(conexao);
        var piores = new List<(string Caso, TimeSpan Pior)>();
        foreach (var (caso, arquivo, prever, confirmar) in Casos())
        {
            var daPrevia = new List<TimeSpan>();
            var daConfirmacao = new List<TimeSpan>();
            for (var i = 0; i < Aquecimento + Medicoes; i++)
            {
                await LimparAsync(conexao);
                var previa = await MedirAsync(servicos, prever, arquivo);
                var confirmacao = await MedirAsync(servicos, confirmar, arquivo);
                if (i < Aquecimento)
                    continue;
                daPrevia.Add(previa);
                daConfirmacao.Add(confirmacao);
            }

            foreach (var (etapa, tempos) in new[] { ("prévia", daPrevia), ("confirmação", daConfirmacao) })
            {
                tempos.Sort();
                piores.Add(($"{caso}, {etapa}", tempos[^1]));
                Escrever($"{caso}, {etapa}: pior {tempos[^1].TotalMilliseconds:0} ms, mediana {tempos[tempos.Count / 2].TotalMilliseconds:0} ms");
            }
        }

        await LimparAsync(conexao);
        var relogio = Stopwatch.StartNew();
        var fila = await Task.WhenAll(Enumerable.Range(0, NaFila).Select(async n =>
        {
            await MedirAsync(servicos, ConfirmarClientesAsync, ArquivoDeClientes(1 + (n * Linhas)));
            return relogio.Elapsed;
        }));
        Escrever($"fila de {NaFila} confirmações de clientes: primeira em {fila.Min().TotalMilliseconds:0} ms, última em {fila.Max().TotalMilliseconds:0} ms");
        Escrever($"máquina: {Environment.ProcessorCount} CPUs, {Environment.OSVersion}");

        piores.Should().AllSatisfy(p => p.Pior.Should().BeLessThan(Limite, p.Caso));
        fila.Max().Should().BeLessThan(Limite, "a espera pela trava não pode chegar perto dos 30 s do comando");
    }

    private static IEnumerable<(string Caso, byte[] Arquivo, Etapa Prever, Etapa Confirmar)> Casos()
    {
        yield return ("clientes com todas as colunas", ArquivoDeClientes(1), PreverClientesAsync, ConfirmarClientesAsync);
        yield return ("contatos de 1.000 clientes", ArquivoDeContatos(i => i), PreverContatosAsync, ConfirmarContatosAsync);
        yield return ("1.000 contatos num cliente", ArquivoDeContatos(_ => 1), PreverContatosAsync, ConfirmarContatosAsync);
    }

    private static byte[] ArquivoDeClientes(int primeiro)
    {
        var texto = new StringBuilder(
            "Nome;Razão social;Documento;Inscrição estadual;E-mail;Telefone;CEP;Logradouro;Número;Complemento;Bairro;Cidade;UF;Observações;Responsável;Etiquetas\r\n");
        for (var i = primeiro; i < primeiro + Linhas; i++)
        {
            texto.Append(
                CultureInfo.InvariantCulture,
                $"Novo {i};Novo {i} Ltda;{Cnpj(50_000 + i)};ISENTO;novo{i}@x.com;(11) 9999-{i};01001-000;Rua {i};{i};sala 1;Sé;São Paulo;SP;{new string('o', 200)};pessoa {i % 20};a,b,c,d,e,f,g,h,i,j\r\n");
        }

        return Encoding.UTF8.GetBytes(texto.ToString());
    }

    /// <summary>Metade das linhas liga pelo documento e metade pelo nome.</summary>
    private static byte[] ArquivoDeContatos(Func<int, int> cliente)
    {
        var texto = new StringBuilder(CabecalhoDeContatos);
        for (var i = 1; i <= Linhas; i++)
        {
            var c = cliente(i);
            texto.Append(
                CultureInfo.InvariantCulture,
                $"{(i % 2 == 0 ? Cnpj(c) : "")};Condomínio Edifício {c};Novo {i};novo{i}@x.com;(11) 9999-{i};Síndico\r\n");
        }

        return Encoding.UTF8.GetBytes(texto.ToString());
    }

    private static async Task<int> PreverClientesAsync(IServiceProvider servicos, byte[] arquivo) =>
        (await ActivatorUtilities.CreateInstance<PreviaImportacaoClientes>(servicos).PreverAsync(Envio(arquivo))).Novas;

    private static async Task<int> ConfirmarClientesAsync(IServiceProvider servicos, byte[] arquivo) =>
        (await ActivatorUtilities.CreateInstance<ConfirmacaoImportacaoClientes>(servicos).ConfirmarAsync(Envio(arquivo))).Gravadas;

    private static async Task<int> PreverContatosAsync(IServiceProvider servicos, byte[] arquivo) =>
        (await ActivatorUtilities.CreateInstance<PreviaImportacaoContatos>(servicos).PreverAsync(Envio(arquivo))).Novas;

    private static async Task<int> ConfirmarContatosAsync(IServiceProvider servicos, byte[] arquivo) =>
        (await ActivatorUtilities.CreateInstance<ConfirmacaoImportacaoContatos>(servicos).ConfirmarAsync(Envio(arquivo))).Gravadas;

    private static IReadOnlyList<ArquivoRecebido> Envio(byte[] arquivo) =>
        [new ArquivoRecebido("carteira.csv", arquivo.Length, () => new MemoryStream(arquivo))];

    private async Task<TimeSpan> MedirAsync(ServiceProvider servicos, Etapa etapa, byte[] arquivo)
    {
        var relogio = Stopwatch.StartNew();
        await using (var escopo = servicos.CreateAsyncScope())
        {
            escopo.ServiceProvider.GetRequiredService<ContextoTenant>()
                .DefinirUsuario(_tenant, _usuario, "Dono", [Permissoes.ClienteGerenciar], null, null);
            (await etapa(escopo.ServiceProvider, arquivo)).Should().Be(Linhas);
        }

        return relogio.Elapsed;
    }

    private static ServiceProvider Servicos(string conexao)
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddInfrastructure(conexao);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Volta à massa: cada medida grava as mesmas mil linhas na empresa com os 10.000 clientes.</summary>
    private static async Task LimparAsync(string conexao)
    {
        await using var db = Contexto(conexao, Quem.Sistema());
        await db.Database.ExecuteSqlRawAsync("DELETE FROM contatos WHERE nome LIKE 'Novo %'");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM clientes WHERE nome LIKE 'Novo %'");
    }

    /// <summary>
    /// 20 pessoas na equipe e 10.000 clientes com documento, endereço, etiquetas e dois contatos, um em cada 20 inativo depois
    /// dos mil primeiros, que o arquivo de contatos cita.
    /// </summary>
    private static async Task SemearAsync(string conexao, Guid tenant)
    {
        var papel = Papel.Padroes(tenant).Single(p => p.Nome == Papel.NomeDono);
        await using (var db = Contexto(conexao, Quem.Equipe(tenant)))
        {
            db.Add(Tenant.Criar(tenant, "Administradora", DateTimeOffset.UtcNow, Guid.NewGuid(), TimeSpan.FromDays(30)));
            db.Add(papel);
            for (var i = 0; i < 20; i++)
            {
                var pessoa = new Usuario($"p{i}-{Guid.NewGuid():N}@x.com", $"Pessoa {i}");
                db.Add(pessoa);
                db.Add(Vinculo.Criar(Guid.NewGuid(), pessoa.Id, papel));
            }

            await db.SaveChangesAsync();
        }

        foreach (var lote in Enumerable.Range(1, Clientes).Chunk(250))
        {
            await using var db = Contexto(conexao, Quem.Equipe(tenant));
            foreach (var i in lote)
            {
                var cliente = Cliente.Criar(Guid.CreateVersion7(), tenant, $"Condomínio Edifício {i}", Cnpj(i), "Portaria 24 horas");
                cliente.DefinirCadastro(
                    $"Condomínio {i}", null, $"c{i}@x.com", "1", new Endereco("01001000", $"Rua {i}", "1", null, "Sé", "São Paulo", "SP"));
                cliente.DefinirEtiquetas(["condomínio", $"grupo-{i % 5}"]);
                cliente.AdicionarContato("Síndico", $"sindico{i}@x.com", "1", "Síndico");
                cliente.AdicionarContato("Zelador", $"zelador{i}@x.com", "2", null);
                if (i > Linhas && i % 20 == 0)
                    cliente.Inativar();
                db.Add(cliente);
            }

            await db.SaveChangesAsync();
        }
    }

    /// <summary>Um CNPJ válido por número.</summary>
    private static string Cnpj(int numero)
    {
        var digitos = $"{numero:00000000}0001";
        foreach (var pesos in new int[][] { [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2], [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2] })
        {
            var resto = digitos.Zip(pesos, (d, p) => (d - '0') * p).Sum() % 11;
            digitos += (resto < 2 ? 0 : 11 - resto).ToString(CultureInfo.InvariantCulture);
        }

        return digitos;
    }

    private static AcorduDbContext Contexto(string conexao, Quem quem)
    {
        var builder = new DbContextOptionsBuilder<AcorduDbContext>();
        AcorduDbContextOptions.Configurar(builder, conexao);
        return new AcorduDbContext(builder.Options, quem);
    }

    private void Escrever(FormattableString linha) => saida.WriteLine(linha.ToString(CultureInfo.InvariantCulture));
}
