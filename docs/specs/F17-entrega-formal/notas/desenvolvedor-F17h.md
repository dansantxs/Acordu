# F17h — premissas do desenvolvedor

Portal e fechamento (camada web; ajuda, README). Cenários F17-44 e F17-46.

## O que entrou

- Web: `features/portal/AnexosDoPortal.tsx` (anexos do portal com o selo "Entrega" e o aviso; `avisoDaEntrega`), usado na conversa do `DetalhePortal` (conta e link) e na lista "Entregas desta solicitação" da aprovação. O `DetalhePortal` ganhou a prop `prestador`, que a rota com conta tira do contexto (`eu`) e a `TelaLink` do `GET /portal/eu`.
- Testes: `features/portal/entregas.test.tsx` (F17-44 pela conta e pelo link, o nome que o portal mostra; F17-46 a lista, abrir uma entrega, aprovar sem abrir, sem entregas sem lista).
- Ajuda da equipe: seção "Entrega formal" (`entregas`, `solicitacao.ver`, com a captura) e uma dica em "O que o cliente vê". Guia do portal: dicas em "Conversar com a equipe", "Aprovar uma entrega" e "Seus dados". Novidades de 12/12 para a equipe e para o cliente.
- Captura: `entregas` em `CAPTURAS`, receita em `ajuda/capturas.captura.ts` e o pedido `.github/ajuda-request` (que também pede de novo a `portal-detalhe`, cujo visual muda).
- Demonstração: a resposta da Clara no "QR code do cardápio nas mesas" (a solicitação resolvida que a `portal-detalhe` já fotografa) passa a levar dois PDFs marcados como entrega; o contato da padaria abre um deles pelo portal depois de aceitar o convite.
- Fechamento: spec `Concluída` (e a linha do F17 no `docs/specs/README.md`, como no F16), README com o F17 concluído no Status e no Roadmap.

## Premissas (decisões técnicas)

1. **O nome do prestador no aviso** é o `prestador.nome` do `GET /portal/eu`, que a API já monta como o nome do portal ou, sem ele, o da empresa (`ConsultasPortal`: `NomePortal ?? Nome`), o mesmo da barra do portal e da mensagem do envio indisponível. Nada do fornecedor entra no texto (ADR 0017), e nada novo na API.
2. **Aviso por arquivo, ligado ao botão.** Cada entrega mostra o selo "Entrega" e, logo abaixo, "Ao abrir este arquivo, {prestador} fica sabendo."; o aviso é a descrição acessível do botão (`aria-describedby`), para o leitor de tela ouvir antes de abrir. Arquivo comum fica como antes. O selo do portal não leva o "formal" escondido da tela da equipe: para o cliente, "Entrega" basta.
3. **Lista da aprovação (F17-46)** lê as entregas da mesma consulta da conversa (`consultaInteracoesPortal`, mesma chave, uma chamada só), na ordem da conversa, sem rota nova. Aparece só com ao menos uma entrega; o texto diz que não é preciso abrir para aprovar. O botão é o download de sempre do portal (registra a leitura, F17d); aprovar não pede nenhum arquivo.
4. **Sem "lida" no portal.** A tela não tem nada de leitura: a API não manda (F17-45), e o teste confere que a conversa não traz "lida", "leu" nem "abriu em".
5. **Dados da demonstração (captura).** O seed não tinha anexo nenhum, e a captura pede uma entrega lida e uma não lida. Como texto fictício novo vai para o `demonstracao.json` (convenções §4), o passo `interacao` ganhou `anexos` (`arquivo`, `entrega`, `lida`) e o `PassoFicticio` o campo `Anexos` (record `AnexoFicticio`), opcional. Só o bot do manual cria os arquivos (PDF mínimo pelo multipart, com `entregas`) e faz o contato abrir o marcado como `lida` (`GET /portal/anexos/{id}/download` com o token do aceite do convite). A carga da API (`CargaDosDadosFicticios`, dados de exemplo e empresa de demonstração) continua registrando a mensagem sem arquivos: os exemplos não guardam arquivo no armazenamento, e mudar isso seria outro escopo. `DadosFicticiosTests.Arquivo_Anexos_SoEmRespostaAoClienteELidaSoNaEntregaQueOContatoDoPortalVe` e o `dadosFicticios.test.ts` conferem o arquivo.
6. **Receita da captura `entregas`:** a conversa da solicitação resolvida (`entregaId` da demonstração), pronta quando aparece "não lida". A leitura é feita antes das fotos, então a "lida em … por Sérgio" já está na tela.
7. **Política de privacidade sem mudança** (D9 (a)): a transparência é o aviso no arquivo; o guia do portal, em "Seus dados", diz que a empresa fica sabendo quando o contato abre uma entrega.

## Pendências

- Captura `public/ajuda/entregas.webp` (e a `portal-detalhe` refeita): só o bot gera (workflow Ajuda, com a API, o Postgres, o Mailpit e o Chromium). Até o bot commitar o arquivo, `capturas.test.ts › toda captura listada tem o arquivo gerado pelo bot` falha, como no F16f. O bot também é a primeira execução real do trecho novo do `demonstracao.ts` (multipart e leitura).
- Conferência manual (design §3): a frase do portal com o nome do portal configurado e sem ele (nome da empresa), pela conta e pelo link.
- Sem teste funcional da API para "as entregas continuam não lidas depois da aprovação" (F17-46): a aprovação não toca nas leituras, mas nenhum teste confere. Sem Docker nesta sessão para rodar os funcionais; fica para o testador (por exemplo, `LeituraEntregaPortalTests.Aprovar_ComEntregasNaoLidas_AprovaEEntregasContinuamNaoLidas`).
