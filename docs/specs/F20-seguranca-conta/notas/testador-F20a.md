# Notas do testador — F20a (sessões no servidor)

Cenários conferidos: F20-26, F20-27, F20-28, F20-30, F20-31, F20-34 e F20-71. Nenhum defeito de produção.

## Testes acrescentados

- `SessoesDaContaTests`: renovação sem vínculo (`sem-vinculo`); encerrar sessão já terminada (`404`, motivo mantido); `sid` de outra conta ou tenant diferente do da sessão (`401`); refresh ativo sem sessão ganha uma na renovação; expurgo da vencida sem encerramento há 31 dias e dos refresh soltos antigos.
- `DemonstracaoTests`: retirada da demonstração corta a sessão na requisição seguinte.
- `MigrationsTests`: a migration aplicada sobre um banco com refresh ativo e o script idempotente por cima.
- `Apoio/Demonstracoes`: removido o `<summary>` antigo que sobrou em `SessaoNaDemonstracaoAsync`.

## Observações (não reprovam)

1. F20-34 diz que "quem tem conta recebe o ciente"; o contato do portal não recebe, por decisão anterior (F14-120, convenções §4). Quem é só contato passa a ter a sessão registrada sem o aviso da versão 2.
2. Janela do deploy: entre a migration e a troca da versão, a API antiga renova, sai ou redefine a senha sem tocar em `sessoes_conta`; pode sobrar na lista uma sessão "Navegador desconhecido" sem refresh ativo, até vencer (30 dias). Ela pode ser encerrada pela pessoa.
3. F20-28 ("e confirma") e a volta à tela de entrar são de tela: a confirmação é do F20b; o `401` seguido de refresh recusado já é coberto por `shared/api/cliente.test.ts`.
4. `AvisosDeErroTests.Erro500_DiscordLento_RespostaNaoEsperaMaisQueOPrazo` (fora do F20a) falhou uma vez na suíte completa por tempo (4,86 s contra o limite de 4,5 s) e passou rodado à parte.

## Comandos

- `dotnet test`: saída 1, só a falha de tempo do item 4 (1.551 funcionais verdes; unidade, integração e arquitetura verdes).
- `dotnet test tests/Acordu.Api.FunctionalTests --filter` (avisos de erro, sessões, demonstração): saída 0, 62 testes.
- `apps/web`: `pnpm test`, `pnpm lint`, `pnpm format:check` e `pnpm build`: saída 0.
- `conferir-specs.mjs`: saída 0.

## Rodada 1

Conferidos só os três ajustes da devolução. Nenhum defeito.

- `trocaDeEmpresa.test.ts`: os casos do desenvolvedor rodavam só sem Web Locks (o jsdom não os tem). Acrescentados, com e sem locks: 401 durante a troca com o texto que a pessoa vê; troca que falha (a sessão anterior segue, renova e repete); troca depois de falha e duas seguidas; com locks, duas pedidas ao mesmo tempo.
- `SessoesDaContaTests`: o refresh sem sessão de um colega continua valendo depois do meu "encerrar todas as outras".

Observações (não reprovam):

1. A troca de empresa não renova nem repete depois de um `401` (só renova antes, pelo relógio do navegador). Com o relógio atrasado, a primeira tentativa falha com "Erro 401" no aviso; a requisição seguinte renova.
2. Sem Web Locks (navegador antigo), duas trocas sobrepostas não são serializadas.

Comandos: funcionais (sessões e textos legais) com saída 0, 53 testes; `apps/web`: `pnpm test` (1.393 verdes, 10 pulados), `lint`, `format:check` e `build` com saída 0.
