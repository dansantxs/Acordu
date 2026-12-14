# Notas do testador — F18b

PARECER: aprovado com ressalvas.

Cobertura (F18-25 a F18-36, F18-38, F18-41): todos têm teste com o "então" verificado (tarefas por cliente, modelo, prazo,
data da recorrência, responsável, commits). Acrescentei:

- `Application.UnitTests/GeracaoRecorrenciasTests.ExecutarAsync_FalhaNoMeioDaOcorrencia_DataParadaERetomadaSemDuplicar`
  (F18-27): o segundo commit cai, o banco simulado fica com o primeiro lote e a data parada; a execução seguinte cria só as 150
  que faltam.
- `Api.FunctionalTests/GeracaoRecorrenciasPorEtiquetaTests.Tick_MaisClientesQueUmLote_...` (F18-25, F18-27): 130 clientes no
  Postgres, uma recorrência nova e outra com o primeiro lote de 100 já gravado: 130 tarefas únicas cada e a data avançada.
- `IntegrationTests/ConsultasRecorrenciaTests`: `ClientesComTarefaAsync_ContextoDeOutraEmpresa_Vazio`,
  `ClientesNoAlvoAsync_ContextoDeOutraEmpresaOuSemNinguem_Vazio` (isolamento entre empresas, F18-41) e
  `ClientesNoAlvoAsync_VariosClientes_OrdenadosPeloId` (ordem do D3). Os dois métodos já tinham integração com Postgres
  (ativo, grafia exata, tenant, responsável; ocorrência certa).
- F18-17: `ExecutarAsync_PorClienteComResponsavelQueSaiuDaEquipe_SoTarefaCriadaSemResponsavel` fixa a mudança declarada
  (só `TarefaCriada(null)`, sem `TarefaAtribuida`).

Ressalvas:

- A falha no meio é simulada (unidade que lança e desfaz o que não foi gravado); não há teste que derrube um commit real no
  Postgres. A retomada no banco é provada pelo estado pós-falha semeado (funcional).
- A ordem entre recorrências na mesma data usa a comparação de `Guid` do .NET (nota do desenvolvedor); só desempata, sem teste
  dedicado.
- Casos obrigatórios sem rota: isolamento entre tenants coberto (funcional e integração). Dado inválido e 403/409 não se
  aplicam (PR sem rota). Empresa só leitura no agendador e pausada/encerrada (F18-39, F18-40, F18-42) estão fora da lista do
  F18b; F18-37 e F18-46 são do F18c.
- Nenhum defeito encontrado; testes de Application (27 de Recorrencias), integração (5) e funcional (22) verdes.
