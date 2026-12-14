# Notas do testador — F18c (tetos da geração e desempenho)

Parecer: aprovado com ressalvas.

Cobertura conferida (cada "então" tem teste que verifica o resultado, não só que o código roda): F18-37, F18-39, F18-40, F18-42, F18-43 e F18-46 (plano na CI; medição à mão registrada na spec e nas notas do desenvolvedor).

Testes acrescentados:
- Unidade `ExecutarAsync_OrcamentoZeradoPelaPrimeira_SeguintesNaoGeramENoTickSeguinteACortadaContinuaSemDuplicar`: a primeira empresa gasta o orçamento, as duas seguintes não leem as devidas nem gravam; no tick seguinte a cortada continua e fecha com uma tarefa por cliente, data avançada.
- Funcional `Tick_PrimeiraEmpresaGastaOOrcamento_SegundaNaoGeraNadaEFicaParaOTickSeguinte`: o mesmo de ponta a ponta pelo job (a segunda fica com a data parada e gera no tick seguinte).

Pontos olhados:
- Orçamento zerado: coberto agora em unidade (duas empresas seguintes) e no funcional (segunda empresa).
- Corte sem duplicar: coberto na unidade (lotes 100/200/250, depois 50), no funcional do teto da empresa (5/5/5/3, 18 únicas) e no orçamento do tick.
- Funcional com Api de tetos pequenos: determinístico dentro da coleção serial. O teste do orçamento roda antes um tick de produção para zerar a dívida das outras empresas do banco; a ordem das duas é a do Postgres (`uuid`) comparada pelo texto minúsculo do Id, equivalente. Rodado, passa. Ressalva: depende de nenhuma outra empresa ter mais de 5.000 tarefas devidas e de a coleção seguir serial; o tick com tetos pequenos também gera (até 5) para empresas de outros testes que estejam devidas, o que é inofensivo hoje porque cada teste faz o seu próprio tick.
- Casos obrigatórios: PR sem rota, então 403, 400 e If-Match não se aplicam. Isolamento entre tenants: F18-41 (F18b) segue verde e o orçamento é só contagem, sem dado de outra empresa; as tarefas de cada empresa conferidas por tenant nos funcionais. Só leitura: F18-42. Portal sem item interno: não se aplica.
- Ressalva: a medição de desempenho é local (sem a latência do Neon), como o desenvolvedor já registrou; a CI só garante o plano das consultas.

Execução: unit Recorrencias 43 verdes; funcional `GeracaoRecorrencias*` 21 verdes; integração `PlanoRecorrenciaEtiqueta` verde.
