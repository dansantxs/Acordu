using Acordu.Application.Common;
using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Notificacoes;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// ADR 0015 (design do F14, D2; RF-EMP-02): o contexto recusa incluir, alterar ou remover dado da empresa num tenant
/// VENCIDO ou CANCELADO, antes de qualquer SQL, e deixa passar o que é da pessoa ou rastro. A situação vale pelo tenant da
/// entidade gravada.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class GuardaSomenteLeituraTests(BancoFixture banco)
{
    /// <summary>Empresa gravada como TESTE, com um cliente, e posta na situação pedida por SQL (fora da guarda).</summary>
    private async Task<(Guid Tenant, Cliente Cliente)> EmpresaAsync(SituacaoEmpresa situacao)
    {
        var tenant = Guid.NewGuid();
        var cliente = Dados.Cliente(tenant);
        cliente.AdicionarContato("Marina Souza", $"marina-{Guid.NewGuid():N}@bomgrao.com.br", null, null);
        await using var db = banco.DaEquipe(tenant);
        db.Add(Tenant.Criar(tenant, "Estúdio Traço", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
        db.Add(cliente);
        await db.SaveChangesAsync();
        var texto = situacao.ToString().ToUpperInvariant();
        await db.Database.ExecuteSqlAsync($"UPDATE tenants SET situacao = {texto} WHERE id = {tenant}");
        return (tenant, cliente);
    }

    public static TheoryData<SituacaoEmpresa> SoLeitura => new() { SituacaoEmpresa.Vencida, SituacaoEmpresa.Cancelada };

    [Theory]
    [MemberData(nameof(SoLeitura))]
    public async Task SaveChanges_IncluirNaEmpresaSoLeitura_RecusaSemGravar(SituacaoEmpresa situacao)
    {
        var (tenant, _) = await EmpresaAsync(situacao);
        var novo = Dados.Cliente(tenant, "Mercado Central");

        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(novo);
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Clientes.AnyAsync(c => c.Id == novo.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task SaveChanges_AlterarNaEmpresaSoLeitura_RecusaSemGravar()
    {
        var (tenant, cliente) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using (var db = banco.DaEquipe(tenant))
        {
            var carregado = await db.Clientes.SingleAsync(c => c.Id == cliente.Id);
            carregado.Editar("Outro nome", null, null);
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Clientes.SingleAsync(c => c.Id == cliente.Id)).Nome.Should().Be(cliente.Nome);
    }

    [Fact]
    public async Task SaveChanges_RemoverNaEmpresaSoLeitura_Recusa()
    {
        var (tenant, cliente) = await EmpresaAsync(SituacaoEmpresa.Cancelada);

        await using var db = banco.DaEquipe(tenant);
        db.Remove(await db.Clientes.SingleAsync(c => c.Id == cliente.Id));

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
    }

    [Fact]
    public async Task SaveChanges_FilhaDaRaizNaEmpresaSoLeitura_Recusa()
    {
        var (tenant, cliente) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using var db = banco.DaEquipe(tenant);
        var carregado = await db.Clientes.SingleAsync(c => c.Id == cliente.Id);
        // Só a filha (contato, owned) muda; a raiz fica intacta no change tracker.
        carregado.AdicionarContato("Carlos Prado", $"carlos-{Guid.NewGuid():N}@bomgrao.com.br", null, null);

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
    }

    [Fact]
    public async Task SaveChanges_PropriaEmpresaSoLeitura_Recusa()
    {
        var (tenant, _) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using var db = banco.DaEquipe(tenant);
        (await db.Tenants.SingleAsync()).Renomear("Outro nome");

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
    }

    [Fact]
    public async Task SaveChangesSincrono_EmpresaSoLeitura_Recusa()
    {
        var (tenant, _) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using var db = banco.DaEquipe(tenant);
        db.Add(Dados.Cliente(tenant, "Mercado Central"));

        ((Action)(() => db.SaveChanges())).Should().Throw<EmpresaSomenteLeituraException>();
    }

    [Theory]
    [MemberData(nameof(SoLeitura))]
    public async Task SaveChanges_DaPessoaOuRastroNaEmpresaSoLeitura_Grava(SituacaoEmpresa situacao)
    {
        var (tenant, _) = await EmpresaAsync(situacao);
        var usuario = Guid.NewGuid();
        var agora = Dados.Agora.ToUniversalTime();

        await using var db = banco.DaEquipe(tenant);
        var preferencia = new PreferenciaNotificacao(tenant, usuario);
        db.Add(preferencia);
        db.Add(RegistroAuditoria.Criar(tenant, usuario, "auth.login.sucesso", null, null, null, null, agora));
        // A sessão da conta (F20a) é global, sem tenant: passa pela guarda como a conta.
        var sessao = SessaoConta.Abrir(usuario, tenant, (NavegadorDaSessao.Desconhecido, string.Empty), agora, agora.AddDays(30));
        db.Add(sessao);
        db.Add(new RefreshToken(usuario, tenant, $"hash-{Guid.NewGuid():N}", agora, agora.AddDays(30), sessao.Id));

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(SituacaoEmpresa.Teste)]
    [InlineData(SituacaoEmpresa.Ativa)]
    public async Task SaveChanges_EmpresaGravavel_Grava(SituacaoEmpresa situacao)
    {
        var (tenant, _) = await EmpresaAsync(situacao);

        await using var db = banco.DaEquipe(tenant);
        db.Add(Dados.Cliente(tenant, "Mercado Central"));

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().NotThrowAsync();
    }

    [Fact]
    public async Task SaveChanges_OutraEmpresaSoLeitura_NaoAfetaEsta()
    {
        await EmpresaAsync(SituacaoEmpresa.Vencida);
        var (gravavel, _) = await EmpresaAsync(SituacaoEmpresa.Teste);

        await using var db = banco.DaEquipe(gravavel);
        db.Add(Dados.Cliente(gravavel, "Mercado Central"));

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().NotThrowAsync();
    }

    [Fact]
    public async Task SaveChanges_PessoaJuntoComDaEmpresaNaSoLeitura_RecusaTudo()
    {
        var (tenant, _) = await EmpresaAsync(SituacaoEmpresa.Vencida);
        var usuario = Guid.NewGuid();
        var novo = Dados.Cliente(tenant, "Mercado Central");

        await using (var db = banco.DaEquipe(tenant))
        {
            db.Add(new PreferenciaNotificacao(tenant, usuario));
            db.Add(novo);
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Clientes.AnyAsync(c => c.Id == novo.Id)).Should().BeFalse();
        (await leitura.Set<PreferenciaNotificacao>().AnyAsync(p => p.UsuarioId == usuario)).Should().BeFalse("a gravação é uma só");
    }

    [Fact]
    public async Task SaveChanges_EmpresaQueAindaNaoExiste_Grava()
    {
        // Registro: a empresa e o resto entram na mesma gravação.
        var tenant = Guid.NewGuid();

        await using var db = banco.DaEquipe(tenant);
        db.Add(Tenant.Criar(tenant, "Estúdio Novo", Dados.Agora, Guid.NewGuid(), TimeSpan.FromDays(30)));
        db.Add(CalendarioUtil.Padrao(tenant));

        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().NotThrowAsync();
    }

    // ---------- Mudança de situação num escopo marcado (ADR 0015, item 2; F14l) ----------

    [Theory] // F14-65, F14-68
    [MemberData(nameof(SoLeitura))]
    public async Task SaveChanges_MudancaDeSituacaoNoEscopoMarcado_GravaNaEmpresaSoLeitura(SituacaoEmpresa situacao)
    {
        var (tenant, _) = await EmpresaAsync(situacao);
        var agora = Dados.Agora.AddDays(40);

        await using (var db = banco.DaEquipe(tenant))
        {
            db.PermitirMudancaDeSituacao();
            var empresa = await db.Tenants.SingleAsync();
            if (situacao == SituacaoEmpresa.Cancelada)
                empresa.Reativar(agora);
            else
                empresa.Ativar(agora);
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().NotThrowAsync();
        }

        await using var leitura = banco.DaEquipe(tenant);
        var gravada = await leitura.Tenants.AsNoTracking().SingleAsync();
        gravada.Situacao.Should().Be(SituacaoEmpresa.Ativa);
        gravada.GravavelDesde.Should().Be(agora.ToUniversalTime());
    }

    [Fact]
    public async Task SaveChanges_MudancaDeSituacaoSemOEscopoMarcado_Recusa()
    {
        var (tenant, _) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using (var db = banco.DaEquipe(tenant))
        {
            (await db.Tenants.SingleAsync()).Ativar(Dados.Agora.AddDays(40));
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Tenants.AsNoTracking().SingleAsync()).Situacao.Should().Be(SituacaoEmpresa.Vencida);
    }

    [Fact]
    public async Task SaveChanges_EscopoMarcadoComOutroCampoDoTenant_Recusa()
    {
        var (tenant, _) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using (var db = banco.DaEquipe(tenant))
        {
            db.PermitirMudancaDeSituacao();
            var empresa = await db.Tenants.SingleAsync();
            empresa.Ativar(Dados.Agora.AddDays(40));
            empresa.Renomear("Outro nome");
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        var gravada = await leitura.Tenants.AsNoTracking().SingleAsync();
        gravada.Situacao.Should().Be(SituacaoEmpresa.Vencida);
        gravada.Nome.Should().Be("Estúdio Traço");
    }

    [Fact]
    public async Task SaveChanges_EscopoMarcadoComDadoDaEmpresa_RecusaTudo()
    {
        var (tenant, _) = await EmpresaAsync(SituacaoEmpresa.Cancelada);
        var novo = Dados.Cliente(tenant, "Mercado Central");

        await using (var db = banco.DaEquipe(tenant))
        {
            db.PermitirMudancaDeSituacao();
            (await db.Tenants.SingleAsync()).Reativar(Dados.Agora.AddDays(40));
            db.Add(novo);
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Clientes.AnyAsync(c => c.Id == novo.Id)).Should().BeFalse();
        (await leitura.Tenants.AsNoTracking().SingleAsync()).Situacao.Should().Be(SituacaoEmpresa.Cancelada);
    }

    // ---------- Reposição de anonimizações num escopo marcado (ADR 0015, item 2, emenda do F22) ----------

    [Theory] // F22-73
    [MemberData(nameof(SoLeitura))]
    public async Task SaveChanges_ContatoAnonimizadoNoEscopoDaReposicao_GravaNaEmpresaSoLeitura(SituacaoEmpresa situacao)
    {
        var (tenant, cliente) = await EmpresaAsync(situacao);
        var contato = cliente.Contatos.Single().Id;

        await using (var db = banco.DaEquipe(tenant))
        {
            db.PermitirReposicaoDeAnonimizacoes();
            (await db.Clientes.SingleAsync()).AnonimizarContato(contato, Dados.Agora.ToUniversalTime(), 1);
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().NotThrowAsync();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Clientes.AsNoTracking().SingleAsync()).Contatos.Single().AnonimizadoEm.Should().NotBeNull();
        (await leitura.Tenants.AsNoTracking().SingleAsync()).Situacao.Should().Be(situacao);
    }

    [Theory] // F22-43, F22-73: a marca não abre mais nada
    [InlineData("incluir cliente")]
    [InlineData("incluir contato")]
    [InlineData("a própria empresa")]
    [InlineData("outra coisa junto")]
    [InlineData("sem a marca")]
    public async Task SaveChanges_ForaDaReposicaoDeAnonimizacoes_RecusaTudo(string caso)
    {
        var (tenant, cliente) = await EmpresaAsync(SituacaoEmpresa.Vencida);

        await using (var db = banco.DaEquipe(tenant))
        {
            if (caso != "sem a marca")
                db.PermitirReposicaoDeAnonimizacoes();
            var gravado = await db.Clientes.SingleAsync();
            gravado.AnonimizarContato(gravado.Contatos.Single().Id, Dados.Agora.ToUniversalTime(), 1);
            if (caso == "incluir cliente")
                db.Add(Dados.Cliente(tenant, "Mercado Central"));
            else if (caso == "incluir contato")
                gravado.AdicionarContato("Carlos Prado", $"carlos-{Guid.NewGuid():N}@bomgrao.com.br", null, null);
            else if (caso == "a própria empresa")
                (await db.Tenants.SingleAsync()).Ativar(Dados.Agora.AddDays(40));
            else if (caso == "outra coisa junto")
                db.Add(Categoria.Criar(Guid.NewGuid(), tenant, "Manutenção"));
            await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<EmpresaSomenteLeituraException>();
        }

        await using var leitura = banco.DaEquipe(tenant);
        (await leitura.Clientes.AsNoTracking().SingleAsync()).Contatos.Single().Nome.Should().Be(cliente.Contatos.Single().Nome);
    }
}
