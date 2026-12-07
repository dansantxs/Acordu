# F16 — notas do analista (etapa 2)

07/12/2026. Entrada: issue #209 pelo resumo do handoff (o subagente não lê a issue no GitHub).

O que já existe e pesou na spec:
- `apontamento.ver` já mostra as horas de toda a equipe (tela Horas com "Toda a equipe", `GET /apontamentos` sem `usuarioId`); Dono, Membro e Leitor têm a permissão. Por isso a recomendação da pergunta 1 é reaproveitá-la.
- Panorama (`GET /dashboard`, contrato §11): período `de`/`ate`, padrão mês corrente, até 366 dias, `400` em `errors.ate`; bloco nulo sem a permissão da área. O relatório segue o mesmo padrão.
- Consumo do contrato (read side §3): franquia mensal cheia, sem acumular; banco de horas acumulado até o fim do período ou hoje. A comparação do relatório reaproveita esses números (pergunta 4).
- Lista de clientes filtra por `etiqueta` (grafia exata) e `responsavelId` (responsável interno); daí a leitura de "responsável" da pergunta 2.
- `Apontamento.ClienteId` é opcional (tarefa avulsa): linha "Sem cliente". `ContratoId` nulo: linha "Sem contrato" por cliente.

ERS: RF-REL-01 e RF-REL-02 novos (seção "Relatórios", depois do dashboard) e o escopo §1.2 com o relatório.

Impacto provável para o arquiteto (não decidido aqui): contrato da API (rota do relatório e do CSV), openapi, read side (seção nova; os índices `apontamentos (tenant_id, usuario_id, data)` e `(tenant_id, cliente_id, data)` já existem), segurança §3.1 só se a pergunta 1 mudar, navegação do front, ajuda da tela. Sem migration prevista se a pergunta 1 seguir a recomendação. BPMN: o fluxo não muda (é leitura).

`If-Match`/`409` não se aplica (só leitura), registrado nos termos da spec.
