# Notas do testador — F18f (leituras da recorrência por etiqueta)

Cada cenário do escopo (F18-05, 18 a 24, 52, 55, 68 a 75) tem teste que verifica o "então" (conteúdo da resposta, não só o status), em funcional, e na maioria também em unidade e integração. A coluna Teste da spec já vinha preenchida pelo desenvolvedor; conferi que os métodos existem e acrescentei dois.

Casos obrigatórios conferidos: 403 (sem `recorrencia.ver`; sem `tarefa.ver` com e sem `recorrencia.ver`; contato do portal por conta e por link nas três rotas novas, em `TodasAsRotas_ContatoDoPortalContaOuLink_403`); 404 igual de outra empresa e de id inexistente (recorrência e cliente do filtro); 400 no campo (etiqueta, tipoContrato, responsavelId, clienteId); isolamento por tenant (clientes no alvo, prévia, quantidade no detalhe e na lista, e as consultas com contexto de outra empresa); `temContrato` presente e `contrato` nulo sem `contrato.ver`; inativo e grafia diferente fora do alvo e da quantidade; por cliente sem mudança (F18-17: regressão em `RecorrenciasTests`, `GeracaoRecorrenciasTests` e `ClientesNoAlvo_PorCliente...`); teste de plano do histórico (F18-52) cobre total e página, sem e com filtro, sem seq scan.

Lacunas que cobri (testes novos, em `Api.FunctionalTests/LeiturasRecorrenciaPorEtiquetaTests`):
- `Lista_Paginada_QuantidadePorLinhaCertaEmCadaPagina` (F18-55): a quantidade por linha com tamanho de página 1, nas três páginas (a consulta agrupada só era testada na página única).
- `Historico_PaginaMalformada_400`: `pagina=abc` no histórico é 400 (parâmetro malformado na rota nova).

Observações (sem bloqueio): o filtro por cliente de outra empresa na lista segue como lista vazia, não 404 (decisão do desenvolvedor, fora do cenário). No plano do histórico com filtro por cliente o teste aceita dois índices (convenções §6).

Execução: funcionais `LeiturasRecorrenciaPorEtiquetaTests` e `RecorrenciasPorEtiquetaTests` (53 verdes), `Application.UnitTests` (1096 verdes), integração `ConsultasRecorrenciaTests` e `PlanoRecorrenciaEtiquetaTests` (14 verdes), `node scripts/conferir-specs.mjs` ok.
