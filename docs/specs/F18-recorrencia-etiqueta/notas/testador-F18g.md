# Notas do testador — F18g

Parecer: aprovado. F18-57, F18-58 e F18-59 têm teste que verifica o "então", no backend e na web; nenhum defeito achado.

Já coberto pelo desenvolvedor: item por data com etiqueta, quantidade e responsáveis; filtros por cliente (inclui inativo, outra grafia, etiqueta ganha na hora) e por responsável; isolamento com a mesma etiqueta em outra empresa (agenda e Panorama); sem `recorrencia.ver`; contato do portal 403 em `/agenda`, `/dashboard` e `/agenda/assinatura`; ICS com UID estável, título com a etiqueta e modo discreto; unidade da `LeituraAgenda`.

Testes que escrevi (`AgendaRecorrenciaPorEtiquetaTests`):
- `PorEtiquetaPausadaOuEncerrada_ForaDaAgendaDoPanoramaEDoCalendario`.
- `Agenda_PorEtiquetaSemClientesNoAlvo_ZeroClientesSemResponsavelENenhumEventoNoCalendario` (0 clientes, sem item no filtro por responsável, sem evento no ICS).
- `PorCliente_AoLadoDaPorEtiqueta_ContinuaComClienteEResponsavelDaRecorrencia` (F18-17 na agenda, no Panorama e no ICS).

Web (`agenda.test.tsx`): etiqueta com `responsaveis` vazia cai em "Sem responsável" na linha do tempo e no plano da semana, sem aparecer nas faixas das pessoas; agrupada por cliente, a faixa da etiqueta aparece na tela.

Observações para a descrição do PR:
- A etiqueta sem clientes continua na agenda com "nenhum cliente" (D6); o aviso é da F18i (F18-56, sem teste ainda, fora do escopo).
- Os campos `etiqueta`, `quantidadeClientes` e `responsaveis` vêm nulos nos itens por cliente (testado).
- Calendário e Panorama levam só a etiqueta, sem quantidade (D6).

Verificação: `conferir-specs` ok; `Api.FunctionalTests --filter AgendaRecorrenciaPorEtiqueta` 12 verdes; web `pnpm test` 904 verdes, lint e format:check limpos.
