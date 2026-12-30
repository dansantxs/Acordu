using System.Globalization;
using Acordu.Application.Abstractions;
using Acordu.Application.Abstractions.Eventos;
using Acordu.Domain.Acesso;
using Acordu.Domain.Entities;
using Acordu.Domain.Events;

namespace Acordu.Application.Notificacoes;

/// <summary>
/// Aviso da primeira leitura de uma entrega formal (RF-POR-10, RF-NOT-03/04; F17, design D7; F17-34 a F17-39, F17-53),
/// depois do commit, na categoria <see cref="CategoriaAviso.Entregas"/> (e-mail ligado por padrão): quem marcou a entrega e
/// o responsável <b>de agora</b> da solicitação, uma vez só se forem a mesma pessoa, cada um só se ainda é da equipe e tem
/// <c>solicitacao.ver</c> (F17-37). O contato nunca recebe. Chave do sino <c>entrega-lida:{entregaId}</c>: a reentrega da
/// outbox não duplica. Empresa só leitura: a outbox descarta a mensagem, então nada sai (F17-53); demonstração e empresa
/// não liberada: o sino sim, o e-mail pelo <c>PodeAvisarAsync</c> do <see cref="AvisoInterno"/> (F17-38). Os textos não
/// escrevem o nome do fornecedor (F17-39, ADR 0017).
/// </summary>
public sealed class AvisosDeEntrega : IManipuladorPosCommit<EntregaLida>
{
    private readonly IRepositorio<EntregaFormal> _entregas;
    private readonly IRepositorio<Solicitacao> _solicitacoes;
    private readonly IRepositorio<Interacao> _interacoes;
    private readonly IRepositorio<Cliente> _clientes;
    private readonly IPessoasDaEquipe _pessoas;
    private readonly ICalendarios _calendarios;
    private readonly AvisoInterno _aviso;
    private readonly EnderecosPublicos _enderecos;

    public AvisosDeEntrega(
        IRepositorio<EntregaFormal> entregas,
        IRepositorio<Solicitacao> solicitacoes,
        IRepositorio<Interacao> interacoes,
        IRepositorio<Cliente> clientes,
        IPessoasDaEquipe pessoas,
        ICalendarios calendarios,
        AvisoInterno aviso,
        EnderecosPublicos enderecos)
    {
        ArgumentNullException.ThrowIfNull(entregas);
        ArgumentNullException.ThrowIfNull(solicitacoes);
        ArgumentNullException.ThrowIfNull(interacoes);
        ArgumentNullException.ThrowIfNull(clientes);
        ArgumentNullException.ThrowIfNull(pessoas);
        ArgumentNullException.ThrowIfNull(calendarios);
        ArgumentNullException.ThrowIfNull(aviso);
        ArgumentNullException.ThrowIfNull(enderecos);
        _entregas = entregas;
        _solicitacoes = solicitacoes;
        _interacoes = interacoes;
        _clientes = clientes;
        _pessoas = pessoas;
        _calendarios = calendarios;
        _aviso = aviso;
        _enderecos = enderecos;
    }

    /// <summary>Começo da chave do sino; o resto é o Id da entrega.</summary>
    public const string PrefixoDaChave = "entrega-lida:";

    public const string ArquivoSemNome = "arquivo";
    public const string ContatoSemNome = "um contato do cliente";

    /// <summary>O que o sino mostra quando a entrega do aviso não existe mais (F22; design do F22, D6).</summary>
    public const string TituloSemEntrega = "Entrega lida";

    /// <summary>
    /// O título como a pessoa o vê: no sino, montado na leitura com o nome atual do contato (F22; design do F22, D6), e no
    /// assunto do e-mail (design do F17, D7).
    /// </summary>
    public static string Titulo(int numero, string arquivo, string contato) => $"{TituloGravado(numero, arquivo)}, por {contato}";

    /// <summary>O título que fica na tabela: sem o nome do contato, que mudaria com a anonimização (F22-17).</summary>
    public static string TituloGravado(int numero, string arquivo) => $"Entrega lida em #{numero}: {arquivo}";

    public async Task TratarAsync(EntregaLida evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evento);
        // Entrega lida não se desmarca (F17-04); sumida, só pelo expurgo da empresa: nada a avisar.
        if (await _entregas.ObterPorIdAsync(evento.EntregaId, cancellationToken) is not { } entrega
            || await _solicitacoes.ObterPorIdAsync(evento.SolicitacaoId, cancellationToken) is not { } solicitacao)
            return;

        var podemVer = (await _pessoas.ComPermissaoAsync(Permissoes.SolicitacaoVer, cancellationToken)).ToDictionary(p => p.UsuarioId);
        var destinatarios = new[] { entrega.MarcadaPorId, solicitacao.ResponsavelId }
            .OfType<Guid>()
            .Distinct()
            .Select(id => podemVer.GetValueOrDefault(id))
            .OfType<PessoaDaEquipe>()
            .ToList();
        if (destinatarios.Count == 0)
            return;

        var interacao = await _interacoes.ObterPorIdAsync(entrega.InteracaoId, cancellationToken);
        var arquivo = interacao?.Anexos.FirstOrDefault(a => a.Id == entrega.AnexoId)?.NomeArquivo ?? ArquivoSemNome;
        var cliente = await _clientes.ObterPorIdAsync(entrega.ClienteId, cancellationToken);
        var contato = cliente?.Contatos.FirstOrDefault(c => c.Id == evento.ContatoId)?.Nome ?? ContatoSemNome;
        var calendario = await _calendarios.DoTenantAsync(cancellationToken);
        var quando = TimeZoneInfo.ConvertTime(evento.Em, calendario.Fuso).ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
        var titulo = Titulo(solicitacao.Numero, arquivo, contato);
        var link = _enderecos.SolicitacaoInterna(solicitacao.Id);
        foreach (var pessoa in destinatarios)
        {
            await _aviso.AvisarAsync(
                pessoa,
                CategoriaAviso.Entregas,
                PrefixoDaChave + entrega.Id,
                TituloGravado(solicitacao.Numero, arquivo),
                link,
                new MensagemEmail(
                    pessoa.Email,
                    titulo,
                    $"""
                    Olá, {pessoa.Nome}!

                    {contato} abriu a entrega {arquivo} da solicitação #{solicitacao.Numero} — {solicitacao.Titulo}, em {quando}.

                    {link}
                    """,
                    "aviso-entrega-lida"),
                cancellationToken);
        }
    }
}
