# Notas do desenvolvedor — F20g (segundo fator nas telas)

Cenários: F20-39, F20-61, F20-73 e F20-74. Testes de tela também para F20-36, F20-42 a F20-44, F20-46, F20-47, F20-49, F20-50, F20-52 a F20-54 e F20-57, que contam no F20e e no F20f. Sem mudança na API.

## Onde fica cada coisa

- `features/conta/SegundoFator` (seção, um passo por vez), `rotasSegundoFator.ts` (chamadas e o texto do `.txt`) e `QrCode` (o único que importa o `uqr`).
- `shared/ui/CampoCodigo` e `shared/ui/errosNoFormulario` (`useFocoNoErro`, `usePedeCodigo`): em `shared/` porque a área de operação (F20h) só importa de lá.
- `features/sessao/FormularioEntrar`: as duas etapas do login. `entrar` devolve o desafio, ou nulo quando a sessão abriu.

## Biblioteca do QR

`uqr` 0.1.3: `LICENSE` do pacote é MIT (Project Nayuki e Anthony Fu), sem `dependencies`. No build, `QrCode` com ela dá 10,5 kB (4,1 kB gzip), fora da entrada. Os QR das capturas foram lidos pelo OpenCV: a URI volta igual, no claro e no escuro.

## Premissas

1. **Passos na própria seção, sem janela:** fechar uma janela por engano levaria os códigos de recuperação embora. "Cancelar" fica indisponível durante o envio pelo mesmo motivo.
2. **Foco:** os passos do QR e dos códigos focam o título do passo; os da senha, o primeiro campo, com a explicação na descrição dele; ao terminar ou cancelar, o título da seção.
3. **QR preto no branco nos dois temas**, porque é o que a câmera lê. Se o arquivo dele não carregar, a tela diz e a chave em texto resolve.
4. **`422` (ativação vencida, ligado ou desligado em outra aba):** volta ao começo da seção, com a mensagem da API num aviso e o resumo relido.
5. **O `.txt` não leva o e-mail da conta:** quem achar o arquivo não fica sabendo de qual conta é.
6. **O formato do código é conferido só pela API**, que não conta o erro para o bloqueio (F20-59). O campo só exige não estar vazio.
7. **Desafio vencido:** volta à senha com o e-mail preenchido, a mensagem da API e o foco na senha. O `?voltar=` continua no endereço.
8. **A senha sai da memória** ao passar para a etapa do código (a mutação usa `gcTime: 0` e o componente dela sai).
9. **Convite:** o campo só aparece depois que a API o pede (antes da senha certa, a tela não sabe do segundo fator).
10. **Sem os códigos e sem o aplicativo:** a tela e a ajuda mandam falar com o fornecedor, pelos marcadores. O desligamento pela área chega no F20h; até lá, não há quem atenda o pedido pelo sistema.
11. **Novidades:** uma nota para a equipe (senha, e-mail, sessões e segundo fator) e uma para o portal, sem a troca de e-mail.
12. Minha conta e a tela de entrar não têm captura no manual: nada a pedir ao bot.

## Conferência no navegador

API e Postgres de verdade, build de produção com a CSP: equipe e portal, claro e escuro, 1280 e 375 px, sem rolagem lateral. No portal, o perfil do contato foi simulado e as rotas da conta eram as de verdade. Os aceites de convite não foram abertos no navegador, só nos testes de tela.

## Testes que dependem da hora

Já falhavam antes deste PR, perto da meia-noite de São Paulo; não mexi neles: `useLembreteCronometro.hook.test.tsx` (o relógio falso cruza as 23:59) e dois de `detalhe.test.tsx` das solicitações ("há 1 h" vira "ontem" entre 0h e 1h). Com o relógio adiantado 12 h, a suíte inteira passa.

## Rodada 1

- **Defeito (vem do F20b):** `ROTAS_SEM_RENOVACAO` (`shared/api/cliente.ts`) deixava as rotas `/auth/conta/*` fora da renovação do token. Quem demorava no QR confirmava com o access token vencido e lia "Sua sessão foi encerrada", com a sessão valendo.
- **Correção:** as rotas da conta renovam por padrão, antes de enviar e depois de um 401; só `email/confirmacao` e `email/nao-fui-eu`, públicas, são exceção. O teste do cliente classifica todas as rotas `/auth/conta` do contrato: rota nova sem classificação não passa no typecheck.
- **Repetir é seguro:** nas rotas da conta, o 401 só sai da autenticação ou de `SessaoDaConta`, as duas antes do limite das ações da conta e do caso de uso. As recusas das ações são 400, 403, 404, 409, 422 e 429, então nenhuma falha é contada nem nada é gravado duas vezes.
- **Fica de fora:** `/auth/textos/ciente` pede sessão e também não renova (F14). A devolução não a cita; não mudei.

## Rodada 2

- **Defeito:** com o envio no ar, o `Button` do React Aria vira `type="button"`; num formulário de um campo só, o navegador envia no Enter mesmo sem botão de envio. A confirmação ia duas vezes, e o `422` da segunda tirava os códigos da tela com o fator já ligado.
- **Trava:** `shared/ui/useEnvioUnico.ts`, num `ref` que vale na hora e só solta quando a mutação termina (com o `onSuccess` incluído). Usada em ligar, confirmar, gerar, desligar, etapa do código, trocas de senha e e-mail e os dois convites. O Enter repetido atinge os de um campo só (nos convites, a conta existente antes de a API pedir o código); os outros, só dois envios antes da renderização.
- **Trocar o tipo do código durante o envio** chamava o `reset` da mutação, que soltava o botão: agora o `limpar` espera o pedido terminar.
- **Códigos na tela:** nenhuma resposta que chegue depois muda o passo; só "Já guardei os códigos" fecha a lista. A exceção é uma resposta com códigos mais novos, que os substitui.
- **Etapa da senha do login:** não mudou; tem dois campos, e o Enter repetido não envia.
- **Fumaça:** o Enter duplo na confirmação e na etapa do código, com a resposta segurada por 400 ms, manda um pedido só no Chromium.
