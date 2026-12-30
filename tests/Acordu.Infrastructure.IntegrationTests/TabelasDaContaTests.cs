using Acordu.Domain.Entities;
using Acordu.Infrastructure.Persistence;
using Acordu.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace Acordu.Infrastructure.IntegrationTests;

/// <summary>
/// Design do F22, D4 (convenções §1, "Trava da conta"): toda coluna do modelo que pode apontar para uma conta tem destino
/// conhecido quando a conta é apagada. Coluna nova sem classificação faz este teste falhar antes de deixar dado órfão ou de a
/// anonimização apagar uma conta em uso.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class TabelasDaContaTests(BancoFixture banco)
{
    /// <summary>Saem com a conta, por <see cref="TabelasDaConta"/>.</summary>
    private static readonly string[] Apagadas =
    [
        "CodigoRecuperacao.UsuarioId", "RefreshToken.UsuarioId", "SegundoFator.UsuarioId", "SessaoConta.UsuarioId",
        "TokenConta.UsuarioId", "TrocaEmail.UsuarioId",
    ];

    /// <summary>Seguram a conta na anonimização de contato: estão na consulta do <see cref="ContasDoContato"/>.</summary>
    private static readonly string[] Seguram =
    [
        "AceiteTexto.UsuarioId", "Contato.UsuarioId", "ConviteEquipe.UsuarioId", "ConvitePortal.UsuarioId", "Tenant.CriadoPorUsuarioId",
        "Vinculo.UsuarioId",
    ];

    /// <summary>
    /// Só a equipe preenche: quem foi da equipe tem o convite aceito ou o vínculo, que seguram a conta. No
    /// <see cref="ApagadorDeEmpresa"/>, saem com os dados da empresa.
    /// </summary>
    private static readonly string[] SoDaEquipe =
    [
        "AjusteSaldo.AutorId", "Apontamento.UsuarioId", "AssinaturaAgendaRegistro.UsuarioId", "Atividade.ResponsavelId",
        "Cliente.ResponsavelId", "ComentarioTarefa.AutorId", "ConviteEquipe.ConvidadoPor", "Cronometro.UsuarioId",
        "EntregaFormal.MarcadaPorId", "Notificacao.UsuarioId", "PreferenciaNotificacao.UsuarioId", "Seguidor.UsuarioId",
        "Solicitacao.ResponsavelId", "Sugestao.PessoaId", "Tarefa.ResponsavelId",
    ];

    /// <summary>
    /// O Id fica no histórico do trabalho e se lê sem a conta: quem agiu sai com o rótulo do contato, pelos convites aceitos
    /// (<c>Nomes</c>, F22a).
    /// </summary>
    private static readonly string[] Historico =
        ["Atividade.AutorId", "Interacao.AutorId", "MensagemOutbox.AutorId", "RegistroAuditoria.AlvoId", "RegistroAuditoria.UsuarioId"];

    /// <summary>Identificador de outra coisa.</summary>
    private static readonly string[] NaoEConta =
    [
        "AcessoPortal.ContatoId", "AcessoPortal.SolicitacaoId", "AjusteSaldo.ContratoId", "Apontamento.ContratoId", "Apontamento.TarefaId",
        "Atividade.AlvoId", "Atividade.Chave", "ComentarioTarefa.TarefaId", "ConversaPorEmail.SolicitacaoId", "ConviteEquipe.PapelId", "ConvitePortal.ContatoId",
        "Cronometro.TarefaId", "EmailRecebido.ItemTriagemId", "EmailRecebido.SolicitacaoId", "EntregaFormal.AnexoId",
        "EntregaFormal.InteracaoId", "EntregaFormal.SolicitacaoId", "Interacao.SolicitacaoId", "ItemTriagemEmail.SolicitacaoRespondidaId",
        "LeituraEntrega.ContatoId", "LeituraEntrega.EntregaId", "LeituraEntrega.SolicitacaoId", "MarcadorAviso.Referencia", "Projeto.ContratoId",
        "RecorrenciaTarefa.ContratoId", "Seguidor.AlvoId", "SessaoConta.TenantAtualId", "Solicitacao.CategoriaId", "Solicitacao.ContatoId",
        "Solicitacao.ContratoId", "Sugestao.EmpresaId", "Tarefa.ProjetoId", "Tarefa.RecorrenciaId", "Tarefa.SolicitacaoId",
        "Usuario.UltimoTenantId", "Vinculo.PapelId",
    ];

    [Fact] // F22-23, F22-26
    public async Task ColunasDeIdentificador_TodasClassificadas_NumaListaSo()
    {
        await using var db = banco.Contexto(Quem.Sistema());
        var doModelo = (
            from tipo in db.Model.GetEntityTypes()
            from coluna in tipo.GetProperties()
            where (Nullable.GetUnderlyingType(coluna.ClrType) ?? coluna.ClrType) == typeof(Guid)
            where coluna.Name is not ("Id" or "TenantId" or "ClienteId")
            // Com chave estrangeira o banco cuida: a de outra tabela não é conta, e a da conta é conferida abaixo.
            where !coluna.IsForeignKey()
            select $"{tipo.ClrType.Name}.{coluna.Name}").Distinct().ToList();

        string[] classificadas = [.. Apagadas, .. Seguram, .. SoDaEquipe, .. Historico, .. NaoEConta];
        classificadas.Should().OnlyHaveUniqueItems();
        doModelo.Except(classificadas).Should().BeEmpty("diga o que acontece com a coluna quando a conta é apagada");
        classificadas.Except(doModelo).Should().OnlyContain(c => c == "AceiteTexto.UsuarioId", "a lista não tem coluna fora do modelo");
    }

    [Fact] // F22-23: a lista única é a das colunas que saem, mais a própria conta
    public void TabelasDaConta_SaoAsDasColunasQueSaemEAPropriaConta() =>
        TabelasDaConta.Tipos.Select(t => t.Name).Should().BeEquivalentTo([.. Apagadas.Select(c => c.Split('.')[0]), nameof(Usuario)]);

    [Fact] // F22-23
    public async Task ChavesEstrangeirasParaAConta_TodasEmCascata()
    {
        await using var db = banco.Contexto(Quem.Sistema());

        var chaves = db.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys())
            .Where(f => f.PrincipalEntityType.ClrType == typeof(Usuario)).ToList();

        chaves.Should().NotBeEmpty().And.OnlyContain(f => f.DeleteBehavior == DeleteBehavior.Cascade);
    }
}
