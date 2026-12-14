using Acordu.Domain.Entities;
using Acordu.Domain.Enums;
using Acordu.Domain.Events;
using Acordu.Domain.Exceptions;
using Acordu.Domain.ValueObjects;

namespace Acordu.Domain.UnitTests.Entities;

public sealed class RecorrenciaTarefaTests
{
    private static DateOnly D(int ano, int mes, int dia) => new(ano, mes, dia);

    private static ModeloTarefa Modelo() =>
        new("Fechamento mensal", "Rotina do mês", null, ["Conciliar extratos", "Emitir guias"], Duracao.FromHoras(4), true);

    /// <summary>Mensal, dia 31, 3 dias de antecedência, a partir de 01/10/2026 (exemplo do contrato da API).</summary>
    private static RecorrenciaTarefa Criar(DateOnly? fim = null, int antecedencia = 3) =>
        RecorrenciaTarefa.Criar(
            Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, contratoId: null, Modelo(),
            new RegraRecorrencia(Periodicidade.Mensal, 31, antecedencia, D(2026, 10, 1), fim), D(2026, 10, 1));

    /// <summary>Por etiqueta "condomínio", com tipo MENSAL_FIXO e a mesma regra de <see cref="Criar"/>.</summary>
    private static RecorrenciaTarefa CriarPorEtiqueta(DateOnly? fim = null, int antecedencia = 3) =>
        RecorrenciaTarefa.CriarPorEtiqueta(
            Guid.NewGuid(), Calendarios.Tenant, "condomínio", TipoContrato.MensalFixo, Modelo(),
            new RegraRecorrencia(Periodicidade.Mensal, 31, antecedencia, D(2026, 10, 1), fim), D(2026, 10, 1));

    public sealed class CriarRecorrencia
    {
        [Fact]
        public void NasceAtivaComAPrimeiraOcorrencia()
        {
            var recorrencia = Criar();

            recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
            recorrencia.ProximaData.Should().Be(D(2026, 10, 31));
            recorrencia.ClienteId.Should().Be(Contratos.Cliente);
        }

        [Fact]
        public void InicioNoPassado_SoAncoraOCiclo()
        {
            var recorrencia = RecorrenciaTarefa.Criar(
                Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, null, Modelo(),
                new RegraRecorrencia(Periodicidade.Trimestral, 10, 0, D(2026, 1, 1)), D(2026, 10, 13));

            recorrencia.ProximaData.Should().Be(D(2027, 1, 10));
            recorrencia.GerarDevidas(D(2026, 10, 13)).Should().BeEmpty();
        }

        [Fact]
        public void ContratoVazio_LancaExcecao()
        {
            var acao = () => RecorrenciaTarefa.Criar(
                Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, Guid.Empty, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            acao.Should().Throw<ArgumentException>().WithParameterName("contratoId");
        }
    }

    public sealed class CriarPorEtiquetaRecorrencia
    {
        [Fact] // F18 (D1): alvo etiqueta, sem cliente nem contrato pelo id
        public void CriarPorEtiqueta_EtiquetaETipo_NasceAtivaSemClienteComAPrimeiraOcorrencia()
        {
            var recorrencia = CriarPorEtiqueta();

            recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
            recorrencia.ProximaData.Should().Be(D(2026, 10, 31));
            recorrencia.ClienteId.Should().BeNull();
            recorrencia.ContratoId.Should().BeNull();
            recorrencia.Etiqueta.Should().Be("condomínio");
            recorrencia.TipoContrato.Should().Be(TipoContrato.MensalFixo);
            recorrencia.PorEtiqueta.Should().BeTrue();
        }

        [Fact]
        public void CriarPorEtiqueta_SemTipo_FicaSemContrato()
        {
            var recorrencia = RecorrenciaTarefa.CriarPorEtiqueta(
                Guid.NewGuid(), Calendarios.Tenant, "condomínio", null, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            recorrencia.TipoContrato.Should().BeNull();
        }

        [Fact]
        public void CriarPorEtiqueta_EspacosNasPontasERepetidos_GravaNormalizada()
        {
            var recorrencia = RecorrenciaTarefa.CriarPorEtiqueta(
                Guid.NewGuid(), Calendarios.Tenant, "  Condomínio   residencial ", null, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            recorrencia.Etiqueta.Should().Be("Condomínio residencial");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void CriarPorEtiqueta_EtiquetaVazia_LancaNoCampo(string? etiqueta)
        {
            var acao = () => RecorrenciaTarefa.CriarPorEtiqueta(
                Guid.NewGuid(), Calendarios.Tenant, etiqueta!, null, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            acao.Should().Throw<ArgumentException>().WithParameterName(nameof(etiqueta));
        }

        [Fact]
        public void CriarPorEtiqueta_EtiquetaAcimaDoLimite_LancaNoCampo()
        {
            var acao = () => RecorrenciaTarefa.CriarPorEtiqueta(
                Guid.NewGuid(), Calendarios.Tenant, new string('a', 31), null, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            acao.Should().Throw<ArgumentException>().WithParameterName("etiqueta");
        }

        [Fact]
        public void CriarPorEtiqueta_TipoDesconhecido_LancaNoCampo()
        {
            var acao = () => RecorrenciaTarefa.CriarPorEtiqueta(
                Guid.NewGuid(), Calendarios.Tenant, "condomínio", (TipoContrato)99, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            acao.Should().Throw<ArgumentException>().WithParameterName("tipoContrato");
        }

        [Fact]
        public void Criar_ClienteVazio_LancaExcecao()
        {
            var acao = () => RecorrenciaTarefa.Criar(
                Guid.NewGuid(), Calendarios.Tenant, Guid.Empty, null, Modelo(),
                new RegraRecorrencia(Periodicidade.Mensal, 31, 3, D(2026, 10, 1)), D(2026, 10, 1));

            acao.Should().Throw<ArgumentException>().WithParameterName("clienteId");
        }

        [Fact] // F18-17: a por cliente continua com o cliente e sem etiqueta nem tipo
        public void Criar_PorCliente_SemEtiquetaNemTipo()
        {
            var recorrencia = Criar();

            recorrencia.PorEtiqueta.Should().BeFalse();
            recorrencia.Etiqueta.Should().BeNull();
            recorrencia.TipoContrato.Should().BeNull();
        }
    }

    public sealed class AlvoFixo
    {
        [Fact]
        public void AlterarEtiqueta_PorEtiqueta_TrocaNormalizada()
        {
            var recorrencia = CriarPorEtiqueta();

            recorrencia.AlterarEtiqueta(" academia  de bairro ");

            recorrencia.Etiqueta.Should().Be("academia de bairro");
            ((Action)(() => recorrencia.AlterarEtiqueta(" "))).Should().Throw<ArgumentException>().WithParameterName("etiqueta");
        }

        [Fact]
        public void AlterarTipoContrato_PorEtiqueta_TrocaOuTira()
        {
            var recorrencia = CriarPorEtiqueta();

            recorrencia.AlterarTipoContrato(TipoContrato.BancoHoras);
            recorrencia.TipoContrato.Should().Be(TipoContrato.BancoHoras);
            recorrencia.AlterarTipoContrato(null);
            recorrencia.TipoContrato.Should().BeNull();
            ((Action)(() => recorrencia.AlterarTipoContrato((TipoContrato)99))).Should().Throw<ArgumentException>();
        }

        [Fact]
        public void AlterarEtiquetaOuTipo_PorCliente_LancaExcecao()
        {
            var recorrencia = Criar();

            ((Action)(() => recorrencia.AlterarEtiqueta("condomínio"))).Should().Throw<InvalidOperationException>();
            ((Action)(() => recorrencia.AlterarTipoContrato(TipoContrato.Avulso))).Should().Throw<InvalidOperationException>();
            recorrencia.Etiqueta.Should().BeNull();
            recorrencia.TipoContrato.Should().BeNull();
        }

        [Fact]
        public void AlterarContrato_PorEtiqueta_LancaExcecao()
        {
            var recorrencia = CriarPorEtiqueta();

            ((Action)(() => recorrencia.AlterarContrato(Guid.NewGuid()))).Should().Throw<InvalidOperationException>();
            recorrencia.ContratoId.Should().BeNull();
        }

        [Fact]
        public void AlterarEtiquetaOuTipo_Encerrada_LancaTransicaoInvalida()
        {
            var recorrencia = CriarPorEtiqueta();
            recorrencia.Encerrar();

            ((Action)(() => recorrencia.AlterarEtiqueta("academia"))).Should().Throw<TransicaoInvalidaException>();
            ((Action)(() => recorrencia.AlterarTipoContrato(null))).Should().Throw<TransicaoInvalidaException>();
            recorrencia.Etiqueta.Should().Be("condomínio");
        }

        [Fact]
        public void Transicoes_PorEtiqueta_ComoNaPorCliente()
        {
            var recorrencia = CriarPorEtiqueta();

            recorrencia.Pausar();
            recorrencia.Status.Should().Be(StatusRecorrencia.Pausada);
            recorrencia.Retomar(D(2027, 1, 10));
            recorrencia.ProximaData.Should().Be(D(2027, 1, 31));
            recorrencia.AlterarModelo(new ModeloTarefa("Outro", null, null, [], null, false));
            recorrencia.AlterarRegra(new RegraRecorrencia(Periodicidade.Semanal, 1, 0, D(2026, 10, 1)), D(2026, 10, 6));
            recorrencia.ProximaData.Should().Be(D(2026, 10, 12));
            recorrencia.Encerrar();
            recorrencia.Status.Should().Be(StatusRecorrencia.Encerrada);
        }
    }

    public sealed class ProximaDevidaEConcluir
    {
        [Fact]
        public void ProximaDevida_AntesDaAntecedencia_Nula()
        {
            var recorrencia = Criar();

            recorrencia.ProximaDevida(D(2026, 10, 27)).Should().BeNull();
        }

        [Fact]
        public void ProximaDevida_NoDiaDaAntecedencia_DevolveSemAvancar()
        {
            var recorrencia = CriarPorEtiqueta();

            recorrencia.ProximaDevida(D(2026, 10, 28)).Should().Be(D(2026, 10, 31));
            recorrencia.ProximaDevida(D(2026, 10, 28)).Should().Be(D(2026, 10, 31));
            recorrencia.ProximaData.Should().Be(D(2026, 10, 31));
        }

        [Fact]
        public void ProximaDevida_PausadaOuEncerrada_Nula()
        {
            var pausada = CriarPorEtiqueta();
            pausada.Pausar();
            var encerrada = CriarPorEtiqueta();
            encerrada.Encerrar();

            pausada.ProximaDevida(D(2026, 12, 31)).Should().BeNull();
            encerrada.ProximaDevida(D(2026, 12, 31)).Should().BeNull();
        }

        [Fact]
        public void ConcluirOcorrencia_ProximaData_AvancaParaASeguinte()
        {
            var recorrencia = CriarPorEtiqueta();

            recorrencia.ConcluirOcorrencia(D(2026, 10, 31));

            recorrencia.ProximaData.Should().Be(D(2026, 11, 30));
            recorrencia.ProximaDevida(D(2026, 11, 26)).Should().BeNull();
            recorrencia.ProximaDevida(D(2026, 11, 27)).Should().Be(D(2026, 11, 30));
        }

        [Fact]
        public void ConcluirOcorrencia_AgendadorParado_UmaDataPorVezEmOrdem()
        {
            var recorrencia = Criar();
            var datas = new List<DateOnly>();

            while (recorrencia.ProximaDevida(D(2027, 1, 5)) is { } data)
            {
                datas.Add(data);
                recorrencia.ConcluirOcorrencia(data);
            }

            datas.Should().Equal(D(2026, 10, 31), D(2026, 11, 30), D(2026, 12, 31));
            recorrencia.ProximaData.Should().Be(D(2027, 1, 31));
        }

        [Fact]
        public void ConcluirOcorrencia_UltimaDaRegra_EncerraARecorrencia()
        {
            var recorrencia = CriarPorEtiqueta(fim: D(2026, 10, 31));

            recorrencia.ConcluirOcorrencia(D(2026, 10, 31));

            recorrencia.ProximaData.Should().BeNull();
            recorrencia.Status.Should().Be(StatusRecorrencia.Encerrada);
        }

        [Fact]
        public void ConcluirOcorrencia_DataDiferenteDaProxima_LancaNoCampo()
        {
            var recorrencia = Criar();

            var acao = () => recorrencia.ConcluirOcorrencia(D(2026, 11, 30));

            acao.Should().Throw<ArgumentException>().WithParameterName("data");
            recorrencia.ProximaData.Should().Be(D(2026, 10, 31));
        }

        [Fact]
        public void ConcluirOcorrencia_Encerrada_LancaTransicaoInvalida()
        {
            var recorrencia = Criar();
            recorrencia.Encerrar();

            var acao = () => recorrencia.ConcluirOcorrencia(D(2026, 10, 31));

            acao.Should().Throw<TransicaoInvalidaException>();
        }
    }

    public sealed class GerarDevidas
    {
        [Fact]
        public void AntesDaAntecedencia_NaoGera()
        {
            var recorrencia = Criar();

            recorrencia.GerarDevidas(D(2026, 10, 27)).Should().BeEmpty();
            recorrencia.ProximaData.Should().Be(D(2026, 10, 31));
        }

        [Fact]
        public void NoDiaDaAntecedencia_GeraEAvanca()
        {
            var recorrencia = Criar();

            recorrencia.GerarDevidas(D(2026, 10, 28)).Should().Equal(D(2026, 10, 31));
            recorrencia.ProximaData.Should().Be(D(2026, 11, 30));
        }

        [Fact]
        public void ChamadaRepetidaNoMesmoDia_NaoDuplica()
        {
            var recorrencia = Criar();
            recorrencia.GerarDevidas(D(2026, 10, 28));

            recorrencia.GerarDevidas(D(2026, 10, 28)).Should().BeEmpty();
        }

        [Fact]
        public void AgendadorParado_GeraTodasAsAtrasadasEmOrdem()
        {
            var recorrencia = Criar();

            recorrencia.GerarDevidas(D(2027, 1, 5)).Should().Equal(D(2026, 10, 31), D(2026, 11, 30), D(2026, 12, 31));
            recorrencia.ProximaData.Should().Be(D(2027, 1, 31));
        }

        [Fact]
        public void SemAntecedencia_GeraNoProprioDia()
        {
            var recorrencia = Criar(antecedencia: 0);

            recorrencia.GerarDevidas(D(2026, 10, 30)).Should().BeEmpty();
            recorrencia.GerarDevidas(D(2026, 10, 31)).Should().Equal(D(2026, 10, 31));
        }

        [Fact]
        public void LimitePorChamada_ContinuaNaProxima()
        {
            var recorrencia = RecorrenciaTarefa.Criar(
                Guid.NewGuid(), Calendarios.Tenant, Contratos.Cliente, null, Modelo(),
                new RegraRecorrencia(Periodicidade.Semanal, 1, 0, D(2020, 1, 1)), D(2020, 1, 1));

            var primeira = recorrencia.GerarDevidas(D(2026, 10, 1));
            var segunda = recorrencia.GerarDevidas(D(2026, 10, 1));

            primeira.Should().HaveCount(RecorrenciaTarefa.MaximoOcorrenciasPorChamada);
            segunda[0].Should().Be(primeira[^1].AddDays(7));
        }

        [Fact]
        public void EsgotaNoFim_EncerraARecorrencia()
        {
            var recorrencia = Criar(fim: D(2026, 11, 30));

            recorrencia.GerarDevidas(D(2026, 12, 31)).Should().Equal(D(2026, 10, 31), D(2026, 11, 30));
            recorrencia.ProximaData.Should().BeNull();
            recorrencia.Status.Should().Be(StatusRecorrencia.Encerrada);
        }

        [Fact]
        public void Pausada_NaoGera()
        {
            var recorrencia = Criar();
            recorrencia.Pausar();

            recorrencia.GerarDevidas(D(2026, 12, 31)).Should().BeEmpty();
            recorrencia.ProximaData.Should().Be(D(2026, 10, 31));
        }
    }

    public sealed class Transicoes
    {
        [Fact]
        public void Retomar_NaoGeraRetroativas()
        {
            var recorrencia = Criar();
            recorrencia.Pausar();

            recorrencia.Retomar(D(2027, 1, 10));

            recorrencia.Status.Should().Be(StatusRecorrencia.Ativa);
            recorrencia.ProximaData.Should().Be(D(2027, 1, 31));
            recorrencia.GerarDevidas(D(2027, 1, 10)).Should().BeEmpty();
        }

        [Fact]
        public void Retomar_DepoisDoFim_Encerra()
        {
            var recorrencia = Criar(fim: D(2026, 11, 30));
            recorrencia.Pausar();

            recorrencia.Retomar(D(2026, 12, 15));

            recorrencia.Status.Should().Be(StatusRecorrencia.Encerrada);
        }

        [Fact]
        public void Pausar_NaoAtiva_LancaExcecao()
        {
            var recorrencia = Criar();
            recorrencia.Pausar();

            ((Action)recorrencia.Pausar).Should().Throw<TransicaoInvalidaException>();
        }

        [Fact]
        public void Retomar_Ativa_LancaExcecao()
        {
            var acao = () => Criar().Retomar(D(2026, 10, 10));

            acao.Should().Throw<TransicaoInvalidaException>();
        }

        [Fact]
        public void Encerrar_DeAtivaOuPausada()
        {
            var ativa = Criar();
            var pausada = Criar();
            pausada.Pausar();

            ativa.Encerrar();
            pausada.Encerrar();

            ativa.Status.Should().Be(StatusRecorrencia.Encerrada);
            pausada.Status.Should().Be(StatusRecorrencia.Encerrada);
        }

        [Fact]
        public void Encerrada_TudoLancaExcecao()
        {
            var recorrencia = Criar();
            recorrencia.Encerrar();

            ((Action)recorrencia.Encerrar).Should().Throw<TransicaoInvalidaException>();
            ((Action)recorrencia.Pausar).Should().Throw<TransicaoInvalidaException>();
            ((Action)(() => recorrencia.Retomar(D(2026, 10, 10)))).Should().Throw<TransicaoInvalidaException>();
            ((Action)(() => recorrencia.AlterarModelo(Modelo()))).Should().Throw<TransicaoInvalidaException>();
            ((Action)(() => recorrencia.AlterarContrato(null))).Should().Throw<TransicaoInvalidaException>();
            recorrencia.GerarDevidas(D(2027, 1, 1)).Should().BeEmpty();
        }

        [Fact]
        public void AlterarRegra_RecalculaAPartirDeHoje()
        {
            var recorrencia = Criar();

            recorrencia.AlterarRegra(new RegraRecorrencia(Periodicidade.Semanal, 1, 0, D(2026, 10, 1)), D(2026, 10, 6));

            recorrencia.ProximaData.Should().Be(D(2026, 10, 12));
        }

        [Fact]
        public void AlterarContrato_TrocaOuRemove()
        {
            var recorrencia = Criar();
            var contrato = Guid.NewGuid();

            recorrencia.AlterarContrato(contrato);
            recorrencia.ContratoId.Should().Be(contrato);
            recorrencia.AlterarContrato(null);
            recorrencia.ContratoId.Should().BeNull();
            ((Action)(() => recorrencia.AlterarContrato(Guid.Empty))).Should().Throw<ArgumentException>();
        }

        [Fact]
        public void AlterarModelo_Substitui()
        {
            var recorrencia = Criar();
            var novo = new ModeloTarefa("Fechamento trimestral", null, null, [], null, false);

            recorrencia.AlterarModelo(novo);

            recorrencia.Modelo.Should().Be(novo);
        }
    }

    public sealed class TarefaGerada
    {
        [Fact]
        public void CriarDeRecorrencia_CopiaOModeloEReferencia()
        {
            var recorrencia = Criar();

            var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, D(2026, 10, 31), Contratos.Cliente, null);

            tarefa.TenantId.Should().Be(recorrencia.TenantId);
            tarefa.ClienteId.Should().Be(Contratos.Cliente);
            tarefa.Titulo.Should().Be("Fechamento mensal");
            tarefa.Descricao.Should().Be("Rotina do mês");
            tarefa.Estimativa.Should().Be(Duracao.FromHoras(4));
            tarefa.VisivelCliente.Should().BeTrue();
            tarefa.RecorrenciaId.Should().Be(recorrencia.Id);
            tarefa.DataReferencia.Should().Be(D(2026, 10, 31));
            tarefa.Prazo.Should().Be(D(2026, 10, 31));
            tarefa.Status.Should().Be(StatusTarefa.AFazer);
            tarefa.Checklist.Select(i => i.Texto).Should().Equal("Conciliar extratos", "Emitir guias");
            tarefa.Checklist.Should().OnlyContain(i => !i.Feito);
        }

        [Fact] // F18 (D1): na por etiqueta, o cliente e o responsável vêm da Application
        public void CriarDeRecorrencia_PorEtiqueta_ClienteEResponsavelInformados()
        {
            var recorrencia = CriarPorEtiqueta();
            var cliente = Guid.NewGuid();
            var responsavel = Guid.NewGuid();

            var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, D(2026, 10, 31), cliente, responsavel);

            tarefa.ClienteId.Should().Be(cliente);
            tarefa.ResponsavelId.Should().Be(responsavel);
            tarefa.RecorrenciaId.Should().Be(recorrencia.Id);
            tarefa.DataReferencia.Should().Be(D(2026, 10, 31));
            tarefa.VisivelCliente.Should().BeTrue();
            tarefa.Eventos.OfType<TarefaCriada>().Should().ContainSingle().Which.ResponsavelId.Should().Be(responsavel);
        }

        [Fact]
        public void CriarDeRecorrencia_SemResponsavel_NasceSemResponsavel()
        {
            var tarefa = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), CriarPorEtiqueta(), D(2026, 10, 31), Guid.NewGuid(), null);

            tarefa.ResponsavelId.Should().BeNull();
        }

        [Fact] // F18-17: a tarefa da por cliente é sempre do cliente dela
        public void CriarDeRecorrencia_PorClienteComOutroCliente_LancaNoCampo()
        {
            var acao = () => Tarefa.CriarDeRecorrencia(Guid.NewGuid(), Criar(), D(2026, 10, 31), Guid.NewGuid(), null);

            acao.Should().Throw<ArgumentException>().WithParameterName("clienteId");
        }

        [Fact]
        public void CriarDeRecorrencia_ClienteVazio_LancaNoCampo()
        {
            var acao = () => Tarefa.CriarDeRecorrencia(Guid.NewGuid(), CriarPorEtiqueta(), D(2026, 10, 31), Guid.Empty, null);

            acao.Should().Throw<ArgumentException>().WithParameterName("clienteId");
        }

        [Fact]
        public void CriarDeRecorrencia_ItensComIdsProprios()
        {
            var recorrencia = Criar();

            var a = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, D(2026, 10, 31), Contratos.Cliente, null);
            var b = Tarefa.CriarDeRecorrencia(Guid.NewGuid(), recorrencia, D(2026, 11, 30), Contratos.Cliente, null);

            a.Checklist[0].Id.Should().NotBe(b.Checklist[0].Id);
        }
    }
}
