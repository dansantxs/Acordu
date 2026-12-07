# Notas do testador — F15o (etapa 5)

Cenários F15-02 e F15-08, mais as ações da triagem na tela (F15-73 a F15-76, F15-80, F15-83, F15-101 pela tela).

## Conferido (verifica o "então")
- F15-02: `recebimentoEmail.test.tsx` confere endereço (somente leitura), Copiar (clipboard), estado em texto, ausência do interruptor sem `configuracao.gerenciar`, a capa abrindo na Empresa, o interruptor ligando e desligando (PUT com `{ligado}`), a recusa da API, empresa só leitura e sem domínio de entrada.
- F15-08: demonstração sem endereço, sem região e sem interruptor, com o resto da Empresa visível ao Dono. A parte "e-mail a endereço de nenhuma empresa" é do F15-22 (Api, já testada).
- Os três testes antigos alterados: `casca.test.tsx` e `configuracoes.test.tsx` só ajustam a lista de destinos; a proteção do F14-12 segue (sem situação, formulário nem interruptor). Havia um problema em `situacao.test.tsx`: o teste esperava o título "Empresa", que aparece antes dos dados carregarem, então os "não aparece" valiam por estar carregando. Corrigi para esperar a região "Recebimento por e-mail" antes dos `queryBy`.
- Ações já cobertas pelo desenvolvedor: converter (contato do remetente, cliente e contato, cadastrar remetente só com `cliente.gerenciar`, 403/422/409/404/400), juntar (respondida, busca só em aberto + RESOLVIDA, encerrada), descartar (confirmação, só leitura), painel e permissões por ação.

## Acrescentado em `triagem/painel.test.tsx`
- Juntar: erros 403, 422, 400 (campo `contatoId`), 409 corrida e 404 mostrados na janela; lista e contagem relidas após juntar; item que sumiu na corrida (409) passa a dizer "já foi tratado".
- Converter: 409 corrida relê contagem e o painel diz que foi tratado; 422 ao cadastrar remetente já cadastrado; sem oferta de "Cadastrar" quando um contato já tem o e-mail do remetente.
- Descartar: 403, 404 e 409 na janela; lista e contagem relidas após descartar.

## Observações para o PR
- O aviso (toast) é global e sobra entre testes do mesmo arquivo; por isso os testes de recusa conferem a janela aberta em vez da ausência do aviso de sucesso.
- Sem E2E por tela (o projeto só tem a fumaça); a conferência em navegador do `CampoCliente` fechando a lista, citada pelo desenvolvedor, continua pendente.
- 403/404 de outro tenant e 400 com `errors` estão no back (F15k a F15m); na tela, mostrados nos testes acima.

## Verificação
`pnpm test` (843 verdes), `pnpm lint`, `pnpm format:check` e `node scripts/conferir-specs.mjs` ok.
