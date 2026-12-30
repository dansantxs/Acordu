# Notas do desenvolvedor — F22c

## Premissas e decisões

**Conta**
- **Mais um motivo de "fica", além dos da D4:** registro na trilha de outra empresa. A indicação para a demonstração cria vínculo sem convite; tirada a indicação, só a trilha de lá mostra que a pessoa agiu. Erra para o lado de não apagar.
- **Contato já anonimizado não é outro uso** (decisão do Daniel em 30/12; F22-83): o convite aceito por ele não segura a conta, nem a sessão, o refresh e a trilha que ficaram na empresa dele. "Empresa dele" é a que tem convite aceito por esta conta de um contato já anonimizado. Equipe, vínculo, outro contato vivo ou inativo naquela empresa seguram pelas próprias colunas. Convite de contato que não se acha segura (na dúvida, fica).
- **A demonstração fica fora dessa exceção:** a indicação retirada só deixa a trilha de lá, e a consulta não separa a trilha da indicada da do contato. Quem foi contato anonimizado na demonstração tem a conta mantida ao ser anonimizado em outra empresa. Só pesa em conta real posta como contato na demonstração.
- **Trilha de papel sem outro sinal:** fora da demonstração, todo papel de equipe vem de convite aceito ou da criação da empresa, e por isso ignorar a trilha da empresa do anonimizado não esconde nenhum.
- **Limite conhecido:** equipe da própria demonstração sem convite, retirada, e depois contato de um cliente da demonstração. A trilha é da mesma empresa e não segura a conta. Só acontece na demonstração, com dados fictícios.
- **Login sem segundo fator e emissão de link de senha passam a travar e reler a conta.** Antes inseriam sessão e token sem trava, o que era inofensivo porque a conta não sumia; agora deixariam linhas de uma conta apagada. Efeito colateral bom: a senha redefinida entre a conferência e a sessão não abre sessão com a antiga.
- **Sair (logout) no mesmo instante** pode fazer a anonimização responder `409`: é só repetir, como nas outras disputas. O `ApagadorDeEmpresa` não trava as contas (não mexi): a disputa com a anonimização daria falha do job, refeito no dia seguinte.
- **O log de produção deixa de trazer os comandos SQL do EF** (`Logs__Formato=json`, só no provedor do console; os que falham saem). Em `Information`, que é o nível de hoje, o `DELETE FROM usuarios` diria no log se a conta foi apagada, contra a D4. Vale para toda a API; no desenvolvimento, nada muda.
- `IContasDoContato` é registrada fora do `AddInfrastructure`, porque depende de `OperadoresDaOperacao`: sem a lista, o contêiner não monta, em vez de tratar todos como não operadores.

**Refazer**
- O instante e o número são os da linha; a revogação de vínculo, links e sessões usa a hora do comando, que é quando ela acontece.
- A linha precisa ser **inteira** a mensagem. Um trecho igual dentro de outro texto do log não vale, para ninguém conseguir forjar uma anonimização por um campo que vá parar no log.
- Número já usado: a linha vai para o fim. Se fosse na ordem, o "próximo número" podia ser o de outra linha que ainda vem.
- O comando recusa banco com migration pendente, entrada vazia e `--sem-operadores` junto com a lista preenchida (código 2, sem tocar no banco).
- Não registra provedor de log: de um erro sai o tipo e o código do Postgres. Não escreve a linha 700: a original continua no log e serve para uma segunda restauração.
- `RefazerAnonimizacoes` só é registrada no contêiner do comando; no da API nada a resolve.
- As raízes que o núcleo toca não emitem evento, então nada vai à outbox (há teste).

## Experimentos

**Corte por `REVOKE ALL ON ALL TABLES … FROM acordu_app`** (Postgres 17 no Docker, Npgsql 10 com pool, os roles da Parte B). O `REVOKE` não esperou as transações abertas (menos de 50 ms).

| Situação na hora do corte | Resultado |
|---|---|
| Conexão aberta, comando novo (também já preparado) | recusado, `42501` |
| Conexão devolvida ao pool, e conexão nova | recusado, `42501` |
| Transação aberta que já gravou, comando novo | recusado, `42501`, e ela se desfaz |
| Transação aberta que já gravou, só o `COMMIT` | **passa** |
| Transação `REPEATABLE READ`, leitura nova | recusado, `42501` |
| Comando já em execução | **termina** |
| `SELECT 1` | passa: saúde da API não prova o corte |

Mesmo resultado por um PgBouncer 1.26 em modo de transação. **Não testado:** o pooler do Neon, que não dá para alcançar daqui; o guia manda conferir pela API antes de seguir. O corte se sustenta; por causa das duas exceções, o guia manda buscar o log só alguns minutos depois.

**Guia de ponta a ponta** (Postgres 17 no Docker): bundle das migrations como `acordu_migrator`, `pg_dump`, banco novo com a Parte B, `pg_restore --no-owner --no-privileges` e o comando pela **imagem**, como `acordu_app`. Refez numa empresa VENCIDA, apagou conta, sessão e vínculo; de novo, "já estava". Também: sem `-i`, sem as variáveis e em banco sem migrations, código 2.
- A imagem foi construída com um Dockerfile temporário igual ao do repositório mais o certificado do proxy deste ambiente. O `docker/api.Dockerfile` puro não constrói aqui por causa do proxy.
- **Não provado:** o Neon, o R2 e o `gcloud logging read` contra o log real. O formato `value(jsonPayload.message)` foi conferido com a biblioteca do próprio `gcloud` numa entrada montada à mão, uma mensagem por linha.

**SQL que gera as linhas a partir do banco antigo** (passo 4 do guia; Postgres 17 no Docker com o schema das migrations). Depois do `REVOKE`, o `acordu_app` é recusado e o `acordu_migrator`, dono das tabelas, lê. Com a sessão no fuso de São Paulo, a data sai em UTC com sete casas, e o comando leu as linhas e refez num banco de antes; repetidas, "já estava". A data como o Postgres a mostra (`2026-12-30 12:34:56.123456+00`) é recusada. A trilha guarda o autor original também na linha refeita, e a consulta serve num banco que já passou por uma restauração. A última casa é sempre zero: o Postgres guarda microssegundos. Não rodou no SQL Editor do Neon, só no `psql`.

## Retenção do log (F22-67, aceite manual feito)

O Daniel conferiu no console em 30/12/2026: o bucket `_Default` do Cloud Logging (Logging → Log Storage) guarda **30 dias**, mais que os 14 do backup. Está no setup-infra ("Restore em produção") e a regra no deploy §8.

O que o repositório configura não descarta a linha 700 (`Information`): o `appsettings.json` tem `Default: Information` e só `Microsoft.AspNetCore` em `Warning`; o `deploy.yml` não define nível de log; os filtros no código alcançam só o HttpClient do Discord e, desde este PR, os comandos SQL do EF, não a categoria do `RegistroDeAnonimizacao`. Não há sink nem filtro de exclusão no repositório; se há algum criado à mão no console, não foi conferido aqui.

## Para o F22d

- A prévia e a tela **não podem dizer** se a conta do portal vai ser apagada (F22-28): no máximo que o acesso ao portal acaba.
- A política (versão 3) pode dizer que a conta sem outro uso é apagada, e que os backups duram 14 dias; numa restauração, as anonimizações são refeitas.
- Contagens da prévia não devem usar `IContasDoContato`: a resposta dela é segredo entre empresas.
