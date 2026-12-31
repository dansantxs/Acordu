namespace Acordu.Application.Auditoria;

/// <summary>Nomes das ações auditadas (segurança §8), no formato <c>área.ação</c>, estáveis: a tela filtra por eles.</summary>
public static class AcoesAuditoria
{
    public const string LoginSucesso = "login.sucesso";

    /// <summary>
    /// Sem tenant (o login acontece antes de escolher um): fica só para a operação. <c>dados</c> <c>{ email, motivo }</c>,
    /// também na etapa do código (F20-70), com os motivos <c>codigo</c> e <c>desafio-vencido</c>. Nunca a senha nem o código.
    /// </summary>
    public const string LoginFalha = "login.falha";

    public const string LinkPortalTroca = "portal.link.troca";

    /// <summary>
    /// Sessão da conta encerrada pela própria pessoa em Minha conta (F20-27; design do F20, §1.2 "Trilha"): no tenant da
    /// sessão de onde ela agiu, a sessão encerrada no alvo (<c>sessao</c>), sem <c>dados</c>. Nunca o navegador nem o IP dela.
    /// </summary>
    public const string ContaSessaoEncerramento = "conta.sessao.encerramento";

    /// <summary>"Encerrar todas as outras" (F20-28): no tenant da sessão de onde a pessoa agiu, sem alvo, com <c>quantas</c>.</summary>
    public const string ContaSessaoEncerramentoOutras = "conta.sessao.encerramento-outras";

    /// <summary>
    /// Senha trocada pela própria pessoa em Minha conta (F20-01; design do F20, §1.2 "Trilha"): no tenant da sessão de onde
    /// ela agiu, a conta no alvo (<c>usuario</c>), sem <c>dados</c>. Nunca a senha, nem a antiga nem a nova.
    /// </summary>
    public const string ContaSenhaTroca = "conta.senha.troca";

    /// <summary>
    /// Troca do e-mail da conta pedida em Minha conta (F20-10; design do F20, §1.2 "Trilha"): no tenant da sessão de onde a
    /// pessoa agiu, a conta no alvo (<c>usuario</c>), sem <c>dados</c>. Nunca os endereços, nem o antigo nem o novo.
    /// </summary>
    public const string ContaEmailPedido = "conta.email.pedido";

    /// <summary>
    /// Troca do e-mail confirmada pelo link do endereço novo (F20-12, F20-72): a rota é pública, então vai ao último tenant
    /// usado pela conta (o mesmo em que o login abre; sem vínculo, sem tenant), a conta no alvo, sem <c>dados</c> nem endereços.
    /// </summary>
    public const string ContaEmailConfirmacao = "conta.email.confirmacao";

    /// <summary>
    /// Troca do e-mail cancelada (F20-14): em Minha conta, no tenant da sessão; pelo "não fui eu" do aviso ao e-mail atual,
    /// no último tenant usado, com <c>dados</c> <c>{ origem: "nao-fui-eu" }</c>. A conta no alvo; nunca os endereços.
    /// </summary>
    public const string ContaEmailCancelamento = "conta.email.cancelamento";

    /// <summary>
    /// Segundo fator ligado em Minha conta (F20-43; design do F20, §1.2 "Trilha"): no tenant da sessão de onde a pessoa agiu,
    /// a conta no alvo (<c>usuario</c>), sem <c>dados</c>. Nunca a chave do aplicativo, o código nem os códigos de recuperação.
    /// </summary>
    public const string ContaSegundoFatorAtivacao = "conta.segundo-fator.ativacao";

    /// <summary>Segundo fator desligado em Minha conta (F20-54): como a ativação.</summary>
    public const string ContaSegundoFatorDesativacao = "conta.segundo-fator.desativacao";

    /// <summary>Códigos de recuperação novos gerados em Minha conta (F20-53): como a ativação.</summary>
    public const string ContaSegundoFatorCodigos = "conta.segundo-fator.codigos";

    /// <summary>
    /// Um código de recuperação usado no lugar do código do aplicativo (F20e: nas trocas de senha e de e-mail; F20f: no
    /// login, F20-69, e no aceite de convite; F20h: na abertura da área de operação, sem tenant): a conta no alvo e
    /// <c>dados</c> <c>{ restantes }</c>, quantos ainda valem. Nunca o código.
    /// </summary>
    public const string ContaSegundoFatorRecuperacao = "conta.segundo-fator.recuperacao";

    /// <summary>
    /// Sessão de operação aberta (ADR 0014, itens 2 e 6; F14k): sem tenant, com o operador em <c>usuario</c>.
    /// Fica só para a operação, como o login com falha.
    /// </summary>
    public const string OperacaoSessao = "operacao.sessao";

    /// <summary>
    /// Sessão de operação recusada, em qualquer das duas etapas: sem tenant, com o e-mail (o digitado; na etapa do código, o da
    /// conta, vazio se o desafio não aponta nenhuma) e o motivo, que a resposta não distingue. Desde o F20h, também
    /// <c>sem-segundo-fator</c>, <c>codigo</c> e <c>desafio-vencido</c> (F20-63, F20-64). Nunca a senha nem o código.
    /// </summary>
    public const string OperacaoSessaoFalha = "operacao.sessao.falha";

    /// <summary>
    /// Segundo fator de uma conta desligado pelo fornecedor (F20-65; ADR 0021, item 8): sem tenant, o operador em
    /// <c>usuario</c>, a conta no alvo (<c>usuario</c>), sem <c>dados</c>. Nunca o e-mail da conta nem código nenhum.
    /// </summary>
    public const string OperacaoContaSegundoFatorDesligamento = "operacao.conta.segundo-fator.desligamento";

    /// <summary>
    /// Ações do fornecedor sobre a situação de uma empresa (F14l): sem tenant, o operador em <c>usuario</c>, a empresa no alvo e
    /// a situação antes e depois em <c>dados</c> (ADR 0014, item 6; design D14).
    /// </summary>
    public const string OperacaoEmpresaAtivacao = "operacao.empresa.ativacao";

    public const string OperacaoEmpresaProrrogacao = "operacao.empresa.prorrogacao";
    public const string OperacaoEmpresaCancelamento = "operacao.empresa.cancelamento";
    public const string OperacaoEmpresaReativacao = "operacao.empresa.reativacao";

    /// <summary>
    /// Liberação de um documento para novo teste (F14-71, F14-108): sem tenant, sem alvo e sem o documento (nem o HMAC);
    /// <c>dados</c> só com as datas da liberação, antes e depois.
    /// </summary>
    public const string OperacaoDocumentoLiberacao = "operacao.documento.liberacao";

    /// <summary>
    /// Convites de empresa do fornecedor (F14-72 a F14-74): sem tenant, o operador em <c>usuario</c>, o convite no alvo e, em
    /// <c>dados</c>, o e-mail convidado e a situação e a validade antes e depois (nunca o token).
    /// </summary>
    public const string OperacaoConviteEmissao = "operacao.convite.emissao";

    public const string OperacaoConviteReenvio = "operacao.convite.reenvio";
    public const string OperacaoConviteRevogacao = "operacao.convite.revogacao";

    /// <summary>
    /// Lista de espera na área de operação (F14-76, F14-77): sem tenant, o operador em <c>usuario</c>, a entrada no alvo e, em
    /// <c>dados</c>, o e-mail dela e a situação antes e depois (no convite, o convite emitido; no descarte, só o antes).
    /// </summary>
    public const string OperacaoListaConvite = "operacao.lista.convite";

    public const string OperacaoListaDescarte = "operacao.lista.descarte";

    /// <summary>
    /// Empresa de demonstração na área de operação (F14-87 a F14-90; RF-NEB-02): sem tenant, o operador em <c>usuario</c>, a
    /// demonstração no alvo (<c>empresa</c>) e o antes e o depois em <c>dados</c>; na indicação e na retirada, também o
    /// e-mail da pessoa.
    /// </summary>
    public const string OperacaoDemonstracaoCriacao = "operacao.demonstracao.criacao";

    public const string OperacaoDemonstracaoRestauracao = "operacao.demonstracao.restauracao";
    public const string OperacaoDemonstracaoIndicacao = "operacao.demonstracao.indicacao";
    public const string OperacaoDemonstracaoRetirada = "operacao.demonstracao.retirada";

    public const string EquipeConvite = "equipe.convite";
    public const string EquipeConviteRevogacao = "equipe.convite.revogacao";
    public const string EquipePapelTroca = "equipe.papel.troca";
    public const string EquipeRemocao = "equipe.remocao";
    public const string EquipeCapacidade = "equipe.capacidade";

    public const string AgendaLinkEmissao = "agenda.link.emissao";
    public const string AgendaLinkRevogacao = "agenda.link.revogacao";

    public const string PortalAcessoConcessao = "portal.acesso.concessao";
    public const string PortalAcessoEscopo = "portal.acesso.escopo";
    public const string PortalAcessoRevogacao = "portal.acesso.revogacao";
    public const string PortalLinkEmissao = "portal.link.emissao";
    public const string PortalLinkRevogacao = "portal.link.revogacao";

    /// <summary>
    /// Importação de clientes ou de contatos por CSV que gravou ao menos uma linha (F21-53; design do F21, §1.4; contrato
    /// §11a): um registro por importação, no alvo <c>importacao</c> sem id, com <c>dados</c>
    /// <c>{ tipo, gravadas, puladas, recusadas }</c>. Nunca nome, documento, e-mail nem o nome do arquivo.
    /// </summary>
    public const string ClienteImportacao = "cliente.importacao";

    /// <summary>
    /// Contato anonimizado a pedido do titular (F22-50; RF-CLI-12): o contato no alvo e <c>dados</c> <c>{ clienteId }</c>. Nunca
    /// nome, e-mail, telefone ou cargo, nem o que aconteceu com a conta dele. O acesso cortado junto não gera outro registro.
    /// </summary>
    public const string ContatoAnonimizacao = "contato.anonimizacao";

    public const string ContratoCriacao = "contrato.criacao";
    public const string ContratoEdicao = "contrato.edicao";
    public const string ContratoSuspensao = "contrato.suspensao";
    public const string ContratoReativacao = "contrato.reativacao";
    public const string ContratoEncerramento = "contrato.encerramento";
    public const string ContratoAjusteSaldo = "contrato.ajuste_saldo";
    public const string ContratoFechamentoPeriodo = "contrato.fechamento_periodo";

    public const string ApontamentoEdicao = "apontamento.edicao";
    public const string ApontamentoExclusao = "apontamento.exclusao";

    public const string SolicitacaoStatus = "solicitacao.status";
    public const string SolicitacaoResponsavel = "solicitacao.responsavel";
    public const string SolicitacaoContrato = "solicitacao.contrato";

    /// <summary>Contato trocado ou definido (RF-SOL-16): <c>de</c> e <c>para</c> só por identificador, sem o nome (RNF-PRIV-04).</summary>
    public const string SolicitacaoContato = "solicitacao.contato";

    /// <summary>
    /// Anexo marcado ou desmarcado como entrega formal (F17-13; design do F17, §1.2 "Trilha"; contrato §11a): a solicitação
    /// no alvo e, em <c>dados</c>, o <c>anexoId</c> e a <c>interacaoId</c>, sem o nome do arquivo. Só a mudança de estado vai
    /// à trilha; as leituras da entrega nunca (segurança §8).
    /// </summary>
    public const string EntregaMarcacao = "entrega.marcacao";

    public const string EntregaDesmarcacao = "entrega.desmarcacao";

    /// <summary>
    /// Dados de exemplo carregados ou apagados pelo Dono (RF-EMP-05, F14r): a empresa no alvo e, em <c>dados</c>, quantos
    /// clientes de exemplo entraram ou saíram.
    /// </summary>
    public const string ExemplosCarga = "exemplos.carga";

    public const string ExemplosRemocao = "exemplos.remocao";

    /// <summary>
    /// Recebimento por e-mail ligado ou desligado (F15-93; contrato §11a): a empresa no alvo e, em <c>dados</c>, o
    /// <c>antes</c> e o <c>depois</c> (<c>recebimentoEmail</c>). Sem o endereço de entrada.
    /// </summary>
    public const string ConfiguracaoRecebimentoEmail = "configuracao.recebimento-email";

    /// <summary>
    /// E-mail descartado da triagem (F15-76, F15-104; design do F15, D10; contrato §11a): o item no alvo
    /// (<c>triagem-email</c>) e, em <c>dados</c>, o <c>motivo</c> dele. Sem o endereço nem o texto do e-mail (ADR 0008).
    /// </summary>
    public const string TriagemDescarte = "triagem.descarte";

    /// <summary>
    /// E-mail da triagem convertido em solicitação (F15-73, F15-74, F15-104; design do F15, D10; contrato §11a): o item no
    /// alvo (<c>triagem-email</c>) e, em <c>dados</c>, o <c>motivo</c> dele e o resultado: <c>solicitacaoId</c>,
    /// <c>contatoId</c> e <c>contatoCadastrado</c> (o remetente virou contato). Sem o endereço nem o texto (ADR 0008).
    /// </summary>
    public const string TriagemConversao = "triagem.conversao";

    /// <summary>
    /// E-mail da triagem juntado a uma solicitação (F15-75, F15-104; design do F15, D10; contrato §11a): o item no alvo
    /// (<c>triagem-email</c>) e, em <c>dados</c>, o <c>motivo</c> dele e o resultado: <c>solicitacaoId</c>,
    /// <c>interacaoId</c> (a mensagem criada) e <c>contatoId</c>. Sem o endereço nem o texto (ADR 0008).
    /// </summary>
    public const string TriagemJuncao = "triagem.juncao";
}
