# F22 — notas do arquiteto (etapa 3, 29/12/2026)

O que é decisão está no `design.md`; aqui, o que foi conferido e as premissas.

## Conferido no código

- **Autor gravado:** `UsuarioId ?? ContatoId` em `ComandosPortal`, `ComandosEntradaEmail`, `ConversaoTriagemEmail` e `JuncaoTriagemEmail`. `RegistroDeAtividades` grava a mudança de status feita pelo contato com `autorEhCliente = false`.
- **Leituras que mostram nome de quem fala como cliente:** `ConsultasSolicitacao.InteracoesAsync`, `ConsultasPortal.InteracoesAsync`, `ConsultasArquivosCliente`, `RegistroAtividades.ListarAsync`, `ConsultasAuditoria.ListarAsync` e o CSV dela. `ConsultasEntrega` e `ConsultasLinkPortal` partem do contato. As que usam `DeUsuariosAsync` são só de equipe.
- **Um papel por vez:** `vinculos` é único por empresa e conta, então "o último convite aceito até t" é inequívoco. Vínculo nasce em: cadastro da empresa, aceite do portal, aceite da equipe, semeadura e indicação da demonstração.
- `convites_portal` e `convites_equipe` não têm expurgo, e a revogação só mexe nos pendentes.
- `RevogacaoAcessoPortal.RevogarAsync` usa entidades rastreadas e não salva. Portal, links e aceite de convite conferem contato e cliente ativos.
- `UsarContaNoConviteAsync` trava e relê a conta; conta sumida dá `400`.
- `AvisosAoContato` e `EnvioConvitePortal` leem o contato na hora do envio e param se inativo (F22-31, F22-32).
- `ContatosDeEntrada.PorEmailAsync` não casa e-mail vazio. `ItemTriagemEmail` normaliza o remetente como o contato, então a contagem da prévia é por igualdade.
- `aceites_textos` tem FK com cascata para `usuarios`; contato do portal nunca tem linha ali.
- **Quem altera um contato existente:** `AtualizarContato`, `InativarContato`, `ReativarContato`, `VincularUsuarioAoContato` (aceite e semeadura) e `DesvincularUsuarioDoContato` (revogação). Importação e triagem só chamam `AdicionarContato` ou leem o contato.
- `DbUpdateConcurrencyException` já vira `409 conflito-versao` no `ManipuladorExcecoes`. `JanelaContato`, `Confirmacao` e `AceiteConvitePortal` mostram a mensagem dele; só o link recusado troca o formulário de aceite pelo "não vale mais".
- O deploy é só manual (`workflow_dispatch`).
- `transicao-invalida` é `422`; o log da API está em `Information`.

- **Quem altera contato, também:** `ComandosCliente.InativarAsync`, por `RevogarTodosAsync`; só muda contato com conta ligada (devolução 2).
- **Trilha com alvo `usuario`:** as ações `conta.*` e as de equipe e agenda. As de contato são só `conta.*`; `login.sucesso` não tem alvo, e o encerramento de sessão aponta a sessão. `ConsultasAuditoria` filtra por `usuarioId` e `alvoId` direto na coluna.
- **Sino:** `NotificacaoDto.Titulo` vem da coluna, cortada em 300 na gravação; montado na leitura, não é cortado.
- **Só leitura:** `Cliente`, `ConvitePortal`, `AcessoPortal` e `Vinculo` são da empresa em `ClassificacaoSomenteLeitura`. O único escopo marcado é `PermitirMudancaDeSituacao`, restrito ao `Tenant`. O ADR 0015 não prevê outro: daí a emenda.
- **Comando:** a imagem tem `ENTRYPOINT ["dotnet", "Acordu.Api.dll"]`, então o argumento passa direto; `Program.cs` hoje não olha argumentos. `ContextoTenant.DefinirEquipe` dá contexto sem usuário. `RegistroAuditoria.Criar` já aceita autor e instante.
- **Feed:** `RegistroAtividades.ListarAsync` filtra `pessoaId` por `AutorId` com `autorEhCliente` falso, valor com que a mudança de status do contato é gravada.
- **Chaves da API:** `AddAcorduApi` exige HMAC de documentos, segundo fator e JWT; `AddInfrastructure` só pede a connection string.
- **Demonstração:** contas fictícias sem senha; a carga grava solicitações de origem INTERNA e mensagens com `autorEhCliente: false`.
- **Backups:** `db/` e `db/reset/` têm o mesmo lifecycle de 14 dias.

## Provado fora do repositório

Cópia do código no scratchpad, Postgres 16 descartável: `xmin` como versão em `contatos` (filha `OwnsMany`) funciona. Incluir contato passa; gravar outro contato do mesmo cliente passa; regravar um contato já alterado por outra conexão lança `DbUpdateConcurrencyException`. O EF gera `AddColumn` de `xmin`, e a tabela criada fica sem essa coluna. Produção é Postgres 17; a CI confirma.

## Não conferido

- Retenção do Cloud Logging no projeto (premissa: 30 dias, o padrão). Condição de aceite do F22c.
- Custo da consulta de convites com volume; o F22a mede.
- Caminho dos campos no JSON do Cloud Logging e o formato de saída do `gcloud logging read`; o F22c confere com uma linha real.
- `REVOKE` nas tabelas do `acordu_app` como corte do banco antigo, com conexões já abertas e pelo pooler; o F22c experimenta num banco de teste.
- Subida do comando só com `AddInfrastructure`: os serviços são criados quando pedidos, então o que falta só aparece rodando; o F22c testa.

## Spec

Mudaram os títulos das tabelas (PR de cada grupo) e, na devolução 1, o F22-54, que não citava a trilha exigida pelo RNF-PRIV-04. A triagem continua no F22-57, que avisa quando há itens.

Nas ressalvas da aprovação: F22-72 reescrito para o comando e F22-82 novo (filtros).
