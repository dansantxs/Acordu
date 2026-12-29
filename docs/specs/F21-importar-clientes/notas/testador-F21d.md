# Notas do testador — F21d (prévia de contatos)

Parecer: aprovado com ressalvas. Nenhum defeito encontrado.

Acrescentados em `ImportacaoClientesTests.ContatosAceite.cs`: modelo, exportado e recusadas na rota trocada (F21-04); CNPJ alfanumérico, documento formatado, nome com espaços repetidos, e cliente de exemplo ou de outra empresa sem criar ambiguidade (F21-29 a F21-31); recusadas de um arquivo Windows-1252 com vírgula e campos a mais, salvas pela planilha com as colunas completadas (F21-44, F21-45, F21-54).

Ressalvas:

- Premissa 1 do desenvolvedor: contato ativo de cliente inativo sai "já existe", e não com o erro do F21-33. Segue o termo "já existe" da spec §2; vale aparecer na descrição do PR.
- F21-44, F21-45, F21-47 a F21-49 e F21-57: a parte da prévia de contatos está testada (`PreviaDeContatos_LinhasRecusadas_*`, `PreviaDeContatos_RecusadasSalvasPelaPlanilha_*`, `ModelosEPrevia_Leitor_403AntesDoArquivo`, `ModelosEPrevia_ContatoDoPortal_403`, `PreviaDeContatos_ClienteEContatoDeOutraEmpresa_*`, `PreviaDeContatos_AceitaERecusada_NadaDoArquivoNoLog`), mas a coluna Teste desses cenários não foi mexida neste PR.

## Segunda passada (devolução 1: homônimo com outro documento)

Aprovado, sem defeito. As ressalvas acima continuam. Acrescentado `PreviaDeContatos_DocumentoSemClienteComNomeNaColuna_MensagemConformeOCadastroSemODocumentoDele`: as três mensagens (cliente do nome sem documento, com outro documento, nenhum ou ambíguo), também com cliente inativo, de exemplo ou só de outra empresa; a mensagem nas recusadas; nenhum documento cadastrado na resposta nem no CSV; as duas saídas sugeridas funcionam.

Observação: com o cliente do nome inativo, a mensagem sugere ligar por ele e a prévia seguinte pede para reativar (premissa 4 do desenvolvedor).
