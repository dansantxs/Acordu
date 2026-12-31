# Specs por marco

Uma pasta por marco: `docs/specs/<marco>-<nome-curto>/`, com `spec.md` (o quê) e `design.md` (como). Templates em `_template/`. Como escrever, aprovar e manter: skill `fabrica:processo` §3 (plugin `fabrica`, ADR 0018) e [`docs/processo.md`](../processo.md). A CI confere a estrutura (`scripts/conferir-specs.mjs`).

| Marco | Spec | Design | Status |
|---|---|---|---|
| F8 | [Deploy no nível 0](F8-deploy/spec.md) | — | Em implementação |
| F9 | [Proteção do cadastro](F9-protecao-cadastro/spec.md) | — | Concluída (código); F9-46/47 conferidos no primeiro deploy |
| F10 | [Preenchimento do cliente pelo CNPJ](F10-cnpj-cliente/spec.md) | — | Concluída |
| F11 | [Fluxo sem retrabalho entre solicitação, tarefas e projeto](F11-fluxo-sem-retrabalho/spec.md) | — | Concluída |
| F12 | [Cronômetro sem retrabalho, notificação do navegador e app instalável](F12-cronometro-notificacoes-app/spec.md) | — | Concluída |
| F13 | [Monitoramento pelo Discord e "Sugerir melhoria"](F13-monitoramento-sugestoes/spec.md) | — | Concluída |
| P1 | [Fábrica agêntica semi-autônoma](P1-fabrica-agentica/spec.md) | [design](P1-fabrica-agentica/design.md) | Concluída |
| F14 | [Situação da empresa e cadastro controlado](F14-lancamento-controlado/spec.md) | [design](F14-lancamento-controlado/design.md) | Concluída |
| F15 | [Omnichannel A: solicitação por e-mail e situação pelo canal de origem](F15-omnichannel-email/spec.md) | [design](F15-omnichannel-email/design.md) | Concluída |
| F16 | [Relatório de horas por pessoa, cliente e contrato](F16-relatorio-horas/spec.md) | [design](F16-relatorio-horas/design.md) | Concluída |
| F17 | [Entrega formal de documento com confirmação de leitura](F17-entrega-formal/spec.md) | [design](F17-entrega-formal/design.md) | Concluída |
| F18 | [Recorrência aplicada a todos os clientes com uma etiqueta](F18-recorrencia-etiqueta/spec.md) | [design](F18-recorrencia-etiqueta/design.md) | Concluída |
| F19 | [Listagens com ordenação, filtro, colunas e exportação; Panorama e contrato em gráficos](F19-primereact/spec.md) | [design](F19-primereact/design.md) | Concluída |
| F20 | [Segurança da conta: senha, e-mail, sessões e segundo fator](F20-seguranca-conta/spec.md) | [design](F20-seguranca-conta/design.md) | Concluída |
| F21 | [Importar clientes e contatos por CSV](F21-importar-clientes/spec.md) | [design](F21-importar-clientes/design.md) | Concluída |
| F22 | [Anonimizar contato a pedido do titular (LGPD)](F22-anonimizar-contato/spec.md) | [design](F22-anonimizar-contato/design.md) | Concluída |
| F23 | [Lembrete ao cliente e troca do contato da solicitação](F23-lembrete-e-troca-de-contato/spec.md) | [design](F23-lembrete-e-troca-de-contato/design.md) | Em implementação |
