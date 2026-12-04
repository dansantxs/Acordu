# Notas do desenvolvedor — F15k (etapa 4)

Premissas técnicas do PR das rotas da triagem (F15-71, F15-72, F15-76, F15-77, F15-79, F15-107; design D10, D16 e §1.2; ADR 0002, 0015 e 0016). Backend compilado e testado nesta sessão (Postgres por Testcontainers).

## Camadas

- **Domain:** sem mudança. O item já nasce imutável (F15h); sair da triagem é remover a raiz.
- **Application** (`Acordu.Application.EntradaEmail.Triagem`):
  - `LeituraTriagemEmail` (lista, resumo, detalhe, URL do anexo) confere `solicitacao.criar` antes de qualquer consulta (convenções §5: a rota filtra, a Application decide), e o item ou anexo que não existe vira `404`;
  - `ComandosTriagemEmail.DescartarAsync`: permissão → item (`404`) → remove, trilha `triagem.descarte` (alvo `triagem-email`, `dados` só com o `motivo`) → grava → arquivos fora do storage depois do commit, em melhor esforço (como o comentário de tarefa);
  - `ITriagemEmail` (obter, remover e `SaiuNoMeio`): a Application não conhece o EF, então quem diz que a falha da gravação é a corrida é a Infrastructure. `SaiuNoMeio` reconhece a `DbUpdateConcurrencyException` cuja entrada é o item **ou um anexo dele** (o EF pode apagar o anexo owned antes do item, e a falha de linha afetada cai nele). A Application troca por `TriagemJaTratadaException` (mantém a original como `InnerException`), e o `ManipuladorExcecoes` responde `409 triagem-ja-tratada`.
- **Infrastructure:** `TriagemEmail` e `ConsultasTriagemEmail` sob os filtros do tenant (nenhum `IgnoreQueryFilters`); o expurgo da triagem é `ExpurgoEmailEntrada.ExpurgarTriagemAsync`, no mesmo ponto revisado do registro de entrada (D16).
- **Api:** `TriagemEmailEndpoints` no grupo interno (`Politicas.Equipe`: o contato, conta ou link, recebe `403`, F15-79) e `RequirePermissao(solicitacao.criar)` em cada rota.

## Decisões de detalhe

- **DTOs:** a lista não leva o texto (só a quantidade de anexos); o detalhe leva o texto, os clientes possíveis com o nome (para a tela do F15o) e a solicitação respondida com número e título. Cliente ou solicitação que não existe mais (expurgo) só não aparece; a ordem dos clientes é a guardada.
- **Download do anexo:** pela rota do item (`/triagem-email/{id}/anexos/{anexoId}`), não pela `/anexos/{id}/download` das solicitações: o anexo só sai se for daquele item da empresa (plano-2, ressalva 6: de outro item, outra empresa ou item já tratado → `404`).
- **Trilha do descarte já no F15k** (design §2, contrato §11a): o F15-104 fecha no F15m com as três ações; aqui o descarte já registra, com teste.
- **Expurgo:** dois métodos na mesma classe (`ExecutarAsync` do registro, que os testes do F15e usam, e `ExpurgarTriagemAsync`), chamados no mesmo passo `expurgo-email-entrada` do diário: a triagem primeiro, depois o registro. O passo conta os registros (como antes) e a triagem sai em `triagemRemovida` na resposta do diário. A linha do resumo em #deploy não mudou (o teste do F15e confere a posição dos passos no resumo; a triagem fica na resposta e no log do passo). Lê os ids e as chaves dos vencidos, apaga por id com `ExecuteDelete` (os anexos do banco em cascata pela FK) e só depois tira os arquivos do storage; a falha no storage fica no log só com a contagem (`EventId` 412). Sem `IArmazenamentoArquivos` registrado, só o banco.
- **`EmailEntrada__DiasTriagem`:** padrão 30, de 1 a 90 (o mesmo teto do registro); valor presente e inválido impede a subida. Não entrou no `deploy.yml` (é opcional, como o `DiasRegistro`); o deploy-ci §7 descreve a variável.
- **Casos obrigatórios que não se aplicam:** `If-Match` velho (D10: as rotas da triagem não usam `If-Match`); `400` com `errors`: nenhuma rota do F15k tem corpo, e a paginação é normalizada como em todas as listas (§1 do contrato); id fora do formato não casa a rota (`{id:guid}`) e dá `404`, com teste. O `400` da conversão (plano-2, ressalva 6) é do F15l.
- **Só leitura:** a leitura segue e o descarte dá `422 empresa-somente-leitura` pela guarda do `SaveChanges` (sem conferência própria), com teste; o cenário F15-80 fecha no F15m.
- **Corrida:** o funcional manda quatro descartes ao mesmo tempo (um `204`, os outros `409` ou `404`, uma linha de trilha só); o integração força a falha de versão com dois contextos (determinístico) e confere o `SaiuNoMeio`; o mapeamento do `409` tem teste próprio.
- **Arquitetura:** teste novo, a triagem sem filtros só no `ExpurgoEmailEntrada` e no `ApagadorDeEmpresa`.

## Front

- Item "Triagem" no grupo Atendimento, logo depois de Solicitações, com `solicitacao.criar` (F15-72: sem ela o item some e o resumo nem é pedido).
- Contagem na capa por `GET /triagem-email/resumo`, com `refetchOnWindowFocus: 'always'` (relê ao voltar o foco mesmo dentro dos 30 s de `staleTime`), sem polling; zero não mostra número. Leitor de tela: "Triagem, N e-mails aguardando".
- Lista só leitura em `/triagem` (`features/triagem`), paginada, com o motivo em texto de quem usa; sem detalhe nem ações (F15o). A consulta usa o prefixo `['triagem-email']`, para as ações do F15o invalidarem lista e contagem juntas.
- Seção "Triagem" no manual, nota de Novidades e o rótulo `triagem.descarte` no filtro da auditoria. A política de privacidade (prazo de 30 dias) é do F15o, como o design diz.

## Documentos

- Contrato §11a, §13, §14 e §18 (rotas, `409 triagem-ja-tratada`, retenção); read side §8d novo e índice; segurança §3.1, §6, §7 e §8; modelo §4.15; deploy-ci §5 e §7; estrutura do repositório; ERS RF-SOL-15 (o "a confirmar no G2" saiu: o G2 aprovou os 30 dias); OpenAPI interno e tipos do front.
- BPMN: tarefa "Tratar e-mail não identificado (triagem)" na raia da equipe (coluna 9), com "Remetente não identificado" vindo de "Abrir solicitação no portal ou por e-mail" e "Converter" indo ao protocolo, como o design §2 pede para o F15k (a conversão em si é do F15l). Roteamento novo `sobe` no script, para a entrada não se sobrepor à linha de "Registrar solicitação".
- Sem mudança: convenções (nenhuma regra nova), setup da infra, ADRs. `docs/estado.md` e a coluna Teste da spec ficam com o orquestrador e o testador.

## Rodada 1

- `JobsEndpoints.cs`: a linha "inclusive as só leitura, D16)," do resumo do `MapDiario` voltou à indentação do bloco; `dotnet format whitespace` limpo no arquivo.
- Nota de Novidades "Triagem dos e-mails" reescrita: diz que a tela entrou no menu e vai reunir os e-mails sem cliente identificado quando o recebimento por e-mail for liberado (até o F15o ninguém liga o recebimento, então a lista fica vazia). Saiu o item dos 30 dias, que só faz sentido com e-mails chegando. Nenhum teste conferia o texto.
