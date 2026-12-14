# Notas do testador — F18a

Parecer: aprovado. Nenhum teste foi escrito nem alterado: a cobertura do desenvolvedor já verifica o "então" de cada cenário; a coluna Teste da spec (F18-17, F18-44, F18-45) já estava preenchida e confere com testes existentes.

Cobertura conferida
- F18-17: regressão em RecorrenciasTests e GeracaoRecorrenciasTests (verdes, sem mudança); índice novo barra a segunda tarefa da mesma data na por cliente; por cliente sai sem etiqueta nem tipo (domínio e banco); fábrica recusa cliente diferente.
- F18-44 e F18-45: testes funcionais e de integração em ExemplosTests, ExpurgoCadastrosTests e DadosDeExemploTests (verdes).
- CHECK ck_recorrencias_alvo: por cliente com etiqueta, por cliente com tipo, sem cliente nem etiqueta, por etiqueta com contrato_id, cliente e etiqueta juntos; todos recusados com o nome da constraint.
- Índice (recorrencia_id, data_referencia, cliente_id): clientes diferentes na mesma data aceitos, mesmo cliente recusado.
- Isolamento: por etiqueta invisível ao contato do portal, visível à equipe; contato não grava recorrência sem cliente; por etiqueta só no próprio tenant; gravar de outro tenant recusa.
- Domínio: Etiquetas.Normalizar/Obrigatoria (limite, vazia, espaços), CriarPorEtiqueta, AlterarEtiqueta/AlterarTipoContrato/AlterarContrato com alvo errado e ENCERRADA, ProximaDevida, ConcluirOcorrencia (avança, encerra, data errada, encerrada), CriarDeRecorrencia.
- Casos obrigatórios: isolamento por tenant e por cliente e dado inválido no domínio cobertos; 403/If-Match não se aplicam (PR sem rota).

Execução: conferir-specs ok; Domain.UnitTests 995 verdes; Infrastructure.IntegrationTests 349 verdes (2 ignorados já existentes, desempenho); FunctionalTests filtrados (Exemplos, Expurgo, Recorrencias, GeracaoRecorrencias) 50 verdes.

Ressalva menor (não bloqueia): o CHECK não tem teste de etiqueta vazia ("") gravada direto; o domínio a recusa antes.
