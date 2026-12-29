# Design — F21: importar clientes e contatos por CSV

Spec: [spec.md](spec.md). Processo: skill `fabrica:processo` §3.3 (plugin `fabrica`) e `docs/processo.md`. ADRs: 0001, 0002, 0008, 0009, 0010, 0015, 0017, 0019. **ADR novo: nenhum** (§2). Notas e premissas: [notas/arquiteto.md](notas/arquiteto.md).

| | |
|---|---|
| **Status** | Aprovado |
| **Data** | 28/12/2026 |
| **Issue** | #318 |

Os comportamentos estão nos cenários; aqui fica o **como**. As 11 perguntas da spec §4 foram decididas pelo Daniel no chat em 28/12/2026 ("Aceitar as 11"): vale a recomendação de cada uma, e a §1.3 fica como registro do que as outras opções mudariam.

Em uma frase: a API lê o arquivo, a prévia só confere, a confirmação recebe o mesmo arquivo de novo, confere outra vez e grava tudo numa transação; nada do arquivo fica guardado. **Sem tabela nova, sem migration, sem pacote novo e sem variável de ambiente nova.**

## 1. Decisões

### 1.1 Pedem a escolha do Daniel

São as 11 perguntas da spec §4, respondidas lá, uma vez só. As perguntas 1 a 9 são de produto e não têm D própria. Duas nasceram deste design e ficam aqui com o lado técnico; as letras são as da spec.

1. **D1 — Quem importou cada cliente ou contato (= pergunta 10 da spec).** `clientes` e `contatos` não têm coluna de quem criou nem de quando: o RNF-AUD-02 não está implementado neles, e o cadastro um a um também não guarda isso.
   - **Recomendado:** só o registro na trilha (F21-53), com pessoa, hora e quantidades. Porque: marcar só os importados deixaria o dado pela metade, e o RNF-AUD-02 é de todas as entidades.
   - (a) Guardar em cada cliente e contato, também no cadastro um a um.
2. **D2 — Contato de cliente inativo (= pergunta 11 da spec)** (F21-33). A ficha não deixa, mas `POST /clientes/{id}/contatos` aceita.
   - **Recomendado:** a importação recusa a linha, como a ficha, e a diferença da API vira uma issue. Porque: quem importa vê a regra que já vê na tela, e o marco não altera uma rota em uso.
   - (a) Recusar também na API, já neste marco.
   - (b) Aceitar na importação, como a API: o contato entra num cliente que a tela não deixa editar.

### 1.2 Técnicas (valem pela recomendação se o G2 não disser outra coisa)

Aqui a (a) é sempre a recomendada.

3. **D3 — Quem lê o arquivo, e como a confirmação o recebe** (F21-15, F21-38, F21-42, F21-57).
   - (a) **Recomendado.** A API lê. `POST …/previa` e a confirmação recebem o mesmo arquivo em `multipart/form-data`; o navegador o guarda em memória entre as duas etapas. Porque: a confirmação tem de conferir tudo de novo de qualquer modo (F21-42), as regras ficam num lugar só, e nada fica no servidor.
   - (b) O navegador lê o CSV e manda JSON: leitor, codificação e limites em TypeScript, e a API ainda teria de validar tudo.
   - (c) A prévia guarda o arquivo (banco ou R2) e devolve um id: contraria o F21-57 e pede expurgo.
4. **D4 — Leitor de CSV** (F21-08 a F21-10).
   - (a) **Recomendado.** Próprio, `LeitorCsv` em `Application/Common/Csv`, ao lado do `EscritorCsv`: RFC 4180 com separador escolhido, uma máquina de estados pequena. Porque: a Application segue sem pacotes, o escritor já é próprio, e o teste de ida e volta entre os dois prova o formato.
   - (b) CsvHelper, Sep ou Sylvan: maduras, de licença permissiva e sem relação com provedor, mas o mapeamento por classe não ajuda aqui (número da linha da planilha, todas as colunas com erro, apóstrofo), e sobra uma dependência para o trecho fácil.
5. **D5 — Codificação e separador** (F21-06, F21-07; pergunta 5).
   - (a) **Recomendado.** UTF-8 estrito (com ou sem BOM); se os bytes não forem UTF-8 válido, Windows-1252 por `CodePagesEncodingProvider.Instance.GetEncoding(1252)`, sem registrar o provedor global. Ele vem no runtime do .NET, sem pacote (conferido aqui com o SDK 10.0.116). O separador é o que reconhece mais cabeçalhos na primeira linha, entre `;` e `,`; no empate, `;`. Porque: texto acentuado em 1252 quase nunca é UTF-8 válido, então não há adivinhação estatística; e contar cabeçalhos reconhecidos não erra com vírgula dentro de um valor.
   - (b) `Encoding.Latin1`: dispensa o provedor, mas erra `€`, `–` e as aspas curvas do Excel (0x80 a 0x9F).
   - (c) Tabela própria dos 32 bytes que diferem do Latin1: funciona, mas refaz o que o runtime tem.
6. **D6 — Reconhecer quem já existe** (F21-20 a F21-23, F21-29 a F21-32, F21-58).
   - (a) **Recomendado.** Uma consulta traz `Id`, `Nome`, `Documento` e `Ativo` de todos os clientes da empresa, menos os de exemplo, e um índice em memória responde por documento e por nome. A chave do nome sai de uma função só, em C# (`ChaveDeNome`: decomposição Unicode sem as marcas, maiúsculas, espaços juntos e aparados), usada nos dois lados da comparação, nos cabeçalhos e no Responsável. Porque: são 10 mil linhas curtas numa ida ao banco, e não existe uma segunda regra em SQL para divergir da primeira.
   - (b) `lower(unaccent(nome))` no Postgres com a lista de chaves: `unaccent` e a decomposição do .NET tratam alguns caracteres de forma diferente, `unaccent` não é `IMMUTABLE` (sem índice direto), e a regra ficaria escrita duas vezes.
   - (c) Coluna normalizada em `clientes`, com índice: rápida em qualquer volume, mas pede migration e preenchimento. Fica para quando uma empresa passar muito de 10 mil clientes.
7. **D7 — A mesma validação do cadastro, com todos os erros de uma vez** (F21-16, F21-17, F21-34). O domínio lança no primeiro erro.
   - (a) **Recomendado.** `ValidacaoDaLinha` (Application) chama as fábricas do domínio uma vez por coluna, com valores válidos fixos nas outras (`Cliente.Criar("x", documento, null)`, `new Endereco(cep, "x", …)`), e junta as mensagens. Sem erro, a entidade nasce pelas mesmas chamadas do `ComandosCliente`. Porque: nenhuma regra nem mensagem é copiada, e o domínio não muda.
   - (b) O domínio ganha um validador que acumula erros: mais limpo, mas reescreve `Cliente`, `Endereco` e `Texto` e o tratamento de erro de quem já os usa.
   - (c) Validação própria da importação: duplica as regras e diverge com o tempo.
   - Um teste percorre as colunas e compara a mensagem da prévia com a do `POST /clientes` e a do `POST …/contatos` para o mesmo valor.
8. **D8 — Confirmações simultâneas e corrida com o cadastro** (F21-43, F21-70). Não há índice único em documento nem em nome, e o cadastro aceita repetidos.
   - (a) **Recomendado.** `pg_advisory_xact_lock` com chave derivada do `TenantId`, na transação da unidade de trabalho, aberta antes como no `GeradorProtocolo`. A leitura de quem já existe vem **depois** da trava, em outro comando, pela mesma razão da convenção §1 ("Regra entre uma raiz da empresa e uma de rastro"). Uma trava só para clientes e contatos da empresa. Porque: solta sozinha no commit ou no rollback, funciona no pooler do Neon em modo transação (a trava de sessão não funcionaria, ADR 0010 §6), não grava linha e não segura o cadastro um a um.
   - (b) Linha própria em `contadores`, como o protocolo: funciona, mas grava só para travar, fora do change tracker.
   - (c) `SELECT … FOR UPDATE` no `tenants`: disputa com a mudança de situação e com o que mais atualiza a empresa.
   - (d) Índice único em documento: contraria a spec (o cadastro aceita repetido) e não cobre o nome.
   - **O cadastro um a um não entra na trava.** Se alguém cadastra o mesmo cliente no instante da confirmação, os dois podem ficar, como hoje com dois cadastros à mão (spec §3); a importação seguinte vê os dois como "já existe". No contato (F21-70), o índice único parcial (cliente e e-mail, ativos) barra: a importação inteira se desfaz e responde `409 conflito-versao`, "Os dados mudaram durante a importação. Nada foi gravado; tente de novo.".
   - **Quem traduz esse `409`.** Hoje a violação de unicidade é uma `DbUpdateException`, que o `ManipuladorExcecoes` responde com `500`. Segue-se o padrão do F17 (convenções §1, `IEntregasFormais.MarcacaoSimultanea`): a porta da importação, `IImportacaoClientes`, tem `ContatoSimultaneo(Exception)`, e só a Infrastructure vê o Npgsql, conferindo `UniqueViolation` e o nome do índice. O caso de uso envolve o `SalvarAsync` num `catch … when` e lança `ListaDesatualizadaException` com a mensagem acima, que o `ManipuladorExcecoes` já responde como `409 conflito-versao`. O índice ganha a constante e o `HasDatabaseName` com o nome que já tem, `ix_contatos_cliente_id_email`: sem migration. Outra `DbUpdateException` continua `500`.
9. **D9 — Como a pessoa recebe as linhas recusadas** (F21-44, F21-45, F21-57).
   - (a) **Recomendado.** O CSV vem pronto na resposta da prévia e da confirmação (`arquivoRecusadas`, base64 dos bytes do `EscritorCsv`; nulo sem linha com erro), e o navegador só o salva. Porque: um escritor só, com a mesma proteção contra fórmula, e o arquivo é exatamente o daquele resultado. Custo: até uns 3 MB de resposta no pior caso (2 MB todos com erro).
   - (b) O navegador monta o CSV com os valores das linhas: duplica o formato e a neutralização em TypeScript.
   - (c) Rota própria que recebe o arquivo de novo: uma terceira leitura, que pode divergir do resultado mostrado.
10. **D10 — Rotas** (F21-01, F21-47, F21-48).
    - (a) **Recomendado.** `/api/v1/importacoes/clientes` e `/api/v1/importacoes/contatos`, cada uma com `GET /modelo.csv`, `POST /previa` e `POST` na raiz (confirma); todas com `cliente.gerenciar`. Porque: os contatos importados são de vários clientes e não cabem em `/clientes/{id}/contatos`, e outra importação futura tem onde entrar.
    - (b) `/clientes/importacao…`: junto do recurso, mas os contatos ficariam com um caminho torto.
    - (c) Uma rota só com `?confirmar=true`: um parâmetro esquecido grava.
11. **D11 — Apóstrofo da exportação** (F21-54, F21-55).
    - (a) **Recomendado.** O leitor tira **um** apóstrofo inicial só quando o caractere seguinte é um dos que o `EscritorCsv` neutraliza (`=`, `+`, `-`, `@`, tabulação, `\r`), com a lista partilhada entre os dois. `'Kombi` e `'s-Hertogenbosch` ficam como estão. O único valor que muda é o que já começava por apóstrofo **seguido** de um desses caracteres (`'=x`): no arquivo ele é idêntico ao neutralizado, e a diferença não pode ser recuperada.
    - (b) O escritor passar a dobrar o apóstrofo original: tira a ambiguidade, mas muda o formato de todas as exportações por um caso raríssimo.
12. **D12 — Tela** (F21-59 a F21-69).
    - (a) **Recomendado.** Rota própria `/clientes/importar`, numa página só: escolha (clientes ou contatos), modelo, arquivo, prévia, resultado. A prévia usa a `Tabela` de `shared/tabela`, 50 linhas por página, com o filtro de situação e a página no estado da tela, porque o arquivo só existe em memória e recarregar perde os dois. Porque: mil linhas de grade de uma vez pesam no navegador, e a `Tabela` já resolve teclado, leitor de tela, rolagem na própria caixa e temas.
    - (b) Janela sobre a lista: pouco espaço para a tabela e para os erros, e fechar sem querer perde a prévia.
    - (c) Todas as linhas com rolagem virtual: comportamento novo no invólucro, a conferir com leitor de tela.
13. **D13 — Só leitura na confirmação** (F21-52; ADR 0015).
    - (a) **Recomendado.** Depois de ler o arquivo e antes de travar, o caso de uso confere a situação, como o `ComandosExemplos` já faz; a guarda da gravação continua como barreira. Porque: sem isso, um arquivo só com linhas "já existe" não gravaria nada, a guarda não agiria e a resposta seria `200`, contra o F21-52.
    - (b) Só a guarda: menos código, com esse furo.

**Conferência contra os ADRs aceitos:** nenhuma contradição. 0001 e 0010: sem pacote, SDK nem configuração nova. 0002: leituras sob os filtros globais; a trava não lê dado. 0008: um registro na mesma transação. 0009: abaixo, "Tempo real". 0015: o D13 soma uma conferência à guarda, não a troca. 0019: o item 1 trata das listagens paginadas no servidor; aqui o invólucro continua sem filtrar nem paginar, e quem recorta a resposta já recebida é a tela.

### 1.3 Perguntas da spec §4 e o que cada resposta move

1. **Já existe.** (a) Atualizar: `Editar` e `DefinirCadastro` nas existentes, regra para coluna ausente (apaga ou mantém?), versão entre prévia e confirmação, trilha por cliente; um PR a mais, e mudam F21-20, F21-21 e F21-40. (b) Perguntar linha a linha: idem, mais a escolha no corpo da confirmação. (c) Só pelo documento: o índice do D6 perde o nome, e o F21-21 muda.
2. **Linhas com erro.** (a) Tudo ou nada: a confirmação recusa com erro no arquivo; o CSV das recusadas ainda ajuda na prévia; mudam F21-38 e F21-42.
3. **Contatos.** (a) e (b) Um arquivo só: colunas de contato no de clientes; o F21d e o F21e deixam de existir como rotas e entram no F21b e no F21c; mudam F21-04, F21-29 a F21-37, F21-72 e F21-73.
4. **Limites.** (a) 5.000 linhas: só as constantes e a medida do F21-58, com o risco R1 maior. (b) 10.000: medir antes; pode pedir gravação em lotes, contra o "todas ou nenhuma" do F21-41.
5. **Formatos.** (a) Só o do modelo: o D5 vira uma recusa; mudam F21-06 e F21-07.
6. **Repetição.** (a) Todas com erro ou (b) puladas: muda só a classificação, no F21b e no F21d.
7. **Responsável.** (a) Importar sem ele: situação "nova" com aviso, um campo a mais na linha. (b) Aceitar também o e-mail: mais uma chave no índice da equipe.
8. **CSV exportado.** (a) Respeitar "Inativo": coluna conhecida e `Inativar()` na criação; muda o F21-28. (b) Recusar também "Inativo" em Sim: um erro por linha, e a coluna passa a ir ao CSV das recusadas, como "Exemplo"; muda o F21-28. (c) Ignorar "Exemplo" com aviso: a coluna sai das conhecidas; mudam F21-27, F21-44 e F21-77. (d) Não aceitar: recusa pelo cabeçalho "Inativo"; saem F21-27, F21-28, F21-77 e F21-78.
9. **Permissão e trilha.** (a) Só o Dono: permissão nova no catálogo e migration de dados nos papéis. (b) Sem registro: sai o F21-53. (c) Um por cliente: ação nova por linha, até 1.000 registros por importação.
10. **Quem importou** (D1). (a) Colunas `criado_por` e `criado_em` em `clientes` e `contatos`: migration aditiva, preenchidas também no cadastro um a um, e um PR a mais antes do F21c; os cadastrados até hoje ficam sem valor; cenário novo na spec, modelo de domínio e segurança §8 mudam.
11. **Contato de cliente inativo** (D2). (a) Também na API: `422 transicao-invalida` em `POST /clientes/{id}/contatos`, no F21d, com cenário novo e o contrato §4.2; a issue deixa de ser necessária. (b) Aceitar: o F21-33 muda e o F21d perde essa recusa.

### 1.4 Decisões de implementação (sem portão)

- **Resposta da prévia:** `200 { linhasDoArquivo, novas, jaExistem, comErro, colunasIgnoradas: [], linhas: [{ numero, nome, situacao, motivo, erros: [{ coluna, mensagem }], clienteExistente: { id, nome, ativo } | null }], arquivoRecusadas }`, com `situacao` `NOVA`, `JA_EXISTE` ou `COM_ERRO`. Na de contatos, `cliente` traz o nome do cadastrado (F21-29). **Da confirmação:** `200 { gravadas, puladas, recusadas, linhas, arquivoRecusadas }`, com `GRAVADA` no lugar de `NOVA`. DTOs internos; o portal não tem rota.
- **Ordem na confirmação:** permissão (`403`, pela política da rota, antes de ler o corpo) → tamanho (`413`) → arquivo (`400`) → situação (`422`) → trava → leitura de clientes e equipe → conferência das linhas → `Adicionar` → trilha → `SalvarAsync`. Sem linha nova, `SalvarAsync` só encerra a transação, sem registro na trilha.
- **Erros do arquivo inteiro:** `400 validacao` em `errors.arquivo` (F21-03, F21-04, F21-11 a F21-13, F21-75, F21-76). A ordem é: envio sem arquivo, arquivo vazio, o que não é CSV, coluna que falta, coluna repetida, linhas (aspas abertas, limite de 1.000, nenhuma linha). O que não é CSV vem antes das colunas para a mensagem não repetir conteúdo de um binário.
- **Envio sem arquivo** (F21-76): corpo que não é formulário, sem o campo `arquivo` ou com mais de um arquivo cai na mesma recusa em `errors.arquivo`. A rota não copia a do logo, que lança `BadHttpRequestException` e responde um `400` sem o campo.
- **Aspas abertas** (F21-75): o `LeitorCsv` guarda a linha em que o campo abriu; se o arquivo termina dentro dele, a recusa cita essa linha.
- **Mesma leitura nas duas etapas** (F21-71): a prévia e a confirmação chamam o mesmo leitor do envio, antes de qualquer outra conferência, e por isso recusam igual.
- **Tamanho** (F21-14): 2 MB = 2 × 1024 × 1024 bytes. Tipo novo `413 arquivo-grande-demais` (o de hoje fala em anexo). O corpo tem teto de 2 MB mais 64 KB de envelope; o `413` do Kestrel nessas rotas vira a mesma mensagem. O navegador confere antes de enviar. A leitura usa o `FormularioComAnexos` com o campo `arquivo`. Hoje o `LerAsync` chama `ReadFormAsync` sem `FormOptions`, e o padrão do ASP.NET põe em arquivo temporário o que passa de 64 KB; ele ganha um parâmetro opcional com o limite de memória (`MemoryBufferThreshold`), que a importação passa acima do teto do corpo (F21-57). As outras rotas não mudam.
- **Não é CSV** (F21-12): assinatura de `TiposDeArquivo` (ZIP, OLE, PDF, imagens), byte nulo ou caractere de controle fora de tabulação, `\r` e `\n`. O `EhTexto` de lá não serve sozinho: recusa Windows-1252. UTF-16 cai aqui, com a mensagem que pede para salvar como CSV.
- **Linhas:** o número é o do registro, contando os em branco, porque um campo com quebra de linha ocupa uma linha só na planilha. Em branco é o registro sem nenhum valor. A leitura para na 1.001ª linha de dado. Linha com campos a mais fica com erro mesmo que eles estejam vazios (F21-10); com campos a menos, os que faltam contam como vazios.
- **Colunas:** `ColunasImportacao` lista as de cada arquivo com cabeçalho e obrigatoriedade; o modelo, a leitura e as recusadas usam a mesma lista. "Linha" e "Erros" são conhecidas e ignoradas sem aviso (F21-45). "Exemplo" é conhecida só no arquivo de clientes, fora do modelo e das ignoradas (F21-77); "Inativo" é desconhecida e aparece entre as ignoradas (F21-28). Coluna sem título não conta como repetida e é ignorada só na linha em que a célula está vazia; com valor, é campo a mais (F21-10), porque a planilha completa o cabeçalho com títulos vazios ao salvar. O modelo sai pelo `RotasCsv.Arquivo`, `modelo-clientes.csv` e `modelo-contatos.csv`.
- **"Exemplo"** (F21-77, F21-44): comparada pela `ChaveDeNome`. "Sim" é erro na coluna, "Não" e vazio passam, e outro valor também é erro ("use Sim ou Não"), para um engano não virar cliente real. O CSV das recusadas tem as colunas do modelo, "Exemplo" se o arquivo enviado a tinha, "Linha" e "Erros".
- **Situação da linha:** documento válido procura por documento em todos e, se não achar, pelo nome só entre os sem documento; linha sem documento procura pelo nome em todos; documento inválido só casa pelo nome com cliente sem documento, senão fica com erro. "Já existe" vem antes dos erros. Repetição no arquivo compara só com as linhas aceitas até ali.
- **Documento estragado** (F21-19): a mensagem do cadastro mais a sugestão de formatar a coluna como texto, quando o valor tem notação científica, só dígitos com menos de 14 e quantidade diferente de 11, ou 11 dígitos que viram CNPJ válido com zeros à esquerda.
- **Endereço:** existe se qualquer das sete colunas tem valor, como no formulário; então CEP, Logradouro, Cidade e UF são exigidos, cada erro na sua coluna.
- **Contato e cliente:** cliente de exemplo conta como não encontrado (F21-31). Documento do cliente e Cliente vazios dão um erro só, na coluna Documento do cliente (F21-72). Mais de um cliente com o dado é erro mesmo que só um esteja ativo (F21-32). Documento não encontrado não cai no nome, e a mensagem sugere deixar a coluna vazia para ligar por ele (F21-73): um cliente cadastrado sem documento é pulado na importação de clientes e, sem essa dica, o contato dele nunca acharia o cliente.
- **Gravação de contatos:** uma consulta traz os clientes citados, com os contatos, e `Cliente.AdicionarContato` roda em cada um. Quem inativa um cliente no mesmo instante não é barrado, como no cadastro um a um.
- **Trilha** (F21-53): ação `cliente.importacao`, alvo `importacao` sem id, `dados` `{ tipo: "CLIENTES" | "CONTATOS", gravadas, puladas, recusadas }`; frase no `FraseAuditoria` e na *fixture* `frases-auditoria.json`. No mesmo PR (F21c) vão os rótulos: a área nova "Clientes" em `AREAS_ACAO`, com `cliente.importacao` ("Clientes ou contatos importados"), para o filtro da auditoria oferecê-la, e o alvo `importacao` ("Importação") em `ROTULOS_ALVO` (os dois em `apps/web/src/features/auditoria/acoes.ts`) e nos `Tipos` do `CsvAuditoria`. Sem isso, a tela e o CSV mostrariam o código cru.
- **Tempo real:** criar cliente não emite evento de domínio, então nada vai à outbox nem por e-mail (F21-46), mas cada `Cliente` incluído gera um sinal `cliente`. Mil sinais passam do canal de 256 por conexão, que descarta os mais antigos; basta um para o front reler `['clientes']`, e o ADR 0009 aceita a perda. No nível 0 o SSE está desligado. Sem mudança. Importar só contatos não sinaliza, como hoje ao adicionar um. Quem importou vê a lista nova porque a tela invalida `['clientes']` (F21-65).
- **Limite de requisições:** nenhum novo. A rota pede sessão e permissão, o corpo é pequeno e a trava enfileira as confirmações da empresa; as exportações também não têm.
- **Borda e Cloud Run:** o Worker repassa o corpo em fluxo, e a API tem 1 vCPU e 512 MiB; 2 MB de arquivo e 10 mil clientes em memória cabem. Nada muda no `deploy.yml`.
- **Log:** nenhuma linha nova com conteúdo, nome do arquivo ou valor; exceção da importação não leva valor da linha na mensagem.
- **Tela:** "Importar" fica ao lado de "Novo cliente" e no estado vazio, como link, também na empresa só leitura (modelo e prévia funcionam); só o botão de confirmar leva `grava`. O arquivo é copiado para a memória ao ser escolhido, para a prévia e a confirmação mandarem os mesmos bytes. A confirmação sai pelo `useEnvioUnico`; com uma prévia no ar, a troca de arquivo espera. Totais e erros numa região anunciada; depois de confirmar, o foco vai ao título do resultado. A `Paginacao` ganha o modo sem endereço (`aoMudar`, com botões). A escolha entre clientes e contatos é `RadioGroup` (convenções §4).
- **Tamanho do app:** a rota é carregada sob demanda e entra em `comTabela` e `semGraficos` do `tamanho.json`; na entrada só cresce o registro da rota. Sem `<style>` novo, a CSP não muda.

### 1.5 Riscos

- **R1 — Tempo da confirmação** (F21-58). A guarda de só leitura procura a raiz de cada filha (endereço, contato) varrendo todas as entradas do change tracker (`AcorduDbContext.TenantDe`): com mil filhas são da ordem de um milhão de comparações. O F21e mede; se pesar, indexa as raízes pela chave no mesmo PR, sem mudar a regra. A medida é local (`[FatoDeDesempenho]`); o Neon em produção é mais lento, então uma importação real no limite entra nas conferências do deploy.
- **R2 — Etiqueta com vírgula.** O formulário não deixa criar, mas a API aceita; exportada e importada em outra empresa, vira duas. Aceito.
- **R3 — Planilha que reescreve o arquivo.** O Excel pode mudar documento e telefone ao salvar; o F21-19 cobre o documento, e a ajuda explica como formatar a coluna.

## 2. Impacto nos documentos

- **ERS:** RF-CLI-09 a 11, RNF-SEG-13, RNF-DES-05, RNF-ACE-02 e RNF-AUD-01 já estão neste PR; depois do G2, sai o "até o G2" de cada um.
- **ADR:** nenhum novo nem alterado. As duas regras que outro marco seguiria são de código e viram **convenções**, no PR que cria cada uma:
  - §3, "Importação CSV" (F21a): leitor único, codificação e separador, erros do arquivo em `errors.arquivo`, apóstrofo simétrico ao do escritor (D3, D4, D5, D11);
  - §1, "Trava por empresa" (F21c): `pg_advisory_xact_lock` na transação da unidade de trabalho e leitura posterior à trava (D8).
- **Contrato da API:** seção nova 4.4, "Importação" (F21a a F21e); §11a, ação `cliente.importacao` (F21c); §13 e §14, `arquivo-grande-demais` no `413` (F21a) e o `409` da corrida de contatos (F21-70, F21e). **OpenAPI:** `interno.json` e tipos do SPA do F21a ao F21e; `portal.json` e `operacao.json`, nenhum.
- **Read side:** seção nova curta: o índice de clientes em memória e a chave do nome (F21b); a medida do F21-58 (F21e).
- **Segurança:** §3.1, rotas sob `cliente.gerenciar` (F21a, F21c, F21d, F21e); §6, arquivo não guardado, conteúdo fora do log e apóstrofo na volta (F21a, F21c); §8, ação nova (F21c).
- **Modelo de domínio:** nenhum; `Cliente` e `Contato` não mudam.
- **Deploy e CI, setup de infra:** nenhum. **Migration:** nenhuma (só na opção (a) da pergunta 9 ou na (a) da 10).
- **Estrutura do repositório:** `Application/Clientes/Importacao`, `LeitorCsv` em `Common/Csv` (F21a); `features/clientes/importacao` e a rota `/clientes/importar` (F21f).
- **Fluxo BPMN:** nenhum; o fluxo não tem o passo de cadastrar clientes.
- **Política de privacidade:** nenhuma; nenhum dado, prazo ou fornecedor novo.
- **Ajuda e Novidades:** seção de Clientes, captura nova pelo bot e nota para a equipe (F21f). O guia do portal não muda.
- **README e `docs/estado.md`:** Status e Roadmap no começo (orquestrador) e no F21f.

## 3. Divisão em PRs

Cada PR contra a `main`, sem empilhar, com testes e CI verde, um depois do merge do anterior, nesta ordem. Do F21a ao F21e a importação só existe na API: a `main` pode ir para produção em qualquer ponto, sem tela que a chame. O F21f traz a tela inteira de uma vez, com tudo o que ela chama já publicado.

| PR | Entrega | Camadas | Cenários |
|---|---|---|---|
| F21a | Leitura do arquivo e a rota da prévia de clientes, ainda só com ela: `LeitorCsv`, codificação, separador, apóstrofo, limites, recusas do arquivo, `ColunasImportacao` dos dois arquivos, `ChaveDeNome`, limite de memória no `FormularioComAnexos`; rotas dos dois modelos | Application, Api; contrato §4.4, §13, §14, OpenAPI, convenções §3, segurança §3.1, §6, estrutura | F21-01, F21-02, F21-03, F21-05, F21-06, F21-07, F21-08, F21-09, F21-10, F21-11, F21-12, F21-13, F21-14, F21-75, F21-76 |
| F21b | Conferência das linhas de clientes na prévia: índice de quem já existe, equipe, `ValidacaoDaLinha`, repetição, "Exemplo", situação de cada linha | Application, Infrastructure, Api; contrato §4.4, OpenAPI, read side | F21-15, F21-16, F21-17, F21-18, F21-19, F21-20, F21-21, F21-22, F21-23, F21-24, F21-25, F21-27, F21-28, F21-51, F21-74, F21-77, F21-78 |
| F21c | Confirmação de clientes: trava, conferência de novo, gravação atômica, só leitura, trilha com a frase e os rótulos na tela e no CSV da auditoria; `arquivoRecusadas` na prévia e na confirmação | Application, Infrastructure, Api, web (`features/auditoria/acoes.ts`); contrato §4.4, §11a, OpenAPI, convenções §1, segurança §3.1, §6, §8 | F21-26, F21-38, F21-41, F21-42, F21-44, F21-45, F21-52, F21-53, F21-54, F21-55, F21-57 |
| F21d | Prévia de contatos: ligação ao cliente e situação de cada linha, sobre as peças do F21a e do F21b, com `arquivoRecusadas` | Application, Infrastructure, Api; contrato §4.4, OpenAPI, segurança §3.1 | F21-04, F21-29, F21-30, F21-31, F21-32, F21-33, F21-34, F21-35, F21-36, F21-37, F21-50, F21-72, F21-73 |
| F21e | Confirmação de contatos, com o `409` da corrida com o cadastro um a um; permissões, isolamento, repetição do envio e desempenho das duas importações | Application, Infrastructure, Api; contrato §4.4, §14, OpenAPI, read side, segurança §3.1 | F21-39, F21-40, F21-43, F21-46, F21-47, F21-48, F21-49, F21-58, F21-70, F21-71 |
| F21f | Tela: "Importar" na lista, `/clientes/importar`, `Paginacao` sem endereço, fumaça com CSP e axe, `tamanho.json`, ajuda, captura e Novidades; spec `Concluída`, `aoConcluirMarco`, `Closes #318` | web; estrutura, `README.md`, `docs/estado.md` | F21-56, F21-59, F21-60, F21-61, F21-62, F21-63, F21-64, F21-65, F21-66, F21-67, F21-68, F21-69 |

Conferência: 78 cenários, cada um em exatamente um PR (15, 17, 11, 13, 10 e 12).

- **Prévia em duas partes:** a rota nasce no F21a para os cenários de leitura serem testados por ela. Até o F21b, só há erro de linha para campos a mais e Nome vazio, e as outras saem `NOVA`; a descrição da rota no contrato diz isso, e o F21b tira o aviso. Nada grava antes do F21c, e nenhuma tela a chama.
- **Cenário que vale para clientes e contatos:** o que cita os dois, ou todas as rotas, conta no PR em que o último deles existe: F21-04 no F21d; F21-40, F21-43, F21-47 a F21-49 e F21-71 no F21e. O F21a, o F21b, o F21c e o F21d já testam a sua parte (permissão, contato do portal, outra empresa, arquivo recusado na confirmação, duas confirmações juntas), para nenhuma rota chegar à `main` sem esses testes. Os outros comuns (F21-44, F21-45, F21-52 a F21-55 e F21-57) contam no F21c, já verificáveis com clientes, e o F21d e o F21e os repetem nas rotas de contatos.
- **F21-14:** o `TestServer` não aplica o teto do Kestrel; o teste funcional cobre o arquivo acima de 2 MB, e a tradução do `413` do Kestrel tem teste de unidade.
- **F21-44:** o conteúdo do arquivo conta no F21c; o F21f testa o botão de baixar.
- **F21-53:** a API conta no F21c, com o Vitest dos rótulos em `acoes.test.ts`.
- **F21-70:** teste de integração com uma segunda conexão, que grava o contato entre a leitura e o `SalvarAsync`.

## 4. Registro

Uma linha por PR: o que entrou e as decisões não óbvias que surgiram na implementação.

- 28/12 — rascunho; ajustado à spec revisada (11 perguntas, F21-70).
- 28/12 — segunda revisão (78 cenários): a rota da prévia nasce no F21a e os contatos se dividem em dois PRs (seis no total); quem traduz o `409` do F21-70; rótulos da trilha; "Exemplo" em Sim é erro.
- 28/12 — G2: PR #393 mesclado, com a recomendação das 11 perguntas.
- 28/12 — **F21a:** leitor de CSV, decodificação, recusas do arquivo, `ColunasImportacao`, `ChaveDeNome`, os dois modelos e a rota da prévia de clientes, parcial até o F21b. Não óbvio: aspas abertas já no cabeçalho dão a recusa das aspas, e não a de coluna que falta (F21-75); a rota não usa `.Accepts`, que responderia `415` antes do `403` e no lugar do `400` em `errors.arquivo`; multipart ilegível conta como envio sem arquivo; U+FFFE torna o arquivo "não é CSV", porque é o único caractere que faz a `ChaveDeNome` lançar; coluna desconhecida repetida é citada pela posição, para o título não ir ao log; `jaExistem`, `motivo`, `clienteExistente` e `arquivoRecusadas` só entram na resposta quando tiverem significado (F21b e F21c).
- 28/12 — **F21b:** situação de cada linha de clientes (`ConferenciaDeClientes`, `IndiceDeClientes`, `IndiceDaEquipe`, `ValidacaoDaLinha`), com duas consultas por prévia. Não óbvio: "Exemplo" em Sim (F21-77) e campos a mais (F21-10) vencem o "já existe", e o termo da spec §2 passou a dizer isso; a linha com erro não conta como a primeira na repetição; `DefinirEtiquetas` para na 11ª etiqueta distinta e a `ChaveDeNome` normaliza caractere a caractere, porque uma célula enorme custava o quadrado do tamanho; a limpeza da mensagem de erro virou `ErroDeCampo.Mensagem`.
- 28/12 — **F21c:** confirmação de clientes (`ConfirmacaoImportacaoClientes`), trava por empresa, CSV das recusadas e a ação `cliente.importacao` na trilha, com os rótulos na tela. Não óbvio: valor preenchido sob coluna sem título é campo a mais (amplia o F21-10), porque a planilha completa o cabeçalho ao salvar e a linha entraria com valores trocados de coluna; nas recusadas, esses valores vão depois de "Erros"; sem linha nova, a resposta é `200` e nada vai à trilha; `SituacaoDaLinha` é um enum só para as duas rotas. Fechou as pendências da revisão da spec (F21-24, F21-28, F21-44) e o comentário da `ChaveDeNome`.
- 29/12 — **F21d:** prévia de contatos (`PreviaImportacaoContatos`, `ClientesParaLigar`, `ConferenciaDeContatos`), com duas consultas: os clientes e os contatos ativos só dos citados. Não óbvio: contato ativo de cliente inativo sai "já existe", e não com o erro do F21-33, pelo termo da spec §2; o erro de ligação se soma aos das colunas; a sugestão do F21-73 só sai com um único cliente daquele nome e, se ele tem outro documento, avisa antes, porque pode ser outra empresa.
- 29/12 — **F21e:** confirmação de contatos (`ConfirmacaoImportacaoContatos`), com a parte comum das duas em `GravacaoDaImportacao`, e o `409` da corrida com a ficha (`ContatoSimultaneo`). Não óbvio: a confirmação confere e grava sobre a mesma leitura dos contatos, porque com duas um contato cadastrado entre elas daria `422` com o e-mail na mensagem; o `409` vale também para reativar ou trocar o e-mail pela ficha; incluir contato não muda a versão do cliente. Medida do F21-58: pior caso 0,4 s, contra 10 s (read side); a guarda do R1 custa até 0,2 s e ficou como está; os 30 s do comando na espera pela trava pediriam cerca de 90 confirmações na fila da mesma empresa. Coluna Teste completa para tudo o que é da API.
- 29/12 — **F21f:** a tela (`/clientes/importar`), "Importar" na lista, a fumaça, a ajuda, Novidades e o fechamento do marco. **Diferença do §2:** com uma prévia no ar, trocar o arquivo não espera; a anterior é cancelada, e a resposta atrasada, descartada. Durante a confirmação, o arquivo e o tipo ficam indisponíveis. Não óbvio: a prévia só vale na empresa em que foi feita, então a tela recomeça na troca de empresa e o arquivo só sai com o token dela (`sessaoDaImportacao`); sem a resposta da confirmação, a tela diz que não dá para saber se gravou e que repetir é seguro; a `Paginacao` passa a escrever o milhar com ponto em todas as listagens. Limitação: ida e volta de empresa com a confirmação no ar não mostra que ela ainda está em andamento; o aviso do fim sai. Fora do marco: #394 e #401.
- 29/12 — conferido no deploy de 29/12 (`2fe7871`, execução 52581728479): sem migration a aplicar, health verde nos passos do workflow. Faltam à mão: a importação real de 1.000 linhas com o tempo (F21-58), o modelo e as recusadas no Excel e no LibreOffice, e a tela com leitor de tela, no Firefox e no Safari.
