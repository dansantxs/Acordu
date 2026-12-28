# Spec — F21: importar clientes e contatos por CSV

O **quê** o marco entrega. O **como** fica em [design.md](design.md). Processo: skill `fabrica:processo` §3.2 (plugin `fabrica`) e `docs/processo.md`.

| | |
|---|---|
| **Status** | Em implementação |
| **Data** | 28/12/2026 |
| **Requisitos** | RF-CLI-09 a RF-CLI-11, RNF-SEG-13, RNF-DES-05, RNF-ACE-02 (novos, 28/12); RNF-AUD-01 (ajustado, 28/12); RF-CLI-01, RF-CLI-02, RF-CLI-03, RF-CLI-06, RF-CLI-07, RF-LIS-04, RF-REL-02, RF-EMP-02, RF-EMP-05, RNF-SEG-01, RNF-SEG-05, RNF-OPS-01 (já existentes, tocados) |
| **ADRs** | 0001, 0002, 0008, 0009, 0010, 0015, 0017, 0019 |
| **Issue** | #318 |
| **Design** | [design.md](design.md) |

## 1. Objetivo

Quem chega com dezenas ou centenas de clientes traz a carteira de uma vez: baixa um modelo de CSV, preenche, vê numa prévia o que vai entrar e o que tem erro, e confirma. Os contatos entram do mesmo jeito, num segundo arquivo. Hoje o cadastro é um a um.

## 2. Cenários de aceite

Termos usados nos cenários:

- **Arquivo de clientes** e **arquivo de contatos**: dois CSV separados, importados um de cada vez (pergunta 3). Cada importação tem duas etapas: a **prévia**, que só confere, e a **confirmação**, que grava.
- **Colunas do arquivo de clientes**: Nome (obrigatória), Razão social, Documento, Inscrição estadual, E-mail, Telefone, CEP, Logradouro, Número, Complemento, Bairro, Cidade, UF, Observações, Responsável e Etiquetas. As que também saem na exportação de Clientes têm o mesmo cabeçalho dela.
- **Colunas do arquivo de contatos**: Documento do cliente, Cliente (o nome), Nome do contato, E-mail, Telefone e Cargo. Obrigatórias: Nome do contato, E-mail e ao menos uma das duas do cliente.
- **Situação da linha** na prévia: **nova** (será gravada), **já existe** (será pulada) ou **com erro** (não será gravada). Quem já existe fica "já existe" mesmo que outra coluna da linha tenha erro ou a linha se repita: nada dela seria gravado. Duas exceções ficam sempre "com erro": a linha com "Exemplo" em Sim (F21-77) e a que tem mais campos do que o cabeçalho (F21-10), porque os valores podem ter mudado de coluna.
- **Cliente que já existe** (pergunta 1): há na empresa, ativo ou inativo, um cliente com o mesmo documento (sem pontuação); ou, se a linha ou o cliente cadastrado não tem documento, um com o mesmo nome, sem diferenciar maiúsculas, acentos e espaços repetidos. Mesmo nome com documentos diferentes são dois clientes. Clientes de exemplo (RF-EMP-05) não contam, nem aqui nem para ligar contatos: o contato sumiria com os exemplos. É regra só da importação: o cadastro um a um aceita documento e nome repetidos hoje e continua assim.
- **Contato que já existe**: o cliente tem um contato **ativo** com o mesmo e-mail (a regra do cadastro, RF-CLI-02).
- **Linhas recusadas**: o CSV com as linhas com erro, para corrigir e reenviar (pergunta 2).
- **Número da linha**: o da linha na planilha; o cabeçalho é a linha 1.
- **Só leitura**: empresa VENCIDA ou CANCELADA (RF-EMP-02).
- A importação só cria e nunca edita cliente ou contato que já existe; o `If-Match` não se aplica (o `409` do F21-70 é de outra causa). "Pergunta N" aponta para a seção 4; o Daniel escolheu a recomendação de todas no chat em 28/12/2026. Rotas, nomes de campo e de erro, onde o arquivo é lido, textos exatos e a divisão em PRs ficam para o design.

### Modelo e leitura do arquivo

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F21-01 | pessoa com `cliente.gerenciar` | baixa o modelo de clientes ou o de contatos | recebe um CSV em UTF-8 com BOM e `;`, com o cabeçalho de todas as colunas daquele arquivo e nenhuma linha de dado, sem o nome do fornecedor | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Modelo_ClientesEContatos_CsvSoComOCabecalho; Acordu.Application.UnitTests/Clientes/Importacao/ColunasImportacaoTests › Modelo_ClientesEContatos_SoOCabecalhoEmUtf8ComBom |
| F21-02 | arquivo com as colunas em outra ordem, cabeçalhos sem acento ou em maiúsculas e sem colunas opcionais | pede a prévia | as colunas são reconhecidas pelo cabeçalho; as que faltam contam como vazias | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_OutraOrdemSemAcentoEColunaDesconhecida_ReconheceEDizAsIgnoradas; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_OutraOrdemSemAcentoEmMaiusculasESemOpcionais_ReconhecePeloCabecalho |
| F21-03 | arquivo sem uma coluna obrigatória, ou com o mesmo cabeçalho duas vezes | pede a prévia | `400` com o erro no arquivo, dizendo qual coluna falta ou se repete; nenhuma linha é conferida | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_ArquivoRecusado_400NoArquivo; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_ColunaQueFaltaOuSeRepete_RecusaDizendoQual; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_CabecalhoRepetidoPorAcentoEEspacos_Recusa |
| F21-04 | arquivo de contatos enviado como de clientes, ou o contrário | pede a prévia | recusado como em F21-03 | — |
| F21-05 | arquivo com uma coluna que a importação não conhece | pede a prévia | a coluna é ignorada, e a prévia diz quais foram ignoradas | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_OutraOrdemSemAcentoEColunaDesconhecida_ReconheceEDizAsIgnoradas; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_ColunasDesconhecidas_IgnoradasComoVieram |
| F21-06 | arquivo salvo pelo Excel em Windows-1252 | pede a prévia | os acentos aparecem certos, como no mesmo arquivo em UTF-8, com ou sem BOM (pergunta 5) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_Windows1252EVirgula_MesmaRespostaDoUtf8; Acordu.Application.UnitTests/Common/Csv/DecodificadorCsvTests › Ler_Utf8ComESemBomEWindows1252_MesmoTexto |
| F21-07 | arquivo separado por vírgula | pede a prévia | é lido como o mesmo arquivo com `;`: o separador é reconhecido pelo cabeçalho (pergunta 5) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_Windows1252EVirgula_MesmaRespostaDoUtf8; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_VirgulaOuPontoEVirgula_MesmaLeitura |
| F21-08 | campo entre aspas com `;`, aspas duplicadas ou quebra de linha | pede a prévia | o campo é lido inteiro e as linhas seguintes não se deslocam | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_AspasLinhasEmBrancoECamposAMais_NumeroDaPlanilhaESoALinhaComErro; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_CampoComAspasEmQualquerQuebraDeLinha_LidoInteiroSemDeslocarAsSeguintes; Acordu.Application.UnitTests/Common/Csv/LeitorCsvTests › Ler_CampoComAspas_LidoInteiroEOSeguinteNoLugar |
| F21-75 | aspas abertas e nunca fechadas | pede a prévia | `400` com o erro no arquivo, dizendo o número da linha em que elas abrem; nenhuma linha é conferida | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_ArquivoRecusado_400NoArquivo; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_AspasNuncaFechadas_DizALinhaEmQueAbrem; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_AspasAbertasDepoisDeCampoMultilinha_DizALinhaDaPlanilha |
| F21-09 | arquivo com linhas em branco no meio ou no fim | pede a prévia | elas são ignoradas e não contam no total; o número das outras continua o da planilha | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_AspasLinhasEmBrancoECamposAMais_NumeroDaPlanilhaESoALinhaComErro; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_LinhasEmBranco_NaoContamENumeroContinuaODaPlanilha |
| F21-10 | linha com mais campos do que o cabeçalho | pede a prévia | só essa linha fica com erro | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_AspasLinhasEmBrancoECamposAMais_NumeroDaPlanilhaESoALinhaComErro; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_CamposAMaisENomeVazio_SoEssasLinhasComErro |
| F21-11 | arquivo vazio ou só com o cabeçalho | pede a prévia | `400` com o erro no arquivo: não há linha para importar | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_ArquivoRecusado_400NoArquivo; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_VazioOuSoComOCabecalho_SemLinhaParaImportar |
| F21-76 | envio sem arquivo | pede a prévia | `400` com o erro no arquivo: falta escolher o arquivo | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_SemArquivo_400NoArquivo; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_SemArquivoOuComMaisDeUm_RecusaNoArquivo |
| F21-12 | arquivo que não é CSV (planilha XLSX, imagem, binário), mesmo com o nome terminado em `.csv` | pede a prévia | `400` com o erro no arquivo, que pede para salvar como CSV; nada do conteúdo aparece na resposta | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_NaoECsvComNomeDeCsv_PedeParaSalvarComoCsvSemOConteudo; Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_PlanilhaComNomeDeCsv_PedeCsvSemMostrarOConteudo; Acordu.Application.UnitTests/Common/Csv/DecodificadorCsvTests › Ler_NaoECsv_Nulo |
| F21-13 | arquivo com mais de 1.000 linhas de dado (pergunta 4) | pede a prévia | recusado inteiro, dizendo o limite e pedindo para dividir o arquivo | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_MaisDeMilLinhas_RecusadoInteiro; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_LimiteDeLinhas_AceitaMilERecusaMilEUma; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_MilLinhasComCampoMultilinha_Aceita |
| F21-14 | arquivo com mais de 2 MB (pergunta 4) | pede a prévia | recusado sem ler as linhas, dizendo o limite | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_ArquivoAcimaDe2Mb_413ArquivoGrandeDemais; Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_Exatamente2Mb_Aceita; Acordu.Application.UnitTests/Clientes/Importacao/LeituraDoArquivoTests › Ler_AcimaDe2Mb_RecusaSemAbrir; Acordu.Api.FunctionalTests/EnvioDeImportacaoTests › Ler_CorpoAcimaDoTetoNoKestrel_413ArquivoGrandeDemais; Acordu.Api.FunctionalTests/EnvioDeImportacaoTests › Ler_413DoServidor_CsvGrandeDemais |

### Prévia de clientes

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F21-15 | arquivo com linhas novas, que já existem e com erro | pede a prévia | vê o total de cada situação e, por linha, o número, o nome, a situação e o motivo; nada é gravado | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_TresSituacoes_TotaisMotivosENadaGravado; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_TresSituacoes_TotaisEMotivos |
| F21-16 | linha com valor que o cadastro recusa (ex.: CPF ou CNPJ inválido, e-mail inválido, UF inexistente, endereço sem cidade, texto longo demais, 11 etiquetas) | pede a prévia | a linha fica com erro, com a coluna e a mesma mensagem do cadastro | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_ValorQueOCadastroRecusa_MesmaMensagemDoCadastro; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_Endereco_ExigeOsQuatroCamposSoQuandoHaEndereco |
| F21-17 | linha com erro em mais de uma coluna | pede a prévia | todas as colunas com erro aparecem de uma vez | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_VariosErrosEDocumentos_TodasAsColunasEASugestaoDoTexto; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_VariasColunasComErro_TodasNaOrdemDoModelo |
| F21-18 | documento com ou sem pontuação, ou CNPJ alfanumérico em minúsculas, válido | pede a prévia | é aceito, como no cadastro (RF-CLI-01) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_VariosErrosEDocumentos_TodasAsColunasEASugestaoDoTexto; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_DocumentoValido_Nova; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_CnpjAlfanumericoEmMinusculasDeQuemJaExiste_JaExiste |
| F21-19 | documento que a planilha estragou (`1,12223E+13`, ou sem os zeros à esquerda) | pede a prévia | a linha fica com erro, e a mensagem sugere formatar a coluna como texto; o valor não é adivinhado | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_VariosErrosEDocumentos_TodasAsColunasEASugestaoDoTexto; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_DocumentoInvalido_SugereTextoSoQuandoPareceEstragoDaPlanilha |
| F21-20 | cliente que já existe, com o mesmo documento | pede a prévia | a linha fica "já existe", com o nome do cliente cadastrado e a marca "inativo" se for o caso | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_TresSituacoes_TotaisMotivosENadaGravado; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_TresSituacoes_TotaisEMotivos; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_DocumentoDeUmENomeDeOutro_MostraODoDocumento; Acordu.Infrastructure.IntegrationTests/ImportacaoClientesTests › ClientesAsync_ExemploInativoEOutraEmpresa_SoOsDaEmpresaAtivosPrimeiroNumaConsulta |
| F21-21 | linha ou cliente cadastrado sem documento, e o mesmo nome a menos de maiúsculas, acentos e espaços | pede a prévia | a linha fica "já existe" | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_MesmoNomeERepetidas_JaExisteNovaOuRepetida; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_MesmoNome_JaExisteSoSemDocumentosDiferentes |
| F21-22 | cliente cadastrado com o mesmo nome e outro documento | pede a prévia | a linha fica "nova" | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_MesmoNomeERepetidas_JaExisteNovaOuRepetida; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_MesmoNome_JaExisteSoSemDocumentosDiferentes |
| F21-74 | linha que só coincide com um cliente de exemplo, por documento ou nome | pede a prévia | a linha fica "nova" | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_SoUmClienteDeExemploComEsteDocumentoOuNome_Nova; Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvExportadoComExemplos_JaExistemMenosOsDeExemplo; Acordu.Infrastructure.IntegrationTests/ImportacaoClientesTests › ClientesAsync_ExemploInativoEOutraEmpresa_SoOsDaEmpresaAtivosPrimeiroNumaConsulta |
| F21-23 | duas linhas do arquivo com o mesmo cliente, pela regra de "já existe", ainda não cadastrado | pede a prévia | a primeira sem outro erro segue; as demais ficam com erro, que cita o número daquela (pergunta 6) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_MesmoNomeERepetidas_JaExisteNovaOuRepetida; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_LinhasRepetidas_APrimeiraSemErroSegueEAsDemaisCitamALinhaDela; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_RepetidaSemDocumentoDepoisDeUmaComDocumento_ComErroNoNome; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_JaExisteComOutrosErrosERepetida_JaExisteSemErros |
| F21-24 | Responsável com o nome de uma pessoa da equipe, sem diferenciar maiúsculas e acentos | pede a prévia | a linha é aceita com essa pessoa como responsável interno | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_Responsavel_SoQuemEDaEquipeESemAmbiguidade; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_Responsavel_SoOQueIdentificaUmaPessoa |
| F21-25 | Responsável que não é da equipe, ou nome que duas pessoas da equipe têm | pede a prévia | a linha fica com erro na coluna Responsável, que diz qual dos dois casos é (pergunta 7) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_Responsavel_SoQuemEDaEquipeESemAmbiguidade; Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_ResponsavelRemovidoDaEquipe_ComErro; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_Responsavel_SoOQueIdentificaUmaPessoa |
| F21-26 | Etiquetas separadas por vírgula | confirma a importação | o cliente entra com cada uma, pelas regras do cadastro: aparadas e sem repetir (RF-CLI-07) | — |
| F21-27 | CSV exportado da lista de Clientes (F19), dentro dos limites | pede a prévia na mesma empresa | o arquivo é aceito sem mudar nada nele, e todos os clientes, menos os de exemplo (F21-77), ficam "já existe" (pergunta 8) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvExportadoComExemplos_JaExistemMenosOsDeExemplo; Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvExportadoSoComONome_JaExistem |
| F21-28 | CSV exportado, com a coluna "Inativo" | pede a prévia | a coluna aparece entre as ignoradas: todo cliente importado entra ativo (pergunta 8) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvExportadoComExemplos_JaExistemMenosOsDeExemplo; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_ColunaInativo_EntreAsIgnoradas |
| F21-77 | CSV exportado, com linhas em que "Exemplo" é Sim | pede a prévia, em qualquer empresa | essas linhas ficam com erro: cliente de exemplo não é importado; com Não ou vazio, a coluna não muda nada (pergunta 8) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvExportadoComExemplos_JaExistemMenosOsDeExemplo; Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvComExemplosEmOutraEmpresa_LinhasDeExemploComErro; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_Exemplo_SoSimEValorDesconhecidoSaoErro; Acordu.Application.UnitTests/Clientes/Importacao/PreviaImportacaoClientesTests › Prever_ExemploQueCoincideComClienteReal_ComErroSemMostrarOCliente |
| F21-78 | CSV exportado de uma empresa, com um Responsável que não é da equipe de outra | pede a prévia na outra | a linha desse cliente fica com erro, como em F21-25; esvaziada a coluna, ela é aceita (perguntas 7 e 8) | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_CsvExportadoDeOutraEmpresa_ResponsavelDeForaSoPassaVazio |

### Prévia de contatos

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F21-29 | linha com o documento de um cliente cadastrado | pede a prévia | o contato fica ligado a ele, mesmo que a coluna Cliente traga outro nome: o documento decide, e a prévia mostra o nome do cliente cadastrado | — |
| F21-30 | linha sem documento, com o nome de um cliente cadastrado | pede a prévia | o contato fica ligado a ele, comparado como em F21-21 | — |
| F21-31 | documento ou nome que nenhum cliente da empresa tem, ou que só um cliente de exemplo tem | pede a prévia | a linha fica com erro: cliente não encontrado; importe os clientes antes | — |
| F21-72 | linha com Documento do cliente e Cliente vazios | pede a prévia | a linha fica com erro: falta dizer de que cliente é o contato | — |
| F21-73 | documento que nenhum cliente tem, e na coluna Cliente o nome de um cliente cadastrado | pede a prévia | a linha fica com erro, sem usar o nome; a mensagem sugere deixar o documento vazio para ligar pelo nome | — |
| F21-32 | documento ou nome que mais de um cliente da empresa tem | pede a prévia | a linha fica com erro: há mais de um cliente com esse dado | — |
| F21-33 | cliente inativo | pede a prévia | a linha fica com erro: reative o cliente antes, como na ficha, que não edita contatos de cliente inativo (pergunta 11) | — |
| F21-34 | linha sem o nome do contato, ou com e-mail vazio ou inválido | pede a prévia | a linha fica com erro na coluna, com a mesma mensagem do cadastro | — |
| F21-35 | contato que já existe no cliente | pede a prévia | a linha fica "já existe" | — |
| F21-36 | e-mail igual ao de um contato inativo do cliente, ou ao de um contato de outro cliente | pede a prévia | a linha fica "nova", como o cadastro aceita hoje | — |
| F21-37 | duas linhas com o mesmo cliente e o mesmo e-mail, de um contato ainda não cadastrado | pede a prévia | tratadas como em F21-23 | — |

### Confirmação e linhas recusadas

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F21-38 | prévia de clientes com linhas das três situações | a pessoa confirma | só as novas são gravadas, com todos os campos da linha e ativas; o resultado traz quantas entraram, foram puladas e foram recusadas (pergunta 2) | — |
| F21-39 | prévia de contatos com linhas das três situações | a pessoa confirma | idem, com cada contato ativo no seu cliente | — |
| F21-40 | linha "já existe" com dados diferentes dos cadastrados | a pessoa confirma | o cliente ou contato cadastrado não muda em nada (pergunta 1) | — |
| F21-41 | falha no meio da gravação | a pessoa confirma | nenhuma linha fica gravada, e a pessoa vê o erro e pode tentar de novo | — |
| F21-42 | depois da prévia, outra pessoa cadastrou um dos clientes, ou o responsável de uma linha saiu da equipe | a pessoa confirma | cada linha é conferida de novo: a primeira é pulada, a segunda é recusada, as outras entram, e o resultado mostra o que de fato aconteceu | — |
| F21-71 | arquivo que a prévia recusaria inteiro (F21-03, F21-04, F21-11 a F21-14, F21-75, F21-76) | chega direto à confirmação, sem prévia | é recusado com a mesma resposta, e nada é gravado | — |
| F21-43 | importação já confirmada | o mesmo arquivo é confirmado de novo, ou duas confirmações chegam juntas | nenhum cliente ou contato fica duplicado; os que já entraram são pulados | — |
| F21-44 | prévia ou resultado com linhas com erro | a pessoa baixa as linhas recusadas | recebe um CSV no formato do modelo, só com essas linhas, os valores como foram enviados e duas colunas a mais, com o número da linha e os erros; se o arquivo enviado tinha "Exemplo", ela também vem, para a linha de exemplo não entrar no reenvio (F21-77) | — |
| F21-45 | CSV de linhas recusadas, corrigido | é reenviado sem tirar as duas colunas a mais | é aceito, e as linhas corrigidas ficam novas | — |
| F21-46 | contatos importados | a importação termina | nenhum e-mail nem convite do portal sai, e nenhum contato ganha acesso; o convite continua à parte (RF-CLI-03) | — |
| F21-70 | alguém cadastra à mão o mesmo contato (mesmo cliente e e-mail) no instante da confirmação de contatos | a importação vai gravar | `409`, e nada da importação é gravado; a pessoa pode tentar de novo, e esse contato aparece como "já existe" | — |

### Permissão, isolamento, trilha e segurança do arquivo

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F21-47 | Leitor (sem `cliente.gerenciar`) | chama o modelo, a prévia ou a confirmação | `403` antes de qualquer conferência do arquivo (pergunta 9) | — |
| F21-48 | contato do portal (conta ou link) | chama qualquer rota da importação | `403`, como em toda rota interna | — |
| F21-49 | outra empresa tem um cliente com o mesmo documento, nome ou contato | pede a prévia ou confirma | a linha é "nova", e nada na resposta revela que ele existe na outra empresa (RNF-SEG-01) | — |
| F21-50 | arquivo de contatos com o documento de um cliente que só existe em outra empresa | pede a prévia | a mesma resposta de cliente que não existe (F21-31); nada muda na outra empresa | — |
| F21-51 | Responsável com o nome de alguém que só é da equipe de outra empresa, ou de um contato do portal | pede a prévia | a linha fica com erro, como em F21-25 | Acordu.Api.FunctionalTests/ImportacaoClientesTests › Previa_Responsavel_SoQuemEDaEquipeESemAmbiguidade |
| F21-52 | empresa só leitura | a pessoa confirma | `422 empresa-somente-leitura`, depois da permissão e da validação do arquivo, e nada é gravado; o modelo e a prévia funcionam, por serem leitura | — |
| F21-53 | importação que gravou ao menos uma linha | o Dono abre a auditoria | há um registro só, com quem, quando, se foi de clientes ou de contatos e as quantidades gravada, pulada e recusada, sem nome, documento nem e-mail (pergunta 9) | — |
| F21-54 | valor que começa por `=`, `+`, `-` ou `@` | é importado e sai na exportação de Clientes (ex.: nome ou etiqueta), ou é de uma linha recusada e sai no CSV delas (qualquer coluna, ex.: telefone `+55 11…`) | é tratado como texto, sem ser executado, e sai neutralizado no arquivo (RF-REL-02) | — |
| F21-55 | valor com o apóstrofo que a exportação ou as linhas recusadas puseram antes de `=`, `+`, `-` ou `@` | é importado | o apóstrofo sai, e o valor guardado é o original | — |
| F21-56 | nome com HTML ou script | aparece na prévia e no resultado | é mostrado como texto; nada é executado | — |
| F21-57 | prévia feita ou importação terminada | — | o arquivo enviado não fica guardado, e o log não traz o conteúdo dele (RNF-OPS-01) | — |
| F21-58 | arquivo no limite de linhas, numa empresa com 10.000 clientes | a prévia e a confirmação são medidas | cada uma termina em até 10 s, com a medida e a massa registradas | — |

### Tela

| Id | Dado | Quando | Então | Teste |
|---|---|---|---|---|
| F21-59 | pessoa com `cliente.gerenciar` | abre a lista de Clientes, com ou sem clientes | vê "Importar", que leva à escolha entre clientes e contatos, ao modelo e ao envio do arquivo | — |
| F21-60 | pessoa sem `cliente.gerenciar` | abre a lista de Clientes, ou o endereço da importação | não vê "Importar", e a tela não abre a importação | — |
| F21-61 | prévia com linhas das três situações | a pessoa filtra por uma delas | vê só as linhas dessa situação; os totais continuam os do arquivo | — |
| F21-62 | prévia com ao menos uma linha nova | olha o botão de confirmar | ele diz quantos clientes ou contatos vão entrar | — |
| F21-63 | prévia sem nenhuma linha nova | olha a tela | não dá para confirmar, e a tela diz por quê | — |
| F21-64 | prévia aberta | a pessoa troca o arquivo ou sai da tela sem confirmar | nada é gravado; o arquivo novo ganha uma prévia nova | — |
| F21-65 | importação terminada | a pessoa vai à lista de Clientes | os clientes novos já aparecem, sem recarregar a página | — |
| F21-66 | pessoa só com o teclado | escolhe o arquivo, percorre a prévia, confirma e baixa as recusadas | faz tudo sem mouse, com o foco sempre visível e em ordem lógica | — |
| F21-67 | pessoa com leitor de tela | a prévia, o resultado ou um erro do arquivo aparece | é anunciado, com os totais; a situação de cada linha está em texto, não só em cor | — |
| F21-68 | telas da importação, nos temas claro e escuro | a verificação automática de acessibilidade roda | nenhuma violação séria ou crítica | — |
| F21-69 | celular (375 px) | a pessoa abre a prévia | a tabela rola dentro da própria caixa, e a página não rola de lado | — |

## 3. Fora de escopo

- Importar contratos, solicitações, tarefas e horas.
- Atualizar, inativar ou reativar clientes e contatos pela importação, a menos que o G2 escolha outra opção na pergunta 1.
- Ler XLSX, ODS, Google Planilhas ou arquivo de outro sistema com colunas próprias, e ligar colunas à mão na tela.
- Corrigir os erros dentro da prévia: corrige-se no arquivo.
- Preencher pelo CNPJ (RF-CLI-08) durante a importação.
- Convidar ao portal os contatos importados e definir o escopo deles.
- Desfazer uma importação de uma vez, e guardar um histórico de importações além da trilha.
- Exportar contatos, e mudar as colunas da exportação de Clientes.
- Garantir que o CSV das linhas recusadas caiba no limite de 2 MB (limite aceito): com as duas colunas a mais, o de um arquivo já perto do limite pode passar dele, e a pessoa o divide para reenviar.
- Passar a recusar documento ou nome repetido no cadastro um a um. Por isso, um cliente cadastrado à mão no mesmo instante da confirmação pode ficar duplicado, como hoje com dois cadastros à mão ao mesmo tempo.

## 4. Perguntas ao Daniel (G2)

**Decididas pelo Daniel no chat em 28/12/2026 ("Aceitar as 11"): vale a recomendação de cada uma, como está escrita abaixo.** As opções ficam como registro.

1. **Cliente que já existe.** Recomendo **pular e mostrar na prévia, sem sobrescrever** (F21-20 a F21-22, F21-40), contando como "já existe" o mesmo documento ou, sem documento num dos lados, o mesmo nome. Um arquivo velho não apaga dado novo, e reenviar é seguro. Opções: (a) atualizar o cadastrado com os dados do arquivo; (b) perguntar linha a linha; (c) comparar só pelo documento (quem não tem documento duplica ao reenviar).
2. **Linhas com erro.** Recomendo **gravar as válidas e devolver as recusadas num CSV** para corrigir e reenviar (F21-38, F21-44, F21-45). Opção: (a) tudo ou nada: com um erro, nada entra até o arquivo estar todo certo.
3. **Contatos.** Recomendo **um segundo arquivo, ligado pelo documento ou nome do cliente** (F21-29 a F21-37): um cliente pode ter vários contatos, e dá para importar contatos de clientes já cadastrados. Opções: (a) um arquivo só, com as colunas de um contato na linha do cliente (mais simples, mas um contato por cliente); (b) um arquivo só, repetindo o cliente a cada contato.
4. **Limites.** Recomendo **1.000 linhas e 2 MB por arquivo** (F21-13, F21-14, F21-58): cobre "centenas de clientes", e quem tem mais divide o arquivo. Opções: (a) 5.000 linhas; (b) 10.000, o limite da exportação, com risco de a gravação não caber numa requisição.
5. **Formatos aceitos.** Recomendo **UTF-8 ou Windows-1252, com `;` ou vírgula, reconhecidos sozinhos** (F21-06, F21-07): o Excel em português costuma salvar CSV em Windows-1252. Opção: (a) só o formato do modelo, recusando os outros com a explicação.
6. **Repetição dentro do arquivo.** Recomendo **a primeira linha válida entra e as outras ficam com erro** (F21-23, F21-37), para a pessoa ver qual estava certa. Opções: (a) todas com erro; (b) as repetidas só puladas, sem ir para as recusadas.
7. **Responsável.** Recomendo **identificar pelo nome, como na exportação, e recusar a linha** se ele não é da equipe ou se o nome é ambíguo (F21-24, F21-25), como o cadastro recusa quem não é da equipe. Para seguir, deixa-se a coluna vazia e define-se depois. Opções: (a) importar sem responsável, com aviso na prévia; (b) aceitar também o e-mail da pessoa, que desfaz a ambiguidade.
8. **CSV exportado de Clientes.** Recomendo **aceitar, ignorando "Inativo" com aviso e recusando as linhas com "Exemplo" em Sim** (F21-27, F21-28, F21-77, F21-78), porque dado fictício não deve virar cliente real. O arquivo só traz nome, razão social, documento, responsável e etiquetas, então serve para levar a lista a outra empresa, não como cópia completa. Três consequências: lá, as linhas cujo Responsável não é da equipe são recusadas até a coluna ser esvaziada ou trocada; os inativos entram ativos; e a exportação vai a 10.000 linhas, então acima de 1.000 é preciso dividir. Opções: (a) respeitar "Inativo" e criar o cliente inativo; (b) recusar também as linhas com "Inativo" em Sim; (c) ignorar "Exemplo" com aviso: os clientes de exemplo entram como clientes reais; (d) não aceitar o arquivo exportado.
9. **Permissão e trilha.** Recomendo **`cliente.gerenciar`, sem permissão nova** (F21-47; hoje Dono e Membro), porque a importação só faz o que a pessoa já faz um a um, e **um registro por importação na trilha, só com as quantidades** (F21-53); o cadastro um a um continua fora da trilha. Opções: (a) só o Dono importa (permissão nova); (b) sem registro na trilha; (c) um registro por cliente criado.
10. **Quem importou cada cliente ou contato.** Hoje os clientes e os contatos não guardam quem os criou nem quando, embora o RNF-AUD-02 peça isso. Recomendo **só o registro na trilha** (F21-53): diz quem importou, quando e quantos, mas não quais. Opção: (a) guardar quem criou e quando em cada cliente e contato, também no cadastro um a um, com migration e um PR a mais.
11. **Contato de cliente inativo.** A ficha não deixa mexer nos contatos de um cliente inativo, mas a API do cadastro um a um aceita um contato novo nele. Recomendo **recusar na importação, como a ficha** (F21-33), e abrir uma issue para a API. Opções: (a) recusar também na API, já neste marco; (b) aceitar na importação.
