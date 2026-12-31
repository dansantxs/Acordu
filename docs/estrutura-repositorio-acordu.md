# Acordu — Estrutura do Repositório e Organização do Código

| | |
|---|---|
| **Versão** | 0.1 |
| **Última atualização** | 21/11/2026 |
| **Stack** | .NET 10 · EF Core + Npgsql · PostgreSQL 17 · React + Vite (TS) · Cloud Run + Neon + Cloudflare (ADR 0010) |
| **Base** | ADR 0001 (decisões de engenharia base); projetos com prefixo `Acordu.*`. |

---

## 1. Decisões de topo

- **Monorepo** (backend, web, infra, docs).
- **Central Package Management** (`Directory.Packages.props`) e **SDK fixado** (`global.json`).
- **DDD pragmático**, um bounded context ("Atendimento e Execução de Serviços"), 4 camadas.
- **Domínio por tipo**, namespace espelha a pasta. Convenções em `convencoes-codigo-acordu.md`.
- **(Acordu)** Portal do cliente com **namespace e pasta próprios** em cada camada que o toca (ADR 0002).
- **(Acordu)** Projeto de **testes de arquitetura** para as regras que não podem depender de revisão humana.

---

## 2. Árvore do repositório

```
acordu/
├─ CLAUDE.md                          # regras do projeto para o Claude Code (ADR 0013)
├─ .claude/
│  ├─ fabrica.json                     # configuração da fábrica para o Acordu (ADR 0018); comandos e agentes vêm do plugin fabrica
│  └─ settings.json                    # plugin fabrica preso numa tag e negações da fábrica (processo.md §8)
├─ .githooks/
│  └─ pre-push                         # opcional: ci-local.sh --rapido (git config core.hooksPath .githooks)
├─ .github/
│  └─ workflows/
│     ├─ ci.yml                        # build + testes a cada push/PR
│     ├─ migrations.yml                # gera migrations sob demanda
│     ├─ deploy.yml                    # build amd64 → Artifact Registry → migrations → Cloud Run; Worker e SPA por wrangler
│     └─ backup.yml                    # pg_dump diário → R2
├─ docs/
│  ├─ fluxo-acordu.bpmn                # fluxo de negócio em BPMN, gerado por scripts/gerar-fluxo-bpmn.py
│  ├─ fluxo-acordu.svg                 # a mesma figura para o README, gerada junto
│  ├─ ers/
│  │  └─ ERS-acordu-v1.md
│  ├─ adr/
│  │  ├─ 0001-decisoes-de-engenharia-base.md
│  │  ├─ 0002-portal-escopo-por-cliente.md
│  │  ├─ 0003-sla-horas-uteis.md
│  │  ├─ 0004-tempo-em-minutos-e-consumo-read-model.md
│  │  ├─ 0005-hospedagem-serverless-gratuita.md   # histórico, retomado pelo 0010
│  │  ├─ 0006-retorno-oracle-always-free.md       # revogado
│  │  ├─ 0007-transporte-da-sessao.md
│  │  ├─ 0008-trilha-de-auditoria.md
│  │  ├─ 0009-tempo-real-por-sse.md
│  │  ├─ 0010-hospedagem-serverless-produto-unico.md
│  │  ├─ 0011-desenvolvimento-guiado-por-spec.md   # substituído pelo 0013
│  │  ├─ 0012-avisos-de-operacao-pelo-discord.md
│  │  └─ 0013-fabrica-agentica-semi-autonoma.md
│  ├─ specs/                       # spec.md + design.md por marco (processo.md) + _template/
│  ├─ processo.md                  # como o Acordu é construído (ADR 0013)
│  ├─ estado.md                    # em revisão, marco atual, próximos passos
│  ├─ convencoes-pr-acordu.md
│  ├─ estrategia-produto-acordu.md
│  ├─ modelo-de-dominio-acordu.md
│  ├─ contrato-api-acordu-v1.md
│  ├─ read-side-acordu-v1.md
│  ├─ seguranca-modelo-acesso-acordu-v1.md
│  ├─ deploy-ci-acordu-v1.md
│  ├─ setup-infra-acordu.md
│  ├─ estrutura-repositorio-acordu.md
│  ├─ convencoes-codigo-acordu.md
│  └─ convencoes-commit-acordu.md
├─ src/
│  ├─ Acordu.Domain/                   # NÚCLEO — zero dependências externas
│  │  ├─ Common/                       # EntidadeBase (Id, TenantId, eventos), RaizComCliente (ClienteId), IEventoDominio,
│  │  │                                # Etiquetas (normalização, F18)
│  │  ├─ Entities/                     # Cliente, Contato, Contrato, AjusteSaldo, Solicitacao, Interacao,
│  │  │                                # EntregaFormal, LeituraEntrega (F17),
│  │  │                                # Tarefa, Projeto, Apontamento, Cronometro, RecorrenciaTarefa,
│  │  │                                # AcessoPortal, CalendarioUtil, Categoria
│  │  ├─ Enums/                        # StatusSolicitacao, StatusExterno, Prioridade, TipoContrato...
│  │  ├─ ValueObjects/                 # Duracao, DuracaoAssinada, Periodo, PoliticaSla, RelogioSla,
│  │  │                                # Solucao, ModeloTarefa, RegraRecorrencia, JanelaDiaria
│  │  ├─ Services/                     # CalculadoraSla, GeradorDeDatas
│  │  ├─ Events/                       # SolicitacaoAberta, InteracaoRegistrada, ApontamentoRegistrado...
│  │  └─ Exceptions/                   # DominioException e derivadas
│  ├─ Acordu.Application/              # CASOS DE USO — depende só do Domain
│  │  ├─ Abstractions/                 # ITenantContext, IUnitOfWork, repositórios, IArmazenamentoArquivos,
│  │  │                                # IEnviadorEmail, IGeradorProtocolo
│  │  ├─ Clientes/
│  │  │  └─ Importacao/                # importação por CSV (F21): colunas e modelos (ColunasImportacao), leitura e recusas do arquivo
│  │  │                                # (LeituraDoArquivo), a conferência das linhas (ConferenciaDeClientes, ConferenciaDeContatos, ValidacaoDaLinha), a ligação do
│  │  │                                # contato ao cliente (ClientesParaLigar), a porta das leituras
│  │  │                                # e da trava (IImportacaoClientes), a prévia e a confirmação de clientes e de contatos (com o começo e o fim
│  │  │                                # comuns em GravacaoDaImportacao) e o CSV das LinhasRecusadas
│  │  ├─ Contratos/
│  │  ├─ Solicitacoes/                 # comandos/queries + handlers (CQRS-lite)
│  │  ├─ Entregas/                     # entrega formal (F17): marcar e desmarcar (ComandosEntrega), registrar a leitura (RegistroDeLeitura), a porta da trava (IEntregasFormais) e os DTOs
│  │  ├─ Tarefas/
│  │  ├─ Projetos/
│  │  ├─ Apontamentos/
│  │  ├─ Recorrencias/
│  │  ├─ Dashboard/
│  │  ├─ Relatorios/                   # relatório de horas (F16): leitura, DTOs e a porta das somas (read side §6b)
│  │  ├─ Notificacoes/
│  │  │  └─ Canais/                    # porta de canal dos avisos ao contato, seletor pela origem e o canal de e-mail (F15c, ADR 0016 item 7)
│  │  ├─ Configuracoes/
│  │  ├─ Empresas/                     # situação da empresa: prazos e vencimento do teste (F14)
│  │  ├─ EntradaEmail/                 # entrada por e-mail (F15, ADR 0016): configuração do domínio de entrada (F15b), endereço da conversa (F15c),
│  │  │                                # destino → empresa, admissão, chave de idempotência e registro de entrada (F15d); descartes automático, laço e filtro (F15e);
│  │  │                                # limites por remetente, por empresa e por solicitação (LimitesDeEntrada, F15n)
│  │  │                                # Triagem/: leitura, descarte (F15k), conversão (F15l) e junção (F15m) da triagem pela equipe
│  │  ├─ Exemplos/                     # dados de exemplo (F14r), a semeadura da demonstração (F14s) e o demonstracao.json embutido: os dados fictícios
│  │  │                                # únicos, lidos também pelo bot do manual (apps/web/ajuda) (D13 do F14)
│  │  ├─ AreaOperacao/                 # área de operação: sessão de operação, consultas e DTOs próprios, sem tipo de negócio (ADR 0014)
│  │  ├─ Portal/                       # casos de uso e DTOs EXCLUSIVOS do portal (ADR 0002)
│  │  │  ├─ Solicitacoes/
│  │  │  └─ Extrato/
│  │  └─ Common/                       # validação, paginação, ordem das listas (OrdemDaLista), chave de nome (ChaveDeNome), erros, comportamento transversal
│  │     └─ Csv/                       # exportação CSV (F16, F19e): EscritorCsv (formato fixo, contra fórmula), Rotulos dos enums,
│  │                                   # CatalogoCsv das colunas, ExportacaoListagem (coluna, LIMIT máximo + 1, 422) e o limite
│  │                                   # (OpcoesExportacao); o catálogo de cada listagem fica na pasta dela (CsvSolicitacoes...);
│  │                                   # importação (F21a): LeitorCsv, par do escritor, e DecodificadorCsv (UTF-8 ou Windows-1252)
│  ├─ Acordu.Infrastructure/           # IMPLEMENTAÇÕES — depende de Application + Domain
│  │  ├─ Persistence/
│  │  │  ├─ AcorduDbContext.cs
│  │  │  ├─ Configurations/            # IEntityTypeConfiguration por entidade
│  │  │  ├─ Repositories/
│  │  │  ├─ Consultas/                 # SQL do read side (helper com TenantId/ClienteId obrigatórios)
│  │  │  ├─ Entregas/                  # entrega formal (F17): a trava da linha da entrega (SELECT … FOR UPDATE, ponto revisado do design D2)
│  │  │  ├─ Importacao/                # importação por CSV (F21): clientes, contatos ativos e equipe da empresa para o índice em memória, os clientes com contatos para gravar e a trava por empresa (pg_advisory_xact_lock)
│  │  │  ├─ AreaOperacao/              # consultas da área de operação (ponto revisado de IgnoreQueryFilters, ADR 0014)
│  │  │  ├─ Exemplos/                  # o que é exemplo e a remoção, no tenant do contexto (F14r)
│  │  │  ├─ Demonstracao/              # a empresa de demonstração da área: criar, restaurar, indicar (F14s)
│  │  │  ├─ EntradaEmail/              # entrada por e-mail (F15): unicidade do código de entrada (F15b), conversa da solicitação (F15c),
│  │  │  │                             # consulta global do código (ponto revisado de IgnoreQueryFilters) e registro de entrada (F15d); expurgo do registro (F15e)
│  │  │  │                             # e da triagem de 30 dias, e os itens da triagem para as ações da equipe (F15k); contagens dos limites (F15n)
│  │  │  └─ Migrations/
│  │  ├─ MultiTenancy/                 # filtros globais por TenantId e ClienteId
│  │  ├─ Armazenamento/                # object storage S3-compatível (R2) + URLs assinadas
│  │  ├─ Email/                        # Resend + outbox
│  │  │  └─ Entrada/                   # e-mail recebido: leitura do MIME (MimeKit, F15d) e o recebedor da rota de entrada
│  │  ├─ Agendamento/                  # jobs idempotentes: recorrências, fechamento automático, alertas de SLA
│  │  ├─ Operacao/                     # avisos ao Discord, ocorrências de erro (fora dos tenants, ADR 0012)
│  │  ├─ Seguranca/                    # Identity, JWT, tokens de link, lista de e-mails descartáveis (dominios-descartaveis.txt, embutida);
│  │  │                                # sessões da conta (F20a, ADR 0020): SessaoConta, fins, lista e encerramento, expurgo,
│  │  │                                # analisador próprio do navegador e do sistema (NavegadorDaSessao);
│  │  │                                # a conta em Minha conta (ServicoConta: resumo e troca de senha, F20c; troca de e-mail
│  │  │                                # com TrocaEmail, tabela global trocas_email, e EmpresasDaConta, F20d;
│  │  │                                # TravaDaConta, a ordem única de travas das transações da conta);
│  │  │                                # segundo fator (F20e, ADR 0021): Totp, CifraSegundoFator (AES-GCM), SegundoFator e
│  │  │                                # CodigoRecuperacao (tabelas globais segundos_fatores e codigos_recuperacao),
│  │  │                                # ConferenciaDoSegundoFator e ServicoSegundoFator
│  │  └─ DependencyInjection.cs
│  ├─ Acordu.Api/                      # COMPOSITION ROOT
│  │  ├─ Endpoints/                    # minimal API por feature
│  │  │  └─ Portal/                    # /api/v1/portal/*
│  │  ├─ Jobs/                         # /internal/jobs/* (Cloud Scheduler)
│  │  ├─ EntradaEmail/                 # /internal/email/entrada (Worker da entrada por e-mail, F15d)
│  │  ├─ Manutencao/                   # comandos que rodam no lugar da API, pela mesma imagem (refazer-anonimizacoes, F22c)
│  │  ├─ Middleware/                   # contexto de tenant/cliente, Problem Details
│  │  ├─ Seguranca/                    # autenticação, políticas, JWT, desafio do segundo fator, cookie do refresh, rotas /auth (com /auth/conta, F20a)
│  │  │                                # e os middlewares de segurança: barreira da operação, SessaoDaConta (sessão conferida, F20a);
│  │  │                                # LimiteDaConta (filtro de /auth/conta: escritas por conta e por IP, F20c)
│  │  ├─ Program.cs
│  │  └─ appsettings*.json
│  └─ Acordu.Worker/                   # (ADIADO) — jobs são endpoints internos da Api, disparados pelo Cloud Scheduler
├─ apps/
│  └─ web/                             # React + Vite + TypeScript (SPA)
│     ├─ bancada.html                  # entrada da bancada dos componentes, só no modo `bancada` (F19a)
│     ├─ e2e/                          # Playwright: fumaça e bancada (`bancada.e2e.ts`, projeto `bancada`); conferencias.ts (CSP e axe, F19b); dadosDaFumaca.ts (os dados do passeio, semeados pela API, F19n)
│     ├─ scripts/                      # conferir-csp.mjs (dist e dist-bancada), conferir-tamanho.mjs (F19b), conferir-nomes.mjs
│     ├─ tamanho.json                  # teto do arquivo de entrada e telas que não baixam tabela nem gráficos (F19b)
│     └─ src/
│        ├─ app/                       # rotas, providers
│        ├─ features/                  # app interno: solicitacoes, tarefas, projetos, apontamentos,
│        │                             # contratos, clientes, recorrencias, dashboard, configuracoes;
│        │                             # legal: termos e privacidade (textos/*.md versionados, F14f);
│        │                             # triagem: lista dos e-mails não identificados e a contagem da casca (F15k); detalhe em painel e as ações (F15o);
│        │                             # relatorios: relatório de horas, com a exportação CSV baixada por blob (F16f)
│        ├─ portal/                    # portal do cliente: layout, rotas e telas próprias
│        ├─ bancada/                   # bancada dos componentes: dados fixos para a tabela e os gráficos (F19a)
│        └─ shared/                    # api client, tipos gerados, formatadores, componentes;
│                                      # tabela/: invólucro `Tabela` (Table do React Aria) e graficos/: `Grafico`
│                                      # (Chart.js) com cores.ts, só por eles (ADR 0019)
├─ tests/
│  ├─ Acordu.Domain.UnitTests/
│  ├─ Acordu.Application.UnitTests/
│  ├─ Acordu.Infrastructure.IntegrationTests/   # Testcontainers (Postgres real)
│  ├─ Acordu.Api.FunctionalTests/                # WebApplicationFactory
│  ├─ Acordu.ArchitectureTests/                  # NetArchTest: camadas, relógio, filtros, DTOs do portal
│  └─ fixtures/                                  # casos lidos pelo xUnit e pelo Vitest: frases-auditoria.json (F19d),
│                                                # rotulos-listas.json (rótulos dos CSV, F19e)
├─ docker/
│  └─ api.Dockerfile                   # linux/amd64, aspnet chiseled extra (ICU + tzdata), ReadyToRun
├─ infra/
│  └─ cloudflare/
│     ├─ api-borda/                    # Worker de api.acordu.app.br: proxy para o Cloud Run + token de origem
│     ├─ vigia/                        # Worker da vigia: health a cada 5 min, queda e volta em #alertas (ADR 0012)
│     └─ email-entrada/                # Email Worker do catch-all de entrada.acordu.app.br: MIME → /internal/email/entrada (F15d, ADR 0016)
├─ scripts/
│  ├─ conferir-specs.mjs               # estrutura das specs na CI (processo.md), com conferir-specs.test.mjs
│  ├─ conferir-fabrica.test.mjs        # regras do .claude/settings.json, plugin preso numa tag e caminhos do .claude/fabrica.json
│  ├─ gerar-fluxo-bpmn.py              # gera docs/fluxo-acordu.bpmn e .svg; --conferir na CI (processo.md §1)
│  ├─ rotulos.sh                       # rótulos do backlog (processo.md §7), com rotulos.test.sh
│  ├─ testes-funcionais.sh             # um lote da suíte funcional, como a CI roda (deploy-ci §3), com testes-funcionais.test.sh
│  └─ ci-local.sh                      # o que a CI rodaria na branch (deploy-ci §3.1), com ci-local.test.sh
├─ docker-compose.dev.yml              # dev local: Postgres 17 na porta 5434 (object storage local entra no marco de anexos)
├─ Acordu.sln
├─ Directory.Build.props
├─ Directory.Packages.props
├─ global.json
├─ .editorconfig
├─ .gitignore
├─ .dockerignore
└─ README.md
```

---

## 3. Camadas e regra de dependência

```
Domain          zero dependências
   ▲
Application      → Domain
   ▲
Infrastructure   → Application, Domain
   ▲
Api / Worker     → Application, Infrastructure
```

| Camada | Responsabilidade | Conhece |
|---|---|---|
| **Domain** | Agregados, `Duracao`, máquinas de estado, `CalculadoraSla`, eventos. | Nada. |
| **Application** | Casos de uso internos e do portal, autorização por permissão, read side. | Domain. |
| **Infrastructure** | EF Core, filtros globais, SQL de consulta, object storage, e-mail, agendador, Identity. | Application, Domain. |
| **Api** | Endpoints, autenticação, middleware de contexto, DI. | Application, Infrastructure. |

---

## 4. Onde vivem os dois isolamentos (ADR 0002)

1. **Api:** middleware lê do token `TenantId`, papel, `ClienteId`, `EscopoPortal` e, em sessão de link, `SolicitacaoId`.
2. **Application:** tudo vira `ITenantContext`. Casos de uso do portal aplicam `EscopoPortal` e o escopo da sessão de link.
3. **Infrastructure:** `AcorduDbContext` aplica filtro global por `TenantId` sempre e por `ClienteId` quando o contexto é de Cliente. O helper de SQL exige os mesmos parâmetros.

Testes obrigatórios nos níveis de integração **e** API: cross-tenant (RNF-SEG-01) e cross-cliente (RNF-SEG-02), além de "nenhum item interno no portal" (RNF-SEG-03).

---

## 5. Projetos de teste

| Projeto | Foco | Ferramentas |
|---|---|---|
| `Domain.UnitTests` | `Duracao`, máquinas de estado, `CalculadoraSla`, `GeradorDeDatas`, invariantes. | xUnit + AwesomeAssertions |
| `Application.UnitTests` | Casos de uso com fakes; regras entre agregados (primeira resposta, retomada, limiares). | xUnit + AwesomeAssertions + `FakeTimeProvider` |
| `Infrastructure.IntegrationTests` | Migrations, filtros globais, SQL de consumo/semelhantes, protocolo sequencial, idempotência do agendador. | Testcontainers (Postgres) |
| `Api.FunctionalTests` | Endpoints, autorização, isolamento ponta a ponta, portal sem campos internos. | WebApplicationFactory |
| `ArchitectureTests` | Regras de camadas e proibições (ver convenções §5). | NetArchTest |

---

## 6. Frontend

- `apps/web`: uma SPA com **duas áreas**: app interno (`features/`) e portal (`portal/`, rota `/portal`, layout mobile-first).
- **(F14m)** `src/areaOperacao`: área de operação (rota `/operacao`, rotas em `src/routes/operacao`, ADR 0014), carregada sob demanda, com cliente próprio (`areaOperacao/api.ts`) e a sessão de operação em `shared/sessao/sessaoOperacao.ts`. Não importa `features/` nem é importada por elas (convenções §4). Telas: empresas e liberação de documento (F14m), convites (`/operacao/convites` e `/operacao/convites/{id}`) e lista de espera (`/operacao/lista-espera`) (F14q), empresa de demonstração (`/operacao/demonstracao`, F14s), segundo fator de uma conta (`/operacao/segundo-fator`, F20h).
- **(F19a, ADR 0019)** `shared/tabela` (`Tabela`, sobre o `Table` do React Aria) e `shared/graficos` (`Grafico` e `cores.ts`, sobre o Chart.js) são os únicos lugares que importam essas peças; o build os põe nos arquivos `tabela` e `graficos`, baixados só pela tela que os usa, nunca pela entrada, pelo portal ou pela área de operação. A bancada (`bancada.html`, `src/bancada/`) é uma entrada própria do Vite, construída só no modo `bancada` (`pnpm bancada:build`, pasta `dist-bancada`, fora do Git) e servida com a CSP de produção para o projeto `bancada` do Playwright. **(F19b)** `apps/web/tamanho.json` guarda o teto do arquivo de entrada e as rotas que não podem alcançar a tabela nem os gráficos; `scripts/conferir-tamanho.mjs` (`pnpm tamanho:conferir`) o confere sobre o manifesto do build (`build.manifest`, `dist/.vite/manifest.json`). O lint (`eslint.config.js`) barra o `chart.js` fora de `shared/graficos`, os componentes de tabela do React Aria fora de `shared/tabela` (a bancada pode os dois) e os invólucros no portal, na área de operação e na entrada (`main.tsx`, `app/`, `routes/__root.tsx`). **(F19g)** `shared/listagens/ordem.ts` lê e converte o `?ordem=` das listagens (endereço ↔ coluna da tabela); fica fora de `shared/tabela` porque o `validateSearch` das rotas o usa, e o que a rota importa fora do componente vai para a entrada. Os testes de "todas as listagens trocadas" ficam em `src/testes/listagensTrocadas.test.tsx`, parametrizados por `LISTAGENS_TROCADAS` (`src/testes/listagensTrocadas.ts`, com a API simulada que filtra, ordena e pagina); cada PR de tela acrescenta a sua listagem. **(F19h)** `shared/tabela/colunasEscolhidas.ts` (a escolha de colunas no navegador) e `shared/tabela/exportacao.ts` ("Exportar CSV": nome do arquivo, download e avisos) ficam no arquivo `tabela`, junto com o invólucro; a chamada à rota `.csv` fica no `consultas.ts` da tela (`exportar<Listagem>`). `src/testes/rotulosListas.test.ts` confere os rótulos da tela contra `tests/fixtures/rotulos-listas.json`, a mesma fixture do xUnit. **(F19k)** O Panorama é a primeira tela com gráficos: carrega o `Grafico` com `lazy()`, e o arquivo `graficos` passa a existir no build de produção, baixado só por ela. `src/testes/chartjsFalso.ts` é o Chart.js dos testes de tela (o jsdom não desenha em `<canvas>`), ligado pelo `src/testes/preparar.ts`. **(F19m)** A página do contrato carrega a evolução do consumo (`features/contratos/EvolucaoConsumo.tsx`, que importa o `Grafico`) com `lazy()`; a régua do mês saiu para `features/contratos/Regua.tsx`, para a ficha do cliente usá-la sem alcançar a página do contrato (a ficha, `src/routes/_app/clientes/$id.tsx`, entrou em `semGraficos` do `tamanho.json`).
- Tipos gerados do OpenAPI em `shared/api/interno.d.ts` e `shared/api/portal.d.ts`, a partir de `openapi/*.json` na raiz (contrato versionado, convenções §4); o portal consome só os tipos das rotas `/portal`. A área de operação tem o seu `openapi/operacao.json` (F14k), com os tipos em `shared/api/operacao.d.ts` (F14m), usados só por `src/areaOperacao`.
- **(F1)** pnpm, `pnpm dev` (proxy de `/api` para a API em `http://localhost:5080`), `pnpm test`, `pnpm build`. Rotas por arquivo em `src/routes`.
- **(F14q)** Cadastro controlado nas telas de acesso (`features/sessao`, rotas em `src/routes/_acesso/cadastro/`): `/cadastro` (`TelaCadastro`, cadastro ou lista de espera pelo modo da API) e `/cadastro/convite/{token}` (o token sai da URL para `/cadastro/convite`, `CadastroPorConvite`).
- **(F16f)** `features/relatorios`: a tela "Relatório de horas" (rota `src/routes/_app/relatorios/horas.tsx`, `/relatorios/horas` com período, agrupamento e filtros no endereço) e o download do CSV (`baixarRelatorioHorasCsv`, convenções §4). Só da equipe: o portal não tem relatório.
- **(F20b)** `features/conta`: Minha conta. `TelaConta` (rota `src/routes/_app/conta.tsx`, `/conta`, da equipe) e `ContaPortal` (rota `src/routes/portal/_contato/conta.tsx`, `/portal/conta`, no menu do contato com conta; D13 do F20) usam as mesmas seções da conta: `TrocaDeSenha` (F20c, sobre `senha.ts`, que chama `POST /auth/conta/senha`) e `SessoesAbertas` (lista e encerramentos, sobre `sessoes.ts`, que chama `/auth/conta/sessoes`). **(F20d)** Só na `TelaConta`: `TrocaDeEmail` ("E-mail da conta", sobre `email.ts`, que lê `GET /auth/conta` e chama `/auth/conta/email/*`). As páginas públicas dos links da troca (`LinksDaTrocaDeEmail`) ficam em `src/routes/_acesso/conta/email/`: `/conta/email/{token}` (o token sai da URL para `/conta/email`, confirmação) e `/conta/email/nao-fui-eu/{token}` (para `/conta/email/nao-fui-eu`, cancelamento pelo aviso), as duas com um clique antes do `POST`. **(F20g)** `SegundoFator` (ligar, gerar códigos e desligar, na `TelaConta` e na `ContaPortal`, sobre `rotasSegundoFator.ts`, que chama `/auth/conta/segundo-fator/*`) e `QrCode`, o único que importa o `uqr`, carregado com `lazy()` só no passo do QR. O campo do código fica em `shared/ui/CampoCodigo` (com `shared/ui/errosNoFormulario`: foco no campo recusado e quando mostrar o código; e `shared/ui/useEnvioUnico`: um envio por vez), usado também pela etapa do código do login (`features/sessao/FormularioEntrar`) e pelos dois aceites de convite. `shared/app/baixarArquivo` é o download de `blob` das listagens e dos códigos.
- **(F21f)** `features/clientes/importacao`: a importação por CSV (rota `src/routes/_app/clientes/importar.tsx`, `/clientes/importar`, aberta por "Importar" na lista). `TelaImportacao` (escolha, modelo, arquivo, prévia, confirmação e resultado), `LinhasDoArquivo` (a tabela com o filtro de situação), `consultas.ts` (chama `/importacoes/*`) e `textos.ts` (totais e mensagens de erro).
- **(F14f)** `features/legal`: os textos legais em Markdown (`textos/termos.md`, `textos/privacidade.md`) com a versão na constante `versoes.ts` (convenções §4), e as páginas públicas `/termos` e `/privacidade` (rotas `src/routes/termos.tsx` e `privacidade.tsx`, fora das guardas de sessão).
- Separar em dois apps só se o bundle do portal ficar pesado para o cliente final — medir antes.

---

## 7. Infra e deploy

- Nada é compartilhado com outros produtos (ADR 0010). A API vai como imagem para o Cloud Run; o SPA, como estático para o Cloudflare Pages; a borda da API, como Worker.
- O SPA chama a API em `VITE_URL_API` (`https://api.acordu.app.br` em produção; vazio em dev, com o proxy do Vite).
- Jobs agendados ficam em `Infrastructure/Agendamento` e são expostos pela Api em `/internal/jobs/*`; o disparo é o Cloud Scheduler.
- A entrada por e-mail (F15d, ADR 0016) chega pelo Cloudflare Email Routing ao Worker `infra/cloudflare/email-entrada`, que chama `/internal/email/entrada` (Api `EntradaEmail/`, Infrastructure `Email/Entrada`). O MimeKit (`MimeKit.Core`, em `Directory.Packages.props`) é biblioteca de protocolo, não SDK de provedor (ADR 0010 §10).
- Detalhes: `deploy-ci-acordu-v1.md` e `setup-infra-acordu.md`.

---

## 8. Documentação

- `docs/ers/`, `docs/adr/` e os demais em `docs/`.
- **Estratégia de produto e cronograma** também ficam em `docs/`. Contêm estratégia de negócio: revisar (ou remover do histórico) antes de qualquer abertura pública do repositório.

> **Regra de manutenção:** decisão de arquitetura → ADR; convenção de código → `convencoes-codigo-acordu.md`, no mesmo turno em que é decidida.

---

## 9. Ordem de criação

1. **Esqueleto:** arquivos de raiz, `Acordu.sln`, projetos vazios compilando, `ArchitectureTests` já com as regras, `ci.yml`.
2. **Domain:** `Duracao`, `Periodo`, `CalendarioUtil` + `CalculadoraSla` (maior risco, primeiro), `Solicitacao` e máquina de estados, `Contrato`, `Tarefa`, `Apontamento`, `RecorrenciaTarefa` + `GeradorDeDatas`. Cada um com testes.
3. **Infrastructure base:** `AcorduDbContext`, migrations, filtros por tenant **e por cliente**, testes de isolamento (Testcontainers).
4. **Api + auth:** Identity/JWT (ADR 0001), contexto de tenant/cliente, endpoints de clientes, contratos e solicitações, testes funcionais.
5. **Esqueleto andante no ar:** criar solicitação interna → tarefa → apontamento → ver consumo; deploy no Cloud Run.
6. **Portal:** convite de contato, rotas `/portal`, extrato, aprovação, link sem senha.
7. **Restante do v1:** recorrências + agendador, notificações por e-mail (outbox), dashboard, semelhantes.
8. **Hardening:** `deploy.yml` completo, backup, alertas no Discord.

Regra de ouro: cada camada nasce com seus testes, de dentro para fora; os dois isolamentos são testados assim que a Infrastructure existe.
