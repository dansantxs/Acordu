# F21 — notas do arquiteto (etapa 3, 28/12/2026)

O que é decisão está no `design.md`; aqui, o que foi conferido e as premissas.

## Conferido no código

- `Cliente`, `Contato`, `Documento`, `Email`, `Texto` e `Endereco` lançam `ArgumentException` no primeiro erro; `Texto` é interno do Domain (por isso o D7 usa as fábricas públicas).
- `clientes` não tem índice em documento nem colunas de criação (snapshot do EF); `contatos` tem índice único parcial (cliente, e-mail) nos ativos.
- `Cliente` não registra evento de domínio; o `ColetorSinais` sinaliza cada `Cliente` incluído.
- `UnitOfWork.SalvarAsync` usa a transação já aberta, faz commit e desfaz na falha.
- `ComandosExemplos.GravavelAsync` já confere a situação antes da guarda (precedente do D13).
- `AcorduDbContext.TenantDe` varre as entradas por filha (risco R1).
- Não há `EnableRetryOnFailure`: abrir a transação à mão é seguro.
- As rotas internas com sessão não têm limite de requisições.
- `CodePagesEncodingProvider.Instance.GetEncoding(1252)` funciona num console `net10.0` sem pacote; 81, 8D, 8F, 90 e 9D viram controle, e a regra do "não é CSV" os recusa. Normalizar 10 mil nomes levou 31 ms nesta máquina.
- `ManipuladorExcecoes.Classificar`: `ListaDesatualizadaException` vira `409 conflito-versao` com a própria mensagem; `DbUpdateException` cai no `500`. Por isso o D8 traduz no caso de uso.
- O índice de contatos já se chama `ix_contatos_cliente_id_email` no snapshot; fixar o nome na configuração não gera migration.
- `CsvAuditoria.Item` sem id de alvo devolve só o nome do tipo ("Importação"); `AREAS_ACAO` não tem área de clientes.

## Não conferido

- Tempo da prévia e da confirmação (F21-58) e o custo do R1: nenhuma medida de ponta a ponta.
- Peso de mil linhas na `Tabela` do React Aria: a paginação de 50 evita a questão.

## Relatado ao orquestrador

- F21-38 dizia "criadas por essa pessoa", e não há onde guardar isso. Resolvido na revisão da spec: o trecho saiu, e a escolha é a pergunta 10 (D1 do design; a D1 e a D2 trocaram de número para seguir a ordem da spec).
