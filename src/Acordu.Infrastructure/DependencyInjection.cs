using Acordu.Application.Abstractions;
using Acordu.Application.Abstractions.Eventos;
using Acordu.Application.Agenda;
using Acordu.Application.Apontamentos;
using Acordu.Application.Atividades;
using Acordu.Application.Auditoria;
using Acordu.Application.Autenticacao;
using Acordu.Application.Capacidade;
using Acordu.Application.Categorias;
using Acordu.Application.Clientes;
using Acordu.Application.Contratos;
using Acordu.Application.Dashboard;
using Acordu.Application.Equipe;
using Acordu.Application.Notificacoes;
using Acordu.Application.Papeis;
using Acordu.Application.AcessosPortal;
using Acordu.Application.Portal;
using Acordu.Application.Portal.Extrato;
using Acordu.Application.Projetos;
using Acordu.Application.Recorrencias;
using Acordu.Application.Solicitacoes;
using Acordu.Application.Tarefas;
using Acordu.Infrastructure.Agendamento;
using Acordu.Infrastructure.Email;
using Acordu.Infrastructure.MultiTenancy;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Persistence.Agenda;
using Acordu.Infrastructure.Persistence.Atividades;
using Acordu.Infrastructure.Persistence.Auditoria;
using Acordu.Infrastructure.Persistence.Cadastros;
using Acordu.Infrastructure.Persistence.Colaboracao;
using Acordu.Infrastructure.Persistence.Consultas;
using Acordu.Infrastructure.Persistence.Eventos;
using Acordu.Infrastructure.Persistence.Notificacoes;
using Acordu.Infrastructure.Persistence.Outbox;
using Acordu.Infrastructure.Persistence.Protocolo;
using Acordu.Infrastructure.Persistence.Solicitacoes;
using Acordu.Infrastructure.Seguranca;
using Acordu.Infrastructure.TempoReal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Acordu.Infrastructure;

/// <summary>
/// Registro da Infrastructure no container. O <see cref="ContextoTenant"/> é por escopo e começa vazio: a Api o define a
/// partir do token; jobs o definem para o tenant que processam.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.TryAddSingleton(TimeProvider.System);
        services.AddLogging(); // idempotente; jobs e testes de integração sem host também têm ILogger<T>
        services.AddScoped<ContextoTenant>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<ContextoTenant>());
        services.AddDbContext<AcorduDbContext>(options => AcorduDbContextOptions.Configurar(options, connectionString));

        services.AddScoped<DespachanteEventos>();
        services.AddScoped<MensagensDaRequisicao>();
        services.AddSingleton<DifusorSinais>();
        services.AddScoped<OrigemDoEvento>();
        services.AddScoped<IOrigemDoEvento>(sp => sp.GetRequiredService<OrigemDoEvento>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped(typeof(IRepositorio<>), typeof(Repositorio<>));
        services.AddScoped<IGeradorProtocolo, GeradorProtocolo>();
        // Entrega formal (F17b): a mensagem do anexo e a trava da linha da entrega (design D2, ponto revisado).
        services.AddScoped<Application.Entregas.IEntregasFormais, Persistence.Entregas.EntregasFormais>();
        services.AddScoped<IControleVersao, ControleVersao>();
        services.AddScoped<ICalendarios, Calendarios>();
        services.AddScoped<IMembrosDaEquipe, MembrosDaEquipe>();
        services.AddSingleton<Application.Clientes.IContatosSimultaneos, Persistence.Clientes.ContatosSimultaneos>();
        // Anonimização de contato (F22b): a trava da conta na unidade de trabalho e o registro fora do banco.
        services.AddScoped<ITravaDaConta, Seguranca.TravaDaContaNaUnidade>();
        services.AddSingleton<Application.Clientes.IRegistroDeAnonimizacao, Persistence.Clientes.RegistroDeAnonimizacao>();
        services.AddScoped<Application.Clientes.Importacao.IImportacaoClientes, Persistence.Importacao.ImportacaoClientes>();
        services.AddScoped<ITenantAtual, TenantAtual>();
        services.AddScoped<IAcessosDoPortal, AcessosDoPortal>();
        services.AddScoped<ITravaDaSolicitacao, TravaDaSolicitacao>();
        services.AddScoped<Application.EntradaEmail.IConversasPorEmail, Persistence.EntradaEmail.ConversasPorEmail>();
        // Entrada por e-mail (F15d): destino → empresa (consulta global revisada) e o registro de entrada no tenant.
        services.AddScoped<Application.EntradaEmail.IEmpresasDeEntrada, Persistence.EntradaEmail.EmpresasDeEntrada>();
        services.AddScoped<Application.EntradaEmail.IEmailsRecebidos, Persistence.EntradaEmail.EmailsRecebidos>();
        // As contagens dos limites de entrada (F15n, design do F15 D12), sobre o mesmo registro e sob os filtros.
        services.AddScoped<Application.EntradaEmail.IContagensDeEntrada, Persistence.EntradaEmail.EmailsRecebidos>();
        // Abertura por e-mail (F15f): os contatos com o e-mail do remetente, no tenant do destino.
        services.AddScoped<Application.EntradaEmail.IContatosDeEntrada, Persistence.EntradaEmail.ContatosDeEntrada>();
        // Triagem (F15k): os itens para as ações da equipe e a leitura, sob os filtros do tenant.
        services.AddScoped<Application.EntradaEmail.Triagem.ITriagemEmail, Persistence.EntradaEmail.TriagemEmail>();
        services.AddScoped<Application.EntradaEmail.Triagem.IConsultasTriagemEmail, ConsultasTriagemEmail>();
        services.AddScoped<IVinculos, Vinculos>();
        services.AddScoped<IPessoasDaEquipe, PessoasDaEquipe>();
        services.AddScoped<IMarcadoresDeAviso, MarcadoresDeAviso>();
        services.AddScoped<IAuditoria, TrilhaDeAuditoria>();
        services.TryAddScoped<IOrigemRequisicao, SemOrigemRequisicao>();
        services.AddSingleton<ExpurgoAuditoria>();
        services.AddScoped<INotificacoes, RegistroNotificacoes>();
        services.AddScoped<IPreferenciasNotificacao, PreferenciasNotificacao>();
        services.AddScoped<IEnviosBloqueados, EnviosBloqueados>();
        services.AddScoped<IFalhasNosLinks, FalhasNosLinks>();
        services.AddScoped<ISeguidores, RegistroSeguidores>();
        services.AddScoped<IAssinaturasAgenda, AssinaturasAgenda>();
        services.AddScoped<IAtividades, RegistroAtividades>();
        services.AddSingleton<ExpurgoNotificacoes>();
        services.AddSingleton<ExpurgoSessoes>();
        services.AddSingleton<ExpurgoAtividades>();
        services.AddSingleton<ApagadorDeEmpresa>();
        services.AddSingleton<ExpurgoCadastros>();
        services.AddSingleton<Operacao.ExpurgoOcorrenciasErro>();
        // Expurgo dos convites de empresa encerrados (#213): só banco e relógio, como os outros expurgos de retenção.
        services.AddSingleton<Persistence.ConvitesEmpresa.ExpurgoConvitesEmpresa>();
        services.AddSingleton<Operacao.MarcasDeOperacao>();
        services.AddScoped<Application.Sugestoes.ISugestoes, Persistence.Sugestoes.RegistroSugestoes>();
        services.AddSingleton<Application.Abstractions.Operacao.IMarcasDeOperacao>(sp => sp.GetRequiredService<Operacao.MarcasDeOperacao>());
        services.AddScoped<IConvitesEquipe, ConvitesEquipe>();
        services.AddScoped<IConsultasEquipe, ConsultasEquipe>();
        services.AddScoped<IConsultasComentariosTarefa, ConsultasComentariosTarefa>();
        services.AddScoped<IConsultasArquivosCliente, ConsultasArquivosCliente>();
        services.AddScoped<IConsultasCapacidade, ConsultasCapacidade>();
        services.AddScoped<IConsultasPapel, ConsultasPapel>();
        services.AddScoped<IPortalAtual, PortalAtual>();
        services.AddSingleton<ProcessadorOutbox>();
        services.AddSingleton<ExecutorPorTenant>();

        services.AddScoped<ConsultaSql>();
        services.AddScoped<IConsultasCliente, ConsultasCliente>();
        // Dados de exemplo (F14r): o que é exemplo e a remoção, no tenant do contexto.
        services.AddScoped<Application.Exemplos.IDadosDeExemplo, Persistence.Exemplos.DadosDeExemplo>();
        services.AddScoped<IConsultasCategoria, ConsultasCategoria>();
        services.AddScoped<IConsultasContrato, ConsultasContrato>();
        services.AddScoped<IConsultasRecorrencia, ConsultasRecorrencia>();
        services.AddScoped<IConsultasAuditoria, ConsultasAuditoria>();
        services.AddScoped<IConsultasDashboard, ConsultasDashboard>();
        services.AddScoped<Application.Relatorios.IConsultasRelatorioHoras, ConsultasRelatorioHoras>();
        services.AddScoped<IConsultasAgenda, ConsultasAgenda>();
        services.AddScoped<IConsultasNotificacoes, ConsultasNotificacoes>();
        services.AddScoped<IConsultasProjeto, ConsultasProjeto>();
        services.AddScoped<IConsultaExtratoPortal, ConsultaExtratoPortal>();
        services.AddScoped<IConsultasPortal, ConsultasPortal>();
        services.AddScoped<IConsultasLinkPortal, ConsultasLinkPortal>();
        services.AddScoped<IConsultaSemelhantes, ConsultaSemelhantes>();
        services.AddScoped<IConsultasSolicitacao, ConsultasSolicitacao>();
        services.AddScoped<Application.Entregas.IConsultasEntrega, ConsultasEntrega>();
        services.AddScoped<IConsultasTarefa, ConsultasTarefa>();
        services.AddScoped<IConsultasApontamento, ConsultasApontamento>();
        return services;
    }

    /// <summary>
    /// A conta sem outro uso de um contato anonimizado (F22c). Separado de <see cref="AddInfrastructure"/> porque depende de
    /// <c>OperadoresDaOperacao</c>, que a Api e o comando de manutenção leem da configuração.
    /// </summary>
    public static IServiceCollection AddContasDoContato(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<IContasDoContato, ContasDoContato>();
    }

    /// <summary>
    /// Identity (sem roles: o <c>Papel</c> do domínio cumpre esse papel) e o serviço de sessões. Separado de
    /// <see cref="AddInfrastructure"/> porque só a Api autentica; jobs e testes de integração não precisam.
    /// </summary>
    public static IServiceCollection AddSeguranca(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddIdentityCore<Usuario>(OpcoesIdentidade.Configurar)
            .AddEntityFrameworkStores<AcorduDbContext>();
        services.AddScoped<Persistence.Documentos.RegistroDocumentos>();
        // A liberação da área de operação (F14l) lê o mesmo registro, pelo HMAC.
        services.AddScoped<Application.AreaOperacao.IDocumentosTeste>(sp => sp.GetRequiredService<Persistence.Documentos.RegistroDocumentos>());
        services.AddScoped<Persistence.Aceites.RegistroAceites>();
        // Convites de empresa (F14n, design D12): o cadastro usa o registro; as ações da área, a porta.
        services.AddScoped<Persistence.ConvitesEmpresa.RegistroConvitesEmpresa>();
        services.AddScoped<Application.AreaOperacao.IConvitesEmpresa>(sp => sp.GetRequiredService<Persistence.ConvitesEmpresa.RegistroConvitesEmpresa>());
        // Lista de espera (F14o, design D12): a página pública grava pela inscrição; as ações da área, pela porta.
        services.AddScoped<Persistence.ListaEspera.RegistroListaEspera>();
        services.AddScoped<Application.ListaEspera.IInscricoesListaEspera>(sp => sp.GetRequiredService<Persistence.ListaEspera.RegistroListaEspera>());
        services.AddScoped<Application.AreaOperacao.IListaEspera>(sp => sp.GetRequiredService<Persistence.ListaEspera.RegistroListaEspera>());
        // E-mail descartável (F14p, design D9): o cadastro e a lista de espera recusam; o arquivo versionado é lido uma vez.
        services.AddSingleton<Application.Cadastro.IDominiosDescartaveis>(_ => DominiosDescartaveis.DaListaVersionada());
        services.AddScoped<IServicoAutenticacao, ServicoAutenticacao>();
        services.AddScoped<ISessoesDaConta, ServicoSessoesConta>();
        services.AddScoped<IContaDoUsuario, ServicoConta>();
        // Segundo fator (F20e, ADR 0021): depende da CifraSegundoFator, que a Api lê da configuração (Conta__ChaveSegundoFator).
        services.AddScoped<ISegundoFatorDaConta, ServicoSegundoFator>();
        // Sessão de operação (ADR 0014): depende de OperadoresDaOperacao, que a Api lê da configuração.
        services.AddScoped<Application.AreaOperacao.IServicoOperacao, ServicoOperacao>();
        services.AddScoped<Application.AreaOperacao.ISegundoFatorDasContas, SegundoFatorDasContas>();
        services.AddContasDoContato();
        return services;
    }
}
