# Spec — F19: listagens com ordenação, filtro por coluna, colunas e exportação; Panorama e consumo do contrato em gráficos

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Aprovada |
| **Data** | 17/12/2026 |
| **Requisitos** | RF-LIS-01 a RF-LIS-04, RF-DAS-06, RF-CTR-08, RNF-ACE-01, RNF-SEG-12 e RNF-DES-04 (novos, 17/12); RF-DAS-03, RF-DAS-04, RF-CTR-05, RF-CTR-06, RF-CLI-06, RF-CLI-07, RF-REC-06, RF-REL-02, RF-USR-03, RF-EMP-02, RNF-SEG-01, RNF-SEG-02, RNF-SEG-03, RNF-SEG-05, RNF-SEG-09, RNF-DES-01, RNF-LOC-01, RNF-AUD-01 (já existentes, tocados) |
| **ADRs** | 0001, 0002, 0009, 0015, 0017; 0019 (tabela com o `Table` do React Aria e gráficos com o Chart.js) |
| **Issue** | #185 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

Quem usa o app da equipe ordena e filtra cada listagem pelos cabeçalhos das colunas, escolhe as colunas que quer ver e leva a lista para uma planilha (CSV); e lê o Panorama e o consumo do contrato em gráficos. Tudo com o mesmo visual de hoje, sem afrouxar a CSP de produção, sem pesar no carregamento do app e usável só pelo teclado e com leitor de tela.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Listagens trocadas**: a fila de solicitações (`/solicitacoes`), a lista de clientes (`/clientes`), de contratos (`/contratos`), de projetos (`/projetos`), de recorrências (`/recorrencias`) e a auditoria (Configurações › Auditoria). As demais listas ficam como estão (seção 3).
- **Lista inteira**: todas as linhas que passam na visão (aba) e nos filtros da lista, em todas as páginas, como a API devolve hoje paginada (contrato §1: 50 por página). Ordenar e filtrar valem para a lista inteira, nunca só para a página que está na tela (pergunta 1).
- **Ordem padrão**: a de hoje. Fila: aberta mais recente primeiro (`-abertaEm`); clientes: nome; contratos: nome do cliente, depois o início da vigência mais recente; projetos: nome; recorrências: situação, depois a próxima data; auditoria: mais recente primeiro.
- **Colunas ordenáveis e filtros por coluna**: os da pergunta 2 (tabela da recomendação). Os filtros que não têm coluna (a busca, as visões ou abas, "Mostrar inativos", categoria, "Entrega não lida", o "Histórico deste item" da auditoria) continuam acima da tabela.
- **Colunas escolhidas**: as colunas que a pessoa mostra ou esconde em cada listagem. A coluna que identifica a linha (a solicitação, o nome do cliente, o cliente do contrato, o projeto, a tarefa da recorrência, o "O que" da auditoria) não se esconde. Padrão: as colunas de hoje. A escolha é da pessoa, não vai para o endereço e fica no navegador (pergunta 3).
- **Exportar**: o botão "Exportar CSV" de cada listagem trocada. O arquivo traz a lista inteira, na ordem escolhida, com as colunas visíveis, no formato do CSV do relatório de horas (RF-REL-02: UTF-8 com BOM, separador `;`, fórmula neutralizada), até o limite da pergunta 4.
- **Gráficos**: os do Panorama (bloco "Horas no período" e "Contratos este mês") e o da evolução do consumo na página do contrato (perguntas 5 e 6).
- **Alternativa em texto**: os mesmos números do gráfico em texto que o leitor de tela lê e o teclado alcança (lista ou tabela), além do nome do gráfico.
- **CSP de produção**: a política do `apps/web/public/_headers` (segurança §9): `style-src 'self'` com hashes, sem `'unsafe-inline'`.
- **Visual de hoje**: os tokens de `shared/tema/tokens.css` (cores, fontes, raio, bordas), nos temas claro e escuro e nos três couros (convenções, Tema).
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- Ordenar, filtrar, escolher colunas e exportar só leem: não há `If-Match` nem `409` neste marco. "Pergunta N" aponta para a seção 4; enquanto o G2 não decide, os cenários seguem a recomendação. Componentes, rotas, nomes de parâmetro, onde o CSV é montado e a divisão em PRs ficam para o design.

### Ordenação (todas as listagens trocadas; F19g; F19-06, F19-08 e F19-09 no F19c; F19-05 no F19i)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-01 | listagem com mais de uma página | a pessoa ativa o cabeçalho de uma coluna ordenável | a lista inteira passa a vir naquela ordem, a partir da página 1; a primeira linha é a primeira da lista inteira, não só da página que estava na tela | — |
| F19-02 | listagem ordenada por uma coluna, em ordem crescente | ativa o mesmo cabeçalho de novo | a ordem inverte; ativado uma terceira vez, volta à ordem padrão | — |
| F19-03 | listagem ordenada | olha o cabeçalho | a coluna da ordem mostra a direção (crescente ou decrescente) por um sinal que não depende só de cor; as colunas não ordenáveis não têm controle de ordem | — |
| F19-04 | listagem ordenada por uma coluna | recarrega a página, ou abre o mesmo endereço em outra aba | vê a mesma ordem: a ordem fica no endereço, como os filtros e a página (convenções, "filtros e página das listas vão no endereço"); a ordem padrão fica fora do endereço | — |
| F19-05 | endereço da fila salvo antes do F19, com `?ordem=prioridade` (ou outra ordem que a fila já aceitava) | a pessoa o abre | a fila vem na mesma ordem de antes, com o cabeçalho da coluna marcado | — |
| F19-06 | muitas linhas com o mesmo valor na coluna da ordem (ex.: várias solicitações com a mesma prioridade) | a pessoa percorre todas as páginas | cada linha aparece uma vez só: nenhuma se repete nem some entre páginas (o empate segue a ordem padrão e, por fim, o Id) | `Api.FunctionalTests/OrdemDasListagensTests.Listar_LinhasEmpatadasEmTodasAsOrdens_CadaLinhaUmaVezEntreAsPaginas` (`[Theory]` com as seis listagens trocadas, cada ordem aceita nos dois sentidos e a padrão, sete linhas empatadas, páginas de 2: nenhuma repete nem some, e o empate total vai pelo Id); `Api.FunctionalTests/OrdemDasListagensTests.Listar_ProjetosPorPrazo_SemPrazoNoFimNosDoisSentidos` |
| F19-07 | endereço com uma ordem que a listagem não conhece (`?ordem=xyz`) | a pessoa o abre | a listagem vem na ordem padrão e a API não recebe o valor desconhecido (como o F16-53) | — |
| F19-08 | chamada à API de uma listagem com uma ordem que ela não aceita | a API responde | `400 validacao` com o erro em `errors.ordem`, como o `GET /solicitacoes` hoje | `Api.FunctionalTests/OrdemDasListagensTests.Listar_OrdemQueAListaNaoAceita_400ValidacaoEmErrorsOrdem` (`[Theory]` com as seis rotas); `Application.UnitTests/Common/OrdemDaListaTests.Ler_CampoQueAListaNaoAceita_ErroEmOrdemComAListaAceita`; `Application.UnitTests/Common/OrdemDaListaTests.Ler_Desconhecida_MensagemComTodasAsOrdensDaLista` |
| F19-09 | empresa com ~50 mil solicitações, ~200 mil apontamentos e os clientes, contratos, projetos, recorrências e registros de auditoria proporcionais | cada listagem é pedida em cada ordem que aceita, com e sem filtro, e o tempo de resposta é medido | o resultado é a medida registrada: o p95 de cada listagem em cada ordem, com e sem filtro, anotado com a massa descrita, e cada p95 abaixo de 800 ms (RNF-DES-01) | `IntegrationTests/DesempenhoOrdemListagensTests.ListarAsync_CadaListagemEmCadaOrdemComESemFiltro_P95AbaixoDe800ms` (categoria `Desempenho`, à mão; D9), rodado em 18/12/2026 na sessão na nuvem (Linux, 4 vCPU Intel Xeon 2,1 GHz, 15 GB, Postgres 17 em Testcontainers; a empresa com 50 mil solicitações, 200 mil apontamentos, 600 clientes e contratos, 1.000 projetos, 150 recorrências e 200 mil registros de auditoria, mais duas empresas com metade e um décimo disso; primeira página de 50, 20 medições depois de 2 de aquecimento, na consulta da lista). p95, sem filtro / com filtro, pior ordem de cada lista: solicitações 51 ms (`-prioridade`) / 17 ms (status em aberto e prioridade); clientes 4 / 4 ms (etiqueta e responsável); contratos 6 / 4 ms (cliente); projetos 6 / 4 ms (cliente); recorrências 7 / 5 ms (cliente); auditoria 23 ms (`ocorridoEm`) / 17 ms (período, ação e pessoa). Todas as 56 medidas abaixo de 800 ms; nenhum índice novo |

### Filtro por coluna (todas as listagens trocadas; F19g; F19-12, F19-16 e F19-17 no F19i)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-10 | listagem com mais de uma página | a pessoa aplica o filtro de uma coluna pelo cabeçalho | a lista inteira é filtrada, a partir da página 1; o total e a paginação ("Página 1 de N · T no total") são os do filtro | — |
| F19-11 | filtro aplicado numa coluna | a pessoa olha o cabeçalho | a coluna mostra que está filtrada por um sinal que não depende só de cor, e "Limpar filtros" aparece | — |
| F19-12 | filtros aplicados | recarrega, ou abre o mesmo endereço em outra aba | vê os mesmos filtros e o mesmo resultado; endereços de filtro salvos antes do F19 (ex.: `/solicitacoes?responsavel=ninguem`, `/clientes?etiqueta=Varejo`) continuam abrindo a lista filtrada | — |
| F19-13 | filtro aplicado numa coluna | a pessoa esconde essa coluna | o filtro continua valendo e a tela diz que há filtro ativo numa coluna escondida; "Limpar filtros" o tira | — |
| F19-14 | filtros de coluna e de fora da tabela (busca, categoria) aplicados | a pessoa usa "Limpar filtros" | todos os filtros saem; a visão ou aba e a ordem ficam, como hoje na fila | — |
| F19-15 | filtros que nenhuma linha atende | a pessoa aplica | vê o estado vazio de hoje para filtros ("Nenhuma solicitação com esses filtros", "Nenhum cliente encontrado"…), com o cabeçalho e os filtros à vista para desfazer | — |
| F19-16 | pessoa sem `cliente.ver` | abre a fila, contratos, projetos ou recorrências | o filtro de cliente não aparece, como hoje; o resto filtra normalmente | — |
| F19-17 | endereço com um filtro de valor desconhecido (ex.: `?prioridade=xyz`, `?sla=nada`) | a pessoa o abre | o valor vira o padrão (sem filtro) e não chega à API | — |

### Colunas escolhidas pela pessoa (todas as listagens trocadas; pergunta 3; F19h)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-18 | pessoa que nunca escolheu colunas | abre uma listagem trocada | vê as colunas de hoje, na ordem de hoje | — |
| F19-19 | listagem aberta | a pessoa abre "Colunas" e esconde uma coluna | a coluna some da tabela; o endereço não muda | — |
| F19-20 | coluna escondida | a pessoa recarrega a página, sai e volta, ou fecha e abre o navegador | a coluna continua escondida naquela listagem e só nela | — |
| F19-21 | "Colunas" aberto | a pessoa tenta esconder a coluna que identifica a linha | não consegue: ela aparece marcada e travada, com o motivo | — |
| F19-22 | colunas escolhidas | a pessoa usa "Restaurar colunas" | volta às colunas padrão daquela listagem | — |
| F19-23 | pessoa A escondeu colunas num navegador | a pessoa B entra no mesmo navegador | B vê as colunas padrão (ou as que ela mesma escolheu); a escolha de A não passa para B | — |
| F19-24 | coluna escondida num navegador | a mesma pessoa entra em outro aparelho | vê as colunas padrão (a escolha fica no navegador, pergunta 3) | — |
| F19-25 | escolha guardada com uma coluna que deixou de existir numa versão nova | a pessoa abre a listagem | a listagem abre com as colunas válidas da escolha; a coluna que não existe é ignorada, e coluna nova aparece | — |
| F19-26 | tela estreita (celular, 375 px) | a pessoa abre uma listagem trocada | a coluna de identificação e as colunas visíveis aparecem legíveis; se não couberem, a tabela rola na horizontal dentro da própria caixa e a página não rola de lado (pergunta 8) | — |

### Exportação CSV (todas as listagens trocadas; pergunta 4; F19e: F19-29 a F19-31, F19-34, F19-38, F19-39, F19-102 e F19-103; F19f: F19-27, F19-28, F19-32 e F19-36; F19h: F19-33, F19-35 e F19-37)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-27 | listagem com filtros, ordem escolhida e mais de uma página | a pessoa usa "Exportar CSV" | o arquivo traz todas as linhas da lista inteira com os mesmos filtros, na mesma ordem da tela, e não só a página que está na tela | `Api.FunctionalTests/ExportacaoSeisListagensTests.Exportar_ListaComFiltroOrdemEVariasPaginas_TodasAsLinhasNaOrdemDasPaginasDaLista` (`[Theory]` nas seis rotas: cinco linhas no filtro e uma fora, a lista JSON em três páginas de 2 contra o arquivo, nos mesmos filtros e ordem) |
| F19-28 | colunas escondidas | exporta | cada coluna visível sai no arquivo como um ou mais campos, sempre os mesmos para aquela coluna, juntos e na ordem das colunas na tela; cada campo tem cabeçalho próprio, derivado do rótulo da coluna, e dois campos nunca têm o mesmo cabeçalho (ex.: a coluna "Solicitação" sai nos campos "Solicitação", "Cliente" e "Origem"); nenhum campo de coluna escondida sai | `Api.FunctionalTests/ExportacaoSeisListagensTests.Exportar_ColunasEscondidas_SoOsCamposDasVisiveisComOsCabecalhosDoCatalogo` (`[Theory]` nas seis rotas: cabeçalhos com todas as colunas iguais aos do design §1.2 e sem repetir; com colunas escondidas, só os campos das visíveis, juntos, na ordem e com os mesmos valores); `Application.UnitTests/Projetos/CsvProjetosTests`, `Recorrencias/CsvRecorrenciasTests` e `Auditoria/CsvAuditoriaTests.Catalogo_TodasAsColunas_CabecalhosDoDesignSemRepetir` (e os do F19e para as outras três) |
| F19-29 | qualquer listagem | exporta e abre no Excel em português | os acentos aparecem certos e cada campo cai na sua coluna: UTF-8 com BOM, separador `;`, como o CSV do relatório de horas (F16-47) | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_CadaListagem_Utf8ComBomPontoEVirgulaENomeComAData` (`[Theory]` nas três rotas: BOM, `;`, `\r\n`, cabeçalho, nome e `no-store`); `Application.UnitTests/Common/Csv/ExportacaoListagemTests.ExportarAsync_ListaVazia_SoOCabecalhoComBomENomeComADataNoFuso` |
| F19-30 | nome, título ou etiqueta que começa por `=`, `+`, `-` ou `@`, ou que tem `;`, aspas ou quebra de linha | exporta e abre numa planilha | a célula mostra o texto, nenhuma fórmula é executada e as colunas das linhas seguintes não se deslocam (como F16-48 e F16-49) | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_TextosComFormulaSeparadorAspasEQuebra_NeutralizadosECitados` (título, cliente, razão social, pessoa e etiqueta nas três rotas); `Application.UnitTests/Clientes/CsvClientesTests.Escrever_EtiquetaComFormula_ApostrofoNaFrente` |
| F19-31 | linhas com datas, instantes e tempos | exporta | as datas e os instantes saem no fuso da empresa (RNF-LOC-01), como na tela; os tempos (franquia, estimativa) saem em minutos inteiros e em `hh:mm`, como no F16-46; os rótulos (status, prioridade, tipo, situação) saem em texto, como na tela | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_DatasInstantesTemposERotulos_NoFusoEmMinutosEHorasEEmTexto`; `Application.UnitTests/Common/Csv/RotulosTests` (contra `tests/fixtures/rotulos-listas.json`), `FormatoCsvTests`, `Solicitacoes/CsvSolicitacoesTests`, `Contratos/CsvContratosTests` |
| F19-32 | marcas da linha que a tela mostra fora de coluna própria (cliente "inativo" ou "exemplo"; projeto atrasado; recorrência por etiqueta com a quantidade de clientes e o aviso de alvo vazio; origem da solicitação; situação do prazo do SLA) | exporta | cada marca sai em texto num campo próprio da coluna em que a tela a mostra (F19-28; ex.: "Inativo" e "Exemplo" com Sim ou Não; a situação do prazo como "Em risco", "Pausado"), sem depender de cor nem de ícone | `Api.FunctionalTests/ExportacaoSeisListagensTests.Exportar_MarcasDaLinha_EmTextoNoCampoDaColunaSemCorNemIcone` (cliente inativo e de exemplo, origem "E-mail", "Pausado", projeto atrasado, recorrência por etiqueta com clientes no alvo, "Alvo vazio" e "O de cada cliente"); `Application.UnitTests/Projetos/CsvProjetosTests.Escrever_PrazoESituacao_AtrasadoEmSimOuNao` e `ExportarAsync_PrazoOntemNoFusoMasHojeEmUtc_AtrasadoPeloDiaDaEmpresa`, `Recorrencias/CsvRecorrenciasTests.Escrever_PorEtiqueta_EtiquetaQuantidadeEAlvoVazio` |
| F19-33 | exportação feita em 17/12/2026 | o arquivo é baixado | o nome é `<listagem>-2026-12-17.csv` (ex.: `solicitacoes-2026-12-17.csv`, `auditoria-2026-12-17.csv`), com a data de hoje no fuso da empresa; nem o nome nem o conteúdo trazem o nome do fornecedor (ADR 0017) | — |
| F19-34 | listagem vazia (nenhuma linha nos filtros) | exporta | baixa um arquivo só com o cabeçalho; o botão não some | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_ListaVaziaNosFiltros_SoOCabecalho` (`[Theory]` nas três rotas); `Application.UnitTests/Common/Csv/CatalogoCsvTests.Escrever_SemLinhas_SoOCabecalho` |
| F19-35 | lista inteira acima do limite da exportação (pergunta 4: 10.000 linhas) | a pessoa usa "Exportar CSV" | nenhum arquivo; a tela avisa que a lista passou do limite e pede para filtrar | — |
| F19-36 | lista inteira no limite (10.000 linhas) de cada listagem, na massa do F19-09 | exporta, e o tempo até o arquivo completo é medido | o resultado é a medida registrada: o tempo de cada listagem, anotado com a massa descrita, até 10 s, com o arquivo completo (o cabeçalho e as 10.000 linhas) (pergunta 4) | `IntegrationTests/DesempenhoExportacaoListagensTests.ExportarAsync_CadaListagemNoLimiteDe10MilLinhas_ArquivoCompletoEmAte10s` (categoria `Desempenho`, à mão; D9), rodado em 20/12/2026 na sessão na nuvem (Linux, 4 vCPU Intel Xeon 2,1 GHz, 15 GB, Postgres 17 em Testcontainers): no banco com a massa do F19-09 (as três empresas), uma empresa com exatamente 10.000 linhas em cada listagem (10.000 solicitações, clientes, contratos, projetos, recorrências e registros da trilha, 200 mil apontamentos, 20 pessoas); a exportação inteira pela `ExportacaoListagem` com as consultas reais (leitura, leituras auxiliares e o arquivo com todas as colunas), cinco vezes depois de um aquecimento. Pior / mediana até o arquivo completo (cabeçalho e 10.000 linhas): solicitações 248 / 172 ms; clientes 104 / 88 ms; contratos 286 / 181 ms; projetos 89 / 51 ms; recorrências 169 / 102 ms; auditoria 81 / 61 ms. Todas abaixo de 10 s; sem o HTTP (medido na Application com a Infrastructure) |
| F19-37 | falha ao montar o arquivo (rede, erro da API) | a pessoa exporta | avisa o erro como nas demais telas; nenhum arquivo parcial é baixado | — |
| F19-38 | empresa só leitura | alguém que vê a listagem exporta | exporta normalmente: é leitura (RF-EMP-02, como F16-42) | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_EmpresaSoLeitura_ExportaNormalmente` (VENCIDA e CANCELADA, Dono e Leitor, nas três rotas) |
| F19-39 | lista mudou entre a tela e a exportação (outra pessoa criou ou resolveu algo) | exporta | o arquivo traz o estado do momento da exportação, com os mesmos filtros e ordem | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_ListaMudouDepoisDaTela_EstadoDoMomentoNosMesmosFiltrosEOrdem`; `Application.UnitTests/Common/Csv/ExportacaoListagemTests.ExportarAsync_NoLimite_UmaLeituraDoMaximoMaisUmSemTotalETodasAsLinhas` (uma leitura, sem `COUNT`) |
| F19-102 | pedido de exportação com uma coluna que a listagem não tem (ex.: `coluna=xyz`), sozinha ou junto de colunas válidas | a API recebe | `400` com o erro em `errors.coluna`, que diz as colunas aceitas; nenhum arquivo | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_ColunaDesconhecida_400EmErrorsColunaComAsAceitasSemArquivo` (`[Theory]` nas três rotas, sozinha e com válidas); `Application.UnitTests/Common/Csv/CatalogoCsvTests.Escolher_ColunaDesconhecidaSozinhaOuComValidas_ErroEmColunaComAsAceitas`, `ExportacaoListagemTests.ExportarAsync_ColunaDesconhecida_RecusaSemLer` |
| F19-103 | pedido de exportação direto à API, com a lista inteira acima do limite (10.001 linhas ou mais) | a API recebe | `422` com o limite (10.000) e a mensagem que pede para filtrar; nenhum arquivo, nem parcial (o F19-35 é o mesmo caso visto na tela) | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_ListaAcimaDoLimite_422ComOLimiteSemArquivo` e `Exportar_ListaNoLimite_ArquivoComTodasAsLinhas` (`[Theory]` nas três rotas, com `Exportacao:MaximoLinhas` = 2); `Application.UnitTests/Common/Csv/OpcoesExportacaoTests.Mensagem_LimitePadrao_PedeParaFiltrar` (10.000 e a mensagem), `ExportacaoListagemTests.ExportarAsync_AcimaDoLimite_RecusaComOLimiteSemArquivo` |

### Permissão, isolamento e portal (todas as listagens trocadas; F19f; F19-44 no F19c; F19-47 no F19e; F19-48 no F19h; F19-40 e F19-46 no F19j)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-40 | pessoa sem a permissão de ver a listagem (`solicitacao.ver`, `cliente.ver`, `contrato.ver`, `projeto.ver`, `recorrencia.ver`, `auditoria.ver`) | abre o menu | o item não aparece, como hoje | — |
| F19-41 | pessoa sem a permissão de ver a listagem | pede a lista, em qualquer ordem e filtro, ou a exportação | `403 sem-permissao` e nenhum arquivo (RNF-SEG-05) | `Api.FunctionalTests/ExportacaoSeisListagensTests.ListarEExportar_SemAPermissaoDaListagem_403SemPermissaoSemArquivo` (`[Theory]` nas seis: papel com as outras cinco permissões; a lista sem e com ordem, filtro e página, e o `.csv` com e sem ordem e filtro → `403 sem-permissao` sem `Content-Disposition`; as outras cinco exportações continuam liberadas) |
| F19-42 | Membro e Leitor (papéis padrão, sem `auditoria.ver`) | chamam a auditoria ou a exportação dela | `403`; a seção Auditoria não aparece nas Configurações | `Api.FunctionalTests/ExportacaoSeisListagensTests.ListarEExportarAuditoria_MembroOuLeitor_403` (Membro e Leitor, lista e `.csv`); a seção fora do menu: `apps/web/src/features/configuracoes/configuracoes.test.tsx` "abre a primeira seção do papel e o menu só mostra as permitidas" (de antes do F19) |
| F19-43 | empresas A e B, uma pessoa com vínculo nas duas | lista, ordena, filtra e exporta em A | nenhuma linha, nome, etiqueta ou valor de B aparece na tela nem no arquivo; o filtro com o Id de um cliente ou de uma pessoa de B não traz nada de B (RNF-SEG-01) | `Api.FunctionalTests/ExportacaoSeisListagensTests.ListarEExportar_PessoaNasDuasEmpresas_NadaDaOutraEmpresa` (`[Theory]` nas seis: o Dono de B com vínculo em A, em A; lista e `.csv` sem filtro e com ordem não trazem nome, etiqueta nem Id de B; com o Id de um cliente, de uma pessoa, de um contrato, a etiqueta e a busca de B, nenhuma linha e só o cabeçalho); a tela no F19g a F19j |
| F19-44 | ordenação por uma coluna de texto (nome do cliente, responsável) | ordena em A | a ordem só considera as linhas de A; a posição de uma linha não depende do que existe em B | `Api.FunctionalTests/OrdemDasListagensTests.Listar_OrdemPorTextoComOutraEmpresa_SoAsLinhasDaEmpresaNaMesmaPosicao` (`[Theory]`: clientes por `nome`, contratos por `clienteNome` e projetos por `nome`, nos dois sentidos, com nomes da empresa B entre os de A; as posições em A são as mesmas antes e depois de B existir, e nada de B aparece) |
| F19-45 | contato do portal, com conta ou numa sessão de link | chama qualquer listagem trocada ou a exportação | `403`, como em toda rota interna (contrato §1); nada é lido | `Api.FunctionalTests/ExportacaoSeisListagensTests.ListarEExportar_ContatoDoPortal_403EmTodasSemArquivo` (`[Theory]` conta e sessão de link: as seis listas e as seis exportações, com e sem filtro → `403` sem arquivo e sem dado) |
| F19-46 | contato do portal | usa o portal | as listas e o extrato do portal ficam como estão, sem ordenação por coluna, escolha de colunas nem exportação, e sem item interno (RNF-SEG-03) | — |
| F19-47 | pessoa com `solicitacao.ver` e sem `cliente.ver` (papel customizado) | exporta a fila | o arquivo traz as mesmas colunas e os mesmos dados que a tela mostra a ela, nada além do que a API já lhe devolve na lista | `Api.FunctionalTests/ExportacaoListagensTests.Exportar_FilaSemClienteVer_MesmasColunasEDadosDaLista` |
| F19-48 | pessoa com sessão encerrada no meio da exportação (refresh recusado) | a exportação termina | nenhum arquivo; vai ao login como nas demais telas | — |

### Fila de solicitações (F19i)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-49 | fila aberta | a pessoa olha a tabela | ordena por #, Prioridade, Prazo e Aberta (pergunta 2); a ordem padrão é Aberta, a mais recente primeiro | — |
| F19-50 | fila aberta | filtra pelo cabeçalho | Responsável (inclusive "Comigo" e "Sem responsável"), Prioridade e Prazo (em risco, violado) filtram pelo cabeçalho da coluna; a busca, o cliente, a categoria, "Entrega não lida" e as visões ficam acima da tabela; os resultados são os mesmos dos filtros de hoje | — |
| F19-51 | solicitação aberta no painel lateral | a pessoa ordena, filtra ou esconde colunas | o painel continua aberto, a linha dela continua destacada, e o Esc fecha o painel e devolve o foco à linha | — |
| F19-52 | fila ordenada e filtrada | chega o sinal de tempo real de uma solicitação nova ou alterada (ADR 0009) | a lista se atualiza mantendo ordem, filtros, colunas e página | — |
| F19-53 | solicitação com prazo em risco, violado, pausado ou cumprido | a pessoa olha a coluna Prazo | vê a mesma situação de hoje, com o texto lido pelo leitor de tela ("Em risco:", "Pausado:") além da cor | — |

### Clientes, contratos, projetos e recorrências (F19-56 e F19-57 no F19g; F19-54, F19-55 e F19-58 no F19h)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-54 | lista de clientes | a pessoa usa a tabela | ordena por Nome (pergunta 2); Responsável e Etiquetas filtram pelo cabeçalho, com a regra de hoje (responsável interno, RF-CLI-06; uma etiqueta, grafia exata, RF-CLI-07); a busca e "Mostrar inativos" ficam acima | — |
| F19-55 | cliente inativo ou de exemplo na lista | a pessoa olha a linha e exporta | vê as marcas "inativo" e "exemplo" como hoje; o arquivo traz a mesma informação (F19-32) | — |
| F19-56 | lista de contratos | a pessoa usa a tabela | ordena por Cliente e por Vigência (início) (pergunta 2); Cliente filtra pelo cabeçalho; as abas de situação ficam como hoje | — |
| F19-57 | lista de projetos | a pessoa usa a tabela | ordena por Projeto (nome) e por Prazo (pergunta 2); o cliente filtra pelo cabeçalho da coluna Projeto; as abas de situação ficam como hoje; o projeto atrasado continua em vermelho e com "(atrasado)" para o leitor de tela | — |
| F19-58 | lista de recorrências com recorrências por cliente e por etiqueta | a pessoa usa a tabela | ordena por Próxima (pergunta 2); o cliente filtra pelo cabeçalho com a regra de hoje (a por etiqueta entra quando o cliente tem a etiqueta, read side §8f); a por etiqueta mostra a etiqueta, a quantidade de clientes e o aviso de alvo vazio, como hoje (F18-55, F18-56) | — |

### Auditoria (pergunta 7; F19j; F19-63 e F19-64 no F19f)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-59 | pessoa com `auditoria.ver` | abre Configurações › Auditoria | vê os registros numa tabela com as colunas Quando, Quem, O que (a frase de hoje) e Item (o link para a solicitação, o contrato ou o cliente), do mais recente para o mais antigo | — |
| F19-60 | auditoria aberta | a pessoa filtra pelo cabeçalho | Quando filtra pelo período (de, até), Quem pela pessoa e O que pela ação, com os resultados dos filtros de hoje; "Histórico deste item" continua filtrando pelo item, acima da tabela | — |
| F19-61 | registro com campos alterados ou IP | a pessoa abre "Detalhes" da linha, pelo mouse ou pelo teclado | vê o que mudou e o IP, como hoje; fecha e o foco volta ao botão | — |
| F19-62 | auditoria aberta | ordena por Quando | alterna entre o mais recente e o mais antigo primeiro, na lista inteira | — |
| F19-63 | qualquer filtro | exporta | o arquivo traz Quando, Quem, O que e Item das colunas visíveis, sem o IP nem os campos alterados dos Detalhes (pergunta 4) | `Api.FunctionalTests/ExportacaoSeisListagensTests.ExportarAuditoria_RegistrosComIpEDados_QuandoQuemOQueItemSemIpNemDados` (Quando no fuso, "Sistema", a frase, `Contrato <id>` e `Solicitação #N`; com `coluna`, só O que e Item; nem o IP nem os `dados` em nenhum arquivo); `Api.FunctionalTests/ExportacaoSeisListagensTests.Exportar_RotaNovaColunaDesconhecida_400EmErrorsColunaSemArquivo` (`coluna=ip`, `coluna=dados`); `Application.UnitTests/Auditoria/CsvAuditoriaTests.Escrever_RegistroComIpEDados_SemIpNemDadosNoArquivo`, `Item_CadaAlvo_TipoENumeroOuId` |
| F19-64 | período `de` depois de `até`, ou data inválida | a pessoa filtra ou exporta | a lista e a exportação recusam com `400`: data inválida como a lista já fazia, e `de` depois de `até` em `errors.ate` ("O fim do período não pode ser anterior ao início."); a exportação não devolve arquivo | data inválida: `Api.FunctionalTests/ExportacaoSeisListagensTests.ExportarAuditoria_DataInvalida_MesmaRecusaDaListaSemArquivo` (`[Theory]`: mês 13, 30/02, texto e outro formato → o mesmo `400` da lista, sem arquivo). `de` depois de `até` (decisão do Daniel em 21/12/2026: recusar com `400`): `Api.FunctionalTests/ExportacaoSeisListagensTests.ListarEExportarAuditoria_DeDepoisDeAte_400EmErrorsAteSemArquivo` (lista e `.csv` → `400` em `errors.ate`, sem arquivo; o mesmo dia continua valendo); `Application.UnitTests/Auditoria/FiltroAuditoriaTests` |

### Panorama em gráficos (pergunta 6; F19k)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-65 | pessoa com `dashboard.ver` e horas no período | abre o Panorama | o bloco "Horas no período" mostra num gráfico o faturável × o não faturável e, noutro, as horas faturáveis por cliente, com os mesmos números de hoje (`GET /dashboard`) e na mesma ordem | — |
| F19-66 | gráfico das horas por cliente | a pessoa escolhe um cliente pelo mouse, pelo toque ou pelo teclado | abre a ficha do cliente, como o link de hoje | — |
| F19-67 | pessoa com `contrato.ver` e contratos ativos | abre o Panorama | o bloco "Contratos este mês" mostra o consumo de cada contrato num gráfico, na ordem de hoje (percentual maior primeiro), com a franquia, a marca de 80% e de 100% e a cor de hoje (acento, âmbar a partir de 80%, vermelho a partir de 100%); o contrato sem franquia aparece só com o consumido | — |
| F19-68 | contrato que passou de 100% | a pessoa olha o gráfico e a alternativa em texto | o "passou" é dito em texto (percentual acima de 100), não só pela cor | — |
| F19-69 | período sem horas, ou nenhum contrato ativo | abre o Panorama | não aparece gráfico vazio: vem o texto de hoje ("Nenhum contrato ativo") ou o total zero | — |
| F19-70 | pessoa sem `contrato.ver`, ou sem `apontamento.ver` no atalho | abre o Panorama | o bloco que ela não vê some, como hoje; o atalho "Ver relatório" segue a regra do F16-57 | — |
| F19-71 | Panorama aberto | troca o período (este mês, mês passado, intervalo) | os gráficos mostram os números do novo período; o endereço guarda o período, como hoje | — |
| F19-72 | os blocos Fila agora, SLA e Tarefas | abre o Panorama | continuam como números com link, sem gráfico (pergunta 6) | — |

### Evolução do consumo na página do contrato (pergunta 5; F19m; F19-76, F19-80 e F19-104 no F19l)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-73 | contrato MENSAL_FIXO com franquia, com 12 meses ou mais de vigência | a pessoa abre a página do contrato | vê, além da régua do mês de hoje, um gráfico dos últimos 12 meses da vigência até o mês aberto, cada mês com o consumido e o contratado (franquia + ajustes do mês), iguais aos do `GET /contratos/{id}/consumo` daquele mês | — |
| F19-74 | contrato BANCO_HORAS | abre a página | o gráfico mostra, por mês, o consumido do mês e o saldo acumulado no fim dele (no mês corrente, até hoje), iguais aos do consumo daquele mês (read side §3.2), com as recargas (RF-CTR-06) | — |
| F19-75 | contrato AVULSO ou MENSAL_FIXO sem franquia | abre a página | o gráfico mostra só o consumido de cada mês, sem contratado nem saldo | — |
| F19-76 | contrato com menos de 12 meses de vigência, ou encerrado | abre a página | o gráfico só tem os meses da vigência; nenhum mês antes do início nem depois do fim | — |
| F19-77 | mês em que o consumido passou do contratado, ou o saldo ficou negativo | a pessoa olha o gráfico | o mês aparece destacado e a alternativa em texto diz que passou, com o excedente ou o saldo negativo em horas e minutos | — |
| F19-78 | gráfico na tela | a pessoa escolhe um mês, pelo mouse, pelo toque ou pelo teclado | a página passa a mostrar aquele mês (o `?mes=` de hoje), com a régua, os ajustes e o fechamento dele | — |
| F19-79 | apontamento lançado, editado ou excluído, ou ajuste de saldo registrado | a página do contrato está aberta | o gráfico mostra os números novos sem recarregar, como a régua do mês | — |
| F19-80 | contrato de outra empresa, ou que não existe | a pessoa abre o endereço dele | o `404` de hoje; nenhum gráfico nem número dele aparece (RNF-SEG-01) | — |
| F19-104 | pedido da evolução do consumo com um mês inválido (ex.: `2026-13`, `13/2026`, `abc`) | a API recebe | `400` com o erro em `errors`, no campo do mês pedido; nenhum número | — |

### Visual, tema e CSP (F19a: F19-81, F19-82 e F19-84; F19-83, F19-85 e F19-86 no F19n)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-81 | build de produção | a CI confere a CSP (`pnpm csp:conferir`) | passa: `style-src` continua `'self'` com hashes, sem `'unsafe-inline'` nem `'unsafe-eval'`, e todo `<style>` que o bundle cria em tempo de execução tem o hash na política (RNF-SEG-12) | apps/web/scripts/conferir-csp.test.mjs › ConferirCsp_BuildComOsDoisStyleDoReactAria_Passa; apps/web/scripts/conferir-csp.test.mjs › ConferirCsp_UnsafeInlineOuHashQueFalta_Falha; apps/web/e2e/bancada.e2e.ts › Bancada_StylesCriadosNaPagina_TemHashNaCspDeProducaoEIguaisEmDuasCargas (projeto `bancada`, CSP de produção, sem `securitypolicyviolation`); `pnpm csp:conferir` no job Frontend sobre o `dist` e o `dist-bancada` |
| F19-82 | versão nova de uma biblioteca que muda o texto de um `<style>` injetado, ou passa a injetar outro | a CI roda | a conferência da CSP falha e diz qual estilo mudou, antes de chegar à produção | apps/web/scripts/conferir-csp.test.mjs › ConferirCsp_BibliotecaMudaOTextoDeUmStyle_FalhaEDizQualMudou; apps/web/scripts/conferir-csp.test.mjs › ConferirCsp_BibliotecaPassaACriarOutroStyle_FalhaPelaContagem |
| F19-83 | SPA servido com a CSP de produção | a pessoa abre cada listagem trocada e cada gráfico, ordena, filtra, abre "Colunas" e os menus de filtro, exporta e troca o tema e o couro | o navegador não registra nenhuma violação de CSP e nenhum estilo deixa de ser aplicado | — |
| F19-84 | qualquer tela do app | carrega | nenhuma folha de estilo de tema de biblioteca é baixada; as listagens e os gráficos usam os tokens do Acordu | apps/web/src/shared/tabela/Tabela.test.tsx › FontesDoApp_QualquerArquivo_NaoImportaFolhaDeEstiloDeBiblioteca; apps/web/e2e/bancada.e2e.ts › Bancada_CargaDaPagina_NaoBaixaFolhaDeTemaDeBiblioteca |
| F19-85 | listagens trocadas e gráficos | conferem-se os estilos que as tabelas e os gráficos aplicam | fonte, cor, borda, raio e espaçamento das linhas, dos cabeçalhos e dos gráficos vêm só dos tokens do Acordu (`shared/tema/tokens.css`), os mesmos das listas não trocadas (ex.: tarefas, triagem), e o anel de foco é o mesmo dos componentes de hoje; nenhuma cor nem medida fixa fora dos tokens | — |
| F19-86 | tema claro ou escuro, e cada couro (Café, Conhaque, Bordô) | a pessoa troca pelo menu do usuário | tabelas e gráficos mudam junto, sem recarregar; toda cor que o gráfico usa (texto, eixos, grade, barras, marcas de 80% e 100%, destaque do mês que passou) vem dos tokens do tema e do couro atuais, e, em cada uma das seis combinações, cada par usado tem contraste de pelo menos 4,5:1 entre texto e fundo e de pelo menos 3:1 entre marca (barra, eixo, traço) e fundo, conferido pela combinação dos tokens | — |

### Acessibilidade (RNF-ACE-01; F19g; F19-89 e F19-92 a F19-94 no F19n)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-87 | listagem trocada, só o teclado | a pessoa navega com Tab, Shift+Tab, Enter, Espaço, setas e Esc | alcança e usa, nesta ordem, os filtros de cima, "Colunas" e "Exportar CSV", a tabela (Tab entra nela; pelas setas, os cabeçalhos ordenáveis, os filtros de coluna e os links das linhas) e a paginação; o foco sempre aparece | — |
| F19-88 | menu de filtro ou "Colunas" aberto pelo teclado | a pessoa aperta Esc ou escolhe | o menu fecha e o foco volta ao botão que o abriu; o foco nunca fica preso nem se perde no fim da página | — |
| F19-89 | leitor de tela (NVDA no Firefox e VoiceOver no Safari) | a pessoa chega à tabela | ouve o nome da tabela (ex.: "Solicitações"), os cabeçalhos como cabeçalhos de coluna e, na coluna da ordem, a direção ("crescente", "decrescente") | — |
| F19-90 | leitor de tela | a pessoa ordena, filtra ou troca de página | ouve o novo total ("N solicitações") sem precisar sair do controle que usou | — |
| F19-91 | leitor de tela num botão de filtro de coluna | a pessoa chega a ele | ouve a coluna e se há filtro ativo ("Filtrar Prioridade, filtrado: Alta") | — |
| F19-92 | gráfico do Panorama ou do contrato | o leitor de tela chega a ele | ouve o nome do gráfico e pode ler a alternativa em texto com todos os números; o gráfico em si não é lido como imagem sem nome | — |
| F19-93 | gráfico, só o teclado | a pessoa navega | alcança a alternativa em texto e os links (cliente, contrato, mês) sem o mouse | — |
| F19-94 | as listagens trocadas, os menus de filtro e "Colunas", e as páginas com gráfico | passam pela verificação automática de acessibilidade | nenhuma violação séria ou crítica | — |

### Tamanho do app (RNF-DES-04; pergunta 9; F19b; F19-96 a F19-98 no F19n)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-95 | build de produção | mede o arquivo de entrada do app (o JavaScript que toda tela baixa) | não cresce mais que 5 kB comprimido (gzip) em relação à base medida na `main` imediatamente antes do PR que traz a tabela e os gráficos, medido pelo script de tamanho (gzip do zlib, nível 6; referência: 92,13 kB na `main` de 18/12/2026, que o relatório do Vite mostra como 92,99 kB) | apps/web/scripts/conferir-tamanho.test.mjs › TamanhoJson_TetoDaEntrada_EABaseMaisCincoKb; apps/web/scripts/conferir-tamanho.test.mjs › ConferirTamanho_EntradaDentroDoTeto_PassaERegistraEntradaTabelaEGraficos; apps/web/scripts/conferir-tamanho.test.mjs › ConferirTamanho_EntradaAcimaDoTeto_FalhaComOTamanhoEOTeto; `pnpm tamanho:conferir` no job Frontend sobre o `dist` (base 92,13 kB gzip zlib na `main` antes do F19a, 92,99 kB no relatório do Vite; teto 97,13 kB) |
| F19-96 | a pessoa abre uma tela sem listagem trocada nem gráfico (ex.: Hoje, Tarefas) | a tela carrega | o código da tabela e dos gráficos não é baixado | — |
| F19-97 | a pessoa abre uma listagem trocada | a tela carrega | o código dos gráficos não é baixado; o da tabela é baixado uma vez só e serve às outras listagens | — |
| F19-98 | contato abre o portal, ou alguém abre a área de operação | a tela carrega | nenhum código da tabela nem dos gráficos é baixado; o tamanho do portal não muda | — |
| F19-99 | o PR que traz a tabela ou os gráficos | a CI roda | o tamanho do arquivo de entrada e o dos arquivos da tabela e dos gráficos ficam registrados, e passar do limite do F19-95 falha a verificação | apps/web/scripts/conferir-tamanho.test.mjs › ConferirTamanho_EntradaDentroDoTeto_PassaERegistraEntradaTabelaEGraficos; apps/web/scripts/conferir-tamanho.test.mjs › ConferirTamanho_ResumoDoJob_RecebeATabelaDosTamanhos; apps/web/scripts/conferir-tamanho.test.mjs › ConferirTamanho_EntradaAcimaDoTeto_FalhaComOTamanhoEOTeto; passo "Tamanho do app" (`pnpm tamanho:conferir`) do job Frontend do `ci.yml`, depois do `csp:conferir` |

### Manual e novidades (F19n)

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F19-100 | pessoa abre o "?" de uma listagem trocada, do Panorama ou do contrato | lê a ajuda | a seção explica ordenar pelo cabeçalho, filtrar pela coluna, escolher as colunas (e que a escolha fica neste navegador), exportar com o limite, e ler os gráficos; as capturas mostram o visual novo | — |
| F19-101 | pessoa da equipe depois do F19 | abre as Novidades | vê um item em linguagem de usuário sobre ordenar, filtrar, escolher colunas e exportar as listas, e os gráficos; o portal não ganha item | — |

## 3. Fora de escopo

- O portal do cliente (listas, extrato, contratos do contato) e a área de operação: ficam como estão, sem tabela nova, gráfico nem exportação.
- As outras listas do app (tarefas e o quadro, triagem de e-mail, equipe, notificações, arquivos e movimentos da ficha do cliente, histórico da recorrência, apontamentos da tela Horas), a menos que o G2 escolha incluí-las (pergunta 10).
- O relatório de horas (F16): continua com a tabela, o CSV e a rota de exportação de hoje. Gráficos no relatório, a menos que o G2 escolha (pergunta 6).
- Trocar os componentes de `shared/ui` (botões, campos, janelas, painel, confirmação, abas) ou o `CampoSelecao` dos filtros: continuam do React Aria (issue #185). A tabela e os gráficos seguem o ADR 0019 (tabela com o `Table` do React Aria e gráficos com o Chart.js).
- Filtros novos sem coluna e colunas com dados que as listas não trazem hoje, a menos que o G2 escolha (pergunta 2).
- Ordem por mais de uma coluna ao mesmo tempo.
- Reordenar ou redimensionar colunas arrastando; congelar colunas.
- Guardar a escolha de colunas na conta, para valer em outros aparelhos, a menos que o G2 escolha (pergunta 3).
- Exportação em XLSX ou PDF, exportação agendada ou por e-mail, e registro da exportação na trilha de auditoria, a menos que o G2 escolha (pergunta 4).
- Edição dentro da tabela, seleção de várias linhas e ações em lote.
- Mudar o que cada papel vê: as permissões das listas e dos blocos do Panorama ficam as de hoje.

## 4. Perguntas ao Daniel (G2)

1. **Ordenar e filtrar a lista inteira ou só a página.** As listas são paginadas no servidor (50 por página). Recomendo **ordenar e filtrar sempre a lista inteira**, com a ordem e os filtros no endereço e a API respondendo pela ordem pedida (F19-01, F19-10): é o que a pessoa espera de "ordenar por prazo". Opções: (a) ordenar e filtrar só as 50 linhas da página carregada, sem mudar a API (rápido, mas engana: a "primeira" linha não é a primeira da lista); (b) trazer a lista inteira para o navegador e ordenar lá (não escala com 50 mil solicitações, RNF-DES-01).
2. **Colunas ordenáveis e filtros por coluna.** Recomendo **começar pelo que a pessoa mais usa e pelos filtros que já existem**, sem filtro novo:

   | Listagem | Ordena por | Filtra pelo cabeçalho | Fica acima da tabela |
   |---|---|---|---|
   | Fila | #, Prioridade, Prazo, Aberta (as quatro que a API já aceita) | Responsável, Prioridade, Prazo | busca, cliente, categoria, "Entrega não lida", visões |
   | Clientes | Nome | Responsável, Etiquetas | busca, "Mostrar inativos" |
   | Contratos | Cliente, Vigência (início) | Cliente | abas de situação |
   | Projetos | Projeto (nome), Prazo | cliente (na coluna Projeto) | abas de situação |
   | Recorrências | Próxima | cliente (na coluna Tarefa) | abas de situação |
   | Auditoria | Quando | Quando (período), Quem, O que (ação) | "Histórico deste item" |

   Opções: (a) toda coluna ordenável (Status, Responsável, Tipo, Estimativa, Repete…), o que pede uma ordem nova na API por coluna; (b) filtros novos por coluna (tipo de contrato, status da recorrência sem as abas, documento do cliente).
3. **Onde fica a escolha de colunas.** Recomendo **no navegador, por pessoa e por listagem** (F19-20, F19-23, F19-24), como o couro e as Novidades: não muda a API nem o banco, e cada aparelho pode ter a sua (no celular, menos colunas). Opções: (a) na conta da pessoa, no servidor, valendo em todo aparelho (rota e tabela novas); (b) no endereço, junto com os filtros (o link compartilhado leva as colunas, mas o endereço fica longo e a escolha some ao entrar pelo menu); (c) não guardar (volta ao padrão a cada visita).
4. **O que a exportação leva.** Recomendo **a lista inteira com os filtros e a ordem da tela, só as colunas visíveis, no formato do CSV do relatório de horas, até 10.000 linhas e em até 10 s** (F19-27 a F19-36); na auditoria, sem o IP e sem os campos alterados dos Detalhes (F19-63); **sem registro na trilha**, como o CSV do F16 (a pessoa leva o que já vê). Opções: (a) só a página da tela (50 linhas); (b) todas as colunas, visíveis ou não; (c) sem limite de linhas; (d) registrar cada exportação na auditoria (quem, qual lista, filtros, quantas linhas): dá rastro de quem levou a lista de clientes, com documento e contato (LGPD), e pede mudar o RNF-AUD-01; (e) na auditoria, levar também o IP e os Detalhes.
5. **O gráfico da página do contrato.** Hoje a página mostra um mês por vez, com a régua (barra) da franquia ou do saldo. Recomendo **manter a régua do mês e acrescentar a evolução dos últimos 12 meses da vigência** (F19-73 a F19-79), com os números do consumo de cada mês, e escolher um mês no gráfico abre aquele mês: é o que a régua não mostra (a tendência, os meses que passaram). Opções: (a) só trocar a régua do mês pelo gráfico, com os mesmos números (poupa pouco código e não mostra nada novo); (b) 6 meses em vez de 12; (c) sem gráfico no contrato.
6. **Quais gráficos no Panorama.** Recomendo **trocar só as barras desenhadas à mão** (decisão 6 do F6: faturável × não faturável, horas por cliente e consumo dos contratos) pelo gráfico, com os mesmos números do `GET /dashboard` (F19-65 a F19-72), e deixar Fila, SLA e Tarefas como números com link. Opções: (a) gráficos novos com dados que o Panorama não traz hoje (horas por dia ou semana do período, cumprimento do SLA por semana), que mudam a API do dashboard; (b) gráfico também no relatório de horas (o F16 deixou os gráficos das horas para o #185).
7. **A auditoria vira tabela.** Hoje ela é uma lista de frases. Recomendo **tabela com Quando, Quem, O que (a frase de hoje) e Item, com os Detalhes abrindo na linha** (F19-59 a F19-64), para ela ganhar ordem, filtro por coluna, colunas e exportação como as outras. Opções: manter a lista de frases e acrescentar só a exportação.
8. **Celular.** Hoje as colunas secundárias somem em tela estreita e a tabela rola de lado dentro da caixa. Recomendo **manter isso** (F19-26), com a escolha de colunas valendo por cima. Opções: em tela estreita, cada linha vira um cartão empilhado (outro visual, mais trabalho de teste).
9. **Limite de tamanho do app.** Recomendo **o arquivo de entrada crescer no máximo 5 kB comprimidos** sobre a base medida na `main` logo antes do PR que traz a tabela e os gráficos (medida pelo script de tamanho, gzip do zlib, nível 6; 92,13 kB na `main` de 18/12, como referência, que o relatório do Vite mostra como 92,99 kB) e a tabela e os gráficos só baixarem nas telas que os usam (F19-95 a F19-99), com a CI barrando quem passar. Opções: (a) só medir e registrar, sem barrar; (b) também um teto para o total do app.
10. **Outras listas.** Recomendo **ficar nas seis da issue** e levar as outras (tarefas, triagem, equipe, histórico da recorrência, apontamentos) num marco seguinte, se o F19 for bem. Opções: incluir as tarefas (lista) e a triagem já no F19.
