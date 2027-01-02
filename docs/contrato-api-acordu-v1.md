# Acordu — Contrato da API (v1)

| | |
|---|---|
| **Versão** | 0.1 |
| **Data** | 30/09/2026 |
| **Estilo** | REST sobre HTTP, JSON. API-first (SPA interna + portal do cliente; app mobile no futuro). |
| **Base** | `/api/v1` (interna), `/api/v1/portal` (portal do cliente) e `/api/v1/operacao` (área de operação, §17); `/internal/email/entrada` (Worker da entrada por e-mail, §18) |
| **Base de requisitos** | `ERS-acordu-v1.md`, `modelo-de-dominio-acordu.md`, ADRs 0002–0004 |

---

## 1. Convenções gerais

Convenções gerais, com as adaptações marcadas como (Acordu):

- **Autenticação:** `Authorization: Bearer <token>` em tudo, exceto `/auth/*`, a troca de link do portal, o feed ICS da agenda (`/agenda/{token}.ics`, §11d), o relato de erro do app (`POST /erros-web`, §16) e as duas etapas da abertura da sessão de operação (`POST /operacao/sessao` e `POST /operacao/sessao/codigo`, §17).
- **Tenant:** sempre derivado do token (tenant ativo). Nunca na URL nem no corpo.
- **Duas superfícies (ADR 0002):**
  - `/api/v1/*` — equipe do prestador. Token com papel **Cliente** → **403** em qualquer rota interna.
  - `/api/v1/portal/*` — contatos do cliente. Exige papel Cliente ou sessão de link. DTOs próprios, **sem campos internos**.
  - `/api/v1/operacao/*` — operação (F14, ADR 0014, §17). Só a sessão de operação, sem tenant; qualquer outra sessão ou ninguém → **404**, igual a rota inexistente. DTOs próprios, só com a relação da empresa com o fornecedor.
- **Isolamento:** recurso de outro tenant **ou de outro cliente** → **404** (para o chamador, não existe).
- **Instantes:** ISO-8601 em UTC (`2026-09-30T17:05:00Z`). **Datas civis** (prazo de tarefa, data de apontamento, período): `2026-09-30`. **Período mensal:** `2026-09`.
- **Tempo (ADR 0004):** sempre **inteiro em minutos**, em campos com sufixo `Minutos` (`duracaoMinutos: 90`). Nunca horas decimais no contrato; formatação é do front.
- **Ids:** GUID em string. **Protocolo** da solicitação: inteiro (`numero: 1042`), exibido como `#1042`.
- **Enums:** string em MAIÚSCULAS_COM_UNDERSCORE (`EM_ANDAMENTO`), igual ao banco.
- **Paginação:** `{ "itens": [...], "pagina": 1, "tamanhoPagina": 50, "total": 213 }`; parâmetros `?pagina=&tamanhoPagina=` (máx. 200).
- **Ordenação (F19c):** `?ordem=campo` / `?ordem=-campo` (decrescente) nas listagens que a suportam, com o nome do campo do DTO. Aceitam: `GET /solicitacoes` (`abertaEm`, `numero`, `prioridade`, `prazoResolucao`; §7), `GET /clientes` (`nome`; §4.1), `GET /contratos` (`clienteNome`, `inicio`; §5), `GET /projetos` (`nome`, `prazo`; §8.2), `GET /recorrencias` (`proximaData`; §10) e `GET /auditoria` (`ocorridoEm`; §11a). Sem `ordem`, a ordem padrão de cada lista. **Empate:** pela ordem padrão da lista e, por fim, pelo Id (na fila, pelo número), para nenhuma linha repetir nem sumir entre as páginas. Nas ordens novas do F19 (todas menos as da fila), a linha **sem a data** da ordem (projeto sem prazo, recorrência sem próxima data) vai para o fim nos dois sentidos; a fila mantém o comportamento de antes (`prazoResolucao` com as sem SLA no fim, `-prazoResolucao` com elas no começo), para os endereços salvos não mudarem de resultado. Valor que a lista não aceita (`xyz`, `-`, outra caixa) → `400 validacao` em `errors.ordem`, com a lista aceita ("A ordem aceita nome (com - para decrescente).").
- **Exportação CSV das listagens (F19e e F19f; design do F19, D4 e §1.2; convenções §3):** `GET /solicitacoes.csv` (§7), `GET /clientes.csv` (§4.1), `GET /contratos.csv` (§5), `GET /projetos.csv` (§8.2), `GET /recorrencias.csv` (§10) e `GET /auditoria.csv` (§11a), ao lado da lista paginada, com os **mesmos filtros e a mesma `ordem`** da lista (sem `pagina` e `tamanhoPagina`), a mesma permissão e os mesmos erros, em Problem Details e antes de qualquer byte do arquivo. Ordem das recusas: permissão (`403`; contato do portal e sessão de link também, como em toda rota interna) → parâmetros (`400`: filtros, `ordem`, `coluna`) → leitura (`422`). A empresa só leitura exporta normalmente (é leitura). Não há registro na trilha de auditoria.
  - **`coluna`** (repetido: `?coluna=numero&coluna=titulo`): os ids das colunas da listagem, na ordem em que saem (a da tela); no OpenAPI, um `enum` por rota. Sem `coluna`, todas as colunas da listagem, na ordem da tela. A coluna que identifica a linha (fixa: `titulo` na fila, `nome` nos clientes, `cliente` nos contratos, `nome` nos projetos, `titulo` nas recorrências, `oQue` na auditoria) sai sempre; se faltar no pedido, entra na posição dela na tela. Id repetido conta uma vez. Id que a listagem não tem (`xyz`, outra caixa, vazio), sozinho ou junto de ids válidos → `400 validacao` em `errors.coluna`, que lista as aceitas ("A coluna xyz não existe nesta lista. Aceitas: nome, documento, responsavel, etiquetas.").
  - **Limite:** a lista inteira nos filtros é lida numa consulta só, até o máximo de linhas (10.000; `Exportacao__MaximoLinhas`) + 1. Acima do máximo → `422 exportacao-grande-demais` com `limite` (o máximo) e `detail` "A lista passou de 10.000 linhas. Filtre para exportar.", e nenhum arquivo, nem parcial. O arquivo traz o estado do banco no momento da exportação.
  - **Resposta:** `200 text/csv; charset=utf-8`, `Content-Disposition: attachment; filename="<listagem>-<data>.csv"` com a data de hoje no fuso da empresa (`solicitacoes-2026-12-17.csv`, `clientes-…`, `contratos-…`) e `Cache-Control: no-store`. Nem o nome nem o conteúdo trazem o nome do fornecedor (ADR 0017).
  - **Formato:** o do CSV do relatório de horas (§11g): UTF-8 com BOM, separador `;`, `\r\n`, cabeçalho em português; campo com `;`, aspas ou quebra de linha entre aspas, com as aspas duplicadas; texto vindo de quem usa (nome, título, razão social, documento, etiqueta) que começa por `=`, `+`, `-`, `@`, tabulação ou `\r` sai com um apóstrofo na frente. Cada coluna sai sempre nos mesmos campos, juntos, com cabeçalho próprio e sem repetir na listagem (abaixo, em cada rota). Datas `dd/mm/aaaa`; instantes `dd/mm/aaaa hh:mm` no fuso da empresa; tempos em minutos inteiros e `hh:mm`; rótulos (status, prioridade, origem, tipo, situação) em texto, como na tela; onde a tela mostra "—", o campo sai vazio. Lista vazia nos filtros → só o cabeçalho.
- **Concorrência otimista:** respostas de recursos mutáveis trazem `versao` (row version do Postgres). `PATCH` e ações de transição aceitam `If-Match: <versao>`; divergência → **409**, também quando a ação só muda uma parte do recurso (o contato do cliente). Valor que não é uma versão → `400 validacao` com `errors["If-Match"]` (F22b).
- **Transições de estado** são sub-recursos de ação (`POST /solicitacoes/{id}/resolucao`), não `PATCH` de campo.
- **(Acordu) `PATCH` recebe todos os campos editáveis do recurso** (o formulário inteiro); campo opcional ausente ou nulo é apagado. Com `If-Match`, não há perda de atualização. Recurso criado → `201` com o detalhe e `Location`; inativação/exclusão → `204`.
- **Erros:** Problem Details (RFC 9457), §13.

---

## 2. Autenticação e sessão

Rotas: `POST /auth/registro`, `/auth/login`, `/auth/login/codigo`, `/auth/refresh`, `/auth/logout`, `/auth/tenant-ativo`, confirmação de e-mail, recuperação de senha e as rotas da conta (`/auth/conta/*`, abaixo).

Sessão (Acordu, formalizado no ADR 0007):
- **Sessão da conta no servidor (F20a, ADR 0020):** login, cadastro e aceite de convite (equipe e portal) abrem uma sessão da conta; renovar (`refresh`) e trocar de empresa (`tenant-ativo`) continuam a mesma sessão. O access token leva `sid` (o id da sessão), e **toda requisição autenticada da equipe ou do contato com conta**, fora das rotas públicas, confere que a sessão do `sid` é da conta do `sub`, não terminou, não venceu e está no tenant do token. Falhou (sessão encerrada, revogada ou vencida, token sem `sid` emitido antes do F20a, ou o token da empresa anterior depois de trocar de empresa) → `401 nao-autenticado` ("Sua sessão foi encerrada. Entre novamente."), a mesma resposta do token vencido: a SPA tenta o refresh, que também falha quando a sessão terminou, e volta à tela de entrar. A sessão de link e a de operação não são sessões da conta e não passam por essa conferência. Terminam a sessão (e revogam os refresh dela): sair, encerrar em Minha conta, reuso do refresh, redefinição de senha, remoção da equipe, acesso ao portal revogado e retirada da demonstração; o expurgo apaga os dados dela 30 dias depois do fim (deploy-ci §5).
- As rotas que abrem sessão (`registro`, `login`, `refresh`, `tenant-ativo`) respondem `{ "accessToken": "eyJ...", "expiraEm": "..." }` (JWT de 60 min) e entregam o **refresh token só em cookie** `acordu_refresh` — HttpOnly, Secure, SameSite=Strict, `Path=/api/v1/auth`, 30 dias. Nunca no corpo: fica fora do alcance de JavaScript. SPA e API estão no mesmo site, então o cookie é first-party.
- `POST /auth/registro` → `201`: `{ nome, email, senha, nomeEmpresa, documento, versaoTermos?, versaoPrivacidade?, convite? }`; cria usuário, tenant (Dono) em TESTE, com o fim do teste no instante do cadastro mais `Empresas__DiasDeTeste` (padrão 30 dias; F14-01), já abre a sessão e envia a confirmação de e-mail (o login **não** exige e-mail confirmado; `/auth/eu` traz `emailConfirmado` para a SPA avisar). Campo inválido, e-mail em uso ou senha curta (< 10) → `400 validacao` com o campo em `errors`.
- **Documento no cadastro (RF-AUT-09, F14g):** `documento` é o CPF ou CNPJ de quem contrata, obrigatório, com a mesma regra do cliente (§6: pontuação opcional, CNPJ alfanumérico em qualquer caixa, dígitos verificadores conferidos), guardado normalizado na empresa. **Um teste por documento:** a comparação é pelo documento normalizado, contra um registro global que guarda só o HMAC dele e sobrevive ao expurgo da empresa (segurança §4). Ordem das recusas, todas `400 validacao` com o campo em `errors` e nada criado: primeiro o que não consulta o banco (campos obrigatórios e formatos, inclusive `errors.documento` "Informe o CPF ou CNPJ." ou "CPF ou CNPJ inválido."), depois o e-mail em uso e a senha, depois o documento que já teve teste: `errors.documento` com "Este CPF ou CNPJ já teve um período de teste no Acordu. Para testar de novo, fale com {{a fornecedor}}: {canal}." (nome e canal de `Fornecedor__*`, decisão 14 do G2 do F14 e ADR 0017; sem o canal, só "fale com {{a fornecedor}}"). Documento com liberação para novo teste ainda não usada (dada pela área de operação) passa (`201`), e a liberação fica usada na mesma transação: vale para um cadastro só. Dois cadastros simultâneos com o mesmo documento: um passa, o outro recebe a recusa.
- **E-mail descartável (RF-AUT-10, F14p; design do F14, D9):** e-mail de domínio descartável, ou de subdomínio de um deles, → `400 validacao` em `errors.email` ("Use um e-mail que você vai continuar usando: endereços de e-mail temporário (descartável) não são aceitos."), conferido junto do que não consulta o banco (logo depois do formato do e-mail, antes do convite), com ou sem convite e em qualquer modo, e nada é criado. A lista é um arquivo versionado na API (origem pública de licença livre, citada no cabeçalho do arquivo), sem consulta a terceiro; o domínio com acento é comparado na forma ASCII. A lista de espera (§16) recusa do mesmo jeito.
- **Aceite dos textos legais (RF-AUT-11, F14h; design do F14, D10 e D16):** `versaoTermos` e `versaoPrivacidade` são as versões dos termos de uso e da política de privacidade que a pessoa aceitou; no OpenAPI são opcionais, com o `enum` da versão vigente (a constante `TextosLegais` da API, a mesma do arquivo do texto no SPA). Tudo depende de `TextosLegais__Publicados` (padrão desligado; deploy-ci §7). **Publicados:** os dois são obrigatórios e precisam ser a versão vigente; faltando um ou com outra versão → `400 validacao` em `errors.versaoTermos` ou `errors.versaoPrivacidade` (nessa ordem), conferido junto do que não consulta o banco (depois do formato do documento, antes do e-mail em uso), e nada é criado. Aceito, a conta guarda, para cada texto, a versão e a data, na mesma transação do cadastro. **Não publicados:** os dois campos são ignorados (até uma versão que não é a vigente), nada de aceite é gravado e o cadastro segue as demais regras. O aceite de convite da equipe (`POST /auth/convite`, §3) segue a mesma regra; o do portal não tem esses campos e nunca grava aceite.
- **Textos pendentes e "ciente" (F14-83, F14-119):** `/auth/eu` traz `textosPendentes`: `[{ texto, versao }]`, com `texto` `TERMOS` ou `PRIVACIDADE` e a versão vigente, para cada texto que a conta ainda não aceitou nessa versão com o nome do fornecedor configurado (ADR 0017: quem aceitou com outro nome também recebe; quem não tem aceite nenhum, como a conta criada com os textos não publicados, recebe os dois). Lista vazia com os textos não publicados e para o contato do portal (`/portal/eu` não tem o campo). A SPA mostra o aviso com os links até o `POST /auth/textos/ciente` (sem corpo, sessão da equipe) → `204`, que grava a versão vigente de cada texto pendente, com o nome do fornecedor configurado e a data; nada pendente, `204` sem gravar. O uso não é bloqueado, e o "ciente" é da pessoa: segue numa empresa só leitura. Textos não publicados → `404 nao-encontrado`, sem gravar (a rota continua no OpenAPI). Contato do portal ou sessão de link → `403`; sem sessão, `401`.
- **Proteção do cadastro (RNF-SEG-10, F9c):** com o Turnstile ligado no servidor (`Turnstile__Segredo`), o corpo leva `tokenTurnstile`, conferido antes de tudo no `siteverify` do Cloudflare (sucesso, ação `registro` e o hostname de `App__UrlPublica`). Ausente ou recusado → `400` em `errors.tokenTurnstile`; Cloudflare sem resposta em 5 s ou com erro → o mesmo `400`, pedindo nova tentativa (fail-closed). Sem o segredo (dev, testes), o campo é ignorado. Limite próprio por IP (IPv6 por /64): 3 cadastros por hora (`RateLimit__Registro__PorHora`), separado do limite das demais rotas de `/auth`; tentativas recusadas também contam; passou → `429 limite-requisicoes`. Segredo do servidor recusado pelo Cloudflare conta como indisponível (e vai para o log).
- **Modo do cadastro e convite de empresa (RF-AUT-08, F14n; design do F14, D11 e D12):** `Cadastro__Modo` é `convite` ou `aberto` (deploy-ci §7); **sem a variável, vale `convite`** (o cadastro nunca abre por esquecimento). `GET /auth/cadastro` (público, sem consultar o banco) → `200 { "modo": "CONVITE" | "ABERTO" }`, para a tela (no modo convite, ela oferece a lista de espera, `POST /lista-espera`, §16).
  - `convite` é o token do link do convite de empresa que o fornecedor emitiu (§17), `{App__UrlPublica}/cadastro/convite/{token}`; a SPA o tira da URL na primeira carga, consulta o convite e mostra o e-mail dele sem deixar trocá-lo (F14-46, F14q). **Modo convite:** sem ele (ausente ou em branco) → `400` em `errors.convite` ("No momento, o cadastro no Acordu é só por convite. Para pedir um, fale com {{a fornecedor}}: {canal}."), conferido junto do que não consulta o banco, e nada é criado (F14-45). **Presente, em qualquer modo:** inexistente, vencido, já usado ou revogado → `400` em `errors.convite` ("Este convite não vale mais: venceu, já foi usado ou foi revogado. Para pedir outro, fale com {{a fornecedor}}: {canal}."), sem distinguir o motivo (F14-45, F14-48); de outro e-mail → `400` em `errors.email` ("Use o e-mail que recebeu o convite…", sem dizer qual é), e o convite continua valendo (F14-49). O convite é conferido antes do e-mail em uso, da senha e do documento (quem não tem um convite que vale não descobre se o e-mail tem conta); um convite válido para um e-mail que já tem conta cai no `400` do e-mail em uso, e o convite continua valendo (F14-105, decisão 18 do G2).
  - Passou: `201`, a empresa nasce em TESTE e o convite fica usado na mesma transação (F14-47); outro cadastro com ele é recusado (F14-48), inclusive ao mesmo tempo (um passa). Pelo convite, a conta nasce com o **e-mail confirmado** e a empresa **liberada para enviar** (o token chegou por esse e-mail, como nos convites da equipe e do portal), e a confirmação de e-mail não é enviada. **Modo aberto** sem convite: como antes (F14-50), com todas as regras do F14 acima: documento, e-mail descartável e aceite dos textos.
  - O Turnstile e o limite de cadastros por IP valem nos dois modos, com ou sem convite, e vêm antes do convite (F14-51): a recusa deles não gasta o convite.
  - `POST /auth/registro/convite/consulta` `{ token }` (público, limite das rotas de `/auth`) → `200 { email, temConta }`: o e-mail do convite, que a tela mostra sem deixar trocar (F14-46), e se ele já tem conta (o cadastro vai recusar, F14-105). Token que não vale (inexistente, vencido, usado ou revogado) → `401`, sem distinguir, como os outros convites.
- `POST /auth/login` → `200`; credencial errada, conta bloqueada (5 falhas, 15 min) ou usuário sem vínculo → `401`, sem distinguir. Abre no último tenant usado. **Conta com o segundo fator ligado (F20f; ADR 0021, item 5):** a senha certa responde `202` `{ desafio, expiraEm }`, sem cookie nem sessão; o `desafio` volta com o código em `POST /auth/login/codigo` e vale 5 min. A senha errada e a conta bloqueada recebem o mesmo `401` de todas as contas, sem revelar o segundo fator. O `desafio` não vale como access token.
- `POST /auth/login/codigo` `{ desafio, codigo }` (público, com o limite das rotas de `/auth`) → `200` com o corpo e o cookie do login, no último tenant usado. O `codigo` é o do aplicativo autenticador ou um de recuperação, com as regras de "Código do segundo fator" (abaixo): vazio ou fora do formato → `400` em `codigo`, sem contar; errado ou já usado → `400` em `codigo` ("Código incorreto."), sem sessão, conta para o bloqueio e o mesmo desafio ainda serve. Desafio inválido, vencido ou emitido antes de a senha mudar ou de o segundo fator ligar ou desligar, e conta bloqueada → `401`, "A etapa do código venceu. Entre de novo.", sem distinguir. O código de recuperação usado para entrar vai à trilha do tenant em que a sessão abre e avisa a conta por e-mail, com quantos restam. A renovação e a troca de empresa não pedem o código (F20-56).
- `POST /auth/refresh` (só o cookie) → `200` com novo access token e **novo** cookie (rotação), na mesma sessão da conta (atualiza o último uso e o navegador). Sessão encerrada ou vencida → `401`. Reapresentar um refresh já trocado encerra a sessão dele e todas as sessões do usuário naquele tenant (caem na requisição seguinte) → `401`.
- `POST /auth/logout` → `204`; revoga o refresh, encerra a sessão da conta dele (o access token cai na requisição seguinte) e apaga o cookie.
- `POST /auth/confirmacao-email` `{ token }` (público) → `204`; token inválido, expirado ou usado → `401`. Link `{App__UrlPublica}/conta/confirmacao/{token}`, válido por 48 h.
- **Envio a terceiros (RF-AUT-06, F9):** enquanto quem criou a empresa não confirmar o e-mail, ela não convida (`POST /convites`, `POST …/acesso-portal`) nem emite link de acesso (`POST /solicitacoes/{id}/acessos-portal`, com ou sem `enviarEmail`): `422 email-nao-confirmado`, depois da checagem de permissão (sem a permissão, `403`). A confirmação pelo link ou a redefinição de senha (que também confirma) libera a empresa de vez. `/auth/eu` traz `tenant.envioLiberado`; o reenvio da confirmação e a redefinição de senha continuam saindo (são para o próprio criador).
- **Empresa de demonstração (RF-NEB-02, F14s; design do F14, D13):** nada sai dela por e-mail (F14-89). Convite da equipe (`POST /convites`), convite do portal (`POST …/acesso-portal`) e link de acesso enviado por e-mail (`POST /solicitacoes/{id}/acessos-portal` sem `enviarEmail: false`) → `422 demonstracao-sem-envio`, depois da checagem de permissão, sem gravar nada; o link com `enviarEmail: false` é emitido (a equipe copia). Os avisos automáticos (ao contato e à equipe) não saem, como no só leitura. Ela nasce com `tenant.envioLiberado` verdadeiro, para a tela não pedir a confirmação do e-mail da conta fictícia que a criou.
- **Situação da empresa (RF-EMP-01, F14):** `/auth/eu` traz em `tenant` a `situacao` (`TESTE`, `ATIVA`, `VENCIDA`, `CANCELADA`), o `fimDoTeste` (instante; nulo em empresa que nunca esteve em teste, e mantido depois do vencimento), o `somenteLeituraDesde` (início do só leitura; nulo em TESTE e ATIVA) e o `expurgoPrevistoEm` (`somenteLeituraDesde` + `Empresas__DiasAteExpurgo`, padrão 30 dias; nulo fora do só leitura). Traz também o `diasFaixaTeste` (inteiro, `Empresas__DiasFaixaTeste`, padrão 7): quantos dias antes do `fimDoTeste` a SPA mostra a faixa do teste (F14-10, F14-11). Todas as pessoas da empresa veem (F14-02). Quem vence é o job diário (deploy-ci §5). `tenant.demonstracao` (booleano, F14s): a empresa de demonstração (RF-NEB-02), sempre `ATIVA`, sem `fimDoTeste`, fora do ciclo; a SPA mostra a faixa da demonstração no lugar da do teste.
- **Empresa só leitura (RF-EMP-02, F14b, ADR 0015):** em VENCIDA ou CANCELADA, toda rota de leitura responde como antes, e toda gravação da empresa (criar, editar ou apagar cliente, contrato, solicitação, interação, tarefa, apontamento, cronômetro, recorrência, projeto, configuração, equipe, papel, convite, acesso ao portal) responde `422 empresa-somente-leitura`, sem gravar nada e sem e-mail. A recusa vem depois da permissão (sem ela, `403`), do `404` e da validação do corpo (`400`), e vem antes do `409 conflito-versao`, que só sai no SQL: na empresa só leitura, um `If-Match` divergente recebe o `422`. A mudança de situação vale na requisição seguinte (a API lê a situação do banco, não do token). Seguem funcionando: entrar, renovar, trocar de empresa, sair, confirmar o e-mail, redefinir a senha, as ações da conta (`/auth/conta/*`: senha, e-mail e sessões), ler e marcar o sino, as próprias preferências de aviso, o próprio link da agenda, seguir e deixar de seguir, e `POST /sugestoes`. A situação de uma empresa não vale em outra: quem tem vínculo nas duas grava na que pode. Na superfície do contato (F14c), a recusa é outra, neutra (abaixo).
- **Portal da empresa só leitura (RF-EMP-02, F14c, decisão 10 do G2):** nas rotas `/portal/*` e `/auth/portal/*`, a mesma recusa sai como `422 portal-indisponivel`, título "Envio indisponível" e `detail` "No momento não é possível enviar por aqui; fale com {prestador}" (nome do portal ou da empresa), sem revelar a situação comercial do prestador. O tipo é escolhido pela rota, não pela sessão. O contato (conta ou link) continua lendo o que lia, só do cliente dele (F14-20); abrir solicitação, responder, anexar, aprovar e reprovar recebem o `422` sem gravar nada (o anexo já enviado sai do storage). `GET /portal/eu` traz `envioDisponivel` (falso no só leitura) para a tela desabilitar essas ações. **Convites antigos:** aceitar convite da equipe (`POST /auth/convite`) responde `422 empresa-somente-leitura`; o do portal (`POST /auth/portal/convite`), `422 portal-indisponivel`. Nos dois, a transação inteira volta: nenhuma conta, vínculo nem sessão é criada, e o convite continua pendente até a validade dele. **Link de acesso antigo:** `POST /auth/portal/link` entra (só grava a trilha) e a sessão lê a solicitação; as gravações recebem o `422 portal-indisponivel`.
- `POST /auth/confirmacao-email/reenvio` (com conta) → `202`; invalida o link anterior; e-mail já confirmado não recebe nada.
- `POST /auth/senha/esqueci` `{ email }` (público) → sempre `202`, tenha o e-mail conta ou não. Link `{App__UrlPublica}/conta/senha/{token}`, válido por 1 h; novo pedido invalida o anterior. E-mail em `.invalid` (contas fictícias da demonstração, RF-NEB-02): o mesmo `202`, sem link nem e-mail (#226).
- `POST /auth/senha/redefinir` `{ token, novaSenha }` (público) → `204` e apaga o cookie: troca a senha, confirma o e-mail, desbloqueia a conta, mantém o segundo fator ligado (a próxima entrada pede o código, F20-58) e encerra **todas** as sessões da conta (em todos os tenants e no portal; caem na requisição seguinte). Senha fraca → `400` em `novaSenha` (o link continua valendo); token inválido, vencido, já usado, emitido antes de a senha mudar (troca em Minha conta ou outra redefinição; #374) ou revogado pela confirmação de uma troca de e-mail (o link foi ao endereço antigo; também a que fez commit enquanto esta esperava a trava da conta) → `401`, a mesma resposta em todos os casos. A troca de e-mail pendente da conta é cancelada na mesma transação (F20-75): o link dela ao endereço novo passa a dar a recusa do link inválido, o "não fui eu" e o cancelamento não acham nada pendente e o `GET /auth/conta` mostra `trocaEmail: null`; sem e-mail e sem ação na trilha por isso.
- `POST /auth/tenant-ativo` `{ tenantId }` (autenticado) → `200`; sem vínculo no tenant → `403`. Revoga o refresh anterior e continua a mesma sessão da conta, agora no tenant novo: o access token da empresa anterior passa a receber `401` (a SPA usa o novo). A sessão encerrada pela troca ou pela redefinição de senha que estava em curso (a renovação e a troca de empresa esperam a trava da conta, segurança §4) → `403` aqui e `401` no `POST /auth/refresh`; nunca `500` por impasse.
- Mudança de papel/permissão vale no próximo refresh (o access token carrega as permissões).

Específico do Acordu:

| Método | Rota | Descrição |
|---|---|---|
| POST | `/auth/portal/link` | Troca o token de um link de acesso por uma sessão restrita a uma solicitação (RF-POR-08). Público, com rate limit. |
| POST | `/auth/portal/convite/consulta` | Dados do convite do portal para a tela de aceite. Público, com rate limit. |
| POST | `/auth/portal/convite` | Aceita o convite: cria a conta (ou confere a senha da existente), vincula o contato e abre a sessão. Público, com rate limit. |
| GET | `/auth/cadastro` | Modo do cadastro (`CONVITE` ou `ABERTO`), para a tela (F14n). Público. |
| POST | `/auth/registro/convite/consulta` | E-mail do convite de empresa e se já tem conta (F14n). Público, com rate limit. |
| GET | `/auth/eu` | Usuário atual, tenant ativo (com a situação e as datas dela), papel, permissões, `textosPendentes` e, se Cliente, `clienteId` e `escopoPortal`. |
| POST | `/auth/textos/ciente` | "Ciente" dos textos legais pendentes da conta (F14h): `204`; textos não publicados → `404`. Só a equipe. |
| GET | `/auth/conta` | Resumo da conta (F20c): o e-mail, se está confirmado, a troca de e-mail pendente (F20d) e o segundo fator (F20e). Equipe e contato com conta. |
| POST | `/auth/conta/senha` | Troca a senha confirmando com a atual (F20c) e, com o segundo fator ligado, o código (F20e): `204`; as outras sessões da conta caem. |
| POST | `/auth/conta/email` | Pede a troca do e-mail da conta confirmando com a senha (F20d) e, com o segundo fator ligado, o código (F20e): `202`; nada muda até o endereço novo confirmar. Só a equipe. |
| POST | `/auth/conta/email/cancelamento` | Cancela a troca de e-mail pendente (F20d): `204`. Só a equipe. |
| POST | `/auth/conta/email/confirmacao` | Confirma a troca pelo link do endereço novo (F20d): `204`. Público, com rate limit. |
| POST | `/auth/conta/email/nao-fui-eu` | Cancela a troca pelo "não fui eu" do aviso ao e-mail atual (F20d): `204`. Público, com rate limit. |
| GET | `/auth/conta/sessoes` | Sessões abertas da conta (F20a). Equipe e contato com conta. |
| POST | `/auth/conta/sessoes/{id}/encerramento` | Encerra uma sessão da conta (F20a): `204`. |
| POST | `/auth/conta/sessoes/encerramento` | Encerra todas as outras sessões da conta (F20a): `204`. |
| POST | `/auth/conta/segundo-fator/ativacao` | Pede a ativação do segundo fator confirmando com a senha (F20e): `200` com a chave e a URI do QR; ainda não liga. |
| POST | `/auth/conta/segundo-fator/confirmacao` | Confirma a ativação com um código do aplicativo (F20e): `200` com os códigos de recuperação, mostrados uma vez. |
| POST | `/auth/conta/segundo-fator/desligamento` | Desliga o segundo fator com a senha e o código (F20e): `204`. |
| POST | `/auth/conta/segundo-fator/codigos` | Gera códigos de recuperação novos com a senha e o código (F20e): `200`; os anteriores deixam de valer. |

**Conta (`/auth/conta/*`; F20, design D4):** da conta, não de uma empresa. Política de quem tem conta (equipe e contato do portal com conta), **sem permissão de papel** (qualquer papel interno, inclusive Leitor e papel sob medida sem permissão nenhuma); sessão de link → `403`, como o `/auth/eu`; sessão de operação → `404` (§17); sem sessão → `401`. Nada aqui é dado da empresa: funciona igual com a empresa só leitura. Nenhuma rota leva `If-Match` (nenhum recurso com versão é editado por formulário).
- **Limite das ações da conta (F20c; design do F20, D15):** toda escrita de `/auth/conta/*` passa por um limite próprio de 10 por minuto **por conta e por IP** (IPv6 por /64; `RateLimit__Conta__PorMinuto`), conferido depois da autenticação e da leitura do corpo (sem sessão → `401`, sessão que não serve → `403`/`404`, JSON malformado → `400`, nenhum deles gasta a cota) e antes de qualquer conferência do caso de uso (campos, senha, bloqueio): passou de um dos dois → `429 limite-requisicoes` ("Muitas tentativas em pouco tempo. Espere um minuto e tente de novo."), sem conferir a senha nem gravar nada. As leituras (`GET`) não contam. Em memória, por instância, como os outros limites.
- `GET /auth/conta` → `200 { email, emailConfirmado, trocaEmail, segundoFator }`: o e-mail da conta (o do login, não o do contato no cadastro do prestador), se ele está confirmado, a troca de e-mail pendente (F20d), `{ email, expiraEm }` (o endereço novo e até quando o link dele vale) ou `null` sem pedido pendente (ou com ele vencido), e o segundo fator (F20e), `{ ligado, codigosRestantes }` (quantos códigos de recuperação ainda valem, sem mostrá-los; `0` com ele desligado). Leitura: nada vai à trilha.
- `POST /auth/conta/senha` `{ senhaAtual, senhaNova, codigo? }` → `204`: troca a senha, muda o carimbo de segurança, encerra **todas as outras** sessões da conta (em qualquer empresa e no portal; caem na requisição seguinte e saem da lista) e mantém esta, sem pedir para entrar de novo; os links de "Esqueci a senha" ainda pendentes deixam de valer (#374); a troca de e-mail pendente da conta é cancelada (F20-75, como na redefinição; sem e-mail nem ação na trilha por isso); a trilha recebe `conta.senha.troca` (§11a) e a conta, o e-mail "senha trocada" (quando, no fuso da empresa da sessão, e em que navegador, com o "Esqueci a senha" e o canal do fornecedor), depois do commit e também com a empresa só leitura. **Ordem das conferências:** limite (`429`) → campos vazios (`400` em `senhaAtual`, "Informe a senha atual.", ou em `senhaNova`, "Informe a senha nova.") → regra da senha nova, a mesma do cadastro (`400` em `senhaNova`, "A senha precisa de ao menos 10 caracteres.") → bloqueio (5 falhas, 15 min, o mesmo do login: `400` em `senhaAtual`, "Conta bloqueada por tentativas de senha. Tente de novo em alguns minutos.", sem conferir a senha; esta sessão continua) → senha atual (errada: `400` em `senhaAtual`, "Senha atual incorreta.", e a falha conta para o bloqueio do login) → **com o segundo fator ligado (F20e), o código** (abaixo, "Código do segundo fator") → senha nova igual à atual (`400` em `senhaNova`, "A senha nova precisa ser diferente da atual."). Só a senha atual errada e o código errado contam para o bloqueio; nada muda em nenhuma recusa. O `codigo` fora do formato é recusado antes de tudo que consulta o banco, logo depois da regra da senha nova, mesmo sem o segundo fator ligado; sem ele ligado, o `codigo` no formato é ignorado. **Ao mesmo tempo:** a redefinição pelo link ou outra troca de senha da mesma conta que grava entre a conferência da senha atual e a gravação da senha nova vale; esta troca responde o mesmo `400` em `senhaAtual`, "Senha atual incorreta." (a senha conferida já não é a da conta), sem contar para o bloqueio e sem gravar nada; nunca grava por cima da senha que a outra deixou. Escolhido em vez do `409 conflito-versao` para não dizer a quem tem só a senha antiga que a conta acabou de mudar.
- **Troca de e-mail (F20d; design do F20, D11; pergunta 4 da spec):** só a equipe (política `Equipe` além da de quem tem conta: o contato do portal → `403`, pergunta 6). A troca só vale quando o endereço novo confirma; as sessões abertas continuam; o e-mail do contato no cadastro de um prestador não muda (é dado do prestador).
  - `POST /auth/conta/email` `{ email, senha, codigo? }` → `202` (sem corpo): nada muda na conta ainda; o pedido anterior, se havia, deixa de valer (o link dele para de funcionar), e o novo fica pendente por 48 h. Depois do commit, o endereço novo recebe o link `{App__UrlPublica}/conta/email/{token}` e o e-mail atual, **se confirmado**, um aviso com o endereço novo, o link "não fui eu" `{App__UrlPublica}/conta/email/nao-fui-eu/{token}` e o canal do fornecedor (o e-mail atual nunca confirmado, como o de quem errou o endereço no cadastro, não recebe nada). **E-mail que já é de outra conta:** a mesma resposta (`202`) e o mesmo `GET /auth/conta` do e-mail livre, sem revelar que ele tem conta; o endereço recebe um aviso sem link de que alguém tentou usá-lo e de que ele já tem conta, e o pedido nunca é confirmado. Trilha: `conta.email.pedido` (§11a), também com a empresa só leitura. **Ordem das conferências:** limite (`429`) → o que não consulta o banco e não conta para o bloqueio: e-mail vazio (`400` em `email`, "Informe o e-mail novo."), fora do formato do cadastro ("E-mail inválido.", ou "E-mail inválido: antes do @, use letras sem acento.") ou de domínio descartável (o texto do cadastro, RF-AUT-10), senha vazia (`400` em `senha`, "Informe a senha."), `codigo` fora do formato (F20e) → bloqueio (`400` em `senha`, "Conta bloqueada por tentativas de senha. Tente de novo em alguns minutos.", sem conferir a senha) → senha (errada: `400` em `senha`, "Senha incorreta.", e conta para o bloqueio do login) → com o segundo fator ligado, o código (F20e; abaixo) → o próprio e-mail atual, sem diferença de maiúsculas e espaços (`400` em `email`, "Este já é o e-mail da sua conta."). Em nenhuma recusa algo é enviado ou gravado (fora a contagem do bloqueio). **Ao mesmo tempo:** dois pedidos da mesma conta, ou o pedido e a confirmação ou o cancelamento do pedido anterior, gravados juntos: o que perde a corrida responde `409 conflito-versao` ("O recurso foi alterado por outra requisição. Recarregue e tente de novo.") e não grava nem envia nada; o outro vale. A redefinição pelo link ou a troca de senha da mesma conta que grava entre a conferência da senha e a gravação do pedido vale (e cancela a pendente, F20-75); o pedido responde o mesmo `400` em `senha`, "Senha incorreta.", sem contar para o bloqueio e sem gravar nem enviar nada.
  - `POST /auth/conta/email/cancelamento` (sem corpo) → `204`: o pedido acaba e o link do endereço novo deixa de valer. Sem troca pendente → `404 nao-encontrado` ("Não há troca de e-mail pendente."), também quando a confirmação, o "não fui eu" ou um pedido novo terminou o pedido ao mesmo tempo (o fim gravado antes fica). Trilha: `conta.email.cancelamento`.
  - `POST /auth/conta/email/confirmacao` `{ token }` (público, limite das rotas de `/auth`) → `204`: o e-mail da conta (e o nome de usuário) passa a ser o novo, já confirmado; a próxima entrada é só com ele. Vale como confirmar o e-mail (RF-AUT-06, RF-AUT-07): a empresa que a pessoa criou fica liberada para enviar e sai do expurgo do cadastro abandonado. Os links de "Esqueci a senha" e de confirmação de e-mail ainda pendentes, que foram ao endereço antigo, deixam de valer. Depois do commit, o e-mail antigo, se era confirmado, recebe o aviso da troca com o canal do fornecedor. Trilha: `conta.email.confirmacao` no tenant em que o login da conta abre (o último usado; sem vínculo, sem tenant), sem os endereços. Link vencido, já usado, cancelado, substituído ou de um endereço que, antes da confirmação, passou a ser de outra conta → `401 nao-autenticado` ("Link de confirmação inválido, expirado ou já usado. Peça a troca de novo em Minha conta."), a mesma resposta em todos os casos, e nada muda (nem na outra conta). Vale também para o pedido cancelado ou substituído ao mesmo tempo que a confirmação: a confirmação que perde a corrida recebe essa recusa e o e-mail não muda. A confirmação espera a troca ou a redefinição da senha da mesma conta que já está em curso (a trava da conta, segurança §4): o pedido cancelado por ela dá essa recusa; nunca `500` por impasse.
  - `POST /auth/conta/email/nao-fui-eu` `{ token }` (público, limite das rotas de `/auth`) → `204`: cancela o pedido enquanto ele está pendente, como o cancelamento em Minha conta. Trilha: `conta.email.cancelamento` no tenant em que o login da conta abre, com `origem: "nao-fui-eu"`. Pedido já confirmado, cancelado, substituído ou vencido → `401` ("Este link não vale mais: o pedido de troca já foi confirmado, cancelado ou venceu."), também quando isso acontece ao mesmo tempo que o clique (o fim gravado antes fica).
  - As páginas dos dois links (SPA, `/conta/email` e `/conta/email/nao-fui-eu`) tiram o token da URL na primeira carga e pedem um clique antes do `POST`: o leitor de links do provedor de e-mail não confirma nem cancela sozinho.
- **Código do segundo fator nas ações da conta, no login e nos convites (F20e e F20f; ADR 0021, itens 3, 4 e 6; design do F20, D7, D9 e §1.2):** o campo `codigo` aceita os 6 dígitos do aplicativo autenticador ou um código de recuperação (`XXXX-XXXX-XXXX`, sem diferença de maiúsculas, espaços e hífens). Fora disso → `400` em `codigo` ("Use os 6 dígitos do aplicativo autenticador ou um código de recuperação (XXXX-XXXX-XXXX)."), sem contar para o bloqueio (F20-59). Pedido e vazio → `400` em `codigo` ("Informe o código do aplicativo autenticador ou um código de recuperação."), sem contar. Errado → `400` em `codigo` ("Código incorreto."), e a falha conta para o mesmo bloqueio do login (5 falhas, 15 min, somadas às de senha). O código do aplicativo vale no passo de 30 s atual e num de cada lado, e só acima do último aceito: o mesmo código não vale de novo (conta como errado). O código de recuperação vale uma vez. **Com o segundo fator ligado, a senha certa não zera a contagem de falhas: só o código certo zera**, nas ações da conta, no login e no aceite de convite; na abertura da sessão de operação (§17), a senha certa também não zera. No login e nos convites, cada código só é conferido depois de a falha anterior contar: tentativas ao mesmo tempo não passam das 5. **Ao mesmo tempo:** duas requisições com o mesmo código (de recuperação, ou do aplicativo no mesmo passo) passam pela trava da conta uma depois da outra; a que chega depois recebe o `400` "Código incorreto.", sem contar para o bloqueio e sem gravar nada. A redefinição pelo link ou a troca de senha da mesma conta que grava entre as conferências e a gravação (inclusive a redefinição para a mesma senha) vale: a troca, o desligamento, a ativação e a geração de códigos respondem o `400` da senha incorreta, sem contar e sem gravar nada, e o código não é gasto. O código de recuperação usado nas trocas de senha e de e-mail, no login e no aceite de convite vai à trilha (`conta.segundo-fator.recuperacao`, com quantos restam) e a conta recebe o e-mail "código de recuperação usado", com quantos restam, depois do commit.
- **Segundo fator (F20e; ADR 0021; design do F20, D6, D7 e D9):** equipe e contato com conta (pergunta 6 da spec), sem permissão de papel, também com a empresa só leitura. Nunca a senha, o código, a chave do aplicativo nem os códigos de recuperação na trilha ou no log.
  - `POST /auth/conta/segundo-fator/ativacao` `{ senha }` → `200 { chave, uri }`: a chave do aplicativo em base32 (32 caracteres, para digitar) e a URI `otpauth://totp/Acordu:{email}?secret={chave}&issuer=Acordu&algorithm=SHA1&digits=6&period=30` do QR (emissor: o produto, não o fornecedor). O segundo fator **ainda não liga**: a chave vale 15 min para a confirmação, e um pedido novo a substitui. Nada vai à trilha nem sai e-mail. Ordem: senha vazia (`400` em `senha`, "Informe a senha.") → bloqueio (`400` em `senha`, sem conferir) → senha (errada: `400` em `senha`, "Senha incorreta.", conta para o bloqueio) → já ligado (`422 transicao-invalida`, "O segundo fator já está ligado nesta conta.").
  - `POST /auth/conta/segundo-fator/confirmacao` `{ codigo }` → `200 { codigosRecuperacao }`: com um código certo do aplicativo, liga o segundo fator e devolve os **10 códigos de recuperação**, só nesta resposta (não são mostrados de novo); muda o carimbo de segurança; trilha `conta.segundo-fator.ativacao`; depois do commit, a conta recebe o e-mail "segundo fator ligado", com o canal do fornecedor. Vazio → `400` em `codigo`; fora dos 6 dígitos → `400` em `codigo` ("Use os 6 dígitos que o aplicativo autenticador mostra."); errado → `400` em `codigo`, "Código incorreto.", **sem contar** para o bloqueio (o segredo ainda não protege nada); sem ativação pendente (nunca pedida, vencida ou substituída ao mesmo tempo, ou com a senha redefinida ou trocada ao mesmo tempo, que encerra as sessões) → `422 transicao-invalida` ("A ativação do segundo fator venceu ou não foi pedida. Comece de novo."), sem ligar nem gravar nada; já ligado → `422` (como na ativação). Até a confirmação, a próxima entrada continua só com a senha.
  - `POST /auth/conta/segundo-fator/desligamento` `{ senha, codigo }` → `204`: o segundo fator desliga e os códigos de recuperação deixam de valer; a próxima entrada é só com a senha; muda o carimbo; trilha `conta.segundo-fator.desativacao`; e-mail "segundo fator desligado" à conta, com o canal do fornecedor.
  - `POST /auth/conta/segundo-fator/codigos` `{ senha, codigo }` → `200 { codigosRecuperacao }`: 10 códigos novos, só nesta resposta; os anteriores (inclusive os ainda não usados) deixam de valer; trilha `conta.segundo-fator.codigos`. Sem e-mail.
  - **Ordem das conferências do desligamento e dos códigos novos:** limite (`429`) → senha vazia (`400` em `senha`) e código vazio ou fora do formato (`400` em `codigo`), sem contar → bloqueio (`400` em `senha`, sem conferir) → senha (errada: `400` em `senha`, conta) → sem o segundo fator ligado (`422 transicao-invalida`, "O segundo fator não está ligado nesta conta.") → código (errado: `400` em `codigo`, conta; F20-55). Em nenhuma recusa algo muda (fora a contagem do bloqueio).
  - **Ao mesmo tempo:** toda ação do segundo fator trava a conta e relê o que decidiu antes (segurança §4): a redefinição ou a troca de senha que grava entre a conferência da senha e a trava vale, e a ação responde o `400` em `senha`, "Senha incorreta.", sem contar e sem gravar nada; o fator desligado no meio de um desligamento ou de códigos novos → `422`; duas ativações da mesma conta: a última vale; duas confirmações: a primeira liga e a outra recebe o `422`.
- `GET /auth/conta/sessoes` → `200 [{ id, navegador, sistema, superficie, empresa, abertaEm, ultimoUsoEm, atual }]`, a de último uso mais recente primeiro: só as abertas (a que saiu, venceu, foi encerrada ou revogada não aparece), cada uma numa linha (renovar e trocar de empresa não abrem outra). `navegador`: nome e versão principal (`Firefox 133`), ou `Navegador desconhecido`; `sistema`: `Windows`, `macOS`, `iOS 18`, `iPadOS 17`, `Android 14`, `ChromeOS`, `Linux` ou vazio (tirados do `User-Agent` na abertura e a cada renovação; o texto do cabeçalho nunca é guardado). `superficie`: `EQUIPE` ou `PORTAL`; `empresa`: o nome da empresa, ou o do portal do prestador quando a sessão está no portal (só empresas em que a conta tem vínculo). `ultimoUsoEm`: a abertura, a última renovação ou a última troca de empresa. `atual`: a sessão do token. Leitura: nada vai à trilha.
- `POST /auth/conta/sessoes/{id}/encerramento` → `204`: a sessão sai da lista e o navegador dela cai na requisição seguinte; as outras continuam. Sessão de outra conta (da mesma empresa ou de outra), inexistente ou já terminada → `404 nao-encontrado`, sem distinguir; a sessão atual → `422 transicao-invalida` ("Para sair desta sessão, use Sair no menu."). Trilha: `conta.sessao.encerramento` (§11a).
- `POST /auth/conta/sessoes/encerramento` (sem corpo) → `204`: encerra todas as outras sessões abertas da conta, em qualquer empresa e no portal; esta continua. Trilha: `conta.sessao.encerramento-outras`, com quantas.

**POST `/auth/portal/link`** → `200 OK`
```json
// request
{ "token": "k3Jq...(43 chars)" }
// response
{ "accessToken": "eyJ...", "expiraEm": "2026-09-30T18:05:00Z",
  "solicitacaoId": "f1e...", "tipo": "LINK_SOLICITACAO" }
```
Token inválido, expirado ou revogado → `401` (sem distinguir o motivo).
Contato ou cliente inativado também invalida o link. A sessão de link não tem refresh nem usuário: `/auth/eu` e `/auth/tenant-ativo` respondem `403` a ela.

**Convite do portal** (decidido na implementação, segurança §4):
- O token chega no link do e-mail (`{App__UrlPublica}/portal/convite/{token}`); a SPA o tira da URL na primeira carga. Vale 7 dias a partir do envio.
- `POST /auth/portal/convite/consulta` `{ token }` → `200` `{ nomePrestador, nomeContato, email, temConta }`. `temConta` diz se a tela pede nome e senha (conta nova) ou só a senha (conta existente).
- `POST /auth/portal/convite` `{ token, nome?, senha, codigo? }` → `201` com o mesmo corpo e cookie do login. Conta nova: `nome` (ou o nome do contato) e senha (≥ 10), e-mail já confirmado. Conta existente: a senha precisa ser a dela (o token sozinho não adota uma conta); errada → `400` em `senha`, contando para o bloqueio. **Com o segundo fator ligado (F20-57)**, também o `codigo` (regras de "Código do segundo fator", acima): sem ele, `400` em `codigo` ("Informe o código do aplicativo autenticador ou um código de recuperação."), sem contar; errado, `400` em `codigo`, contando. Sem o código certo, nenhum vínculo nem sessão é criado e o convite continua pendente; a recusa por outro motivo não gasta o código. Fora do formato → `400` em `codigo` sempre; no formato e sem o fator ligado, é ignorado. E-mail que já tem vínculo no tenant → `422`. Outra gravação do mesmo contato no mesmo instante (a equipe o edita ou o inativa) → `409 conflito-versao`, sem conta, vínculo nem sessão, e o convite continua pendente (F22a).
- Token inválido, expirado, revogado ou já usado → `401`, sem distinguir. Rotas públicas ignoram um `Bearer` enviado junto.

---

## 3. Usuários, convites e papéis

Superfície de equipe (`/usuarios`, `/convites`, `/papeis`), com o aceite do convite em `/auth` (decidido em 07/10, ver abaixo). O papel **Cliente** não pode ser atribuído por `/convites` nem por troca de papel — contatos entram pelo §4.2.

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/equipe` | Pessoas da equipe só com `[{ id, nome }]`, por nome: para escolher responsável e mencionar (decidido em 16/10). | qualquer papel interno |
| GET | `/usuarios` | Equipe do tenant (contatos ficam nos clientes): `[{ usuarioId, nome, email, papel: { id, nome }, dono, capacidadeSemanalMinutos }]`. | `usuario.convidar` ou `usuario.remover` |
| PATCH | `/usuarios/{id}/papel` | `{ papelId }` → `200` com a pessoa. Vale no próximo refresh dela. | `papel.gerenciar` |
| PUT | `/usuarios/{id}/capacidade` | `{ capacidadeSemanalMinutos }` (0 a 10080; padrão 2400 = 40h para quem entra na equipe) → `200` com a pessoa. Base do planejamento (agenda e capacidade, marco 13). Fora da faixa → `400`. | `papel.gerenciar` |
| DELETE | `/usuarios/{id}` | Remove do tenant e encerra as sessões dela aqui (caem na requisição seguinte; F20a) → `204`. As dela em outra empresa continuam; a conta global continua. | `usuario.remover` |
| GET | `/convites` | Pendentes: `[{ id, email, papel, criadoEm, expiraEm }]` (`expiraEm` nulo até o e-mail sair). | `usuario.convidar` |
| POST | `/convites` | `{ email, papelId }` → `202` com o convite; e-mail com link de aceite. Empresa não liberada → `422 email-nao-confirmado` (§2). | `usuario.convidar` |
| DELETE | `/convites/{id}` | Revoga → `204`. | `usuario.convidar` |
| POST | `/auth/convite/consulta` | Público: `{ token }` → `{ nomeTenant, email, papel, temConta }`. | — |
| POST | `/auth/convite` | Público: `{ token, nome?, senha, versaoTermos?, versaoPrivacidade?, codigo? }` → `201` com a sessão (como o login). O `codigo`, só da conta existente com o segundo fator ligado, segue o do convite do portal (§2, F20-57). O aceite dos textos legais segue o do cadastro (§2). | — |

Regras:
- **Sempre ≥ 1 Dono:** rebaixar ou remover o último vínculo com o papel padrão Dono → `422`. Papel customizado com todas as permissões não conta como Dono.
- Convite: convidar como Dono exige também `papel.gerenciar` (senão `403`; decidido em 23/10); papel do tipo CLIENTE → `422`; e-mail que já tem vínculo no tenant (equipe ou contato) → `422`; reconvidar o mesmo e-mail revoga o pendente anterior. Token como o do portal (gerado no envio, só o hash no banco, 7 dias).
- Aceite: em vez de `POST /convites/{id}/aceite`, segue o padrão do portal: só o token, no corpo, em `/auth` (o Id na URL vaza em log e histórico). Conta nova exige `nome` e nasce com e-mail confirmado; conta existente exige a senha dela (`400` em `senha`, conta para o bloqueio). Token inválido, expirado, revogado ou usado → `401`.
- Pessoa que não é da equipe deste tenant (inexistente, de outro tenant ou contato de cliente) → `404`.

Papéis (6e2, todos com `papel.gerenciar`; o `GET /papeis` também com `usuario.convidar`, porque o convite exige escolher o papel — 22/10, F5c):

| Método | Rota | Descrição |
|---|---|---|
| GET | `/papeis` | `[{ id, nome, tipo, padrao, permissoes, pessoas }]`, padrões primeiro (Dono, Membro, Leitor, Cliente). |
| GET | `/papeis/permissoes` | Catálogo do que um papel sob medida pode ter (as internas, §3.1 da segurança). |
| POST | `/papeis` | `{ nome, permissoes }` → `201`. Sempre INTERNO. |
| PATCH | `/papeis/{id}` | Formulário inteiro `{ nome, permissoes }` → `200`. Vale no próximo refresh de quem tem o papel. |
| DELETE | `/papeis/{id}` | `204`; revoga os convites pendentes com o papel. |

- Nome repetido no tenant (sem diferenciar maiúsculas) → `400` em `nome`; permissão fora do catálogo interno ou lista vazia → `400` em `permissoes`.
- Papel padrão não é alterado nem excluído → `422 transicao-invalida`. Papel em uso (alguém com ele) não é excluído → `422`.

---

## 4. Clientes e contatos

### 4.1 Clientes

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/clientes` | Lista (`?busca=&ativo=&etiqueta=&responsavelId=&ordem=`; `ordem`: `nome`, padrão nome e Id, §1). | `cliente.ver` |
| GET | `/clientes.csv` | A lista como CSV (F19e; §1, "Exportação CSV das listagens"): os filtros e a `ordem` da lista e `?coluna=` (`nome`, `documento`, `responsavel`, `etiquetas`). | `cliente.ver` |
| GET | `/clientes/etiquetas` | Etiquetas em uso no tenant, em ordem alfabética. | `cliente.ver` |
| POST | `/clientes` | Cria. | `cliente.gerenciar` |
| GET | `/clientes/{id}` | Detalha, com contatos. | `cliente.ver` |
| PATCH | `/clientes/{id}` | Nome, documento, observações. | `cliente.gerenciar` |
| DELETE | `/clientes/{id}` | Inativa (soft). Outra gravação de um contato que perde o acesso, no mesmo instante → `409 conflito-versao`, sem inativar nada (F22a). | `cliente.gerenciar` |
| POST | `/clientes/{id}/reativacao` | Reativa o cliente inativo → `200` com o detalhe. Os acessos ao portal revogados na inativação não voltam (decidido em 16/10). | `cliente.gerenciar` |

```json
// POST /clientes → 201 (só "nome" é obrigatório)
{ "nome": "Padaria Bom Grão", "razaoSocial": "Bom Grão Panificadora Ltda", "documento": "12.345.678/0001-90",
  "inscricaoEstadual": "ISENTO", "email": "contato@bomgrao.com", "telefone": "(18) 3333-0000",
  "endereco": { "cep": "19700-000", "logradouro": "Rua das Flores", "numero": "120", "complemento": null,
                "bairro": "Centro", "cidade": "Bastos", "uf": "SP" },
  "responsavelId": "0f3…", "etiquetas": ["Varejo"], "observacoes": null }
```

Cadastro ampliado (decidido em 16/10, RF-CLI-01, 06 e 07):
- O `PATCH` recebe o formulário inteiro, como antes: campo ausente ou nulo apaga.
- O detalhe devolve os mesmos campos, com `responsavel` como `{ id, nome }` em vez do Id. A lista devolve também `razaoSocial`, `responsavel` e `etiquetas`.
- Validação, com o erro no campo:
  - `documento`: CPF (11 dígitos) ou CNPJ (14 caracteres; os 12 primeiros podem ter letras, IN RFB 2.229/2024), com os dígitos verificadores conferidos; a pontuação é opcional e a API guarda sem ela, em maiúsculas (`12.abc.345/01de-35` → `12ABC34501DE35`). A busca da lista acha o cliente por um trecho do documento com ao menos um dígito, com ou sem pontuação, em qualquer caixa;
  - `endereco`: quando presente, exige CEP (8 dígitos), logradouro, cidade e UF válida; o erro vem com o caminho aninhado (`endereco.cep`);
  - `inscricaoEstadual`: números e pontuação, ou `ISENTO`;
  - `email`: formato mínimo;
  - `responsavelId`: precisa ser da equipe, conferido só quando o valor muda (quem saiu da equipe continua aparecendo até alguém trocar);
  - `etiquetas`: até 10, de até 30 caracteres; repetidas sem diferenciar maiúsculas viram uma, com a grafia da primeira.
- `busca` procura também na razão social; `etiqueta` filtra pela grafia exata, como aparece em `/clientes/etiquetas`.
- **Colunas do `/clientes.csv`** (F19e): `nome` → "Nome", "Razão social", "Inativo" e "Exemplo" (`Sim`/`Não`, as marcas da tela); `documento` → "Documento" (com a pontuação da tela: `000.000.000-00` ou `00.000.000/0000-00`); `responsavel` → "Responsável" (vazio sem responsável); `etiquetas` → "Etiquetas" (separadas por vírgula).
- **Exemplo (F14r, RF-EMP-05):** a lista e o detalhe trazem `exemplo` (booleano): cliente dos dados de exemplo (§6). Só a carga dos exemplos marca; o corpo do `POST`/`PATCH` não tem o campo.

### 4.2 Contatos e acesso ao portal

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| POST | `/clientes/{id}/contatos` | Adiciona contato. | `cliente.gerenciar` |
| PATCH | `/clientes/{id}/contatos/{contatoId}` | Edita. Como no cadastro e na reativação, e-mail já de outro contato ativo do cliente → `422`, também quando outra pessoa o grava no mesmo instante (#401). | `cliente.gerenciar` |
| DELETE | `/clientes/{id}/contatos/{contatoId}` | Inativa. | `cliente.gerenciar` |
| POST | `/clientes/{id}/contatos/{contatoId}/reativacao` | Reativa o contato → `200` com o contato. Cliente inativo → `422 transicao-invalida`; e-mail já usado por outro contato ativo → `422`. Sem acesso ao portal: convida-se de novo. | `cliente.gerenciar` |
| POST | `/clientes/{id}/contatos/{contatoId}/anonimizacao` | Anonimiza o contato a pedido do titular, sem volta (F22b; RF-CLI-12) → `200` com o contato. Ver abaixo. | `cliente.gerenciar` |
| GET | `/clientes/{id}/contatos/{contatoId}/anonimizacao` | Prévia para a confirmação (F22d): o que está ligado ao contato. Só lê. Ver abaixo. | `cliente.gerenciar` |
| POST | `/clientes/{id}/contatos/{contatoId}/acesso-portal` | Convida o contato para o portal. | `portal.gerenciar_acessos` |
| PATCH | `/clientes/{id}/contatos/{contatoId}/acesso-portal` | Altera `escopoPortal`. | `portal.gerenciar_acessos` |
| DELETE | `/clientes/{id}/contatos/{contatoId}/acesso-portal` | Revoga acesso (mantém histórico). | `portal.gerenciar_acessos` |

Cliente inativo não recebe contato novo nem reativa contato: `422 transicao-invalida` (#394). Editar e inativar os que ele já tem continuam valendo.

```json
// POST .../acesso-portal → 202 (convite enviado por e-mail); corpo: o contato
{ "escopoPortal": "TODAS_DO_CLIENTE" }
```
E-mail já em uso por outro contato ativo do mesmo cliente → `422`. Empresa não liberada → `422 email-nao-confirmado` (§2); o `PATCH` (escopo) não envia e-mail e não é barrado.

Decidido na implementação:
- O contato traz `anonimizadoEm` (F22a; RF-CLI-12): nulo, ou o instante em que os dados dele foram removidos. O anonimizado tem o rótulo em `nome` ("Contato removido 3"), `email` vazio, `telefone` e `cargo` nulos, `ativo` falso e `acessoPortal` nulo; editar, reativar ou convidar para o portal → `422 transicao-invalida`.
- **`POST …/anonimizacao`** (F22b; design do F22, D7): sem corpo, `If-Match` opcional com a `versao` do cliente. Numa transação só: apaga nome, e-mail, telefone e cargo, inativa, revoga convites pendentes, links por solicitação e o vínculo com a conta, encerra as sessões do contato no tenant, apaga a conta do portal que ele usou se ela não tem outro uso em nenhuma empresa (F22c; ter sido de outro contato já anonimizado não é outro uso; entrar com aquele e-mail passa a dar a recusa de e-mail sem conta) e grava `contato.anonimizacao` na trilha (§11a). Se a conta foi apagada ou ficou, nem a resposta nem a trilha dizem. Vale para contato ativo ou inativo, também de cliente inativo ou de exemplo. O contato já anonimizado → `200` com ele como está, sem gravar nada, qualquer que seja a versão. Recusas, sem mudar nada: sem a permissão, ou contato do portal → `403`; cliente ou contato que não existe, de outra empresa ou de outro cliente → `404`; empresa só leitura → `422 empresa-somente-leitura`; versão velha → `409 conflito-versao`. Duas anonimizações no mesmo instante em contatos do **mesmo cliente**, ainda que diferentes → uma vale e a outra recebe `409 conflito-versao`, também sem `If-Match`: é só repetir. A versão do cliente é sempre conferida e muda, então a anonimização disputa do mesmo jeito com editar, inativar ou reativar o **cliente** no mesmo instante, e quem tem a ficha aberta de antes e manda `If-Match` recebe `409`.
- **`GET …/anonimizacao`** (F22d; design do F22, D7; F22-56 a F22-58, F22-75 a F22-78) → `200 { solicitacoesEmAberto, itensNaTriagem, outrosCadastros: [{ cliente: { id, nome }, ativo }] }`, nada além:
  - `solicitacoesEmAberto`: as em que ele é o contato, em ABERTA, EM_ANDAMENTO, AGUARDANDO_CLIENTE ou AGUARDANDO_TERCEIRO (o "Em aberto" da fila; a RESOLVIDA não conta);
  - `itensNaTriagem`: os da empresa cujo remetente é o e-mail dele, qualquer que seja o motivo. Vai a quem tem `cliente.gerenciar`, também sem `solicitacao.criar`: é só o número, sem assunto nem texto;
  - `outrosCadastros`: os outros contatos da empresa com o mesmo e-mail, um por contato, do mesmo cliente ou de outro, também inativos (`ativo` é o do contato) e de cliente inativo, por nome do cliente; os já anonimizados ficam de fora. Contato sem e-mail → `0` e lista vazia;
  - a resposta não diz se a conta do portal será apagada, nem que a pessoa está em outra empresa;
  - sem a permissão, ou contato do portal → `403`; cliente ou contato que não existe, de outra empresa ou de outro cliente → `404`; já anonimizado → `422 transicao-invalida`. Responde também na empresa só leitura, e nada é gravado, nem na trilha.
- **Disputa pelo mesmo contato** (F22a; design do F22, D5): o contato tem versão própria no banco. Editar, inativar, reativar ou revogar o acesso no mesmo instante de outra gravação do **mesmo** contato → `409 conflito-versao`, também sem `If-Match` e sem nada pela metade: a pessoa tenta de novo. Ao editar, inativar e reativar, que mandam a versão, a ficha relê o cliente antes; ao revogar o acesso, que não manda `If-Match`, basta repetir. Sem `If-Match`, gravações de contatos diferentes do cliente não disputam (salvo na anonimização, acima), e o e-mail repetido continua `422`.
- O contato no detalhe do cliente traz `acessoPortal`: `null`, `{ "situacao": "CONVIDADO", "escopoPortal": "...", "conviteExpiraEm": "..." }` (nulo até o e-mail sair) ou `{ "situacao": "ATIVO", "escopoPortal": "...", "conviteExpiraEm": null }`.
- `POST`: `escopoPortal` obrigatório. Reconvidar revoga o convite pendente anterior (o link antigo para de valer). Contato que já tem acesso, contato ou cliente inativo, ou e-mail que já tem vínculo neste tenant (equipe ou contato de outro cliente) → `422`.
- `PATCH` `{ escopoPortal }` → `200` com o contato: altera o acesso (vale no próximo refresh do contato) ou o convite pendente; sem nenhum dos dois → `422`.
- `DELETE` → `204`, idempotente: revoga convites pendentes, links por solicitação e o vínculo, e encerra as sessões do contato no tenant (caem na requisição seguinte; F20a). A conta global dele continua existindo ao revogar ou inativar, e ele pode ser convidado de novo. Inativar o contato faz o mesmo; inativar o cliente, para todos os contatos. Anonimizar também revoga tudo isso, apaga a conta sem outro uso, e aí não há convite de novo.

### 4.3 Arquivos do cliente (marco 16b, RF-COL-05)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/clientes/{id}/arquivos?pagina=&tamanhoPagina=` | Todos os anexos do cliente, do mais novo: `{ itens: [{ id, nomeArquivo, tipoConteudo, tamanhoBytes, enviadoEm, autor, autorEhCliente, interno, origem: { tipo, id, titulo, numero } }], pagina, tamanhoPagina, total }`. | `solicitacao.ver` ou `tarefa.ver` |

Decidido no marco 16 (14/10):
- **Somente leitura, uma lista só.** Junta os anexos das interações das solicitações do cliente (exige `solicitacao.ver`) e dos comentários das tarefas dele (exige `tarefa.ver`); quem tem só uma das permissões vê só aquela origem.
- **`autor`** `{ id, nome }`: do que o contato anonimizado enviou, o Id dele e o rótulo (F22a), como na conversa da solicitação (equipe e portal). O nome do arquivo não muda.
- **`interno`:** verdadeiro para nota interna e para comentário de tarefa, que o cliente não vê.
- **Download:** o mesmo `GET /anexos/{id}/download`.
- **Portal:** sem aba de arquivos no v1; o cliente vê os anexos dentro de cada solicitação.

### 4.4 Importação de clientes e contatos (F21, RF-CLI-09 a RF-CLI-11)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/importacoes/clientes/modelo.csv` | Modelo do arquivo de clientes (`modelo-clientes.csv`): só o cabeçalho, no formato das exportações (UTF-8 com BOM, `;`), com `Cache-Control: no-store`. | `cliente.gerenciar` |
| GET | `/importacoes/contatos/modelo.csv` | Modelo do arquivo de contatos (`modelo-contatos.csv`), igual. | `cliente.gerenciar` |
| POST | `/importacoes/clientes/previa` | Lê o arquivo e diz a situação de cada linha, sem gravar nada. | `cliente.gerenciar` |
| POST | `/importacoes/clientes` | Confirma: recebe o mesmo arquivo, confere tudo de novo e grava as linhas novas, todas ou nenhuma. | `cliente.gerenciar` |
| POST | `/importacoes/contatos/previa` | Lê o arquivo de contatos, liga cada linha ao cliente e diz a situação dela, sem gravar nada. | `cliente.gerenciar` |
| POST | `/importacoes/contatos` | Confirma a de contatos: recebe o mesmo arquivo, confere tudo de novo e grava os contatos novos, todos ou nenhum. | `cliente.gerenciar` |

**Envio:** `multipart/form-data` com um arquivo no campo `arquivo`. O nome do arquivo não importa.

**Colunas**, reconhecidas pelo título, em qualquer ordem, sem diferenciar maiúsculas, acentos e espaços; a que falta conta como vazia:
- **clientes:** Nome (obrigatória), Razão social, Documento, Inscrição estadual, E-mail, Telefone, CEP, Logradouro, Número, Complemento, Bairro, Cidade, UF, Observações, Responsável e Etiquetas;
- **contatos:** Documento do cliente, Cliente, Nome do contato, E-mail, Telefone e Cargo. Obrigatórias: Nome do contato, E-mail e ao menos uma das duas do cliente;
- "Linha" e "Erros" são aceitas nos dois arquivos e "Exemplo" no de clientes: não estão no modelo nem saem em `colunasIgnoradas`. "Inativo", da exportação de Clientes, é desconhecida e sai entre as ignoradas: todo cliente importado entra ativo.

**Leitura:** UTF-8, com ou sem BOM, ou Windows-1252; `;` ou vírgula, o que reconhecer mais títulos. Campo entre aspas pode ter separador, aspas duplicadas e quebra de linha. O apóstrofo que a exportação põe antes de `=`, `+`, `-`, `@`, tabulação ou `\r` sai do valor. Linha em branco é pulada e não conta no total nem no limite.

```json
// POST /importacoes/clientes/previa → 200
{ "linhasDoArquivo": 3, "novas": 1, "jaExistem": 1, "comErro": 1, "colunasIgnoradas": ["Inativo"],
  "linhas": [
    { "numero": 2, "nome": "Padaria Bom Grão", "situacao": "NOVA", "motivo": null, "erros": [], "clienteExistente": null },
    { "numero": 3, "nome": "Oficina", "situacao": "JA_EXISTE", "motivo": "Já existe um cliente com este documento.", "erros": [],
      "clienteExistente": { "id": "0199…", "nome": "Oficina Central", "ativo": false } },
    { "numero": 5, "nome": null, "situacao": "COM_ERRO", "motivo": null,
      "erros": [{ "coluna": "Nome", "mensagem": "O texto é obrigatório." }], "clienteExistente": null } ],
  "arquivoRecusadas": "77u/Tm9tZTtS…" }
```

- `numero` é o da linha na planilha: o cabeçalho é a linha 1, a em branco conta, e um campo com quebra de linha ocupa uma linha só.
- `erros[].coluna` é o título da coluna no modelo (ou "Exemplo"); `null` quando o erro é da linha inteira (campos a mais ou valor em coluna sem título). `erros` só vem na `COM_ERRO`; `motivo` e `clienteExistente`, só na `JA_EXISTE`.
- `colunasIgnoradas` traz os títulos desconhecidos como vieram. Coluna sem título, que a planilha cria ao completar o cabeçalho, não aparece ali: a célula vazia (ou só com espaços) sob ela não conta, e a preenchida dá erro na linha.
- `arquivoRecusadas` é o CSV das linhas `COM_ERRO` (abaixo), em base64; `null` sem nenhuma.

**Situação de cada linha do arquivo de clientes:**
- **`JA_EXISTE`** (será pulada): a empresa tem, ativo ou inativo, um cliente com o mesmo documento, sem pontuação; ou, se a linha ou o cadastrado não tem documento, um com o mesmo nome, sem diferenciar maiúsculas, acentos e espaços repetidos. Mesmo nome com documentos diferentes são dois clientes. Documento inválido só coincide pelo nome com cliente sem documento. Cliente de exemplo não conta. Se mais de um coincide, vem o ativo. Vence os erros das colunas e a repetição, porque nada da linha seria gravado, menos nos dois casos marcados com (*).
- **`COM_ERRO`** (não será gravada), com todos os erros de uma vez: primeiro o da linha inteira, depois os das colunas, na ordem do modelo, e por fim o de "Exemplo" e o da linha repetida:
  - campos a mais do que o cabeçalho, mesmo vazios, ou valor numa coluna sem título (*): os valores podem ter mudado de coluna. Uma coluna inteira preenchida sem título recusa todas as linhas dela; basta dar um título;
  - valor que o cadastro recusa, com a mesma mensagem do `POST /clientes` (§4.1). Com qualquer das sete colunas do endereço preenchida, CEP, Logradouro, Cidade e UF são exigidos. Etiquetas são separadas por vírgula;
  - documento inválido que parece estragado pela planilha (notação científica ou zeros à esquerda perdidos): a mensagem do cadastro mais a sugestão de formatar a coluna como texto. O valor não é adivinhado;
  - Responsável que não identifica uma pessoa da equipe pelo nome, sem diferenciar maiúsculas, acentos e espaços repetidos: ninguém com o nome (contato do portal e pessoa de outra empresa não contam) ou mais de uma pessoa;
  - "Exemplo" com Sim (*): cliente de exemplo não é importado, **mesmo que a linha coincida com um cliente real da empresa**. Não e vazio passam; outro valor também é erro;
  - mesmo cliente, pela regra do `JA_EXISTE`, de uma linha anterior sem erro: o erro cita o número dela e vai na coluna que coincidiu (Documento ou Nome).
- **`NOVA`**: as outras. O cliente entraria com os campos da linha. Na confirmação, a linha gravada sai como **`GRAVADA`**, e `NOVA` não aparece.

Só a própria empresa é consultada: cliente, nome ou pessoa de outra empresa não muda a resposta.

**Prévia de contatos:** `POST /importacoes/contatos/previa`, com o mesmo envio. A resposta tem os mesmos campos da de clientes, menos `clienteExistente`; no lugar dele, cada linha traz `cliente`:

```json
// POST /importacoes/contatos/previa → 200
{ "linhasDoArquivo": 3, "novas": 1, "jaExistem": 1, "comErro": 1, "colunasIgnoradas": [],
  "linhas": [
    { "numero": 2, "nome": "Marina Souza", "cliente": "Padaria Bom Grão", "situacao": "NOVA", "motivo": null, "erros": [] },
    { "numero": 3, "nome": "Carlos Prado", "cliente": "Padaria Bom Grão", "situacao": "JA_EXISTE",
      "motivo": "O cliente já tem um contato ativo com este e-mail.", "erros": [] },
    { "numero": 4, "nome": "Ana", "cliente": null, "situacao": "COM_ERRO", "motivo": null,
      "erros": [{ "coluna": "Cliente", "mensagem": "Cliente não encontrado. Importe os clientes antes." }] } ],
  "arquivoRecusadas": "77u/RG9jdW1l…" }
```

- `nome` é o do contato, como veio. `cliente` é o nome do cliente **cadastrado** a que a linha se liga, mesmo que a coluna Cliente traga outro; `null` quando ela não identifica um só ou tem campos a mais.
- **Ligação ao cliente**, com um erro só por linha, na coluna que o identifica (Documento do cliente ou Cliente):
  - com documento, só ele decide. Inválido ou estragado pela planilha: as mensagens do arquivo de clientes. Se nenhum cliente o tem, a linha não cai no nome: "Cliente não encontrado. Importe os clientes antes."; se a coluna Cliente traz o nome de exatamente um cliente, a mensagem sugere deixar o documento vazio para ligar por ele e, se esse cliente tem outro documento, avisa antes para conferir se é o mesmo, sem mostrar o documento cadastrado;
  - sem documento, o nome, sem diferenciar maiúsculas, acentos e espaços repetidos, tenha o cadastrado documento ou não;
  - sem os dois: falta dizer de que cliente é o contato (em Documento do cliente);
  - mais de um cliente com o dado, mesmo que só um esteja ativo, é erro. Cliente inativo também: é preciso reativá-lo antes;
  - cliente de exemplo e cliente de outra empresa contam como não encontrados.
- **`JA_EXISTE`:** o cliente tem um contato **ativo** com o mesmo e-mail (§4.2). Vence os outros erros da linha, inclusive o do cliente inativo, e a repetição; só não vence os campos a mais. O mesmo e-mail num contato inativo ou em outro cliente não conta.
- **`COM_ERRO`**, com todos os erros de uma vez: o da linha inteira, os das colunas na ordem do modelo, com a mesma mensagem do `POST /clientes/{id}/contatos`, e o da linha repetida (em E-mail): mesmo cliente e mesmo e-mail de uma linha anterior sem erro, cujo número o erro cita.
- **`NOVA`:** as outras. A empresa só leitura também pede esta prévia.

**Confirmação de clientes:** `POST /importacoes/clientes`, com o mesmo envio da prévia. Não depende de ter havido prévia: nada fica guardado entre as duas.

```json
// POST /importacoes/clientes → 200
{ "gravadas": 1, "puladas": 1, "recusadas": 1, "linhas": [ /* como na prévia, com GRAVADA no lugar de NOVA */ ],
  "arquivoRecusadas": "77u/Tm9tZTtS…" }
```

- **Ordem:** permissão (`403`, antes de ler o corpo) → arquivo (as mesmas recusas da prévia, abaixo) → empresa só leitura (`422 empresa-somente-leitura`, também quando nenhuma linha é nova) → conferência e gravação. As linhas são conferidas de novo com o que a empresa tem naquele momento, então o resultado pode diferir da prévia.
- **Gravação:** cada linha nova vira um cliente ativo com todos os campos dela, inclusive o responsável e as etiquetas (aparadas e sem repetir), pelas regras do `POST /clientes`. Quem já existe não muda em nada. É uma transação só: se algo falhar, nada é gravado, e dá para enviar de novo.
- **Duas confirmações da mesma empresa ao mesmo tempo** ficam em fila: a segunda vê o que a primeira gravou e pula essas linhas. O cadastro um a um não entra na fila; um cliente cadastrado à mão no mesmo instante pode ficar repetido.
- **Trilha:** `cliente.importacao` (§11a), um registro por importação que gravou ao menos uma linha. Sem linha nova, `200` com `gravadas: 0` e sem registro.
- **Arquivo:** não é guardado (segurança §6). Nenhum e-mail sai.

**Confirmação de contatos (F21e):** `POST /importacoes/contatos`, com o mesmo envio e as mesmas regras de ordem, transação, fila e trilha da de clientes. A fila é uma só para as duas.

```json
// POST /importacoes/contatos → 200
{ "gravadas": 1, "puladas": 1, "recusadas": 1, "linhas": [ /* como na prévia de contatos, com GRAVADA no lugar de NOVA */ ],
  "arquivoRecusadas": "77u/RG9jdW1l…" }
```

- **Gravação:** cada linha nova vira um contato ativo no cliente a que se liga, pelas regras do `POST /clientes/{id}/contatos`. O contato que já existe não muda; o inativo com o mesmo e-mail continua inativo, e entra um novo, como no cadastro um a um. A `versao` do cliente não muda, então a ficha aberta antes da importação salva normalmente depois dela.
- **O mesmo contato gravado pela ficha durante a importação** (cadastrado, reativado ou com o e-mail trocado): `409 conflito-versao`, "Os dados mudaram durante a importação. Nada foi gravado; tente de novo.". Nenhuma linha entra e nada vai à trilha; ao enviar de novo, esse contato sai `JA_EXISTE`. O cliente renomeado ou com o documento trocado no mesmo instante não barra a importação: o contato entra nele. O cliente inativado durante a leitura dá o mesmo `409`, e ao enviar de novo a linha sai com o erro de cliente inativo; inativado só depois da leitura, o contato ainda entra, como no cadastro um a um (#394).
- **Trilha:** a mesma ação, com `tipo: "CONTATOS"`.
- **Portal:** nenhum convite ou e-mail sai, e nenhum contato ganha acesso; o convite continua à parte (§4.2).

**Linhas recusadas** (`arquivoRecusadas`, nas prévias e nas confirmações): CSV no formato do modelo (UTF-8 com BOM, `;`), só com as linhas `COM_ERRO`, para corrigir e reenviar como está.
- Colunas: as do modelo, na ordem dele; "Exemplo", se o arquivo enviado a tinha; "Linha", com o número da linha no arquivo enviado; e "Erros", com `Coluna: mensagem` de cada erro. As colunas de `colunasIgnoradas` ficam de fora.
- Os valores vão como foram enviados. O que começa por `=`, `+`, `-`, `@`, tabulação ou `\r` ganha o apóstrofo das exportações, que a leitura tira.
- Os campos a mais e os valores das colunas sem título vão no fim da linha, depois de "Erros": reenviada sem correção, a linha volta a ser recusada, também se a planilha tiver completado o cabeçalho ao salvar (menos quando os campos a mais são todos vazios).

**Recusas do arquivo inteiro**, em todas as rotas que recebem arquivo e nesta ordem, depois do `403` (que vem antes de ler o corpo). Fora a do tamanho, `400 validacao` só com `errors.arquivo`:
1. envio sem arquivo (corpo que não é formulário, sem o campo `arquivo`) ou com mais de um;
2. arquivo acima de 2 MB (2 × 1024 × 1024 bytes) → `413 arquivo-grande-demais`;
3. arquivo vazio;
4. conteúdo que não é CSV (planilha, imagem, PDF, UTF-16, caractere de controle ou o inválido U+FFFE), mesmo com o nome terminado em `.csv`; a resposta não traz nada do conteúdo;
5. coluna obrigatória que falta (o arquivo de contatos enviado como de clientes, ou o contrário, cai aqui);
6. coluna repetida; a desconhecida é citada pela posição, não pelo título;
7. aspas que abrem e não fecham, com o número da linha em que abrem; mais de 1.000 linhas de dado; nenhuma linha de dado.

A empresa só leitura baixa o modelo e pede a prévia, que são leitura; só as confirmações são recusadas. O portal não tem rota de importação.

---

## 5. Contratos

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/contratos` | Lista (`?clienteId=&status=&ordem=`; `ordem`: `clienteNome` ou `inicio`, padrão nome do cliente, início mais recente e Id, §1). | `contrato.ver` |
| GET | `/contratos.csv` | A lista como CSV (F19e; §1, "Exportação CSV das listagens"): os filtros e a `ordem` da lista e `?coluna=` (`cliente`, `tipo`, `vigencia`, `horas`, `situacao`). Colunas no arquivo: `cliente` → "Cliente"; `tipo` → "Tipo" (`Mensal fixo`, `Banco de horas`, `Avulso`); `vigencia` → "Início da vigência" e "Fim da vigência" (vazio sem fim); `horas` → "Horas (min)", "Horas (hh:mm)" e "Horas por mês" (`Sim` no MENSAL_FIXO, `Não` nos outros; os três vazios sem franquia); `situacao` → "Situação" (`Ativo`, `Suspenso`, `Encerrado`). | `contrato.ver` |
| POST | `/contratos` | Cria. | `contrato.gerenciar` |
| GET | `/contratos/{id}` | Detalha (inclui SLA e consumo do período corrente). | `contrato.ver` |
| PATCH | `/contratos/{id}` | Franquia, vigência (fim), SLA. | `contrato.gerenciar` |
| POST | `/contratos/{id}/suspensao` · `/reativacao` · `/encerramento` | Transições. | `contrato.gerenciar` |
| POST | `/contratos/{id}/ajustes` | Ajuste de saldo (banco de horas). | `contrato.ajustar_saldo` |
| GET | `/contratos/{id}/consumo` | Consumo de um período (`?periodo=2026-09`). | `contrato.ver` |
| GET | `/contratos/{id}/evolucao` | Evolução do consumo: os meses de `[ate − 11, ate]` na vigência, cada um igual ao `/consumo` daquele mês (`?ate=2026-09`; F19l). | `contrato.ver` |
| POST | `/contratos/{id}/periodos/{periodo}/fechamento` | Fecha o mês para edição de apontamentos. | `contrato.fechar_periodo` |

**POST `/contratos`** → `201`
```json
{
  "clienteId": "c1a...",
  "tipo": "BANCO_HORAS",
  "inicio": "2026-10-01", "fim": null,
  "franquiaMinutos": 1200,
  "sla": [
    { "prioridade": "URGENTE", "primeiraRespostaMinutos": 60,  "resolucaoMinutos": 240 },
    { "prioridade": "ALTA",    "primeiraRespostaMinutos": 120, "resolucaoMinutos": 960 },
    { "prioridade": "MEDIA",   "primeiraRespostaMinutos": 240, "resolucaoMinutos": 1920 },
    { "prioridade": "BAIXA",   "primeiraRespostaMinutos": 480, "resolucaoMinutos": 4800 }
  ]
}
```
`422`: franquia incoerente com o tipo; SLA incompleto; já existe contrato ATIVO do mesmo tipo para o cliente no período.

- `GET /contratos/{id}` traz `sla` (quatro prioridades em minutos), `periodosFechados` (`["2026-09"]`), `versao` e `consumoAtual` (o consumo do mês corrente no fuso do tenant).
- `POST .../encerramento` aceita corpo opcional `{ "data": "2026-10-31" }` (sem corpo: hoje); encerrar nunca estende a vigência. As transições respondem `200` com o contrato.
- `POST .../ajustes` `{ "quantidadeMinutos": 600, "motivo": "...", "data": "2026-10-02" }` (data opcional) → `201`; só em BANCO_HORAS não encerrado (`422`).
- `POST .../periodos/{periodo}/fechamento` → `204`; só mês já encerrado e dentro da vigência (`400` no campo `periodo`); fechar de novo não muda nada.

**GET `/contratos/{id}/consumo?periodo=2026-09`**
```json
{
  "contratoId": "k9...", "tipo": "MENSAL_FIXO", "periodo": "2026-09",
  "franquiaMinutos": 1200,
  "consumidoMinutos": 1035,
  "naoFaturavelMinutos": 180,
  "ajustesMinutos": 0,
  "saldoMinutos": 165,
  "percentual": 86,
  "periodoFechado": false
}
```
Para `BANCO_HORAS`, `saldoMinutos` é o saldo **acumulado** desde o início do contrato (ver read side §3.2) e `periodo` só delimita o detalhamento.

**GET `/contratos/{id}/evolucao?ate=2026-10`** (F19l; design do F19, D6; read side §3.6) → `200`
```json
{
  "contratoId": "k9...", "tipo": "MENSAL_FIXO", "ate": "2026-10",
  "meses": [
    { "contratoId": "k9...", "tipo": "MENSAL_FIXO", "periodo": "2026-05", "franquiaMinutos": 600, "consumidoMinutos": 700, "...": "..." },
    { "contratoId": "k9...", "tipo": "MENSAL_FIXO", "periodo": "2026-10", "franquiaMinutos": 600, "consumidoMinutos": 120, "...": "..." }
  ]
}
```
- `ate` (`yyyy-MM`, opcional): o último mês; sem ele, o mês corrente no fuso da empresa. A janela é `[ate − 11, ate]` (12 meses).
- `meses`: do mais antigo ao mais novo, só os meses da janela com algum dia na vigência do contrato (o mês do início e o do fim contam; nenhum antes do início nem depois do fim). Contrato com menos de 12 meses de vigência, encerrado ou com a janela toda fora da vigência traz menos meses, ou nenhum (`[]`, sem erro).
- Cada item é **o mesmo objeto** do `GET /contratos/{id}/consumo?periodo=` daquele mês (`ConsumoContratoDto`, com `periodoFechado`): no `BANCO_HORAS`, o saldo acumulado até o fim do mês, ou até hoje no mês corrente e nos seguintes.
- Ordem das recusas: sem `contrato.ver` → `403` (o contato do portal também, como em toda rota interna) → `ate` que não é `yyyy-MM` (`2026-13`, `13/2026`, `2026-1`, `abc`) → `400 validacao` em `errors.ate` → contrato de outra empresa ou que não existe → `404`, como o contrato. Só lê; a empresa só leitura responde normalmente.

---

## 6. Configurações do tenant

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET/PUT | `/configuracoes/calendario` | Fuso, expediente por dia, feriados (ADR 0003). | `configuracao.gerenciar` (GET: qualquer interno) |
| GET/PUT | `/configuracoes/empresa` | Nome, "responder para" dos e-mails ao contato e SLA sugerido nos contratos novos (F5a); no GET, também o endereço de entrada por e-mail e o recebimento (F15b). | `configuracao.gerenciar` (GET: qualquer interno) |
| PUT | `/configuracoes/recebimento-email` | Liga ou desliga o recebimento por e-mail (RF-SOL-11, F15b). | `configuracao.gerenciar` |
| GET/PUT | `/configuracoes/portal` | Nome exibido e logotipo (RF-POR-09), dias para fechamento automático. | `configuracao.gerenciar` |
| GET/POST/DELETE | `/configuracoes/exemplos` | Dados de exemplo (RF-EMP-05, F14r): o estado, carregar e apagar. | `configuracao.gerenciar` |
| GET/POST/PATCH/DELETE | `/categorias` | Categorias de solicitação. | `configuracao.gerenciar` |

```json
// PUT /configuracoes/calendario
{
  "fusoHorario": "America/Sao_Paulo",
  "expediente": [
    { "diaSemana": "SEGUNDA", "inicio": "08:00", "fim": "18:00" },
    { "diaSemana": "SEXTA",   "inicio": "08:00", "fim": "17:00" }
  ],
  "feriados": ["2026-10-12", "2026-11-02", "2026-11-15"]
}
```
Dias ausentes em `expediente` são não úteis.

Decidido na implementação:
- `GET /configuracoes/calendario` e `GET /categorias` liberados a qualquer pessoa da equipe; escrita e `/configuracoes/portal` exigem `configuracao.gerenciar`.
- Erros de calendário vêm no campo (`fusoHorario`, `expediente`: horário fora de `HH:mm`, fim antes do início, dia repetido, semana sem dia útil).
- **Mudar o calendário não recalcula prazos de solicitações já abertas**: eles foram fixados com o calendário da época; só o que vier depois usa o novo.
- `PUT /configuracoes/portal` `{ "nomeExibido": "...", "diasFechamentoAutomatico": 5 }` (1 a 60; guardados no próprio tenant); a resposta traz também `nomeTenant` e `logoUrl`.
- `PUT /configuracoes/portal/logo` — multipart, campo `logo`: PNG, JPEG ou WebP (pelo conteúdo) até 512 KB → `200` com a configuração. Tipo errado → `400` em `errors.logo`; acima do limite → `413`. `DELETE /configuracoes/portal/logo` remove (→ `200`). `logoUrl` é uma URL assinada de 1 hora (o bucket é privado); o portal recebe a mesma em `/portal/eu` (`prestador.logoUrl`). Cada envio usa um arquivo novo e o anterior é apagado.
- **Empresa (22/10, F5a, pedido de 16/10 e decisão 3 do F4):** `PUT /configuracoes/empresa` `{ "nome": "...", "responderPara": "atendimento@...", "slaPadrao": [ { "prioridade", "primeiraRespostaMinutos", "resolucaoMinutos" } x4 ] }` → `200` com `{ nome, responderPara, slaPadrao, slaPersonalizado }`. `responderPara` vazio = nenhum; vai como Reply-To nos e-mails ao contato (avisos, convite do portal, link por solicitação), com o "De" ainda no endereço do Acordu; e-mails da equipe e da conta não usam. **Com o recebimento por e-mail ligado (F15c), os avisos ao contato respondem para o endereço da conversa** (§12a), e o `responderPara` fica só no convite do portal e no link por solicitação. `slaPadrao` só **sugere** os prazos no cadastro de contrato (a política continua no contrato); sem ele, o GET devolve a sugestão do sistema (Urgente 1h/4h, Alta 2h/16h, Média 4h/32h, Baixa 8h/80h, em minutos úteis) com `slaPersonalizado: false`. Erros no campo: `nome` (vazio ou longo), `responderPara` (formato), `slaPadrao` (faltando prioridade, prazo zero, resolução menor que a primeira resposta). O `GET` é liberado à equipe porque o cadastro de contrato usa a sugestão.
- **Endereço de entrada e recebimento por e-mail (F15b; RF-SOL-11; spec do F15, F15-01 a F15-09 e F15-93 a F15-96; design do F15, D2 e D9):** cada empresa, menos a de demonstração, tem um endereço de entrada `{código}@{domínio}`: o código tem 8 caracteres de `23456789abcdefghjkmnpqrstuvwxyz` (sem os ambíguos), é sorteado com aleatoriedade criptográfica na criação da empresa (as anteriores ao F15 ganham o seu na migration), é único entre todas as empresas e não sai do nome; o domínio é o da configuração (`EmailEntrada__Dominio`, em produção `entrada.acordu.app.br`). O endereço não muda nem é trocado pela empresa (spec do F15, fora de escopo).
  - `GET /configuracoes/empresa` traz, ao lado dos campos de hoje, `enderecoEntrada` (texto, ou `null` na empresa de demonstração e no ambiente sem o domínio de entrada configurado) e `recebimentoEmail` (`false` por padrão; sempre `false` na demonstração), para qualquer pessoa da equipe (F15-95).
  - `PUT /configuracoes/recebimento-email` `{ "ligado": true }` → `200 { "enderecoEntrada": "k7m2qdxz@entrada.acordu.app.br", "recebimentoEmail": true }`. `ligado` obrigatório (`400` em `errors.ligado`). Ordem das recusas: sem `configuracao.gerenciar` → `403 sem-permissao` (F15-06); empresa só leitura → `422 empresa-somente-leitura`, para ligar ou desligar (F15-07); ligar sem o domínio de entrada configurado → `422 transicao-invalida` "Recebimento por e-mail indisponível." (F15-94); ligar ou desligar na demonstração → `422 transicao-invalida` (F15-96). Nada muda em nenhuma recusa.
  - Sem `If-Match`, como os outros `PUT` de configuração: o corpo diz o estado final, e repetir dá o mesmo resultado. Pedir o estado em que o recebimento já está responde `200` sem gravar nem ir à trilha.
  - Ligado, vale para os e-mails que chegarem dali em diante; desligado, eles são ignorados, e o que já entrou não muda (F15-03, F15-04). A entrada dos e-mails chega no F15d; até lá, o recebimento só fica guardado.
  - Trilha: `configuracao.recebimento-email`, com o antes e o depois (§11a, F15-93).
- **Dados de exemplo (F14r; RF-EMP-05; design do F14, D13):** um conjunto fictício (o mesmo da demonstração e das capturas do manual, `src/Acordu.Application/Exemplos/demonstracao.json`) para a empresa em teste ver as telas funcionando. Só o que é ligado a cliente: clientes (`exemplo: true`, §4.1) com um contato e um contrato cada, projeto, solicitações (com conversa, andamento e resolução), tarefas e horas; o responsável e o autor de tudo é quem carregou. Categorias, equipe, recorrências, cronômetro e portal ficam de fora.
  - `GET /configuracoes/exemplos` → `200 { "disponivel": true, "carregados": false }`. `disponivel`: a carga é possível agora (a Hoje oferece, F14-91): empresa em TESTE, fora da demonstração, sem exemplos e sem dado próprio. "Dado próprio" é a regra de "sem dado" do expurgo de cadastro (read side §8b): registro de negócio, papel criado pela empresa ou vínculo de outra pessoa que não o criador, sem contar o que é ligado aos clientes de exemplo. `carregados`: há exemplos para apagar.
  - `POST /configuracoes/exemplos` → `204`. **Nenhum e-mail sai** (nada vai à outbox: nem aviso no sino, nem feed, nem seguimento). Indisponível (fora de TESTE, com dado próprio ou com os exemplos já carregados) → `422 transicao-invalida` com a explicação, sem carregar nada (F14-93).
  - `DELETE /configuracoes/exemplos` → `204`: apaga os clientes de exemplo e tudo o que tem o `ClienteId` deles, inclusive o que a equipe criou dentro deles (tarefa, apontamento, comentário, contato, acesso ao portal), com os seguidores e as marcas de alerta desses itens; os anexos saem do storage depois do commit. O resto fica (F14-94). Sem exemplos, `204` sem mudar nada. Vale também fora de TESTE (a empresa ativada com os exemplos ainda carregados). Os números de protocolo já usados não voltam.
  - Carregar e apagar são gravação da empresa: na empresa só leitura → `422 empresa-somente-leitura`, antes da regra dos exemplos (ADR 0015). Sem `configuracao.gerenciar` (ou contato) → `403` (F14-95). Tudo no tenant do token: os exemplos de uma empresa nunca aparecem em outra, e apagar em uma não toca a outra (F14-96).
  - Trilha: `exemplos.carga` e `exemplos.remocao` (§11a).
- Categorias: `POST`/`PATCH` `{ "nome": "...", "ativa": true }` (`ativa` nulo mantém; PATCH reativa), `DELETE` inativa; nome repetido no tenant (sem diferenciar maiúsculas) → `400` em `nome`; categoria inativa não entra em nova solicitação (`400` em `categoriaId`).

---

## 7. Solicitações

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/solicitacoes` | Lista filtrável. | `solicitacao.ver` |
| GET | `/solicitacoes.csv` | A fila como CSV (F19e; §1, "Exportação CSV das listagens"): os filtros e a `ordem` da lista e `?coluna=` (`numero`, `titulo`, `status`, `prioridade`, `responsavel`, `prazo`, `abertaEm`). | `solicitacao.ver` |
| POST | `/solicitacoes` | Cria (origem INTERNA). | `solicitacao.criar` |
| GET | `/solicitacoes/{id}` | Detalha (inclui SLA calculado). | `solicitacao.ver` |
| PATCH | `/solicitacoes/{id}` | Título, descrição, prioridade, categoria, responsável, contrato. | `solicitacao.editar` |
| PUT | `/solicitacoes/{id}/contato` | Define ou troca o contato (F23a, abaixo). | `solicitacao.editar` |
| POST | `/solicitacoes/{id}/inicio` · `/aguardando-cliente` · `/aguardando-terceiro` · `/retomada` | Transições. | `solicitacao.editar` |
| POST | `/solicitacoes/{id}/resolucao` | Resolve com solução; `tarefas` opcional (abaixo). | `solicitacao.editar` (+ `tarefa.editar` para concluir junto) |
| POST | `/solicitacoes/{id}/reabertura` · `/cancelamento` | Com motivo; o cancelamento aceita `tarefas` (abaixo). | `solicitacao.editar` (+ `tarefa.editar` para cancelar junto) |
| GET | `/solicitacoes/{id}/interacoes` | Linha do tempo (internas + externas). | `solicitacao.ver` |
| POST | `/solicitacoes/{id}/interacoes` | Comentário, com anexos (multipart). | `solicitacao.comentar` |
| GET | `/solicitacoes/{id}/semelhantes` | Até 5 resolvidas semelhantes (RF-CON-02). | `solicitacao.ver` |
| POST | `/solicitacoes/{id}/acessos-portal` | Emite link sem senha para um contato. | `portal.gerenciar_acessos` |
| DELETE | `/solicitacoes/{id}/acessos-portal/{acessoId}` | Revoga link. | `portal.gerenciar_acessos` |
| GET | `/anexos/{id}/download` | `200 { url }`: URL assinada (curta). Interação ou comentário de tarefa (§8.1a). | `solicitacao.ver` ou `tarefa.ver` |
| PUT | `/anexos/{id}/entrega` | Marca o anexo como entrega formal (F17b, RF-POR-10); `200` com o detalhe da entrega. | `solicitacao.comentar` |
| DELETE | `/anexos/{id}/entrega` | Desmarca a entrega sem leitura (F17b); `204`. | `solicitacao.comentar` |
| GET | `/anexos/{id}/entrega` | Detalhe da entrega com as leituras (F17c); anexo que não é entrega → `404`. | `solicitacao.ver` |

**Filtros do GET `/solicitacoes`:** `?status=ABERTA,EM_ANDAMENTO&clienteId=&responsavelId=&semResponsavel=true&prioridade=&categoriaId=&situacaoSla=EM_RISCO&busca=&abertaDe=&abertaAte=&entregaNaoLida=true&ordem=-abertaEm`.

Decidido na implementação (6c2):
- `situacaoSla` no filtro aceita `EM_RISCO` e `VIOLADO`, resolvidos no banco pelos instantes persistidos (read side §5); solicitação pausada (AGUARDANDO_CLIENTE) não entra em nenhum dos dois. `ordem`: `abertaEm` (padrão `-abertaEm`), `numero`, `prioridade` (pela gravidade: `prioridade` da `BAIXA` à `URGENTE`, `-prioridade` da `URGENTE` à `BAIXA`; issue #300), `prazoResolucao`; empate: na `prioridade`, pela abertura mais recente e pelo número; nas outras, pelo número (§1). `busca`: trecho do título ou número (`#1042`).
- **Colunas do `/solicitacoes.csv`** (F19e): `numero` → "#"; `titulo` → "Solicitação", "Cliente" e "Origem" (`Equipe`, `Portal`, `E-mail`, `WhatsApp`); `status` → "Status"; `prioridade` → "Prioridade"; `responsavel` → "Responsável" (`Sem responsável` como na tela); `prazo` → "Prazo" (o instante do prazo de solução) e "Situação do prazo" (`No prazo`, `Em risco`, `Violado`, `Cumprido`, ou `Pausado` aguardando o cliente; os dois vazios sem SLA); `abertaEm` → "Aberta". Quem tem `solicitacao.ver` sem `cliente.ver` recebe o mesmo nome do cliente que a lista já lhe devolve.
- `semResponsavel=true` (19/10, F2d3): só as sem responsável, a fila "de ninguém"; junto com `responsavelId` → `400` em `errors.semResponsavel`.
- `entregaNaoLida=true` (F17f; design do F17, D8): só as solicitações com ao menos uma entrega formal sem nenhuma leitura (read side §8e); a entrega desmarcada não conta, e a lida por qualquer contato, por qualquer via, conta como lida. Combina com os demais filtros e vale para o `total`. `false` ou ausente não filtra; outro valor → `400 validacao` em `errors.entregaNaoLida` (F17-51). No OpenAPI o parâmetro é `string`: é lido como texto para o valor inválido dar o erro no campo.
- `PATCH` recebe título, descrição, prioridade, categoria e responsável (formulário inteiro). Responsável precisa ser da equipe (`400` no campo).
- `PUT /solicitacoes/{id}/contrato` `{ "contratoId": "k9..." | null }` (`solicitacao.editar`, `If-Match` opcional) → `200` com a solicitação. O contrato precisa ser do mesmo cliente e vigente hoje (`422 contrato-incoerente`); resolvida ou final → `422 transicao-invalida`. SLA: com prazo correndo, recalcula pelo início do ciclo com os prazos do novo contrato (mantém pausas); sem SLA antes, começa agora; `null` remove contrato e SLA. Apontamentos já feitos não mudam. Fora do `PATCH` de propósito: o formulário inteiro sem o campo removeria o contrato.
- **Troca do contato (F23a; RF-SOL-16; F23-64 a F23-88; design do F23, D7 e D8):** `PUT /solicitacoes/{id}/contato` `{ "contatoId": "c7..." }` (`If-Match` opcional) → `200` com a solicitação. Serve também à solicitação sem contato; não dá para deixá-la sem. Só o contato muda: número, status, origem, SLA, contrato, responsável e o prazo do fechamento automático ficam. Na mesma transação, os links do anterior para esta solicitação são revogados (os dele em outras e os de outros contatos nesta continuam), e a troca vai à trilha (§11a). Ordem das recusas:
  1. sem a permissão, ou contato do portal (conta ou link) → `403`;
  2. solicitação de outra empresa ou que não existe → `404`;
  3. sem `contatoId` ou nulo → `400` em `errors.contatoId`;
  4. o contato escolhido já é o da solicitação → `200` sem gravar nada, mesmo com ele ou o cliente inativo, a solicitação encerrada ou o `If-Match` velho;
  5. FECHADA, CANCELADA ou cliente inativo → `422 transicao-invalida`;
  6. contato inativo, anonimizado, de outro cliente, de outra empresa ou que não existe → `400` em `errors.contatoId`, com a mesma mensagem;
  7. empresa só leitura → `422 empresa-somente-leitura`;
  8. `If-Match` velho, ou outra gravação ao mesmo tempo → `409`.
- Transições respondem `200` com a solicitação. `POST /interacoes` aceita JSON `{ "texto": "...", "visibilidade": "EXTERNA", "aguardarCliente": false }` (sem anexos) ou multipart (abaixo). Interação EXTERNA da equipe registra a primeira resposta e, com a solicitação ABERTA, a põe EM_ANDAMENTO (F11-05).
- Tarefas abertas junto (F11c): `tarefas: { "acao": "MANTER" | "CONCLUIR" | "CANCELAR", "ids": [...] }`. Resolver aceita MANTER ou CONCLUIR; cancelar, MANTER ou CANCELAR (outra ação → `400` no campo `tarefas.acao`). Sem `tarefas`, ou MANTER, nada muda nas tarefas. CONCLUIR e CANCELAR exigem também `tarefa.editar` (`403`); `ids` são as tarefas A_FAZER ou FAZENDO que a pessoa viu, e se a lista atual for outra (uma a mais, a menos, ou de outro tenant), `409 conflito-versao` e nada muda. Tudo na mesma transação: A_FAZER passa por FAZENDO para concluir.
- Tarefa criada na solicitação ABERTA, ou tarefa dela que passa a FAZENDO, põe a solicitação EM_ANDAMENTO (F11-18, F11-19).
- Solicitação FECHADA ou CANCELADA (RF-SOL-13, F11b): resposta ao cliente ou anexo → `409 solicitacao-encerrada`, antes de o arquivo chegar ao armazenamento; nota interna sem anexo → `201`. O mesmo vale para `POST /portal/solicitacoes/{id}/interacoes` (conta ou link), sempre `409`. `GET /portal/solicitacoes/{id}` traz `encerrada` (FECHADA ou CANCELADA): o status externo CONCLUIDA também cobre a RESOLVIDA, que ainda aceita mensagem.
- `aguardarCliente: true` (F11-04): só com `visibilidade: EXTERNA` (senão `400` no campo `aguardarCliente`) e exige também `solicitacao.editar` (senão `403`). Na mesma transação da mensagem, a solicitação vai para AGUARDANDO_CLIENTE (de AGUARDANDO_TERCEIRO passa por EM_ANDAMENTO); de outro status, `422` (`transicao-invalida`) e nada é gravado. O contato recebe um só e-mail, o da mensagem, com o assunto "Precisamos de você…".
- O detalhe traz também `descricao`, `categoriaId`, `situacaoSla` (fora do bloco `sla`, para solicitações sem contrato), `resolvidaEm`, `fechadaEm`, `canceladaEm` e `motivoCancelamento`.
- **Origem** (F15f, F15-29): a lista e o detalhe trazem `origem` (`INTERNA`, `PORTAL`, `EMAIL`, `WHATSAPP`); a de e-mail é a solicitação aberta pelo contato pelo endereço de entrada (§18). Campo novo na lista, aditivo (§15).

**POST `/solicitacoes`** → `201`
```json
{ "clienteId": "c1a...", "contatoId": "ct7...", "contratoId": "k9...",
  "titulo": "Ajustar banner da campanha de outubro",
  "descricao": "Trocar a data para 15/10.", "prioridade": "MEDIA",
  "categoriaId": "cat...", "responsavelId": null }
```
Contrato de outro cliente ou não vigente → `422`. Sem `contratoId`, a API usa o contrato ativo do cliente quando houver exatamente um; senão, fica sem contrato (sem SLA).

**GET `/solicitacoes/{id}`**
```json
{
  "id": "s1...", "numero": 1042, "versao": "3419",
  "titulo": "Ajustar banner da campanha de outubro",
  "cliente": { "id": "c1a...", "nome": "Padaria Bom Grão" },
  "contato": { "id": "ct7...", "nome": "Marina" },
  "contratoId": "k9...", "prioridade": "MEDIA",
  "status": "EM_ANDAMENTO", "statusExterno": "EM_ANDAMENTO",
  "origem": "PORTAL", "responsavel": { "id": "u2...", "nome": "Daniel" },
  "abertaEm": "2026-09-30T13:02:00Z",
  "sla": {
    "prazoPrimeiraResposta": "2026-09-30T17:02:00Z", "primeiraRespostaEm": "2026-09-30T13:40:00Z",
    "prazoResolucao": "2026-10-02T15:02:00Z", "pausado": false,
    "situacao": "NO_PRAZO", "percentualConsumido": 22
  },
  "tempoApontadoMinutos": 90,
  "tarefas": [ { "id": "t1...", "titulo": "Refazer arte", "status": "FAZENDO", "projetoId": null } ],
  "solucao": null
}
```

**POST `/solicitacoes/{id}/resolucao`**
```json
{ "solucao": { "problema": "Data errada no banner.", "causa": "Briefing antigo.",
  "texto": "Arte refeita com a data 15/10 e publicada." } }
```

**POST `/solicitacoes/{id}/interacoes`** — `multipart/form-data`: `texto`, `visibilidade` (`INTERNA`|`EXTERNA`, padrão `INTERNA`), `aguardarCliente` (`true`|`false`, opcional), `anexos` (repetido; até 5, 20 MB cada), `entregas` (repetido, opcional). → `201` com a interação. Também aceita JSON sem anexos (e sem `entregas`, que só existe no multipart).
- **`entregas`** (F17c; RF-POR-10; design do F17, D5): a posição, a partir de 0, de cada arquivo que nasce como entrega formal, na ordem dos `anexos` (`entregas=1` marca o segundo arquivo). Valor que não é inteiro sem sinal (`x`, `1.0`, `-1`, vazio) dá `400` já na leitura do formulário, antes de procurar a solicitação (como `aguardarCliente` e `visibilidade`); as demais regras (`visibilidade` INTERNA, inclusive pelo padrão; posição repetida ou fora dos arquivos enviados) vêm depois da permissão e da solicitação (`404`). Todas são conferidas antes da conversa encerrada (`409`) e de qualquer arquivo subir: `400 validacao` em `errors.entregas`, nada gravado e nenhum arquivo no armazenamento. As entregas nascem na transação da mensagem, não lidas, com `marcadaEm` = `enviadaEm` = `registradaEm` e quem enviou como `marcadaPor`, e cada uma grava uma linha `entrega.marcacao` na trilha (§11a). A resposta `201` já traz a `entrega` nos anexos marcados. O multipart não está descrito no `openapi/interno.json`, que documenta o corpo JSON (`InteracaoRequest`); por isso `entregas` só aparece neste contrato.
- O tipo do arquivo é detectado pelo conteúdo (PNG, JPEG, GIF, WebP, PDF, ZIP, Office novo e antigo, texto UTF-8/CSV); o declarado pelo navegador é ignorado. Fora da lista → `422 anexo-invalido`; acima de 20 MB → `413 anexo-grande-demais`.
- Interação (aqui e na linha do tempo) traz `canal` (F15a, RF-SOL-14): `ACORDU` (a equipe, pelo app), `PORTAL` (o contato, com conta ou link), `EMAIL` (o contato, pela entrada por e-mail) ou `WHATSAPP` (#184), por onde a mensagem entrou, independente da `origem` da solicitação. A interação criada por esta rota é sempre `ACORDU`; as anteriores ao F15 são `PORTAL` (do contato) ou `ACORDU` (da equipe). Linha do tempo: `[{ id, autor: { id, nome }, autorEhCliente, autorSistema, texto, visibilidade, canal, registradaEm, anexos }]`.
- **Nota do sistema (F15g; F15-15, F15-98; design do F15, D15; ADR 0016, item 10):** `autorSistema: true` marca a interação que o próprio Acordu escreveu (hoje, a lista dos anexos recusados de um e-mail recebido): sempre `INTERNA`, `autorEhCliente: false`, o canal da entrada que a gerou (`EMAIL`, a exceção à regra "a equipe só pelo `ACORDU`") e `autor` com o Id fixo do autor do sistema e o nome fixo "Acordu (e-mail recebido)", no lugar do nome de uma pessoa. Não vem de nenhuma rota de escrita, nunca aparece no portal (§12, só EXTERNAS) e não gera aviso, sino, feed nem seguimento. Nas demais, `autorSistema: false`.
- Interação (aqui e na linha do tempo) traz `anexos: [{ id, nomeArquivo, tipoConteudo, tamanhoBytes, entrega }]` (`AnexoConversaDto`). `entrega` (F17c): `null` (anexo comum: nunca foi entrega ou foi desmarcado) ou `{ enviadaEm, marcadaEm, marcadaPor: { id, nome }, primeiraLeitura }`, com `primeiraLeitura` `null` (não lida) ou `{ em, contato: { id, nome }, via }` (a leitura de `primeiraEm` mais antiga; as demais no detalhe, abaixo); nomes do cadastro atual (read side §8e). Só na conversa da equipe: os anexos dos comentários de tarefa (§8.1a) e da triagem (§18) continuam sem `entrega`, e o portal tem DTO próprio (§12). `GET /anexos/{id}/download` → `200 { "url": "..." }` com a URL assinada de 5 minutos, sempre como `attachment`; o navegador abre a URL. Era `302` até 19/10: com o token no cabeçalho (ADR 0007), o SPA busca por `fetch`, e um redirect seguido pelo `fetch` não vira download.

**PUT / DELETE / GET `/anexos/{id}/entrega`** — entrega formal (F17b e F17c; RF-POR-10; design do F17, D2 e D6). Sem corpo e sem `If-Match`: as rotas levam a um estado e são idempotentes. Só o anexo de uma resposta EXTERNA da equipe ao cliente vira entrega; a marca é por anexo, e a mensagem e o arquivo não mudam.
- Ordem das conferências, igual nas duas: permissão (`403`) → anexo de interação da empresa (`404` também para anexo de comentário de tarefa, da triagem ou de outra empresa) → `422 entrega-nao-permitida` (anexo de nota INTERNA, inclusive a nota do sistema, ou enviado pelo contato) → `409 solicitacao-encerrada` (FECHADA ou CANCELADA; na RESOLVIDA as duas funcionam) → mesmo estado: marcar a marcada → `200` com o detalhe, desmarcar a desmarcada → `204`, sem gravar nem ir à trilha (vale também na empresa só leitura) → `409 entrega-lida` (só ao desmarcar: a entrega já tem ao menos uma leitura) → `422 empresa-somente-leitura` (gravação na empresa VENCIDA ou CANCELADA).
- Marcar depois do envio: "enviada em" continua o momento da mensagem e "marcada em" é o da marcação; pedidos do arquivo anteriores à marcação não contam como leitura. Duas marcações ao mesmo tempo: a segunda responde `200` como "já marcada" (índice único), sem segunda linha na trilha.
- Desmarcar trava a linha da entrega antes de conferir as leituras (design D2): uma leitura gravada ao mesmo tempo ou entra antes (e a desmarcação dá `409 entrega-lida`) ou não acha mais a entrega.
- `GET` (F17c; `solicitacao.ver`, o Leitor também) → `200` com o detalhe. Anexo que não é entrega (nunca foi ou foi desmarcado, inclusive o de nota INTERNA), de outra empresa ou que não existe → `404`, sem revelar marca nem leitura; sem `solicitacao.ver`, e o contato do portal → `403`. Só lê: a empresa só leitura responde normalmente.
- Detalhe (`200` do `PUT` e do `GET`):
```json
{ "anexoId": "an1...", "nomeArquivo": "proposta.pdf", "solicitacaoId": "s1...",
  "enviadaEm": "2026-12-10T13:00:00Z", "marcadaEm": "2026-12-10T15:20:00Z",
  "marcadaPor": { "id": "u2...", "nome": "Daniel" },
  "primeiraLeitura": null,
  "leituras": [] }
```
  `primeiraLeitura`: `null` (não lida) ou `{ em, contato: { id, nome }, via }`; `leituras`: `[{ contato: { id, nome }, via, primeiraEm, ultimaEm }]`, da primeira leitura para a última; `via` é `PORTAL` ou `LINK`. Nomes do cadastro atual.

**GET `/solicitacoes/{id}/semelhantes`**
```json
[ { "id": "s0...", "numero": 981, "titulo": "Banner com data errada",
    "solucaoResumo": "Arte refeita e republicada...", "resolvidaEm": "2026-08-12T19:00:00Z",
    "relevancia": 0.71 } ]
```

**POST `/solicitacoes/{id}/acessos-portal`** → `201`
```json
// request
{ "contatoId": "ct7...", "validadeDias": 30, "enviarEmail": true }
// response (o link só aparece aqui, uma vez)
{ "acessoId": "a1...", "expiraEm": "2026-10-30T17:10:00Z",
  "link": "https://acordu.app.br/portal/l/k3Jq...", "emailEnviado": true }
```

Decidido na implementação (6d3):
- `contatoId`: contato ativo do cliente da solicitação (senão `400` no campo). `validadeDias` de 1 a 90, padrão 30. `enviarEmail` nulo envia. Um link por (solicitação, contato): emitir de novo revoga os anteriores e derruba na hora a sessão deles, também a de um link que um aviso já substituiu (§12a; F23b, F23-116). Solicitação FECHADA ou CANCELADA, ou cliente inativo → `422`. Empresa não liberada → `422 email-nao-confirmado` (§2), mesmo com `enviarEmail: false`.
- O e-mail sai logo depois do commit, na própria requisição (o token não pode ir para a outbox); falha no envio não desfaz a emissão e volta como `emailEnviado: false`.
- `GET /solicitacoes/{id}/acessos-portal` (`portal.gerenciar_acessos`) → os links que ainda abrem `[{ acessoId, contatoId, contatoNome, emitidoEm, expiraEm }]`, sem o token; o substituído por um aviso (§12a) não aparece. `DELETE .../{acessoId}` → `204`, idempotente: revoga **todos** os links do contato daquele link nesta solicitação, inclusive os substituídos, e a sessão aberta por qualquer um deles para de valer na requisição seguinte (F23b, F23-116). O `acessoId` pode ser o de um já substituído. Se ele já estava revogado, os outros não mudam.

---

## 8. Tarefas e projetos

### 8.1 Tarefas

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/tarefas` | Lista (`?status=&responsavelId=&semResponsavel=true&solicitacaoId=&projetoId=&clienteId=&prazoAte=&minhas=true&busca=&concluidaDesde=`). | `tarefa.ver` |
| POST | `/tarefas` | Cria (avulsa, de solicitação e/ou projeto). | `tarefa.criar` |
| GET | `/tarefas/{id}` | Detalha, com checklist e total apontado. | `tarefa.ver` |
| PATCH | `/tarefas/{id}` | Título, descrição, responsável, prazo, estimativa, `visivelCliente`, `planejadaPara`. | `tarefa.editar` |
| PUT | `/tarefas/{id}/projeto` | Vincula, troca ou tira o projeto (F11d). | `tarefa.editar` |
| POST | `/tarefas/{id}/inicio` · `/retorno` · `/conclusao` · `/reabertura` · `/cancelamento` | Transições (`/retorno`: FAZENDO → A_FAZER, 21/10). | `tarefa.editar` |
| POST | `/tarefas/{id}/itens` | Adiciona item de checklist. | `tarefa.editar` |
| PATCH/DELETE | `/tarefas/{id}/itens/{itemId}` | Marca/edita/remove item. | `tarefa.editar` |

O quadro (kanban) é o mesmo `GET /tarefas` agrupado no front por `status`.

- `PUT /tarefas/{id}/projeto` `{ "projetoId": "p1..." | null }` (`If-Match` opcional, F11-23 a F11-26) → `200` com a tarefa. O projeto precisa ser do mesmo cliente da tarefa (`422 projeto-de-outro-cliente`; tarefa sem cliente não entra em projeto) e estar EM_ANDAMENTO (`422 projeto-encerrado`); sair de um projeto encerrado pode. Projeto que não existe no tenant → `404`; tarefa CANCELADA → `422 transicao-invalida`. A tarefa continua ligada à solicitação. Apontamentos já feitos mantêm o contrato que consumiram; o progresso dos projetos (§8.2) conta as horas pela tarefa, então elas passam para o projeto novo. Fora do `PATCH` de propósito, como o contrato da solicitação. A mudança entra no feed como `TAREFA_PROJETO` (§11f).

`planejadaPara` (opcional, decidido em 14/10, marco 13) é o dia em que a tarefa está planejada para ser feita: o plano da semana e a linha do tempo arrastam este dia, nunca o `prazo` combinado. Como o `PATCH` é o formulário inteiro, omitir o campo limpa o dia planejado. Volta em `GET /tarefas` e no detalhe.

```json
// POST /tarefas → 201
{ "titulo": "Refazer arte", "solicitacaoId": "s1...", "projetoId": null,
  "responsavelId": "u2...", "prazo": "2026-10-01", "estimativaMinutos": 120,
  "visivelCliente": true, "planejadaPara": "2026-09-29" }
```

### 8.1a Comentários de tarefa (marco 14a, RF-COL-01)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/tarefas/{id}/comentarios` | Do mais antigo: `[{ id, autor: { id, nome }, texto, registradoEm, anexos: [{ id, nomeArquivo, tipoConteudo, tamanhoBytes }] }]`. | `tarefa.ver` |
| POST | `/tarefas/{id}/comentarios` | JSON `{ texto }` ou multipart (`texto`, `anexos`) → `201` com o comentário. Texto ou ao menos um anexo; anexos com as regras do §7. | `tarefa.editar` |
| DELETE | `/tarefas/{id}/comentarios/{comentarioId}` | Só o autor → `204` (os demais `403`); os arquivos saem do storage depois. | `tarefa.editar` |

Decidido no marco 14 (14/10): comentário de tarefa é só da equipe (nunca no portal, nem em tarefa visível ao cliente), imutável como as interações, e sem permissão própria: comentar exige `tarefa.editar` (um `tarefa.comentar` mexeria no catálogo e nos papéis já semeados). O download dos anexos é o mesmo `GET /anexos/{id}/download`, que agora aceita `solicitacao.ver` (anexo de interação) ou `tarefa.ver` (anexo de comentário).

**Menções (14b, RF-COL-02):** em comentário de tarefa e em interação **interna** da solicitação, o texto pode citar pessoas como `@{usuarioId}` (o front troca pelo nome na exibição e monta o token na digitação, a partir de `GET /equipe`). Só vale mencionar quem é da equipe e pode ver o alvo (`tarefa.ver` ou `solicitacao.ver`); fora disso, menção em interação EXTERNA ou mais de 20 pessoas → `400` em `errors.texto`. O texto volta como foi gravado, com os tokens.

### 8.1b Seguidores (marco 14c, RF-COL-03)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/solicitacoes/{id}/seguidores` · `/tarefas/{id}/seguidores` | Quem segue: `[{ id, nome }]`, por nome. | `solicitacao.ver` · `tarefa.ver` |
| PUT | `…/seguidores/eu` | Passa a seguir → `204` (idempotente). | idem |
| DELETE | `…/seguidores/eu` | Deixa de seguir → `204`. | idem |

Decidido no marco 14 (14/10):
- **Quem segue automaticamente:**
  - na solicitação: quem abriu pela equipe, o responsável (e cada novo responsável), quem registra interação e quem é mencionado;
  - na tarefa: quem criou (nenhum, se veio de recorrência), o responsável, quem comenta e quem é mencionado.
  - Só pessoas da equipe; o contato do cliente nunca segue.
- **Deixar de seguir** vale até o próximo gatilho: comentar de novo, ser mencionado ou virar responsável faz seguir outra vez.
- **Avisos:** são os da categoria `SEGUIDAS` (§12b). Os seguidores ficam fora dos agregados, numa tabela própria (`seguidores`), como o sino.

### 8.2 Projetos

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET/POST | `/projetos` | Lista (`?clienteId=&status=&ordem=`; `ordem`: `nome` ou `prazo`, sem prazo no fim nos dois sentidos, padrão nome e Id, §1) / cria. | `projeto.ver` / `projeto.gerenciar` |
| GET | `/projetos.csv` | A lista como CSV (F19f; §1, "Exportação CSV das listagens"): os filtros e a `ordem` da lista e `?coluna=` (`nome`, `status`, `prazo`, `estimativa`). Colunas no arquivo: `nome` → "Projeto" e "Cliente"; `status` → "Status" (`Em andamento`, `Concluído`, `Cancelado`); `prazo` → "Início", "Prazo" (vazios sem data) e "Atrasado" (`Sim` no projeto em andamento com o prazo antes de hoje no fuso da empresa, como o vermelho da tela; `Não` nos outros); `estimativa` → "Estimativa (min)" e "Estimativa (hh:mm)" (vazios sem estimativa). | `projeto.ver` |
| GET/PATCH | `/projetos/{id}` | Detalha (com progresso) / edita. | `projeto.ver` / `projeto.gerenciar` |
| POST | `/projetos/{id}/conclusao` · `/cancelamento` | Transições; corpo opcional com as tarefas abertas (F11e). | `projeto.gerenciar` |

F11e (spec do F11):
- `POST /projetos` aceita `tarefaIds` (opcional): as tarefas passam para o projeto novo na mesma transação, com as regras de `PUT /tarefas/{id}/projeto` (§8.1: mesmo cliente, `422 projeto-de-outro-cliente`; tarefa CANCELADA → `422 transicao-invalida`; tarefa que não existe → `400` em `errors.tarefaIds`) e `tarefa.editar` (`403`). É o "Criar projeto" da solicitação (F11-21, F11-22): as tarefas continuam ligadas à solicitação. Nada é criado se uma falhar.
- `POST /projetos/{id}/conclusao` e `/cancelamento` aceitam o corpo opcional `{ "tarefas": { "acao": "MANTER" | "CONCLUIR" | "CANCELAR", "ids": [...] } }`, como a resolução e o cancelamento da solicitação (§7, F11-27): na conclusão vale `CONCLUIR`, no cancelamento `CANCELAR` (a outra → `400` em `errors["tarefas.acao"]`); exige `tarefa.editar`; `ids` diferentes das abertas de agora → `409 conflito-versao` e nada muda. Sem corpo, as tarefas ficam como estão.

`inicio` (opcional, decidido em 14/10, marco 13) é o início planejado: com ele o projeto vira uma barra `inicio`–`prazo` na linha do tempo; sem ele aparece só no prazo. Não pode ser depois do prazo (`400` em `errors.inicio`). Está no corpo do `POST`/`PATCH`, na lista e no detalhe.

```json
// progresso em GET /projetos/{id}
"progresso": { "tarefasConcluidas": 7, "tarefasTotal": 12,
               "apontadoMinutos": 1510, "estimativaMinutos": 2400 }
```

---

Decidido na implementação (6c3):
- `POST /tarefas` aceita também `clienteId` para tarefa avulsa; com solicitação/projeto, o cliente é herdado (e precisa coincidir). Projeto concluído ou cancelado não recebe tarefas (`400` em `projetoId`). `visivelCliente` sem cliente → `400` no campo.
- `concluidaDesde` (instante, 21/10): recorta só as CONCLUIDA (`concluidaEm` a partir dele) e deixa os outros status como estão, para o quadro pedir as abertas e as concluídas recentes numa chamada. Lista e detalhe trazem `concluidaEm` (nulo fora de CONCLUIDA e nas concluídas antes da migration).
- Lista (F3a, 20/10) e detalhe (F3b, 21/10): trazem também `clienteNome`, `solicitacaoNumero` e `projetoNome`, para o cartão e o cabeçalho; `busca` procura no título; `semResponsavel=true` lista as de ninguém e não combina com `responsavelId` nem `minhas` (`400` em `errors.semResponsavel`).
- `PATCH /tarefas/{id}` e `/projetos/{id}` recebem o formulário inteiro; `PATCH .../itens/{itemId}` recebe `{ "texto": "...", "feito": true }` (`feito` nulo mantém).
- Transições de tarefa e projeto respondem `200` com o recurso; itens respondem com o item.

## 9. Apontamentos e cronômetro

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/apontamentos` | Lista (`?usuarioId=&clienteId=&contratoId=&tarefaId=&de=&ate=&faturavel=`). | `apontamento.ver` |
| POST | `/apontamentos` | Registra. | `apontamento.criar` |
| PATCH | `/apontamentos/{id}` | Edita (autor ou `apontamento.editar_todos`). | `apontamento.criar` |
| DELETE | `/apontamentos/{id}` | Exclui (idem). | `apontamento.criar` |
| GET | `/cronometro` | Cronômetro ativo do usuário (ou `204`), com `esquecido` e `sugestaoMinutos` (F12e). | `apontamento.criar` |
| POST | `/cronometro/inicio` | Inicia numa tarefa (`{ "tarefaId": "...", "iniciadoEm": null }`). | `apontamento.criar` |
| POST | `/cronometro/parada` | Para e cria o apontamento (corpo opcional: descrição, descrição externa, faturável, visível, `duracaoMinutos`). | `apontamento.criar` |
| DELETE | `/cronometro` | Descarta sem apontar. | `apontamento.criar` |

> **Contrato do apontamento (marco 12):** o da origem da tarefa (solicitação, projeto ou recorrência), só se a data cai na vigência dele e ele não está SUSPENSO; senão `contratoId: null` (avulso). Fica congelado no registro. **Tarefa gerada por recorrência por etiqueta (F18d; RF-REC-06; design do F18, D4):** o contrato do tipo escolhido na recorrência (`MENSAL_FIXO`, `BANCO_HORAS` ou `AVULSO`) do cliente da tarefa, vigente na data do apontamento e não SUSPENSO; sem ele, ou com a recorrência "sem contrato", avulso. Se dois do tipo cobrem a data (um ENCERRADO e um ATIVO, que o RF-CTR-02 não impede), vale o ATIVO, depois o de início mais recente. A renovação (um contrato termina, outro começa) não pede edição da recorrência: cada apontamento pega o vigente na data dele. Mudar depois o tipo da recorrência ou o contrato do cliente não muda o apontamento já feito.

**POST `/apontamentos`** → `201`
```json
{ "tarefaId": "t1...", "data": "2026-09-30", "duracaoMinutos": 90,
  "descricao": "Ajuste de layout e exportação", "descricaoExterna": "Arte refeita",
  "faturavel": true, "visivelCliente": true }
```
`contratoId` não é enviado: é resolvido pela tarefa e congelado (ADR 0004). Origem do contrato: solicitação, senão projeto, senão recorrência da tarefa (na por etiqueta, pelo tipo, como acima); tarefa avulsa → sem contrato (sem período fechado). Editar/excluir de outra pessoa sem `apontamento.editar_todos` → `403`. `visivelCliente` omitido (no `POST /apontamentos` e na parada) segue o padrão do RF-APT-04: visível se faturável e se a tarefa é visível ao cliente; o de tarefa não visível nasce não visível (#295), salvo se vier `descricaoExterna` (que só existe no visível), e o informado prevalece. `POST /cronometro/parada` sem corpo usa o título da tarefa como descrição, `faturavel: true`, data do início no fuso do tenant; responde `201` com o apontamento. `GET /cronometro` traz `decorridoMinutos`. Data em período fechado → `422` (`tipo: .../periodo-fechado`). Iniciar cronômetro com outro ativo → `409`. Iniciar numa tarefa A_FAZER a passa a FAZENDO (F11-19). F12e: `GET /cronometro` traz `esquecido` (passou 30 min do fim do expediente do dia do início, ou 10 h rodando) e `sugestaoMinutos` (do início ao fim do expediente desse dia; nulo sem expediente depois do início), para a janela de parar sugerir. F12a: `iniciadoEm` opcional começa antes, até 12 h atrás e nunca no futuro (1 min de folga), senão `400` em `errors.iniciadoEm`; a parada aceita `duracaoMinutos` (1 a 1440, senão `400` em `errors.duracaoMinutos`, e o cronômetro continua), e o apontamento sai na data do início no fuso do tenant, não na de hoje.

---

## 10. Tarefas recorrentes

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET/POST | `/recorrencias` | Lista (`?clienteId=&status=&ordem=`; o filtro por cliente traz também as por etiqueta que o alcançam hoje; `ordem`: `proximaData`, sem próxima data no fim nos dois sentidos e empate pela situação e o Id; padrão: situação, próxima data e Id, §1) / cria. | `recorrencia.ver` / `recorrencia.gerenciar` |
| GET | `/recorrencias.csv` | A lista como CSV (F19f; §1, "Exportação CSV das listagens"): os filtros e a `ordem` da lista e `?coluna=` (`titulo`, `periodicidade`, `proximaData`, `responsavel`, `status`). Colunas no arquivo: `titulo` → "Tarefa", "Alvo" (`Cliente` ou `Etiqueta`), "Cliente" (o nome, na por cliente), "Etiqueta" (na por etiqueta), "Clientes no alvo" (os clientes ativos com a etiqueta hoje, na por etiqueta) e "Alvo vazio" (`Sim` sem nenhum cliente no alvo, `Não` com algum; só na por etiqueta não encerrada, como o aviso da tela); `periodicidade` → "Repete" (`Toda semana`, `Todo mês`, `A cada 3 meses`, `Todo ano`); `proximaData` → "Próxima" (só na ativa, como a tela); `responsavel` → "Responsável" (o nome de quem está na equipe; `O de cada cliente` na por etiqueta, `Pessoa que saiu` e `Sem responsável`, como a tela); `status` → "Status" (`Ativa`, `Pausada`, `Encerrada`). | `recorrencia.ver` |
| GET/PATCH/DELETE | `/recorrencias/{id}` | Detalha / edita modelo, regra e o contrato (por cliente) ou a etiqueta e o tipo de contrato (por etiqueta) / encerra (204; fica como histórico). | idem |
| POST | `/recorrencias/{id}/pausa` · `/retomada` | Transições. | `recorrencia.gerenciar` |
| GET | `/recorrencias/{id}/previa` | Próximas datas (`?quantidade=6`, 1–24). | `recorrencia.ver` |
| POST | `/recorrencias/previa` | Próximas datas de uma regra **sem salvar** (`{ regra, quantidade? }`), para o formulário conferir antes de gravar (21/10, F4c). | `recorrencia.ver` |
| GET | `/recorrencias/{id}/clientes` | Clientes no alvo hoje, com o contrato e o responsável que a tarefa teria (F18f). | `recorrencia.ver` (`contrato` só com `contrato.ver`) |
| GET | `/recorrencias/alvo` | Prévia do alvo de uma etiqueta **sem salvar** (`?etiqueta=&tipoContrato=&responsavelId=`), a mesma resposta (F18f). | `recorrencia.ver` (`contrato` só com `contrato.ver`) |
| GET | `/recorrencias/{id}/tarefas` | Histórico das ocorrências: as tarefas geradas, paginadas (`?clienteId=&pagina=&tamanhoPagina=`) (F18f). | `recorrencia.ver` **e** `tarefa.ver` |

```json
// POST /recorrencias → 201
{
  "clienteId": "c1a...", "contratoId": "k9...",
  "modelo": { "titulo": "Fechamento mensal", "responsavelId": "u2...",
              "estimativaMinutos": 240, "visivelCliente": true,
              "checklist": ["Conciliar extratos", "Emitir guias", "Enviar ao cliente"] },
  "regra": { "periodicidade": "MENSAL", "diaReferencia": 31,
             "antecedenciaDias": 3, "inicio": "2026-10-01", "fim": null }
}

// POST /recorrencias → 201 (por etiqueta, RF-REC-06, F18e)
{
  "etiqueta": "condomínio", "tipoContrato": "MENSAL_FIXO",
  "modelo": { "titulo": "Fechamento mensal", "responsavelId": "u2...", "visivelCliente": true },
  "regra": { "periodicidade": "MENSAL", "diaReferencia": 31, "antecedenciaDias": 3 }
}
```
- **Alvo (F18e, design do F18, D5):** `clienteId` (recorrência por cliente, com `contratoId` opcional) **ou** `etiqueta` (por etiqueta: todos os clientes ativos com a etiqueta no momento de cada geração), um e só um dos dois: os dois juntos ou nenhum → `400` em `errors.alvo`. Na por etiqueta, `tipoContrato` (`MENSAL_FIXO`, `BANCO_HORAS`, `AVULSO`; ausente ou nulo = sem contrato) diz qual contrato as horas consomem em cada cliente (§9); `contratoId` com etiqueta → `errors.contratoId`; `tipoContrato` com cliente → `errors.tipoContrato`; valor desconhecido → `errors.tipoContrato` (lido como texto, para dar o erro no campo). A etiqueta é normalizada como a do cliente (aparada, espaços internos simples) e comparada pela grafia exata; vazia, só espaços ou acima de 30 caracteres → `errors.etiqueta`. Etiqueta que nenhum cliente tem hoje é aceita.
- `inicio` (opcional; padrão: hoje no fuso do tenant) é a âncora: nenhuma ocorrência antes dele, e o mês dele define o ciclo de TRIMESTRAL e ANUAL. Início no passado só ancora o ciclo: a primeira ocorrência é a primeira ≥ hoje (sem tarefas retroativas).
- `diaReferencia`: 1–7 em SEMANAL (1 = segunda, 7 = domingo); 1–31 nos demais (dia inexistente no mês vira o último dia).
- `antecedenciaDias`: 0–365.
- `PATCH` recebe `modelo` e `regra` completos e, conforme o alvo, `contratoId` (por cliente) ou `etiqueta` e `tipoContrato` (por etiqueta; `tipoContrato` ausente = sem contrato), também completos; `regra.inicio` ausente mantém o atual. **O tipo do alvo não muda** (pergunta 5 do F18): na por etiqueta, `clienteId` presente → `400` em `errors.alvo`; na por cliente, `etiqueta` presente → `errors.alvo` e `tipoContrato` → `errors.tipoContrato` (o `clienteId` é ignorado, o cliente não muda). Na por etiqueta, `contratoId` → `errors.contratoId`. A etiqueta da por etiqueta pode ser trocada. Vale para as próximas tarefas: as já geradas não mudam. Regra diferente recalcula a próxima data a partir de hoje; regra igual não mexe nela. `If-Match` opcional, como nas demais edições.
- Validação, na ordem (ADR 0015): permissão (`403`), recorrência de outra empresa ou inexistente (`404`, nas rotas com `{id}`), corpo (`400`: alvo, campos do alvo, modelo, regra) e, na gravação, `If-Match` velho (`409 conflito-versao`) e só leitura (`422 empresa-somente-leitura`). Cliente ativo; contrato, se houver, do mesmo cliente e não encerrado; responsável da equipe (checado só quando muda). Erro de campo aninhado vem com o caminho (`regra.diaReferencia`). Editar a ENCERRADA → `422 transicao-invalida`. Pausar, retomar, encerrar e editar a por etiqueta valem para todos os clientes do alvo.
- Detalhe: `{ id, tipoAlvo, clienteId, clienteNome, etiqueta, quantidadeClientes, contratoId, tipoContrato, modelo, regra, proximaData, status, versao }`; `tipoAlvo` é `CLIENTE` ou `ETIQUETA`; na por etiqueta `clienteId`, `clienteNome` e `contratoId` vêm nulos, e na por cliente `etiqueta`, `tipoContrato` e `quantidadeClientes` (F18e). `quantidadeClientes`: os clientes ativos da empresa com a etiqueta hoje, pela grafia exata; zero quando nenhum a tem (F18-05). Listagem paginada com `id`, `tipoAlvo`, `clienteId`, `clienteNome`, `etiqueta`, `quantidadeClientes`, `contratoId`, `tipoContrato`, `titulo`, `responsavelId`, `periodicidade`, `proximaData` e `status` (ativas primeiro, pela próxima data), as por cliente e as por etiqueta, com os mesmos nulos do detalhe (F18f, F18-55). `?clienteId=` traz as recorrências do cliente e as por etiqueta que o alcançam **hoje** (cliente ativo com a etiqueta): o cliente inativo, ou que perdeu a etiqueta, não as acha; cliente de outra empresa ou inexistente → lista vazia, como antes.
- **Leituras da recorrência por etiqueta (F18f, design do F18, D5):**
  - `GET /recorrencias/{id}/clientes` → `{ quantidade, itens: [{ cliente: { id, nome }, temContrato, contrato: { id, tipo, inicio, fim } | null, responsavel: { id, nome } | null }] }`, pelo nome do cliente, sem paginação. Na por etiqueta, os clientes ativos da empresa com a etiqueta hoje, pela grafia exata (como `GET /clientes?etiqueta=`): o inativo e a outra grafia ("Condomínio" × "condomínio") ficam fora (F18-19, F18-20), e o de outra empresa nunca entra (F18-22). `temContrato` diz se o cliente tem hoje contrato do tipo da recorrência vigente e não SUSPENSO (falso = "horas avulsas", e sempre falso na "sem contrato"; F18-21) e vem **sempre**; `contrato` é o que as horas consumiriam hoje, pela mesma escolha do apontamento (§9: o ATIVO, depois o de início mais recente) e só vem com `contrato.ver`: sem ela é nulo mesmo com `temContrato` verdadeiro (F18-75). `responsavel`: o que a tarefa teria hoje (o responsável interno do cliente, se é da equipe, senão o da recorrência, se é da equipe, senão nulo, como na geração). Na recorrência por cliente, o cliente dela se ativo (senão lista vazia), com o contrato escolhido nela se vigente hoje e não SUSPENSO, e o responsável da recorrência. O nome do cliente vem também sem `cliente.ver`, como o `clienteNome` do detalhe (F18-23).
  - `GET /recorrencias/alvo?etiqueta=&tipoContrato=&responsavelId=` → a mesma resposta para uma etiqueta ainda não salva, sem gravar nada (formulário, F18-71). A etiqueta é normalizada como na criação; ausente, vazia, só espaços ou acima de 30 caracteres → `400` em `errors.etiqueta` (F18-72). `tipoContrato` ausente ou vazio = sem contrato, desconhecido → `errors.tipoContrato`; `responsavelId` malformado → `errors.responsavelId`, e fora da equipe conta como sem responsável da recorrência (não é erro: a prévia não grava).
  - `GET /recorrencias/{id}/tarefas?clienteId=&pagina=&tamanhoPagina=` → página (`{ itens, pagina, tamanhoPagina, total }`, §1) de `{ tarefaId, dataReferencia, titulo, status, cliente: { id, nome } }`, da data de referência mais recente e, dentro da data, pelo nome do cliente (F18-52; a tela agrupa por data). Vale para as duas formas de recorrência. `clienteId` filtra pelo cliente: de outra empresa ou que não existe → `404`, a mesma resposta (F18-69); malformado → `400` em `errors.clienteId`; da empresa sem tarefa da recorrência → página vazia.
  - Ordem das conferências: permissão (`403` antes de tudo: sem `recorrencia.ver` nas três, F18-24 e F18-74; no histórico também sem `tarefa.ver`, com ou sem `recorrencia.ver`, F18-68; o contato do portal, conta ou link, cai no `403` de toda rota interna, F18-14) → recorrência de outra empresa ou inexistente (`404`, a mesma resposta, nas duas rotas com `{id}`, F18-70) → parâmetros (`400` no campo) → cliente do filtro do histórico (`404`). Só leem: seguem na empresa só leitura (ADR 0015).
- Prévia sem salvar (`POST /recorrencias/previa`): mesma regra e mesmo gerador; conta a partir de hoje no fuso do tenant (ou do `inicio`, se for depois); erro de campo com o caminho (`regra.diaReferencia`); `quantidade` 1–24, padrão 6.
- Prévia: ATIVA a partir da próxima data; PAUSADA, as datas que valeriam se retomasse hoje; ENCERRADA, lista vazia.

- **Geração (RF-REC-03, RF-REC-06; F18b, F18c, F18d):** no job `tick` (a cada 15 min no expediente, `acordu-tick`, deploy §5), com o "hoje" no fuso de cada tenant: assim que `data de referência − antecedência ≤ hoje`, a ocorrência é gerada copiando o modelo (prazo = data de referência, checklist nova) numa tarefa para cada cliente no alvo **naquele momento**: na recorrência por cliente, o cliente, se ativo; na por etiqueta, cada cliente ativo da empresa com a etiqueta pela grafia exata (como `GET /clientes?etiqueta=`), cada tarefa com o cliente dela. As ocorrências devidas saem na ordem das datas de referência, de todas as recorrências da empresa; no máximo uma tarefa por recorrência, cliente e data (índice único `(recorrência, data, cliente)`). As tarefas são gravadas em lotes de 100, e a próxima data só avança no commit que leva a última tarefa da ocorrência: interrompida no meio (falha, deploy), a execução seguinte cria só as tarefas dos clientes que faltam, com o alvo do momento dela, sem duplicar. Duas execuções juntas: a segunda esbarra no índice e a empresa conta uma falha no tick (com o aviso em #alertas), mas nada duplica e o que faltar sai na execução seguinte. Cliente que ganha a etiqueta recebe as ocorrências ainda não geradas, inclusive a corrente se ela ainda não terminou de ser gerada; nunca as já concluídas (sem retroativas). O que perde a etiqueta ou é inativado deixa de receber, e as tarefas dele já geradas ficam como estão. Sem cliente no alvo, ou com o cliente inativo, a data passa sem gerar e sem acumular, e a recorrência continua ATIVA. **Tetos por execução (F18c):** cada execução cria até 1.000 tarefas por empresa e até 5.000 no passo do tick inteiro, um orçamento repartido entre as empresas na ordem em que o tick as percorre (pelo Id); a empresa que encontra o orçamento zerado fica para o tick seguinte sem ler nada. Contam só as tarefas criadas. O teto pode cortar uma ocorrência no meio: a data dela fica parada, e as execuções seguintes criam só as tarefas que faltam e seguem na ordem das datas, até pôr em dia, sem duplicar nem pular cliente nem data (com o tick a cada 15 min, uma semana parada com 500 clientes por dia sai em quatro ticks). Até 100 ocorrências por recorrência numa execução, contando também as que passam sem tarefa (agendador parado por muito tempo); o resto sai na seguinte. Pausada ou ENCERRADA, nenhum cliente recebe; retomada, volta na primeira ocorrência a partir do dia da retomada, para todos, sem retroativas; a regra que chega ao fim encerra a recorrência sozinha, e as tarefas já geradas ficam. Empresa só leitura: o tick passa por ela sem gerar; na volta, as ocorrências com data anterior ao dia da volta passam sem gerar para nenhum cliente (F14-24). A empresa de demonstração gera como qualquer outra, e nada sai dela. Responsável da tarefa: na por etiqueta, o responsável interno do cliente, se é da equipe, senão o da recorrência, se é da equipe, senão nenhum; na por cliente, o da recorrência, se é da equipe, senão nenhum. Sem aviso por e-mail nem no sino. Cada tarefa gerada é uma mensagem `TarefaCriada` na outbox (seguimento automático do responsável e a linha "tarefa criada" no feed de atividade), sem agrupar: o tick processa até 1.000 mensagens da outbox por execução e a geração pode criar até 5.000 tarefas, então o seguimento e o feed podem chegar alguns ticks depois da tarefa; nada se perde (limitação aceita, design do F18, §1.3). O contrato não é olhado na geração (a tarefa nasce mesmo para o cliente sem contrato do tipo): é resolvido em cada apontamento (RF-APT-03, §9): na recorrência por cliente, o contrato escolhido nela; na por etiqueta, o do tipo dela do cliente da tarefa vigente na data do apontamento, senão avulso (F18d). No portal, a tarefa gerada aparece como qualquer tarefa de recorrência: as horas dela no extrato do contrato do próprio cliente (§12, read side §4), com o título da tarefa se o modelo é visível ao cliente, senão "Atendimento"; nada da etiqueta, da recorrência nem dos outros clientes do alvo.

`GET .../previa` → `["2026-10-31", "2026-11-30", "2026-12-31", "2027-01-31", "2027-02-28", "2027-03-31"]` (clamp de fim de mês visível para o usuário conferir).

---

## 11. Dashboard e notificações

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/dashboard` | Composição da tela inicial (`?de=&ate=`). | `dashboard.ver` |
| GET | `/notificacoes` | Notificações do usuário (`?naoLidas=true&pagina=&tamanhoPagina=`). | autenticado |
| POST | `/notificacoes/{id}/leitura` · `/notificacoes/leitura` | Marca uma / todas como lidas. | autenticado |
| GET/PUT | `/notificacoes/preferencias` | Quais e-mails receber (RF-NOT-04). | autenticado |

**Notificações (11b).** O sino recebe os mesmos avisos internos dos e-mails (§12b): nova solicitação, atribuição, SLA em risco/violado, consumo de contrato e a primeira leitura de uma entrega formal. Só a equipe (contato → 403); cada pessoa vê as suas.
- `GET /notificacoes` → `{ itens: [{ id, categoria, titulo, link, criadaEm, lidaEm }], pagina, tamanhoPagina, total, naoLidas }`, mais recentes primeiro. O `titulo` da `ENTREGAS` é montado na leitura, com o nome atual de quem leu primeiro ("Entrega lida em #12: proposta.pdf, por Marina Souza"; do contato anonimizado, o rótulo; F22a), e é só "Entrega lida" se a entrega não existe mais. `categoria`: `NOVA_SOLICITACAO`, `ATRIBUICAO`, `SLA`, `CONSUMO`, `MENCAO`, `SEGUIDAS`, `CRONOMETRO` (F12e), `ENTREGAS` (F17e, primeira leitura de uma entrega formal); `link` aponta para a solicitação, a tarefa ou o contrato no app.
- `POST /notificacoes/{id}/leitura` e `POST /notificacoes/leitura` (todas) → `204`; de outra pessoa → `404`. Notificações com mais de 90 dias são apagadas pelo job diário.
- `GET/PUT /notificacoes/preferencias` `{ categorias: [{ categoria, email }] }`: liga ou desliga o **e-mail** de uma categoria (no PUT, categoria ausente volta ao padrão: ligada, exceto `SEGUIDAS`, que nasce desligada; `ENTREGAS` nasce ligada); o sino continua. E-mails de conta e os enviados ao contato não entram.

**GET `/dashboard`** (`?de=&ate=`, datas no fuso do tenant; padrão: o mês corrente; até 366 dias, senão `400` em `errors.ate`)
```json
{
  "de": "2026-10-01", "ate": "2026-10-31",
  "fila": { "abertas": 14, "emAndamento": 9, "aguardandoCliente": 4, "aguardandoTerceiro": 1, "semResponsavel": 2 },
  "sla": { "emRisco": 3, "violadas": 1, "cumprimentoPeriodo": 93 },
  "horas": { "faturavelMinutos": 9120, "naoFaturavelMinutos": 1340,
             "porCliente": [ { "clienteId": "c1a...", "nome": "Padaria Bom Grão", "minutos": 1035 } ] },
  "contratos": [ { "contratoId": "k9...", "cliente": "Padaria Bom Grão", "tipo": "MENSAL_FIXO",
                   "franquiaMinutos": 1200, "consumidoMinutos": 1035, "percentual": 86 } ],
  "tarefas": { "vencidas": 2, "proximasRecorrentes": [ { "recorrenciaId": "r1...", "titulo": "Fechamento mensal",
               "cliente": "Contábil Silva", "etiqueta": null, "data": "2026-10-31" },
             { "recorrenciaId": "r2...", "titulo": "Vistoria", "cliente": null, "etiqueta": "condomínio", "data": "2026-11-06" } ] }
}
```
- **Período** vale para `cumprimentoPeriodo` (resolvidas com SLA cujo `resolvidaEm` cai no período; nulo sem nenhuma) e `horas`. Fila, SLA em aberto (`emRisco`, `violadas`: em aberto, não pausadas), contratos e tarefas são do momento.
- **Por permissão:** bloco nulo sem a permissão de leitura da área — `fila`/`sla`: `solicitacao.ver`; `horas`: `apontamento.ver`; `contratos`: `contrato.ver`; `tarefas`: `tarefa.ver` (e `proximasRecorrentes` nulo sem `recorrencia.ver`).
- `horas.porCliente`: os 10 clientes com mais minutos faturáveis. `contratos`: ATIVOS vigentes hoje, consumo do mês corrente (no banco de horas, o acumulado), maior percentual primeiro. `tarefas.vencidas`: A_FAZER/FAZENDO com prazo antes de hoje; `proximasRecorrentes`: as 5 recorrências ATIVAS com a próxima data mais cedo; a por etiqueta (F18g, design do F18, D6) vem com `etiqueta` e `cliente` nulo (a por cliente, o contrário), sem consultar os clientes do alvo.

## 11b. Agenda da equipe (marco 13, RF-PLN-03)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/agenda?de=&ate=&clienteId=&responsavelId=` | Dias do período, equipe e itens com data. Padrão: da segunda-feira desta semana ao domingo da seguinte; até 62 dias (`400 errors.ate`). | qualquer uma de `solicitacao.ver`, `tarefa.ver`, `projeto.ver`, `recorrencia.ver`, `contrato.ver` |

```json
// GET /agenda → 200
{ "de": "2026-10-12", "ate": "2026-10-25", "hoje": "2026-10-14",
  "dias": [ { "data": "2026-10-12", "util": false, "feriado": true }, ... ],
  "equipe": [ { "id": "u1...", "nome": "Ana Lima" } ],
  "itens": [
    { "tipo": "SOLICITACAO", "id": "s1...", "titulo": "Banner", "numero": 128, "inicio": "2026-10-14", "fim": "2026-10-14",
      "situacao": "EM_RISCO", "responsavel": { "id": "u1...", "nome": "Ana Lima" }, "cliente": { "id": "c1...", "nome": "Padaria Bom Grão" } },
    { "tipo": "TAREFA", "id": "t1...", "titulo": "Arte do cardápio", "inicio": "2026-10-15", "fim": "2026-10-15", "prazo": "2026-10-16",
      "situacao": "NO_PRAZO", "estimativaMinutos": 120, "solicitacaoId": "s2...", ... },
    { "tipo": "PROJETO", "inicio": "2026-10-15", "fim": "2026-10-23", ... },
    { "tipo": "RECORRENCIA", "id": "r1...", "inicio": "2026-10-16", "situacao": "PREVISTO", ... },
    { "tipo": "RECORRENCIA", "id": "r2...", "titulo": "Vistoria", "inicio": "2026-10-16", "situacao": "PREVISTO",
      "cliente": null, "responsavel": null, "etiqueta": "condomínio", "quantidadeClientes": 12,
      "responsaveis": [ { "id": "u1...", "nome": "Ana Lima" } ], ... },
    { "tipo": "CONTRATO", "id": "k1...", "marco": "CONSUMO_ALTO", "percentual": 86, "situacao": "EM_RISCO", ... } ] }
```

Decidido no marco 13 (14/10):
- Lista única de itens; o agrupamento por pessoa ou por cliente é do front. Cada tipo só vem com a sua permissão de leitura (como os blocos do dashboard).
- **Tipos e datas:**
  - solicitação em aberto com SLA, no dia do prazo de solução (fuso do tenant);
  - tarefa não cancelada no dia planejado ou, sem ele, no prazo (sem os dois fica fora);
  - projeto EM_ANDAMENTO de `inicio` a `prazo` (sem início, só no prazo);
  - recorrência ATIVA, com as próximas ocorrências calculadas pela regra a partir da próxima data;
  - contrato ATIVO, com o marco `FIM_VIGENCIA` no último dia da vigência e, hoje, `CONSUMO_ALTO` (≥ 80%) ou `CONSUMO_ESGOTADO` (≥ 100%) do período corrente.
- **Situação:**
  - solicitação: `NO_PRAZO`, `EM_RISCO` ou `VIOLADO`, pelas regras da lista (read side §5), ou `PAUSADO`;
  - tarefa e projeto: `NO_PRAZO`, `VENCIDO` (prazo antes de hoje) ou `CONCLUIDO`;
  - recorrência e fim de vigência: `PREVISTO`;
  - consumo: `EM_RISCO` (alto) ou `VIOLADO` (esgotado).
- **Atrasados:** se o período inclui hoje, as solicitações violadas e as tarefas e projetos em aberto com data anterior vêm junto, com a data real (o front os mostra na borda esquerda).
- `responsavelId` restringe a solicitações, tarefas e recorrências da pessoa; projetos e contratos, que não têm responsável, ficam de fora. `clienteId` vale para todos.
- **Recorrência por etiqueta** (F18g; design do F18, D6; pergunta 7): **um item por recorrência e por data**, com o alvo de hoje (clientes ativos com a etiqueta, grafia exata). `cliente` e `responsavel` vêm nulos; no lugar deles, `etiqueta`, `quantidadeClientes` (clientes no alvo hoje; `0` se nenhum) e `responsaveis`: as pessoas da equipe que seriam responsáveis por ao menos uma tarefa da ocorrência (o responsável interno do cliente; sem ele ou fora da equipe, o da recorrência), por nome, vazia se ninguém. Os três vêm nulos nos outros itens. `clienteId` traz o item se o cliente está no alvo hoje; `responsavelId`, se a pessoa está em `responsaveis`. O front põe o item na faixa de cada pessoa de `responsaveis` (ou em "Sem responsável" se vazia). Agenda e quantidades mostram o alvo de hoje mesmo nas datas futuras: quem ganha ou perde a etiqueta muda a agenda na hora.
- Sem paginação: o período curto é o limite.

## 11d. Agenda assinável — ICS (marco 15a, RF-COL-04)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/agenda/assinatura` | `{ ativa, discreta, criadaEm }` do link da própria pessoa (sem a URL). | qualquer permissão de leitura da agenda (§11b) |
| POST | `/agenda/assinatura` | `{ discreta }` → `201 { url, discreta }`. Gera o link e substitui o anterior; é a **única** vez em que a URL com o token aparece. | idem |
| PATCH | `/agenda/assinatura` | `{ discreta }` → `200` com a situação; troca o modo sem trocar o link (`404` sem link). | idem |
| DELETE | `/agenda/assinatura` | Revoga → `204` (`404` sem link). | idem |
| GET | `/agenda/{token}.ics` | Feed `text/calendar` **sem sessão** (segurança §5.4). `404` para token desconhecido ou revogado, ou para quem saiu da equipe. `Cache-Control: private, max-age=900`. | pelo token |

Decidido no marco 15 (14/10):
- O feed traz só o que é da pessoa, de 30 dias atrás a 90 à frente, e só os tipos que o papel dela vê:
  - tarefas em aberto no dia planejado (ou no prazo), como dia inteiro;
  - solicitações em aberto no instante do prazo de solução, como evento de 30 minutos;
  - próximas ocorrências das recorrências dela, como dia inteiro e "(prevista)"; a por etiqueta (F18g) entra quando a pessoa seria responsável por ao menos uma tarefa da ocorrência (a mesma regra de `responsaveis` da agenda, §11b), um evento por data.
- Título padrão `{título} · {cliente}` (na recorrência por etiqueta, `{título} · {etiqueta} (prevista)`); no modo discreto, "Tarefa", "Prazo de solicitação" ou "Tarefa recorrente", sem descrição. Cada evento leva o link do item no app (`URL`).
- `UID` estável por item (`tarefa-{id}@acordu`, `solicitacao-{id}@acordu`, `recorrencia-{id}-{aaaammdd}@acordu`): o calendário atualiza o evento em vez de duplicar.

---

## 11a. Auditoria

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/auditoria` | Trilha do tenant, mais recentes primeiro (`?de=&ate=&acao=&usuarioId=&alvoId=&ordem=&pagina=&tamanhoPagina=`; `ordem`: `ocorridoEm` para o mais antigo primeiro, com o Id crescente no empate; padrão `-ocorridoEm` e Id decrescente, §1). | `auditoria.ver` |
| GET | `/auditoria.csv` | A trilha como CSV (F19f; §1, "Exportação CSV das listagens"): os filtros e a `ordem` da lista (data inválida em `de` ou `ate`, ou `ate` antes de `de` → o mesmo `400` da lista, sem arquivo) e `?coluna=` (`ocorridoEm`, `quem`, `oQue`, `item`). Colunas no arquivo: `ocorridoEm` → "Quando" (`dd/mm/aaaa hh:mm` no fuso da empresa); `quem` → "Quem" (o nome; `Sistema` sem pessoa, como a tela); `oQue` → "O que" (a `frase`); `item` → "Item" (o tipo do alvo por extenso e, na solicitação, o número, `Solicitação #42`; nos demais, o tipo e o Id, `Contrato 01a1...`; vazio sem alvo). **Sem o IP e sem `dados`** (os campos alterados dos Detalhes): não há coluna para eles (F19-63; ADR 0008). | `auditoria.ver` |

```json
// GET /auditoria?acao=login.sucesso → 200
{ "itens": [ { "id": "01a1...", "ocorridoEm": "2026-10-13T17:02:11Z", "acao": "login.sucesso", "frase": "entrou no Acordu",
               "usuario": { "id": "u1...", "nome": "Ana" }, "alvoTipo": null, "alvoId": null, "dados": null, "ip": "177.10.2.3" } ],
  "pagina": 1, "tamanhoPagina": 50, "total": 1 }
```
- `de`/`ate`: datas no fuso do tenant, inclusivas. `ate` antes de `de` → `400 validacao` em `errors.ate` ("O fim do período não pode ser anterior ao início.", como o relatório de horas, a agenda e o Panorama), na lista e no `.csv` (sem arquivo), antes de qualquer leitura (F19f, F19-64; até o F19e a lista respondia `200` vazia). `usuario` nulo: o sistema (job) ou uma sessão de link do portal.
- **Contato anonimizado** (F22a; RF-CLI-12, RNF-PRIV-04; F22-51, F22-81, F22-82): no que a conta fez enquanto era dele, `usuario` sai com o Id do contato e o rótulo, e o alvo `usuario` que é essa conta sai como `alvoTipo: "contato"` com o Id do contato, na lista e no CSV. O registro gravado não muda (ADR 0008). `usuarioId` e `alvoId` comparam com o Id mostrado: o da conta não traz esse período, o do contato traz.
- `frase` (F19d; design do F19, D5): o que aconteceu, sem o autor ("trocou o papel de Ana de Membro para Leitor"), montada pela API (`FraseAuditoria`, Application) a partir da ação e de `dados`, com os rótulos de status, tipo de contrato, escopo e motivo da triagem e o tempo em `1h30`. Pessoa citada (o alvo de `equipe.papel.troca`, `equipe.capacidade` e `equipe.remocao`, o novo responsável de `solicitacao.responsavel`) sai com o nome dela se ainda está na equipe deste tenant, ou como "uma pessoa que já saiu da equipe" (o nome nunca vem de outra empresa); na remoção, "removeu da equipe uma pessoa que já saiu", sem repetir "da equipe" (issue #302). Ação sem frase própria sai com o código da ação. A tela e o CSV usam este campo; o SPA não monta frase (convenções §3, "Frase da trilha"). Os casos ficam em `tests/fixtures/frases-auditoria.json`.
- Ações (`acao`, alvo, `dados`). Login com falha não aparece: `login.falha` fica sem tenant, só para a operação, com `dados` `email` (o digitado; na etapa do código, o da conta) e `motivo`: `email-desconhecido`, `senha`, `bloqueado`, `sem-vinculo` e, desde o F20f, na etapa do código, `codigo` (código errado ou já usado) e `desafio-vencido` (a etapa passou dos 5 min, ou a senha ou o segundo fator mudou depois do desafio); nunca a senha nem o código. Também não aparecem as ações da área de operação (`operacao.*`, sem tenant, só para a operação; §17): `operacao.sessao` (o operador em `usuario`), `operacao.sessao.falha` (`dados`: `email`, o digitado ou, na etapa do código, o da conta, e `motivo`: `email-desconhecido`, `senha`, `bloqueado`, `nao-operador`, `email-nao-confirmado` e, desde o F20h, `sem-segundo-fator`, `codigo` e `desafio-vencido`), o código de recuperação gasto para abrir a área (`conta.segundo-fator.recuperacao`, aqui sem tenant), o segundo fator desligado pela operação (`operacao.conta.segundo-fator.desligamento`, F20h, alvo a conta, sem `dados`), as ações sobre a situação da empresa (`operacao.empresa.ativacao`, `.prorrogacao`, `.cancelamento`, `.reativacao`) a liberação de documento (`operacao.documento.liberacao`) os convites de empresa (`operacao.convite.emissao`, `.reenvio`, `.revogacao`, com o e-mail convidado) a lista de espera (`operacao.lista.convite`, `operacao.lista.descarte`, com o e-mail da entrada) e a empresa de demonstração (`operacao.demonstracao.criacao`, `.restauracao`, `.indicacao`, `.retirada`, as duas últimas com o e-mail da pessoa), com o operador em `usuario` e o antes e o depois em `dados`.

| Área | Ações | Alvo | `dados` |
|---|---|---|---|
| Sessão | `login.sucesso` | — | — |
| | `portal.link.troca` | solicitação | `acessoPortalId`, `contatoId` |
| Conta | `conta.sessao.encerramento` (F20a; no tenant da sessão de onde a pessoa agiu) | `sessao` (a encerrada) | — (sem o navegador nem o IP dela) |
| | `conta.sessao.encerramento-outras` (F20a; idem) | `sessao`, sem id | `quantas` |
| | `conta.senha.troca` (F20c; idem) | `usuario` (a própria conta) | — (nunca a senha) |
| | `conta.email.pedido` (F20d; idem) | `usuario` (a própria conta) | — (nunca os endereços) |
| | `conta.email.confirmacao` (F20d; pelo link, sem sessão: no tenant em que o login da conta abre, ou sem tenant) | `usuario` (a própria conta) | — (nunca os endereços) |
| | `conta.email.cancelamento` (F20d; em Minha conta, no tenant da sessão; pelo "não fui eu", como a confirmação) | `usuario` (a própria conta) | `origem: "nao-fui-eu"` só pelo link (nunca os endereços) |
| | `conta.segundo-fator.ativacao` (F20e; no tenant da sessão de onde a pessoa agiu, na confirmação que liga) | `usuario` (a própria conta) | — (nunca a chave, o código nem os códigos de recuperação) |
| | `conta.segundo-fator.desativacao` (F20e; idem) | `usuario` (a própria conta) | — (nunca o código) |
| | `conta.segundo-fator.codigos` (F20e; idem) | `usuario` (a própria conta) | — (nunca os códigos) |
| | `conta.segundo-fator.recuperacao` (F20e: nas trocas de senha e de e-mail, no tenant da sessão; F20f: no login, no tenant em que a sessão abre, com o `login.sucesso`, e no aceite de convite, no tenant do convite) | `usuario` (a própria conta) | `restantes` (nunca o código) |
| Equipe | `equipe.convite`, `equipe.convite.revogacao` | convite | `email`, `papel` |
| | `equipe.papel.troca` | usuário | `de`, `para` (nomes dos papéis) |
| | `equipe.remocao` | usuário | `papel` |
| | `equipe.capacidade` | usuário | `de`, `para` (minutos por semana) |
| Agenda | `agenda.link.emissao` · `agenda.link.revogacao` | usuário | `discreta` (emissão) |
| Portal | `portal.acesso.concessao`, `portal.acesso.escopo`, `portal.acesso.revogacao` | contato | `clienteId`, `escopo` |
| | `portal.link.emissao`, `portal.link.revogacao` | solicitação | `acessoPortalId`, `contatoId` (emissão: `validadeDias`; revogação: `revogados`, os Ids de todos os links cortados, F23b) |
| Clientes | `contato.anonimizacao` (F22b; só quando algo mudou) | contato | `clienteId` (nunca o nome, o e-mail nem o rótulo) |
| | `cliente.importacao` (F21c; só a importação que gravou ao menos uma linha, um registro por importação) | `importacao`, sem id | `tipo` (`CLIENTES` ou `CONTATOS`), `gravadas`, `puladas`, `recusadas` (sem nome, documento, e-mail nem o nome do arquivo) |
| Contratos | `contrato.criacao` | contrato | `clienteId`, `tipo`, `termos` (vigência, franquia, SLA) |
| | `contrato.edicao` | contrato | `antes`, `depois` (termos) |
| | `contrato.suspensao`, `contrato.reativacao`, `contrato.encerramento` | contrato | encerramento: `fim` |
| | `contrato.ajuste_saldo` | contrato | `ajusteId`, `quantidadeMinutos`, `motivo`, `data` |
| | `contrato.fechamento_periodo` | contrato | `periodo` |
| Apontamentos | `apontamento.edicao` | apontamento | `antes`, `depois` |
| | `apontamento.exclusao` | apontamento | `antes` |
| Solicitações | `solicitacao.status` | solicitação | `de`, `para` (status interno) |
| | `solicitacao.responsavel` | solicitação | `de`, `para` (ids) |
| | `solicitacao.contrato` | solicitação | `de`, `para` (ids dos contratos) |
| | `solicitacao.contato` | solicitação | `de` (nulo se não tinha), `para` (ids dos contatos; F23a) |
| | `entrega.marcacao`, `entrega.desmarcacao` (F17b; a marcação também no envio da resposta com `entregas`, uma linha por entrega, F17c) | solicitação | `anexoId`, `interacaoId` (sem o nome do arquivo; as leituras da entrega não vão à trilha) |
| Triagem | `triagem.descarte` (F15k) | `triagem-email` (o item) | `motivo` (sem o endereço nem o texto do e-mail, ADR 0008) |
| | `triagem.conversao` (F15l) | `triagem-email` (o item) | `motivo`, `solicitacaoId`, `contatoId`, `contatoCadastrado` (sem o endereço nem o texto do e-mail) |
| | `triagem.juncao` (F15m) | `triagem-email` (o item) | `motivo`, `solicitacaoId`, `interacaoId` (a mensagem criada), `contatoId` (sem o endereço nem o texto do e-mail) |
| Empresa | `exemplos.carga`, `exemplos.remocao` (F14r) | empresa | `clientes` (quantos clientes de exemplo entraram ou saíram) |
| | `configuracao.recebimento-email` (F15b) | empresa | `antes`, `depois` (`recebimentoEmail`; sem o endereço de entrada) |

- Status e responsável são auditados por qualquer caminho (equipe, portal, retomada pela resposta do contato, fechamento automático); `usuario` nulo no job e na sessão de link. Links emitidos automaticamente nos e-mails ao contato (§12a) não são auditados: é o sistema agindo.
- Registros com mais de 12 meses são expurgados (segurança §8).

---

## 11c. Capacidade da semana (marco 13, RF-PLN-04)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/capacidade?semana=` | Horas planejadas × capacidade de cada pessoa da equipe numa semana (segunda a domingo). `semana` aceita qualquer data da semana; sem ela, a semana de hoje. | `tarefa.ver` |

```json
// GET /capacidade?semana=2026-10-14 → 200
{ "semana": "2026-10-12", "ate": "2026-10-18",
  "pessoas": [
    { "pessoa": { "id": "u1...", "nome": "Ana Lima" }, "capacidadeMinutos": 2400, "percentual": 77,
      "carga": { "planejadoMinutos": 1860, "tarefas": 6, "tarefasSemEstimativa": 1, "solicitacoes": 2,
                 "porDia": [ { "data": "2026-10-12", "planejadoMinutos": 0 }, ... ] } } ],
  "semResponsavel": { "planejadoMinutos": 60, "tarefas": 1, "tarefasSemEstimativa": 0, "solicitacoes": 1, "porDia": [ ... ] } }
```

Decidido no marco 13 (14/10):
- **Planejado:** soma das estimativas das tarefas em aberto (A_FAZER e FAZENDO) da pessoa, cada uma no dia planejado ou, sem ele, no prazo dentro da semana.
- **O que conta só em quantidade:**
  - tarefa sem estimativa (`tarefasSemEstimativa`);
  - solicitação, que não tem estimativa: `solicitacoes` conta as em aberto com prazo de solução na semana e vem nulo sem `solicitacao.ver`.
- **O que não entra:**
  - tarefas atrasadas de semanas anteriores (a agenda as mostra);
  - tarefas concluídas;
  - recorrências ainda não geradas.
- **`percentual`:** planejado sobre capacidade, nulo com capacidade zero. Acima de 100 indica sobrecarga.
- **`semResponsavel`:** reúne as tarefas e solicitações sem responsável, ou cujo responsável saiu da equipe.

---

## 11e. Tempo real — SSE (marco 15b, RF-COL-04, ADR 0009)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/eventos` | `text/event-stream` com os sinais de mudança do tenant. | equipe (qualquer papel interno; contato `403`) |

```
retry: 5000

event: mudanca
data: {"tipo":"tarefa","id":"t1..."}

: vivo
```

Decidido no marco 15 (14/10):
- O front lê com `fetch` (que envia o `Authorization`), não com `EventSource`.
- **Só sinais:** `tipo` ∈ `solicitacao`, `tarefa`, `projeto`, `recorrencia`, `contrato`, `cliente`, mais o `id`. O front invalida as consultas daquele item (e as listas e agenda que o contêm) e busca de novo pela API.
- **Origem:** toda gravação de caso de uso, depois do commit. Interação e comentário chegam como o item onde aparecem, e apontamento chega como a tarefa. A entrega formal (marcar e desmarcar, F17b) e a leitura dela pelo contato (F17d) chegam como a `solicitacao` da entrega: a conversa aberta pela equipe atualiza quando o contato lê (o contato não recebe sinais).
- **Não sinalizam:** sino, seguidores e preferências.
- **Comentário `: vivo` a cada 25 s.** Conexão lenta pode perder sinal; o front revalida ao focar a janela.

---

## 11f. Feed de atividade (marco 16a, RF-COL-05)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/atividades?clienteId=&pessoaId=&solicitacaoId=&antes=` | Do mais recente, 50 por página; `proximo` é o cursor (`antes`) da página seguinte, nulo no fim. | `solicitacao.ver` ou `tarefa.ver` |

```json
// GET /atividades → 200
{ "itens": [
    { "id": "a1...", "tipo": "TAREFA_STATUS", "ocorridaEm": "2026-10-14T18:02:11Z",
      "autor": { "id": "u1...", "nome": "Ana Lima" }, "autorEhCliente": false,
      "alvo": { "tipo": "TAREFA", "id": "t1...", "titulo": "Arte do banner", "numero": null },
      "cliente": { "id": "c1...", "nome": "Padaria Bom Grão" },
      "detalhe": { "statusDe": "A_FAZER", "statusPara": "FAZENDO", "responsavel": null } } ],
  "proximo": 1234 }
```

Decidido no marco 16 (14/10):
- **Tipos:** `SOLICITACAO_ABERTA`, `SOLICITACAO_ATRIBUIDA`, `SOLICITACAO_STATUS`, `RESPOSTA_DO_CLIENTE`, `RESPOSTA_AO_CLIENTE`, `NOTA_INTERNA`, `TAREFA_CRIADA`, `TAREFA_ATRIBUIDA`, `TAREFA_STATUS`, `COMENTARIO_TAREFA` e `TAREFA_PROJETO` (F11d: `detalhe.projetoDe` e `detalhe.projetoPara`, `{ id, nome }` com o nome atual, nulo = sem projeto). O front monta a frase; o `alvo` traz o título **atual**. Apontamentos não entram. Tipo gravado por uma versão mais nova, depois de um rollback, fica de fora da resposta (F23a, F23-124).
- **Autor:** `autor` nulo = sistema (job, recorrência); `autorEhCliente` marca o contato.
- **Contato anonimizado** (F22a; RF-CLI-12): o que ele fez sai com `autor` `{ id: <do contato>, nome: "Contato removido 3" }`, também a mudança de status que ele provocou. `pessoaId` com o Id da conta que ele usava não traz esse período; com o Id do contato, nada (o filtro é só da equipe).
- **Filtros:** `pessoaId` filtra pelo autor da equipe; `clienteId` alimenta "Últimos movimentos" na ficha do cliente. `solicitacaoId` (19/10, F2e) traz o histórico de uma solicitação para o painel de detalhe (só a solicitação, sem as tarefas dela).
- **Visibilidade:** cada linha só aparece para quem pode ver o alvo (solicitação ou tarefa). Alvo que não aparece mais pelos filtros some do feed. O portal não acessa.
- **Gravação e retenção:** cada linha é gravada depois do commit, uma por mensagem da outbox (`RegistroDeAtividades`). O job `expurgo-notificacoes` apaga também as atividades com mais de 90 dias (`atividadesRemovidas` na resposta).

## 11g. Relatório de horas (F16, RF-REL-01)

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/relatorios/horas?de=&ate=&agrupamento=&clienteId=&etiqueta=&responsavelId=` | Horas apontadas no período, agrupadas, com o faturável e o não faturável. | `apontamento.ver` |
| GET | `/relatorios/horas.csv?de=&ate=&agrupamento=&clienteId=&etiqueta=&responsavelId=` | O mesmo relatório como arquivo CSV (F16e), para planilha. | `apontamento.ver` |

```json
// GET /relatorios/horas?de=2026-10-01&ate=2026-10-31&agrupamento=CLIENTE → 200
{ "de": "2026-10-01", "ate": "2026-10-31", "agrupamento": "CLIENTE",
  "total": { "totalMinutos": 9120, "faturavelMinutos": 7780, "naoFaturavelMinutos": 1340 },
  "linhas": [
    { "pessoa": null, "cliente": { "id": "c1a...", "nome": "Padaria Bom Grão" },
      "totalMinutos": 1215, "faturavelMinutos": 1035, "naoFaturavelMinutos": 180 },
    { "pessoa": null, "cliente": null,
      "totalMinutos": 300, "faturavelMinutos": 240, "naoFaturavelMinutos": 60 } ] }
```

```json
// GET /relatorios/horas?de=2026-09-01&ate=2026-10-31&agrupamento=CONTRATO → 200 (com contrato.ver)
{ "de": "2026-09-01", "ate": "2026-10-31", "agrupamento": "CONTRATO",
  "total": { "totalMinutos": 2070, "faturavelMinutos": 1890, "naoFaturavelMinutos": 180 },
  "comparacaoVisivel": true,
  "linhas": [
    { "pessoa": null, "cliente": { "id": "c1a...", "nome": "Padaria Bom Grão" },
      "contrato": { "id": "k9...", "tipo": "MENSAL_FIXO", "inicio": "2026-01-01" },
      "totalMinutos": 1215, "faturavelMinutos": 1035, "naoFaturavelMinutos": 180,
      "passou": true,
      "comparacoes": [
        { "referencia": "MES", "mes": "2026-09", "ate": null, "contratadoMinutos": 1200, "consumidoMinutos": 1260,
          "saldoMinutos": -60, "percentual": 105, "passou": true },
        { "referencia": "MES", "mes": "2026-10", "ate": null, "contratadoMinutos": 1200, "consumidoMinutos": 600,
          "saldoMinutos": 600, "percentual": 50, "passou": false } ] },
    { "pessoa": null, "cliente": { "id": "c2b...", "nome": "Contábil Silva" },
      "contrato": { "id": "k7...", "tipo": "BANCO_HORAS", "inicio": "2026-09-01" },
      "totalMinutos": 600, "faturavelMinutos": 600, "naoFaturavelMinutos": 0,
      "passou": false,
      "comparacoes": [
        { "referencia": "ACUMULADO", "mes": null, "ate": "2026-10-06", "contratadoMinutos": 1800, "consumidoMinutos": 900,
          "saldoMinutos": 900, "percentual": 50, "passou": false } ] },
    { "pessoa": null, "cliente": { "id": "c1a...", "nome": "Padaria Bom Grão" }, "contrato": null,
      "totalMinutos": 255, "faturavelMinutos": 255, "naoFaturavelMinutos": 0, "passou": null, "comparacoes": null } ] }
// MENSAL_FIXO com franquia sem nenhum mês do período na vigência: "passou": false, "comparacoes": []
```

Decidido no F16 (design D1 e §1.2):
- **Período:** `de` e `ate` são datas civis `yyyy-MM-dd`, as duas inclusive, comparadas com a data do apontamento. Padrão: o mês corrente no fuso da empresa (só `de` ou só `ate` completa o outro lado com o mês corrente, como o `GET /dashboard`). Até 366 dias. A resposta traz o `de` e o `ate` usados.
- **Agrupamento:** `PESSOA` (padrão), `CLIENTE` ou `CONTRATO` (F16d), sem diferenciar maiúsculas; um por vez.
- **Filtros** (F16b, todos opcionais e combinados, E): `clienteId` (só os apontamentos daquele cliente, ativo ou inativo), `etiqueta` (só os dos clientes com a etiqueta, pela grafia exata depois de aparada, uma por vez, como `GET /clientes?etiqueta=`, §4.1) e `responsavelId` (só os dos clientes de que a pessoa é a responsável interna, RF-CLI-06, mesmo que ela tenha saído da equipe). Com qualquer filtro, os apontamentos sem cliente (linha "Sem cliente") ficam fora. Valem em qualquer agrupamento e só pedem `apontamento.ver` (o `GET /apontamentos?clienteId=` já filtra com ela); quem esconde os filtros sem `cliente.ver` é a tela.
- **`clienteId` de outra empresa ou inexistente** → `404 nao-encontrado` ("Cliente não encontrado."), a mesma resposta nos dois casos (RNF-SEG-01). `etiqueta` ou `responsavelId` que nenhum cliente da empresa tem (inclusive pessoa de outra empresa) não é erro: `200` sem linhas e com os totais em zero.
- **Erros em campo** (`400 validacao`): data que não é `yyyy-MM-dd` válida → `errors.de` ou `errors.ate` ("Data inválida."); `ate` antes de `de` → `errors.ate` ("O fim do período não pode ser anterior ao início."); mais de 366 dias → `errors.ate` ("O período vai até 366 dias."); agrupamento desconhecido → `errors.agrupamento` ("Agrupe por pessoa, cliente ou contrato."); `clienteId` ou `responsavelId` que não é um identificador → `errors.clienteId` ou `errors.responsavelId` ("Identificador inválido."). Nada é calculado.
- **Ordem das conferências:** permissão (`403 sem-permissao`) → `clienteId` malformado (`400` em `errors.clienteId`) ou que não é da empresa (`404`) → demais parâmetros (`400`). O contato do portal recebe `403`, como em toda rota interna (§1). Só lê: sem `If-Match`, e a empresa só leitura responde normalmente.
- **Linhas:** uma por pessoa que apontou (`pessoa`, inclusive quem saiu da equipe), por cliente (`cliente`, inclusive o inativo) ou por contrato (`contrato` com `id`, `tipo` e `inicio` da vigência, mais o `cliente` dele); o campo que não é do agrupamento vem nulo. `cliente: null` é a linha "Sem cliente" (apontamentos de tarefa avulsa); no agrupamento por contrato, `contrato: null` com cliente é a linha "Sem contrato" daquele cliente (apontamentos avulsos, RF-APT-03). Os rótulos são do front. O contrato é o congelado no apontamento (ADR 0004), qualquer que seja o status dele hoje (SUSPENSO e ENCERRADO contam como os ativos). Só grupos com apontamento no período, sem paginação: contrato sem apontamento no período não aparece, mesmo com o banco de horas negativo.
- **Ordem das linhas:** `totalMinutos` desc; empate pelo nome (pessoa ou cliente; a linha "Sem cliente" pelo próprio rótulo), no agrupamento por contrato depois pelo início da vigência (mais recente primeiro, "Sem contrato" depois dos contratos do cliente), depois pelo Id.
- **Comparação com o contratado** (F16d, read side §6b; design D2 a D4): só no agrupamento por contrato e só com `contrato.ver`. `comparacaoVisivel` diz se a resposta traz a comparação (falso em outro agrupamento e sem `contrato.ver`, para a tela não confundir "sem permissão" com "contrato sem franquia"). Por linha, `comparacoes` e `passou`:
  - **MENSAL_FIXO com franquia:** uma comparação por mês civil que o período toca e que cai na vigência do contrato (`referencia: "MES"`, `mes` = `yyyy-MM`, `ate: null`), cada uma com os números do mês inteiro, mesmo que o período comece ou termine no meio dele (as horas da linha continuam só as do período). Contratado = franquia + ajustes do mês. A franquia é a de hoje, também nos meses passados, como no `GET /contratos/{id}/consumo` (o contrato não guarda histórico de franquia). Mês futuro dentro do período também entra, com o que já houver apontado nele. Mês sem horas compara com zero. Se nenhum mês do período cai na vigência (apontamentos fora dela), a linha vem com `comparacoes: []` e `passou: false`: o contrato tem contratado, só não há mês a comparar.
  - **BANCO_HORAS:** uma comparação só (`referencia: "ACUMULADO"`, `mes: null`), com o saldo acumulado desde o início do contrato até o corte `ate` = o menor entre o `ate` do relatório e hoje, no fuso da empresa. Contratado = franquia + ajustes com data até o corte.
  - Os números (`contratadoMinutos`, `consumidoMinutos`, `saldoMinutos`, `percentual`) são os do consumo do contrato (§5, `GET /contratos/{id}/consumo`): iguais aos do mês, e no BANCO_HORAS iguais aos do mês quando o `ate` é o último dia dele. Só faturáveis no consumido; os não faturáveis ficam no `naoFaturavelMinutos` da linha. `percentual` nulo com contratado zero ou negativo.
  - `passou` da comparação = saldo negativo; `passou` da linha = algum mês passou (a comparação que passou diz qual).
  - AVULSO, MENSAL_FIXO sem franquia, linha "Sem contrato" e pessoa sem `contrato.ver`: `comparacoes` e `passou` nulos.
- **Totais:** em minutos inteiros; em cada linha e no `total`, `totalMinutos = faturavelMinutos + naoFaturavelMinutos`. O `total` é a soma das linhas, igual à soma das durações dos apontamentos do período (read side §6b).
- **Exportação CSV** (F16e; design D4 e D5; convenções §3): `GET /relatorios/horas.csv` recebe os mesmos parâmetros, pede a mesma permissão e passa pela mesma leitura da rota JSON, então os erros são os mesmos (`403`, `404` do `clienteId`, `400` com `errors` no campo), em Problem Details e antes de qualquer byte do arquivo; o contato do portal e a sessão de link recebem `403`, e a empresa só leitura baixa normalmente.
  - **Resposta:** `200 text/csv; charset=utf-8`, `Content-Disposition: attachment; filename="horas-{de}-a-{ate}.csv"` (com o `de` e o `ate` usados, ex.: `horas-2026-10-01-a-2026-10-31.csv`) e `Cache-Control: no-store`. Nem o nome nem o conteúdo trazem o nome do fornecedor (ADR 0017).
  - **Formato:** UTF-8 com BOM, separador `;`, linhas terminadas em `\r\n`, cabeçalho em português; campo com `;`, aspas ou quebra de linha vai entre aspas, com as aspas duplicadas (RFC 4180). Nome de pessoa ou de cliente que começa por `=`, `+`, `-`, `@`, tabulação ou `\r` sai com um apóstrofo na frente (`'=SOMA(1+1)`), para a planilha mostrar o texto e não executar uma fórmula; números, horas e rótulos gerados pela API não ganham apóstrofo.
  - **Colunas:** o grupo (`Pessoa`; `Cliente`; ou `Cliente`, `Contrato` e `Início da vigência`, este em `dd/mm/aaaa`); depois `Total`, `Faturável` e `Não faturável`, cada um em duas colunas, minutos inteiros (`… (min)`) e `hh:mm` (`… (hh:mm)`, horas sem limite de 24, como `152:30`, e o sinal no negativo, `-01:00`). Só quando a resposta traz a comparação (`comparacaoVisivel`: agrupamento por contrato com `contrato.ver`): `Comparação` (`Mês 10/2026` ou `Até 06/10/2026`), `Contratado`, `Consumido` e `Saldo` (minutos e `hh:mm`), `Percentual` e `Passou` (`Sim`/`Não`). Sem `contrato.ver`, essas colunas não existem no arquivo.
  - **Linhas:** as da rota JSON, na mesma ordem, com os rótulos "Sem cliente" e "Sem contrato" (o tipo do contrato em texto: `Mensal fixo`, `Banco de horas`, `Avulso`), e uma linha `Total` no fim, com o total geral e as colunas da comparação vazias. Contrato com uma comparação a traz na própria linha; com mais de uma (MENSAL_FIXO em vários meses), a linha traz só o `Passou` e cada mês vem numa sublinha logo abaixo, com o grupo repetido e as colunas de horas vazias, de modo que somar a coluna de minutos dá o total. MENSAL_FIXO sem mês na vigência (`comparacoes: []`): só o `Passou` = `Não`. Sem linhas, o arquivo traz o cabeçalho e o `Total` em zero.

---

## 12. Portal do cliente (`/api/v1/portal`)

Todas as rotas aplicam o filtro por `ClienteId` (e `ContatoId` se `escopoPortal = PROPRIAS`). Sessão de **link** acessa só as rotas marcadas com ✓L, e só a sua solicitação.

| Método | Rota | Descrição | Link |
|---|---|---|---|
| GET | `/portal/eu` | Contato, cliente, identidade visual do prestador. | ✓L |
| GET | `/portal/solicitacoes` | Lista (`?statusExterno=&pagina=`). | |
| POST | `/portal/solicitacoes` | Abre solicitação (multipart: título, descrição, prioridade sugerida, anexos). | |
| GET | `/portal/solicitacoes/{id}` | Detalhe externo. | ✓L |
| GET | `/portal/solicitacoes/{id}/interacoes` | Só interações EXTERNAS. | ✓L |
| POST | `/portal/solicitacoes/{id}/interacoes` | Responde (sempre EXTERNA). | ✓L |
| POST | `/portal/solicitacoes/{id}/aprovacao` | Aprova entrega (RESOLVIDA → FECHADA). | ✓L |
| POST | `/portal/solicitacoes/{id}/reprovacao` | Reprova com motivo (→ EM_ANDAMENTO). | ✓L |
| GET | `/portal/contratos` | Contratos ativos do cliente. | |
| GET | `/portal/contratos/{id}/extrato` | Extrato do período (`?periodo=2026-09`). | |
| GET | `/portal/anexos/{id}/download` | `200 { url }` (URL assinada), só de interações externas; registra a leitura da entrega formal (F17d); a primeira leitura da entrega avisa a equipe (§12b, F17e). | ✓L |

**GET `/portal/solicitacoes/{id}`** — nada de status interno, responsável completo ou tempo não visível:
```json
{
  "id": "s1...", "numero": 1042, "titulo": "Ajustar banner da campanha de outubro",
  "statusExterno": "EM_ANDAMENTO",
  "abertaEm": "2026-09-30T13:02:00Z",
  "responsavel": { "nome": "Daniel" },
  "sla": { "prazoResolucao": "2026-10-02T15:02:00Z", "situacao": "NO_PRAZO", "pausado": false },
  "tarefasVisiveis": [ { "titulo": "Refazer arte", "status": "FAZENDO" } ],
  "tempoVisivelMinutos": 90,
  "podeAprovar": false
}
```

**GET `/portal/contratos/{id}/extrato?periodo=2026-09`**
```json
{
  "contrato": { "tipo": "MENSAL_FIXO", "franquiaMinutos": 1200 },
  "periodo": "2026-09",
  "consumidoMinutos": 1035, "saldoMinutos": 165, "percentual": 86,
  "itens": [
    { "data": "2026-09-30", "solicitacaoNumero": 1042, "solicitacaoTitulo": "Ajustar banner...",
      "descricao": "Arte refeita", "duracaoMinutos": 90 }
  ]
}
```
`consumidoMinutos` do extrato soma **apenas** apontamentos faturáveis; a lista mostra os `visivelCliente`. Um apontamento faturável marcado como não visível entra no total com a descrição genérica "Atendimento" (o cliente nunca vê um total que não consegue conferir linha a linha).

Decidido na implementação (6d2):
- **Sessão de link (6d3):** rotas sem ✓L → `403`; outra solicitação → `404`; acesso revogado ou expirado → `401` na requisição seguinte. `/portal/eu` traz `solicitacaoId` (nulo na sessão com conta). Resposta pelo link tem como autor o contato (nome do contato nas interações). `POST /portal/solicitacoes` tem rate limit por usuário (`RateLimit__Portal__PorMinuto`, padrão 10).
- **Sessão:** a cada requisição do portal, o contato e o escopo são lidos do banco (contato ativo, de cliente ativo, com vínculo). Acesso revogado → `401 nao-autenticado` já na requisição seguinte; mudança de escopo vale na hora nas rotas do portal (o token só é atualizado no próximo refresh).
- **Escopo PROPRIAS:** solicitações em que o contato é o contato da solicitação agora: a que ele abriu pelo portal entra porque o grava como contato, e sai se a equipe trocar o contato (F23a; F23-80, F23-81), inclusive da contagem, da conversa e dos anexos. Fora do escopo → `404`. `/portal/contratos` e o extrato → `403` (`veContratos` em `/portal/eu` diz se a tela mostra).
- `GET /portal/eu` → `{ contato: { id, nome, email }, cliente: { id, nome }, prestador: { nome, logoUrl }, escopoPortal, veContratos, solicitacaoId, envioDisponivel }`. `envioDisponivel` é falso com a empresa só leitura (§2, F14c), sem dizer o motivo.
- `GET /portal/solicitacoes` → página de `{ id, numero, titulo, statusExterno, abertaEm, podeAprovar }`, mais recentes primeiro; `statusExterno` aceita lista separada por vírgula.
- `POST /portal/solicitacoes/{id}/interacoes` aceita JSON `{ texto }` ou multipart (`texto`, `anexos`), com as mesmas regras de anexo da equipe e rate limit do portal. Interações do portal trazem `anexos`; `GET /portal/anexos/{id}/download` só serve anexo de interação EXTERNA de solicitação visível ao contato (escopo e link), senão 404.
- `POST /portal/solicitacoes` `{ titulo, descricao?, prioridade? }` em JSON, ou multipart com os mesmos campos e `anexos` → `201` com o detalhe. Os anexos viram a primeira interação EXTERNA, do contato, sem texto; anexo inválido → nada é criado. Origem PORTAL, prioridade padrão MEDIA, contrato = o único ATIVO vigente do cliente (senão sem SLA).
- Detalhe: inclui `descricao`; `sla` nulo sem contrato; `podeAprovar` só em RESOLVIDA e com a permissão.
- **Entrega esperando aprovação (23/10):** para quem tem `portal.solicitacao.aprovar`, a RESOLVIDA sai como `statusExterno: AGUARDANDO_VOCE` na lista, no filtro `?statusExterno=` e no detalhe (`StatusNoPortal`), porque espera a aprovação do contato. Sem a permissão, segue `CONCLUIDA` (modelo de domínio, status externo).
- `GET .../interacoes` → `[{ id, texto, autorNome, daEquipe, canal, registradaEm, anexos }]` (só EXTERNAS). Cada anexo: `{ id, nomeArquivo, tipoConteudo, tamanhoBytes, entrega }`; `entrega` (F17d; F17-44) diz só se o arquivo é entrega formal. Nenhuma resposta do portal traz leituras (nem as do próprio contato), quem marcou nem quando (F17-45; DTO próprio, ADR 0002). `canal` como na conversa da equipe (§7; F15-61, pergunta 11 do F15): o contato vê por onde cada mensagem entrou (`ACORDU` nas da equipe). `POST` `{ texto }` → `201` com a interação, de canal `PORTAL`; em AGUARDANDO_CLIENTE retoma a solicitação.
- **Leitura da entrega formal no download (F17d; design do F17, D2, D3 e D4; RF-POR-10):** o `GET /portal/anexos/{id}/download` confere a visibilidade (escopo, cliente e link; senão `404` e nada é gravado) e, se o anexo é entrega, trava a linha da entrega (a mesma trava da desmarcação, convenções §1) e grava a leitura antes de devolver a URL: uma por (entrega, contato, via), com a primeira e a última vez (o mesmo contato pedindo de novo pela mesma via só muda a última). O contato é o da sessão (no link, o do acesso, mesmo que outra pessoa tenha aberto o link); a via é `LINK` na sessão de link e `PORTAL` na conta. Falha na gravação → `500` sem URL. Entrega desmarcada enquanto a trava esperava → o arquivo sai como anexo comum, sem leitura. Anexo que não é entrega → URL como antes, sem nada gravado. Registra também na solicitação FECHADA ou CANCELADA (ler não é responder) e na empresa só leitura (a leitura é rastro, segurança §3.3). A URL vale 5 minutos e pode ser aberta de novo sem novo registro; a "última leitura" é o último pedido à API. Nada vai à trilha. O download da equipe (`GET /anexos/{id}/download`) nunca registra leitura.
- `aprovacao` e `reprovacao` `{ motivo }` → `200` com o detalhe; fora de RESOLVIDA → `422 transicao-invalida`; motivo vazio → `400`. Se a troca do contato ficar pronta durante o pedido, quem perdeu o acesso recebe `404` (F23-78).
- `GET /portal/contratos` → contratos ATIVOS vigentes hoje `[{ id, tipo, inicio, fim, franquiaMinutos }]`. Extrato sem `periodo` usa o mês corrente no fuso do tenant; `saldoMinutos` e `percentual` seguem o read side §3 (nulos sem franquia).

---

## 12a. E-mails ao contato (RF-NOT-01, 7c1)

Sem rota própria: saem depois do commit quando a solicitação tem contato ativo (de cliente ativo).

| Quando | Assunto |
|---|---|
| Aberta (qualquer origem) | "Recebemos sua solicitação #N" (protocolo) |
| Mensagem EXTERNA da equipe | "Nova mensagem na solicitação #N" (com o texto) |
| Status vira AGUARDANDO_CLIENTE | "Precisamos de você na solicitação #N" |
| Resolvida | "Solicitação #N resolvida: confira e aprove" (com o prazo do fechamento automático) |
| Resposta por e-mail com anexos recusados (F15j) | "Arquivos não recebidos na solicitação #N" (com a lista), a quem respondeu |

- Remetente com o nome do prestador. A resposta do próprio contato não gera e-mail para ele. Só a mensagem EXTERNA da equipe gera aviso, com o texto dela; nota INTERNA nunca gera aviso nem aparece em e-mail ao contato (RNF-SEG-03, F15-53).
- **Canal (RF-NOT-06, F15c; design do F15, D7; ADR 0016, item 7):** os avisos saem pelo canal da origem da solicitação; no v1, todas as origens (INTERNA, PORTAL, EMAIL) saem por e-mail.
- **Reply-To e endereço da conversa (F15c; F15-51, F15-52; design do F15, D3):**
  - recebimento por e-mail ligado: o Reply-To de todo aviso é o endereço da conversa da solicitação, `{código de entrada}+{token}@{domínio de entrada}` (token de 16 caracteres do mesmo alfabeto do código, sorteado uma vez por solicitação e guardado em claro, `ConversaPorEmail`, criada no primeiro aviso com o recebimento ligado); a resposta de um contato do cliente a ele entra na solicitação (§18, F15i e F15j). O "responder para" da empresa não vai nos avisos;
  - recebimento desligado (ou sem o domínio de entrada configurado): o aviso sai como antes do F15, com o "responder para" da empresa no Reply-To, se houver; nenhuma conversa é criada.
- **Marcadora (F15-57; design do F15, D13):** com o recebimento ligado, o texto de todo aviso começa pela linha "— Escreva sua resposta acima desta linha —" e uma linha em branco; desligado, não.
- **Fio da origem EMAIL (F15f; F15-16, F15-50; design do F15, D4):** na solicitação aberta por e-mail, todo aviso sai como resposta ao e-mail que a abriu: assunto `Re: {assunto do e-mail do contato} (#N)` (`Re: (#N)` se ele não tinha assunto), o assunto da tabela acima como a primeira linha do texto (depois da marcadora, se houver; ex.: "Recebemos sua solicitação #N") e `In-Reply-To` e `References` com o `Message-ID` dele, para o programa de e-mail mostrar tudo na mesma conversa. O fio vale com o recebimento ligado ou não (o Reply-To e a marcadora seguem as regras acima); o e-mail sem `Message-ID` abre a solicitação sem o fio, e os avisos dela saem com os assuntos da tabela. As origens INTERNA e PORTAL seguem com os assuntos da tabela.
- **Anexos recusados no aviso de recebida (F15g; F15-15; design do F15, D14):** na solicitação aberta por e-mail com anexos fora da política (§18), o aviso de recebida diz ao contato quais arquivos não entraram, um por linha com o motivo ("tipo de arquivo não permitido", "maior que 20 MB", "além do limite de 5 anexos por e-mail"; até 20 linhas e "e mais N arquivos"), e pede que mande de outro jeito se precisar deles. A lista sai do registro de entrada (§18), não da nota do sistema (§7), que nunca vai ao contato (F15-98).
- **Anexos recusados na resposta (F15j; F15-34, F15-38, F15-41; design do F15, §1.2):** a resposta por e-mail que entra na conversa (§18) com anexos fora da política gera um aviso próprio (`aviso-anexos-recusados`, evento `AnexosDoEmailRecusados`) **a quem respondeu**, o contato da solicitação ou o colega do mesmo cliente (F15-38): "Recebemos o seu e-mail na solicitação #N." (só o número, sem o título, que o colega de escopo PROPRIAS não vê no portal; decisão de 04/12 no PR #259) e a mesma lista do aviso de recebida, lida do registro de entrada da resposta. Segue as regras dos demais (contato e cliente ativos, sem dados de exemplo, empresa liberada para enviar: sem a liberação, não sai, F15-41), sai pelo canal e com o fio e o Reply-To da conversa, mas **sem link**: o link sem senha daria ao colega de escopo PROPRIAS o acesso a uma solicitação que ele não vê no portal (RNF-SEG-02). Os quatro avisos da tabela continuam indo só ao contato da solicitação. Quando a resposta abre uma solicitação nova (encerrada, F15-33), os recusados vão no aviso de recebida dela, como acima.
- **Mensagem automática (F15-55):** todo aviso leva `Auto-Submitted: auto-generated` (RFC 3834) e `X-Auto-Response-Suppress: OOF, AutoReply` (Exchange e Outlook), para respostas automáticas do outro lado não dispararem ou não voltarem como mensagem. No Resend vão no campo `headers`; no SMTP do desenvolvimento, direto na mensagem. Convites, link por solicitação e e-mails da equipe e da conta não levam.
- Link: contato com conta → `{App__UrlPublica}/portal/solicitacoes/{id}`; sem conta → link de acesso sem senha (30 dias) **novo a cada e-mail**. Solicitação fechada ou cancelada não ganha link novo.
- **Link substituído (F23b; F23-114 a F23-118; design do F23, D1, D6 e D7):** depois que o e-mail sai, o link dele substitui os anteriores da mesma solicitação e contato: o velho recebe a mesma recusa do revogado (`401`), mas a sessão que ele já abriu segue até o fim dela (no máximo 60 minutos). De dois avisos ao mesmo tempo, fica só o link do mais recente, na ordem em que foram emitidos. Se o provedor recusa o e-mail, o link novo é revogado; se não dá para saber se saiu (tempo esgotado, conexão caída, erro do provedor), nenhum muda; nos dois casos, o anterior continua abrindo até um aviso sair, e a outbox repete o aviso.
- **Empresa não liberada (RF-AUT-06, F9b):** nenhum desses e-mails sai e nenhum link é gerado; o aviso é descartado (fica no log a categoria e a empresa, nunca o endereço), não adiado: vale o estado na hora do evento, então nem uma nova tentativa da outbox entrega depois da liberação o que foi gerado antes dela. A operação que causou o aviso segue normalmente.
- **Cliente dos dados de exemplo (F14r, RF-EMP-05):** nenhum desses e-mails sai, nem pelo que a equipe faz depois nos exemplos (o contato é fictício, com e-mail `.invalid`).

## 12b. E-mails internos (RF-NOT-02, 7c2)

Empresa não liberada (RF-AUT-06, F9b): o sino recebe tudo como sempre; o e-mail sai só para o criador da empresa, e os dos demais são descartados.

| Quando | Para quem |
|---|---|
| Solicitação aberta (equipe, portal ou e-mail) | Responsável; sem ele, quem tem `solicitacao.editar`. Nunca quem abriu. O e-mail diz por onde ela chegou ("pela equipe", "pelo cliente, no portal", "pelo cliente, por e-mail"; F15-17). |
| Responsável alterado | O novo responsável, se não atribuiu a si mesmo. |
| Menção (`MENCAO`, 14b) em interação interna ou comentário de tarefa | Cada pessoa mencionada que ainda é da equipe (nunca o autor). Sino com "{autor} mencionou você na solicitação #N …" ou "na tarefa …"; e-mail com um trecho de até 280 caracteres em que as menções viram `@Nome`. Um aviso por (interação ou comentário, pessoa). |
| Primeira leitura de uma entrega formal (`ENTREGAS`, F17e; RF-POR-10): o contato abre pela primeira vez, pelo portal ou pelo link, um arquivo marcado como entrega (§12) | Quem marcou a entrega e o responsável **de agora** da solicitação, uma vez só se forem a mesma pessoa, cada um só se ainda é da equipe e tem `solicitacao.ver`; o contato nunca. Só a primeira leitura da entrega avisa: a releitura, a de outro contato e a pela outra via não (duas leituras juntas geram um aviso só, pela trava da entrega). Sino "Entrega lida em #N: {arquivo}, por {contato}" (chave `entrega-lida:{entregaId}`), com o link da solicitação; e-mail com o mesmo assunto, o número e o título da solicitação, o arquivo, o contato, a data e a hora no fuso da empresa e o link. E-mail ligado por padrão. Empresa só leitura: nada sai (a outbox descarta, RF-EMP-02); demonstração: só o sino (RF-NEB-02). |
| Cronômetro esquecido (`CRONOMETRO`, F12e): 30 min depois do fim do expediente do dia do início, ou 10 h rodando | Só o dono do cronômetro, uma vez por cronômetro, pelo tick. E-mail ligado por padrão. |
| Novidade no que a pessoa segue (`SEGUIDAS`, 14c): interação na solicitação, comentário na tarefa, mudança de status | Quem segue o item e ainda pode vê-lo, menos quem causou o evento e quem foi mencionado no mesmo texto (recebe a `MENCAO`). E-mail desligado por padrão; o sino sempre. |
| SLA em risco (75% do prazo útil) ou violado | Responsável; sem ele, quem tem `solicitacao.editar`. Verificado no `tick`; situação = a pior entre primeira resposta e resolução (read side §5); um alerta por (solicitação, ciclo do SLA, situação); reabrir inicia novo ciclo. As solicitações dos clientes de exemplo (F14r) não alertam. |

O `tick` responde também `alertasSla` (solicitações alertadas), `tarefasRecorrentes` (tarefas geradas, §10) e `falhas` (tenants com erro em algum dos passos, logados).

**Consumo de contrato (RF-CTR-07, 7c3):** depois de cada apontamento (registro, edição, exclusão) ou ajuste de saldo, se o contrato cruzar **80%** ou **100%** para cima, quem tem `contrato.gerenciar` recebe "Contrato de {cliente} atingiu N%…", com consumido, franquia e saldo. Um aviso por (contrato, período, limiar); cair abaixo rearma. Período: o mês no MENSAL_FIXO; o contrato inteiro (acumulado até hoje) no BANCO_HORAS; AVULSO e sem franquia não avisam. Limiares fixos no v1 (configuráveis depois).

## 13. Formato de erro (RFC 9457)

```json
{
  "type": "https://acordu.app.br/erros/transicao-invalida",
  "title": "Transição de status inválida",
  "status": 422,
  "detail": "Não é possível ir de FECHADA para EM_ANDAMENTO.",
  "traceId": "00-4bf9..."
}
```

Tipos (`type`) do v1: `validacao` (com `errors` por campo), `transicao-invalida`, `periodo-fechado`, `contrato-incoerente`, `projeto-de-outro-cliente`, `projeto-encerrado` (422, F11d), `anexo-invalido` (422: tipo não permitido, vazio, mais de 5), `anexo-grande-demais` (413), `arquivo-grande-demais` (413: CSV de importação acima de 2 MB, §4.4), `corpo-grande-demais` (413: relato de erro do app acima de 16 KB, §16), `conflito-versao` (409: `If-Match` divergente ou, sem ele, a gravação que perdeu a corrida, como o pedido de troca de e-mail, §2, ou a importação de contatos, §4.4), `cronometro-ativo`, `solicitacao-encerrada` (409), `entrega-nao-permitida` (422: o anexo não é de uma resposta EXTERNA da equipe e não pode ser entrega formal, §7), `entrega-lida` (409: a entrega já tem leitura e não pode ser desmarcada, §7), `triagem-ja-tratada` (409: outra pessoa tratou o mesmo item da triagem ao mesmo tempo, §18), `nao-encontrado`, `sem-permissao`, `email-nao-confirmado` (422: a empresa ainda não envia a terceiros, §2), `empresa-somente-leitura` (422: gravação da empresa VENCIDA ou CANCELADA, §2), `portal-indisponivel` (422: a mesma recusa nas rotas do portal, com mensagem neutra, §2), `demonstracao-sem-envio` (422: convite ou link por e-mail na empresa de demonstração, §2), `exportacao-grande-demais` (422: a lista inteira passou do máximo de linhas da exportação CSV, com `limite`; §1), `nao-autenticado` (401), `limite-requisicoes` (429), `erro-interno` (500).

---

## 14. Códigos de status

| Código | Uso |
|---|---|
| `200` / `201` / `202` / `204` | Sucesso (202 quando dispara e-mail assíncrono, ex.: convite; e em todo e-mail que a rota de entrada trata ou ignora, §18). |
| `400` | JSON malformado, parâmetro inválido. |
| `401` | Sem token, token inválido, link inválido/expirado; sessão da conta encerrada, revogada ou vencida, na requisição seguinte ao fim (§2, ADR 0020). |
| `403` | Sem permissão; papel Cliente em rota interna; sessão de link fora do seu escopo. |
| `404` | Inexistente, de outro tenant **ou de outro cliente**; qualquer rota da área de operação sem a sessão de operação, e a sessão de operação fora dela (§17); rota interna (jobs, entrada por e-mail, §18) sem o token. |
| `409` | Versão divergente (`If-Match`); cronômetro já ativo; solicitação encerrada (RF-SOL-13); entrega formal já lida, ao desmarcar (`entrega-lida`, §7; as rotas da entrega não usam `If-Match`); item da triagem tratado por outra pessoa ao mesmo tempo (`triagem-ja-tratada`, §18; as rotas da triagem não usam `If-Match`); pedido de troca de e-mail gravado ao mesmo tempo que outro da mesma conta (`conflito-versao`, §2, sem `If-Match`); contato gravado pela ficha durante a importação dele (`conflito-versao`, §4.4, sem `If-Match`); o mesmo contato gravado por outra pessoa no mesmo instante (`conflito-versao`, §4.1, §4.2 e aceite do convite do portal no §2, sem `If-Match`; F22a). |
| `413` | Anexo acima do limite; CSV de importação acima de 2 MB (`arquivo-grande-demais`, §4.4); relato de erro do app acima de 16 KB; e-mail recebido acima do tamanho máximo (§18). |
| `422` | Regra de negócio violada; exportação CSV de uma lista acima do limite de linhas (`exportacao-grande-demais`, §1). |
| `429` | Rate limit (login, portal, link, relato de erro do app, cadastro, lista de espera, ações da conta por conta e por IP, §2); limite de sugestões por hora. |

---

## 15. Versionamento

`/api/v1`; mudança incompatível abre `/api/v2`. A entrada por e-mail (F15) entra na v1 como rotas novas e campos aditivos (§18). Entradas previstas para a v2 (WhatsApp como origem, base de conhecimento, projeção do contrato, relatório PDF) entram como **novos** endpoints ou campos aditivos.

---

## 16. Operação (F13, ADR 0012)

### `POST /api/v1/erros-web` — erro do app no navegador (RNF-OPS-03, F13d)

Pública (sem login, sem cookie): pega erros também na tela de entrar, no cadastro e no portal por link. Limite por IP (IPv6 por /64) de 10 por minuto (`RateLimit__ErrosWeb__PorMinuto`) → `429`; corpo acima de 16 KB → `413 corpo-grande-demais`.

```json
{
  "mensagem": "TypeError: x.y is not a function",
  "pilha": "TypeError: x.y is not a function\n    at Ab (https://acordu.app.br/assets/index-B3x9aZk1.js:12:345)",
  "rota": "/tarefas/:id",
  "versao": "abc1234",
  "navegador": "Mozilla/5.0 ..."
}
```

- `mensagem` é obrigatória (`400` em `errors.mensagem`); o resto é opcional. Campos longos são cortados (mensagem 500, pilha 4.000, rota 200, navegador 200 caracteres); versão fora de `[A-Za-z0-9.-]{1,40}` vira `desconhecida`.
- Antes de registrar, a API limpa: e-mails viram `[email]`, ids (GUID) `:id`, números de 4 dígitos ou mais `#`, e a query das URLs sai. A rota vira modelo (ids, números e trechos longos → `:id`, sem query nem `#`); fora do padrão (não começa com `/`, ou começa com `//`), `(sem rota)`.
- Responde `204`. O erro vira uma linha `ERROR` do serviço `acordu-web` no log (Error Reporting) e passa pelos avisos de #alertas, com a impressão digital da mensagem sem números, do primeiro quadro sem o hash do arquivo e da rota modelo.
- A versão do relato vai no `serviceContext` do Error Reporting (uma aba com o SPA antigo mostra a dela). Também saem antes de registrar: tokens base64url de 32 caracteres ou mais (`[token]`), números formatados como CPF, CNPJ ou telefone (`#`) e crases (viram `'`, para não abrir código no Discord). A query só sai de URLs; linha e coluna da pilha ficam.
- O app só relata em produção (`VITE_VERSAO`), uma vez por erro e por carga de página (no máximo 10 por carga), e nunca uma resposta da API, uma falha de rede, `Script error.`, `AbortError` ou um chunk que sumiu depois de um deploy. Manda como `text/plain` (requisição simples, sem preflight do CORS); a API lê o corpo como JSON.

### `POST /api/v1/lista-espera` — lista de espera (RF-AUT-08, F14o; design do F14, D12)

Pública (sem login): quem quer usar o Acordu enquanto o cadastro é só por convite (§2, `Cadastro__Modo`) deixa os dados, e o fornecedor escolhe a quem convidar na área (§17). Um `Bearer` enviado junto é ignorado.

```json
// requisição
{ "nome": "Ana Souza", "email": "ana@estudiotraco.com.br", "nomeEmpresa": "Estúdio Traço",
  "mensagem": "Organizar o atendimento dos clientes.", "tokenTurnstile": "0.Ab..." }
// 202, sem corpo
```

- **Turnstile e limite (F14-54):** como no cadastro (§2): com `Turnstile__Segredo`, o `tokenTurnstile` é conferido antes de tudo no `siteverify`, agora com a ação `lista-espera` (o token do cadastro, de ação `registro`, não vale aqui, nem o daqui lá); ausente ou recusado → `400` em `errors.tokenTurnstile`; Cloudflare fora do ar → o mesmo `400`, pedindo nova tentativa. Sem o segredo, o campo é ignorado. Limite próprio por IP (IPv6 por /64): 3 por hora (`RateLimit__ListaEspera__PorHora`), separado do cadastro; as tentativas recusadas também contam; passou → `429`.
- **Campos (F14-55):** `nome`, `email` e `nomeEmpresa` obrigatórios (até 200, 254 e 200 caracteres); `mensagem` opcional, até 1.000. Faltando um, ou e-mail inválido (a regra dos outros e-mails, convenções §2) → `400 validacao` com o campo em `errors` (o primeiro, na ordem do formulário), e nada é gravado. E-mail de domínio descartável → `400 validacao` em `errors.email`, com o mesmo texto e a mesma lista do cadastro (§2; RF-AUT-10, F14-60), conferido depois dos campos, e nada é gravado.
- **Resposta (F14-52, F14-53):** `202` sem corpo. A entrada é gravada fora dos tenants, com a data de chegada, e aparece na área como `AGUARDANDO`. O e-mail que já está na lista (comparado normalizado) **não duplica** e não muda a entrada que existe, e a resposta é a mesma `202`: a rota não revela quem está na lista. Dois envios ao mesmo tempo com o mesmo e-mail também ficam numa entrada só. Nenhum e-mail sai.

### `POST /api/v1/sugestoes` — "Sugerir melhoria" (RF-SUG-01, F13e)

Qualquer pessoa da equipe com conta, sem permissão específica (decisão 5 da spec do F13); sessão do portal → `403`, sem login → `401`.

```json
// requisição
{ "texto": "Seria bom filtrar tarefas por cliente.", "tela": "/tarefas" }
// 201
{ "id": "…", "numero": 12 }
```

- `texto` de 10 a 2.000 caracteres (sem os espaços das pontas) → senão `400` em `errors.texto`. `tela` é opcional: vira rota modelo; fora do padrão, fica sem.
- Até 5 por hora por pessoa → `429 limite-requisicoes` com "Muitas sugestões em pouco tempo. Tente de novo mais tarde.".
- A sugestão é gravada fora dos tenants e sai em #sugestoes com o número, o texto, a tela e o nome da empresa, sem a pessoa e com menções desligadas. Se o Discord não responder em 3 s, a resposta sai igual e o próximo tick reenvia (`sugestoesReenviadas` na resposta do tick).
- Nenhuma rota lista ou devolve sugestões.


---

## 17. Área de operação (`/api/v1/operacao`, F14, ADR 0014)

Operação sobre as empresas (RF-NEB-01): só os dados da relação com o fornecedor, nunca dado de negócio do prestador (RNF-PRIV-01). Documento OpenAPI próprio, `openapi/operacao.json`, fora do `interno.json`.

**Sessão de operação (F14k; em duas etapas desde o F20h, ADR 0021, item 7).** Quem é operador vem só de `Operacao__Operadores` (e-mails de contas existentes, com o e-mail confirmado; deploy-ci §7); sem a configuração, a área inteira responde `404`.

```json
// 1. POST /operacao/sessao (público, sem cookie)
{ "email": "operacao@fornecedor.com.br", "senha": "…" }
// 200: a senha confere, e a conta é de operador com o segundo fator ligado; nenhuma sessão ainda
{ "desafio": "eyJ...", "expiraEm": "2026-11-18T14:05:00Z" }

// 2. POST /operacao/sessao/codigo (público, sem cookie): código do aplicativo ou de recuperação
{ "desafio": "eyJ...", "codigo": "123456" }
// 200
{ "accessToken": "eyJ...", "expiraEm": "2026-11-18T14:30:00Z", "tipo": "OPERACAO" }
```

- O operador precisa ter o **segundo fator ligado** na conta (Minha conta, §2). O `desafio` vale 5 min e só aqui (o do login não serve, nem o daqui no login, nem como token); deixa de valer se a senha ou o segundo fator mudar. O código de recuperação vale uma vez, e a conta recebe o e-mail "código de recuperação usado".
- O token vale 30 min, **sem refresh e sem cookie**; claims só `sub` e `tipo = OPERACAO`, sem `tenant_id`, papel nem permissões (segurança §5.5). O SPA guarda só em memória.
- Qualquer recusa das duas etapas responde `404 nao-encontrado`, o mesmo de uma rota inexistente, sem distinguir: segundo fator desligado, código errado, já usado, vazio ou fora do formato, desafio vencido, conta que deixou de ser operadora entre as etapas, senha errada, conta bloqueada (5 falhas, 15 min, como o login; o código errado conta junto com a senha, e só o código certo zera a contagem), e-mail sem conta, conta fora da lista, e-mail não confirmado, corpo vazio ou malformado. O limite das rotas de `/auth` (10 por minuto por IP) vale, e o estouro também responde `404`.
- Sucesso e recusa vão para a trilha **sem tenant** (`operacao.sessao`, quando a sessão abre; `operacao.sessao.falha`, com o e-mail e o motivo; §11a), visível só para a operação. A primeira etapa aceita não grava nada.

**Barreira (F14-63).** Toda rota de `/api/v1/operacao/*` (inclusive caminho inexistente, método errado ou outra caixa de letras), chamada por equipe (inclusive Dono), contato do portal, sessão de link, token expirado ou ninguém, responde o mesmo `404 nao-encontrado` de uma rota inexistente, antes de qualquer outra resposta (`401`, `403`, `405`, `400`). As únicas exceções são o `POST /operacao/sessao` e o `POST /operacao/sessao/codigo`, que respondem `404` à recusa. A conta do token é conferida a cada requisição: quem sai da lista recebe `404` na revisão seguinte, sem esperar o token expirar. No sentido inverso, a sessão de operação recebe `404` em toda rota da API fora da área que não é pública (clientes, solicitações, `/auth/eu`, portal, sugestões…).

| Método | Rota | Descrição |
|---|---|---|
| GET | `/operacao/empresas` | Empresas, criadas por último primeiro (`?situacao=TESTE\|ATIVA\|VENCIDA\|CANCELADA&pagina=&tamanhoPagina=`; situação inválida → `400`). F14-61. |
| GET | `/operacao/empresas/{id}` | Uma empresa, com a `versao`. Inexistente → `404`. F14-62. |
| POST | `/operacao/empresas/{id}/ativacao` | TESTE ou VENCIDA → ATIVA, sem fim de teste. F14-65. |
| POST | `/operacao/empresas/{id}/prorrogacao` | TESTE ou VENCIDA → TESTE até o fim do dia `ate`. F14-66. |
| POST | `/operacao/empresas/{id}/cancelamento` | TESTE, ATIVA ou VENCIDA → CANCELADA (só leitura). F14-67. |
| POST | `/operacao/empresas/{id}/reativacao` | CANCELADA → ATIVA. F14-68. |
| POST | `/operacao/documentos/liberacao` | Libera um CPF ou CNPJ que já teve teste para um novo cadastro. F14-71, F14-108. |
| POST | `/operacao/contas/segundo-fator/desligamento` | Desliga o segundo fator de uma conta, pelo e-mail. F20-65, F20-66. |
| GET | `/operacao/convites` | Convites de empresa, os emitidos por último primeiro (`?pagina=&tamanhoPagina=`). F14n. |
| GET | `/operacao/convites/{id}` | Um convite de empresa. Inexistente → `404`. |
| POST | `/operacao/convites` | Emite um convite de empresa para um e-mail e envia o link. F14-72. |
| POST | `/operacao/convites/{id}/reenvio` | Link novo, validade reiniciada; o anterior para de valer. F14-73. |
| POST | `/operacao/convites/{id}/revogacao` | O link para de valer. F14-74. |
| GET | `/operacao/lista-espera` | Lista de espera por ordem de chegada (`?pagina=&tamanhoPagina=`). F14-75. |
| POST | `/operacao/lista-espera/{id}/convite` | Emite um convite de empresa para o e-mail da entrada, que fica convidada. F14-76. |
| DELETE | `/operacao/lista-espera/{id}` | Descarta a entrada: ela é apagada. F14-77. |
| GET | `/operacao/demonstracao` | A empresa de demonstração (campos nulos se ainda não existe) e quem foi indicado. F14s. |
| POST | `/operacao/demonstracao` | Cria a demonstração com os dados fictícios. F14-87. |
| POST | `/operacao/demonstracao/restauracao` | Volta a demonstração aos dados iniciais, sem tocar outra empresa. F14-88. |
| POST | `/operacao/demonstracao/indicacoes` | Indica uma conta que já existe: ela entra como Dono. F14-90, F14-110. |
| DELETE | `/operacao/demonstracao/indicacoes/{usuarioId}` | Tira a pessoa indicada da demonstração. |

```json
// GET /operacao/empresas/{id} → 200 (a linha da lista é igual, sem "versao")
{ "id": "01a1...", "nome": "Estúdio Traço", "documento": "52998224725", "situacao": "VENCIDA", "demonstracao": false,
  "criadaEm": "2026-10-06T13:00:00Z", "fimDoTeste": "2026-11-05T13:00:00Z",
  "somenteLeituraDesde": "2026-11-06T06:40:00Z", "canceladaEm": null, "expurgoPrevistoEm": "2026-12-06T06:40:00Z",
  "criador": { "nome": "Ana", "email": "ana@estudiotraco.com.br" }, "pessoasNaEquipe": 3, "versao": "1043" }
```

- `documento`: CPF ou CNPJ normalizado (nulo nas empresas anteriores ao F14g). Datas como no `/auth/eu` (§2): `somenteLeituraDesde` é a data do vencimento na VENCIDA (e fica na CANCELADA que veio dela), `canceladaEm` a do cancelamento, `expurgoPrevistoEm` = `somenteLeituraDesde` + `Empresas__DiasAteExpurgo` (calculada; nula fora do só leitura).
- `criador`: nome e e-mail da conta que criou a empresa; nulo se a conta não existe mais. `pessoasNaEquipe`: vínculos da equipe, sem os contatos do portal.
- `demonstracao` (booleano, #225): a empresa de demonstração (RF-NEB-02, F14s), sempre `ATIVA` e fora do ciclo de situação; nenhuma ação de situação vale para ela (`422`). A SPA mostra a etiqueta "Demonstração" na lista e no detalhe e, no detalhe, troca as ações pelo link para `/operacao/demonstracao`. É da relação com o fornecedor, não dado de negócio (ADR 0014).
- `versao`: a do `Tenant` (`xmin`), para o `If-Match` das ações sobre a empresa (F14l, design D5).
- **Sem dado de negócio:** nem campo nem rota para clientes, contatos, solicitações, tarefas, horas, contratos ou anexos (F14-62). As consultas leem só o `Tenant`, a conta de quem o criou e a contagem da equipe (read side, "Área de operação").

**Ações sobre a situação (F14l; modelo de domínio §4.11.3; design do F14, D5).** Transições de estado como sub-recursos de ação (§1), sem corpo, menos a prorrogação:

```json
// POST /operacao/empresas/{id}/prorrogacao   (If-Match: "1043")
{ "ate": "2026-12-15" }
// 200: o detalhe da empresa, com a versão nova
{ "id": "01a1...", "situacao": "TESTE", "fimDoTeste": "2026-12-16T03:00:00Z", "somenteLeituraDesde": null, ..., "versao": "1051" }
```

| De \ Ação | `ativacao` | `prorrogacao` | `cancelamento` | `reativacao` |
|---|---|---|---|---|
| TESTE | ATIVA | TESTE (novo fim) | CANCELADA | `422` |
| VENCIDA | ATIVA | TESTE (novo fim) | CANCELADA | `422` |
| ATIVA | `422` | `422` | CANCELADA | `422` |
| CANCELADA | `422` | `422` | `422` | ATIVA |

- Todas respondem `200` com o detalhe (o mesmo do `GET`), com a `versao` nova. A volta a gravar vale na requisição seguinte da equipe (a situação é lida do banco a cada escopo, ADR 0015).
- **`If-Match`** com a `versao` do detalhe (§1): a versão é conferida **antes** da regra, e a divergente dá `409 conflito-versao` mesmo quando a ação também não valeria no estado novo (o diário ou outra ação mudou a empresa depois da leitura, F14-107): a área recarrega e decide de novo. Sem o cabeçalho, não há conferência (convenções §5); `If-Match` que não é uma versão → `400`.
- `ativacao`: sem fim de teste (`fimDoTeste` nulo). `prorrogacao`: `ate` é o último dia do teste, data civil no fuso da empresa (o calendário dela); o fim gravado é o início do dia seguinte nesse fuso. Hoje vale (o teste vai até o fim do dia); dia já passado → `422`; sem `ate` → `400` em `errors.ate`. `cancelamento`: `canceladaEm` = agora; o só leitura começa agora, ou continua contando do vencimento na VENCIDA (a data do expurgo não muda). `reativacao`: sai do só leitura, com `canceladaEm`, `somenteLeituraDesde` e `fimDoTeste` nulos.
- A saída do só leitura (VENCIDA ativada ou prorrogada, CANCELADA reativada) grava o instante da volta: as recorrências não geram as datas que passaram no só leitura (F14-24).
- Transição que não vale (tabela acima, e qualquer uma na empresa de demonstração) → `422 transicao-invalida`, com a explicação em `detail`; nada muda (F14-69). Empresa inexistente ou já expurgada → `404` (F14-106).

**Liberação de documento (F14-71, F14-108).**

```json
// POST /operacao/documentos/liberacao
{ "documento": "529.982.247-25" }
// 204
```

- O documento é normalizado como no cadastro (com ou sem pontuação, CNPJ alfanumérico em qualquer caixa); vazio ou inválido → `400` em `errors.documento`. O registro é achado pelo HMAC (segurança §4), inclusive o de uma empresa já expurgada, da qual só ficou o registro. O documento digitado não é guardado nem vai para a trilha.
- O próximo cadastro com o documento passa e usa a liberação (§2, F14-59); ela vale para um cadastro só. Uma liberação já usada é substituída por uma nova; a usada não volta sozinha (nem pelo expurgo do cadastro abandonado).
- Documento que nunca teve teste (o cadastro já passa) ou com uma liberação ainda não usada → `422 transicao-invalida`, sem gravar nada.

**Desligar o segundo fator de uma conta (F20h; ADR 0021, item 8).** Para quem perdeu o aplicativo e os códigos de recuperação, depois de a operação conferir fora do sistema que é a pessoa.

```json
// POST /operacao/contas/segundo-fator/desligamento
{ "email": "ana@exemplo.com" }
// 204
```

- Apaga o segundo fator e os códigos de recuperação da conta; a próxima entrada é só com a senha, e as etapas do código já começadas deixam de valer. As sessões abertas continuam. A conta recebe o e-mail "segundo fator desligado".
- E-mail vazio, sem conta, ou de conta sem o segundo fator ligado → `400 validacao` em `errors.email`, sem gravar nem enviar nada.
- Trilha sem tenant: `operacao.conta.segundo-fator.desligamento`, alvo a conta, sem `dados` (nem o e-mail).

**Convites de empresa (RF-AUT-08, F14-72 a F14-74; design do F14, D12; decisões 4 e 7 do G2).** Só o fornecedor convida. O convite vale para um e-mail e um cadastro só (§2), por `Cadastro__DiasConvite` dias (padrão 7) a partir do último envio.

```json
// POST /operacao/convites
{ "email": "ana@estudiotraco.com.br" }
// 201 (Location: /api/v1/operacao/convites/{id})
{ "convite": { "id": "01b2...", "email": "ana@estudiotraco.com.br", "situacao": "PENDENTE",
               "criadoEm": "2026-11-23T15:00:00Z", "enviadoEm": "2026-11-23T15:00:00Z", "expiraEm": "2026-11-30T15:00:00Z",
               "usadoEm": null, "revogadoEm": null },
  "emailEnviado": true }
```

- `situacao` é calculada na leitura: `PENDENTE` (nem usado nem revogado, na validade), `VENCIDO` (passou a validade), `USADO` (um cadastro o usou) ou `REVOGADO`. A resposta nunca traz o token: ele vai só no e-mail, com o link `{App__UrlPublica}/cadastro/convite/{token}`; o banco guarda só o SHA-256 (segurança §4).
- O e-mail sai na própria requisição, depois do commit (não há tenant para a outbox); a falha no envio não desfaz a ação e volta como `emailEnviado: false` (o fornecedor reenvia). Remetente: o Acordu.
- `POST /operacao/convites`: e-mail vazio ou inválido → `400` em `errors.email` (normalizado como os outros convites); e-mail de domínio descartável (lista versionada do F14-60) → `400` em `errors.email` com o mesmo texto do cadastro, sem convite, e-mail nem trilha (#224: o cadastro com ele seria recusado); e-mail que já tem um convite em aberto (nem usado nem revogado, vencido ou não) → `422 transicao-invalida` (reenviar ou revogar o que existe). O e-mail que já tem conta não é recusado aqui: o cadastro recusa (F14-105).
- `reenvio` → `200` com o mesmo corpo da emissão: token novo e validade reiniciada; o link anterior para de valer (F14-73). Vale para o convite pendente ou vencido. `revogacao` → `200` com o convite: o link para de valer, e o cadastro com ele recebe o `400` do convite (F14-74). Nas duas, convite usado ou revogado → `422 transicao-invalida`; inexistente → `404`. Sem `If-Match`: a ação sobre um convite que já mudou cai na regra (`422`).

**Lista de espera (RF-AUT-08, F14-75 a F14-77; design do F14, D12; decisão 5 do G2).** As entradas chegam pela rota pública (§16); a conversão em convite é manual.

```json
// GET /operacao/lista-espera → 200
{ "itens": [ { "id": "01c3...", "nome": "Ana Souza", "email": "ana@estudiotraco.com.br", "nomeEmpresa": "Estúdio Traço",
               "mensagem": "Organizar o atendimento dos clientes.", "situacao": "AGUARDANDO",
               "criadaEm": "2026-11-23T15:00:00Z", "convidadaEm": null, "conviteId": null } ],
  "pagina": 1, "tamanhoPagina": 50, "total": 1 }
```

- A lista é por ordem de chegada (`criadaEm`, a mais antiga primeiro). `situacao` é calculada: `AGUARDANDO` ou `CONVIDADA` (com `convidadaEm`). `conviteId` é o convite que saiu da entrada, nulo se ela aguarda ou se o convite não existe mais.
- `POST …/{id}/convite` (sem corpo) → `201` com o mesmo corpo e `Location` da emissão (`{ convite, emailEnviado }`): o convite de empresa sai para o e-mail da entrada pelo mesmo caminho do `POST /operacao/convites` (validade, link, e-mail na requisição, `emailEnviado: false` na falha) e guarda a entrada de origem; a entrada fica `CONVIDADA` na mesma gravação. Entrada já convidada, e-mail de domínio descartável (a inscrição já recusa, mas a lista de domínios pode ter ganhado o dele depois; #224) ou e-mail que já tem um convite em aberto → `422 transicao-invalida` com a explicação em `detail`, sem convite, e-mail nem trilha, e a entrada não muda; inexistente → `404`. O cadastro com esse convite segue o §2 (F14-47).
- `DELETE …/{id}` → `204`: a entrada é apagada, aguardando ou convidada (não fica guardada sem motivo). O convite que saiu dela continua valendo, sem a origem. Depois disso, o mesmo e-mail pode entrar de novo pela rota pública. Inexistente → `404`.
- Convidar e descartar a mesma entrada ao mesmo tempo: a segunda ação falha na versão → `409 conflito-versao`.

**Empresa de demonstração (RF-NEB-02, F14-87 a F14-90, F14-110; design do F14, D1 a1 e D13; decisões 11 e 17 do G2).** Há uma só. Os dados vêm do mesmo arquivo do manual e dos exemplos (`src/Acordu.Application/Exemplos/demonstracao.json`, convenções §4).

```json
// GET /operacao/demonstracao → 200 (sem demonstração: "empresaId", "nome" e "criadaEm" nulos e "indicadas" vazia)
{ "empresaId": "01d4...", "nome": "Estúdio Aurora", "criadaEm": "2026-11-24T13:00:00Z",
  "indicadas": [ { "usuarioId": "01a9...", "nome": "Daniel", "email": "daniel@fornecedor.com.br" } ] }
// POST /operacao/demonstracao/indicacoes
{ "email": "daniel@fornecedor.com.br" }
// 200: o mesmo corpo do GET
```

- O `GET` responde `200` também sem demonstração: o `404` da área continua sendo só a barreira.
- `POST /operacao/demonstracao` (sem corpo) → `201` com o corpo do `GET` (`Location: /api/v1/operacao/demonstracao`). A empresa nasce `ATIVA`, com a marca de demonstração, sem `fimDoTeste` nem documento, fora do ciclo de situação: nenhuma ação de situação vale (`422`, F14-69), o diário nunca a vence nem a expurga, e nenhum aviso de situação sai. Nasce com os dados fictícios inteiros: a equipe (contas fictícias em `.invalid`, **sem senha**: ninguém entra com elas), papéis e calendário padrão, categorias, clientes com contato e contrato, projeto, solicitações, tarefas, horas, recorrências, o cronômetro rodando e um contato com acesso ao portal. Nada vai à outbox e nenhum e-mail sai. Já existe uma → `422 transicao-invalida` (restaure-a); um dos e-mails fictícios é de uma conta com senha → `422`, sem criar nada. Aparece na lista de empresas (§17, acima) como `ATIVA`, com `demonstracao: true`.
- `POST …/restauracao` (sem corpo) → `200` com o corpo do `GET`: apaga tudo o que tem o tenant da demonstração (dados, papéis, vínculos, convites, notificações, trilha dela, anexos no storage depois do commit) e semeia de novo, com o protocolo recomeçando em 1. Ficam a empresa (com o nome e a configuração iniciais), as contas e as sessões abertas nela; as pessoas indicadas voltam como Dono. Nenhuma outra empresa é tocada (F14-88). Sem demonstração → `404`.
- `POST …/indicacoes` (F14-90): a conta do e-mail entra na demonstração como Dono e passa a vê-la na troca de empresa (`/auth/eu`, `tenants`); quem não foi indicado não a vê nem troca para ela (`403`). E-mail vazio ou inválido → `400` em `errors.email`. **Sem conta no Acordu** (ou de uma conta fictícia) → `400` em `errors.email` com a explicação ("Este e-mail não tem conta no Acordu. A demonstração não manda convite…"), sem criar conta, vínculo nem e-mail (F14-110). Já está na demonstração → `422 transicao-invalida`. Sem demonstração → `404`.
- `DELETE …/indicacoes/{usuarioId}` → `204`: o vínculo sai e as sessões dela na demonstração são revogadas (param na renovação). Conta que não é indicada (as fictícias) ou sem demonstração → `404`.

**Trilha (ADR 0014, item 6; design D14).** Toda ação vai para a trilha **sem tenant**, com o operador em `usuario` (§11a): `operacao.empresa.ativacao`, `operacao.empresa.prorrogacao`, `operacao.empresa.cancelamento` e `operacao.empresa.reativacao` (alvo `empresa`, `dados` com `antes` e `depois`: `situacao`, `fimDoTeste`, `somenteLeituraDesde`, `canceladaEm`); `operacao.documento.liberacao` (alvo `documento` sem id, `dados` com `antes` e `depois`: `liberadoEm`, `liberacaoUsadaEm`; nunca o documento nem o HMAC); `operacao.convite.emissao`, `operacao.convite.reenvio` e `operacao.convite.revogacao` (alvo `convite`, `dados` com o `email` convidado e, de cada lado, `situacao` e `expiraEm`; na emissão o `antes` é `null`, e a que sai da lista de espera tem também a `entradaListaEspera`; nunca o token); `operacao.lista.convite` (alvo `lista-espera`, `dados` com o `email` da entrada, `antes.situacao` e `depois` com `situacao`, `convidadaEm` e `conviteId`) e `operacao.lista.descarte` (alvo `lista-espera`, `dados` só com o `email`, o `antes` (`situacao`, `criadaEm`, `convidadaEm`) e o `depois` `null`, porque a entrada é apagada; o nome, a empresa e a mensagem não ficam na trilha); `operacao.demonstracao.criacao` (alvo `empresa`, `antes` `null`, `depois` com `nome`, `situacao` e `clientes`), `operacao.demonstracao.restauracao` (`antes` com `nome` e `clientes`, `depois` com `nome` e `clientes`), `operacao.demonstracao.indicacao` e `operacao.demonstracao.retirada` (alvo `empresa`, `dados` com o `email` da pessoa; na indicação `antes` `null` e `depois.papel`, na retirada `antes.papel` e `depois` `null`). **Formato comum (F14-70, conferido no F14p):** toda ação da área tem a linha com o operador em `usuario`, o instante, a empresa no alvo ou o e-mail em `dados` (a liberação de documento, nenhum dos dois, de propósito) e as chaves `antes` e `depois` em `dados`, `null` do lado em que o alvo não existe; ação recusada não deixa linha. A empresa não vê essas linhas no `GET /auditoria`. **Exceção (ADR 0017):** o convite aos operadores sem conta, emitido pela rota interna `/internal/jobs/convite-operadores` (deploy-ci §5), deixa o `operacao.convite.emissao` de sempre com `usuario` vazio: é do sistema, não de um operador.

---

## 18. Entrada por e-mail (F15, ADR 0016)

### `POST /internal/email/entrada` — e-mail recebido (RF-SOL-11, RF-SOL-15; design do F15, D1, D5, D6, D10, D11, D12, D13 e D14; F15d a F15j)

Chamada só pelo Worker `acordu-email-entrada` (Cloudflare Email Routing, regra *catch-all* do subdomínio de entrada), pela borda (`api.acordu.app.br`, com o `X-Origem-Token` do ADR 0010 §3). Fora do OpenAPI, como `/internal/jobs/*`: não é rota de cliente.

```http
POST /internal/email/entrada
Content-Type: message/rfc822
X-Email-Token: <EmailEntrada__Token>
X-Email-Remetente: ana@cliente.com.br             (envelope: MAIL FROM; vazio nas devoluções)
X-Email-Destinatario: k7m2qd9w@entrada.acordu.app.br   (envelope: RCPT TO; o endereço da empresa ou da conversa)
X-Email-Autenticidade: pass | fail | none         (veredito do Worker, D11)
X-Email-Filtro: ok | spam | virus                 (o que o provedor indicar, D11)

<o MIME bruto do e-mail, em stream>
```

Respostas (ADR 0016, item 2):

| Status | Quando |
|---|---|
| `202` sem corpo | tudo o que foi tratado **ou** ignorado de propósito, **sem dizer qual**: solicitação aberta (F15-10), resposta na conversa (F15-30), e-mail na triagem (F15-70), destino que não é de empresa nenhuma (F15-22), empresa com o recebimento desligado (F15-05) ou só leitura (F15-19), MIME ilegível, repetição da mesma entrega, e-mail automático (F15-85), laço (F15-88), spam ou vírus pelo filtro do provedor (F15-87) e e-mail retido por um limite (F15-90 a F15-92). |
| `413` | o corpo passa de `EmailEntrada__TamanhoMaximoBytes` (padrão 25 MiB, F15-89): pelo `Content-Length` antes de ler ou, sem ele, na leitura; nada é gravado. O Worker recusa antes, pelo tamanho da mensagem. |
| `404` | sem `X-Email-Token` certo (comparado em tempo constante) ou sem `EmailEntrada__Token` configurado (a rota inteira responde `404`). |
| `5xx` | falha inesperada: o Worker lança erro, o Email Routing devolve falha temporária ao servidor de origem, e ele repete mais tarde; a idempotência absorve a repetição. |

- **Ordem das conferências** (D12): token → tamanho declarado → destino → empresa (desconhecida, só leitura, desligada) → leitura do MIME (tamanho real) → repetição → automático, laço e filtro → limite da empresa → endereço da conversa (resposta, F15i) → identificação do remetente → limite do remetente (antes de abrir ou de ir à triagem) ou da solicitação (antes de a resposta entrar) → abertura, triagem ou resposta, e o registro na empresa. Os descartes antes da empresa não leem o corpo e não gravam nada, nem o registro de entrada.
- **Destino → empresa** (ADR 0016, item 3): o destinatário do envelope, sem diferenciar maiúsculas, é `{código}@{domínio}` ou `{código}+{token}@{domínio}`; outro domínio ou código fora do formato é desconhecido. O código é procurado entre todas as empresas numa consulta revisada da Infrastructure; o resto roda num escopo com o tenant fixado, com os filtros e as guardas de isolamento e de só leitura.
- **Registro de entrada** (D6): cada e-mail aceito para uma empresa grava um `EmailRecebido` (chave de idempotência, hash do remetente, instante da recepção e resultado; na abertura, o Id da solicitação e os anexos recusados, F15g; na triagem, o Id do item, F15h), sem assunto, texto nem endereços em claro. A chave é o SHA-256 do `Message-ID` e do destino, ou do MIME inteiro e do destino sem `Message-ID`; a repetição esbarra no índice único por empresa e responde `202` sem gravar, e a corrida de duas entregas iguais desfaz a segunda inteira (nem segunda solicitação, nem segundo item da triagem, nem aviso, e os anexos que ela subiu saem do storage; F15-97, F15-103). O resultado é `SOLICITACAO` na abertura (também a da resposta a uma encerrada, F15-33), `MENSAGEM` (com o Id da solicitação, F15i, e os anexos recusados da resposta, F15j) na resposta que entra na conversa, `TRIAGEM` na triagem (também a da resposta de quem não é contato do cliente, F15-39) `IGNORADO` nos descartes e na resposta só com a citação (F15-36) e `RETIDO` no excedente de um limite (F15n). A mesma resposta entregue de novo não entra duas vezes, e os avisos dela saem uma vez (F15-23).
- **Automático, laço e filtro** (F15e; D11 e D12; ADR 0016, item 9): depois da empresa e antes da identificação, viram **descarte registrado**: o `EmailRecebido` fica `IGNORADO` (a repetição continua idempotente), nada é criado (nem solicitação, nem mensagem, nem triagem) e nada é respondido; a resposta é o mesmo `202`. Nessa ordem:
  - **automático** (F15-85, F15-86): `X-Email-Remetente` vazio ou `<>` (devolução); remetente do envelope ou do `From` com a parte local `mailer-daemon`, `postmaster`, `noreply` ou `no-reply`; `Auto-Submitted` diferente de `no` (RFC 3834); `Precedence: bulk`, `junk` ou `list`; `List-Id` ou `List-Unsubscribe`; `X-Autoreply` ou `X-Autorespond`; corpo `multipart/report` (aviso de entrega). Sem o cabeçalho `X-Email-Remetente`, o envelope não conta;
  - **laço** (F15-88): o `From` ou o envelope no domínio de entrada (`EmailEntrada__Dominio`) ou no domínio do remetente dos avisos (`Email__Remetente`);
  - **filtro** (F15-87): `X-Email-Filtro` `spam` ou `virus`, sem diferenciar maiúsculas; outro valor, ou nenhum, segue.
- **Abertura por e-mail (F15f; F15-10 a F15-13, F15-27; design §1.2, D4, D9 e D11):** o e-mail ao endereço da empresa (sem `+token`) de **remetente conhecido** abre uma solicitação. Remetente conhecido: o `From` com um endereço só, normalizado como o e-mail dos contatos, de exatamente um contato ativo de cliente ativo da empresa, e `X-Email-Autenticidade: pass` (sem diferenciar maiúsculas; `fail`, `none` ou sem o cabeçalho não confirmam). O envelope não identifica ninguém: o redirecionamento automático da caixa do prestador, que mantém o `From` e o DKIM do remetente original, abre com o contato original (F15-27). A solicitação nasce ABERTA, origem EMAIL, com o próximo protocolo, o cliente e o contato do remetente, prioridade MEDIA, sem responsável e com o contrato como no portal (o único ATIVO vigente do cliente; senão sem SLA); título = o assunto sem os prefixos de resposta e encaminhamento do começo (`Re:`, `Res:`, `Fw:`, `Fwd:`, `Enc:`, `Tr:`, `Aw:`, `Wg:`, com ou sem contador, repetidos, sem diferenciar maiúsculas), cortado em 200, ou "E-mail sem assunto"; descrição = a parte `text/plain` ou, sem ela, o HTML convertido em texto (sem marcação nem script), cortada em 10.000 (corpo vazio, sem descrição). Na mesma transação, a conversa da solicitação (`ConversaPorEmail`) com o `Message-ID` e o assunto do e-mail, para o fio dos avisos (§12a).
- **Anexos da abertura (F15g; F15-14, F15-15; RNF-SEG-07; design D14 e D15):** toda parte do e-mail que não é o corpo em texto (o `text/plain` ou `text/html` que não é anexo) é um anexo, inclusive a imagem embutida no corpo (`cid:`), e passa pela política do portal (§7) **um por um**, na ordem do MIME: tipo declarado que nunca entra (mensagem anexada `message/*`, parte de `multipart/encrypted`, `application/pgp-*`, `application/pkcs7-*`) → "tipo não permitido"; acima de 20 MB → "maior que 20 MB"; tipo detectado pelo conteúdo fora da lista, ou arquivo vazio → "tipo não permitido"; válido, entra até o 5º, e os seguintes → "além do limite". O nome é o do `filename` (ou `name`), sem caminho nem caractere de controle, até 255; sem nome, `anexo-N` com a extensão do tipo declarado. Os válidos sobem ao storage na chave da solicitação (segurança §7) e viram a primeira interação EXTERNA do contato, sem texto, canal `EMAIL`, como na abertura pelo portal; se a gravação falhar, saem do storage. Com recusados, a solicitação é criada mesmo assim (até sem nenhum válido), com a nota do sistema que os lista para a equipe (§7) e a lista no registro de entrada (nome e motivo, `jsonb`, com o Id da solicitação), que o aviso de recebida lê (§12a). Os avisos (o de recebida ao contato e o de nova solicitação à equipe, §12a e §12b) saem pela outbox antes do `202`, como no fim de qualquer requisição; falha nesse despacho não muda a resposta, e o `tick` repete. O horário é o da recepção, nunca o `Date` do e-mail.
- **Resposta na conversa (F15i; F15-30 a F15-32, F15-37, F15-40 a F15-45, F15-56, F15-86; RF-SOL-13, RF-POR-05, RF-SOL-09; design D3 e §1.2):** o e-mail ao endereço da conversa (`{código}+{token}@{domínio}`, o Reply-To dos avisos, §12a) é reconhecido **só pelo destinatário**: o token (16 símbolos do alfabeto do código; fora do formato, nem é procurado) é procurado só dentro da empresa do código. O "#N" do assunto e os `In-Reply-To`/`References` nunca contam: ao endereço da empresa, o e-mail é sempre e-mail novo (F15-37). Token que não é de conversa nenhuma da empresa (adulterado, de outra empresa, de uma conversa que não existe mais) → o e-mail segue as regras do e-mail novo ou da triagem **na empresa do código**, e nada entra em solicitação nenhuma (F15-40). Com a conversa achada, nesta ordem (F15j; F15-33 a F15-36, F15-38, F15-39, F15-46; design D13 e §1.2):
  - **quem responde:** o `From` com um endereço só, de um **contato ativo do cliente da solicitação** (ativo; o contato dela ou um colega, F15-38), com `X-Email-Autenticidade: pass`. Senão, o e-mail vai à **triagem** (motivo `NAO_CONTATO_DA_SOLICITACAO` para contato de outro cliente, desconhecido, contato ou cliente inativo, `From` sem um endereço só; `REMETENTE_NAO_CONFIRMADO` para o contato do cliente sem `pass`), com a **solicitação respondida** no item, e nada entra nela (F15-39, isolamento por cliente);
  - **texto novo:** do corpo (só HTML: sem os blocos `blockquote`, `gmail_quote` e `divRplyFwdMsg`, tirados antes da conversão), só o que vem antes da primeira citação reconhecida: a linha marcadora dos avisos, mesmo citada com `>` e sem diferenciar espaços e travessão/hífen (F15-46); a linha "Em … escreveu:"/"On … wrote:" com a data (numa linha ou em duas); "-----Mensagem original-----"/"-----Original Message-----"; o bloco "De:/From:" com "Enviado:/Sent:" logo abaixo. As linhas citadas (`>`) e a de sublinhados que sobram no fim também saem; a assinatura fica (F15-35). Cortado em 10.000. O texto original não é guardado;
  - **só a citação**, sem texto novo nem anexo: nada é criado, nem mensagem nem aviso; registro `IGNORADO` (F15-36);
  - **solicitação FECHADA ou CANCELADA:** nada entra nela (RF-SOL-13); abre-se uma **solicitação nova** do mesmo cliente com quem respondeu como contato, como na abertura por e-mail (origem `EMAIL`, prioridade MÉDIA, contrato como no portal, os anexos e a nota dos recusados, a conversa no fio da resposta), com o título "Continuação: " seguido do título da anterior (cortado em 200; não o assunto da resposta, F15-11) e a descrição "Em continuação à solicitação #N", uma linha em branco e o texto novo; o aviso de recebida vai a quem respondeu, com a regra da liberação (F15-33, F15-18); registro `SOLICITACAO`;
  - **senão**, entra como numa resposta pelo portal (`POST /portal/solicitacoes/{id}/interacoes`, §12; o mesmo núcleo): mensagem EXTERNA de quem respondeu, canal `EMAIL`, autor a conta do portal dele ou, sem ela, o próprio contato; os anexos válidos pela política um por um, na chave da solicitação; os **recusados** viram a nota do sistema (§7) e vão ao registro, que gera o aviso a quem respondeu (§12a, F15-34); só recusados, sem texto nem válido: só a nota e o aviso, sem mensagem do contato. Efeitos iguais aos do portal: AGUARDANDO_CLIENTE volta a EM_ANDAMENTO (F15-31); RESOLVIDA recebe a mensagem e continua RESOLVIDA, com o prazo do fechamento automático contado da resolução (F15-32, F15-45); o responsável e os seguidores são avisados ("O cliente respondeu em #N …", sino e e-mail pelas preferências e pela liberação, F15-30); nenhum contato recebe aviso dela (F15-56), com a empresa liberada ou não (F15-41), e os avisos da solicitação continuam indo só ao contato dela (F15-38). O colega de escopo PROPRIAS continua sem ver a solicitação no portal (exceção do RNF-SEG-02).

  Empresa só leitura ou com o recebimento desligado: o descarte de antes da empresa, nada gravado (F15-42, F15-43); a resposta automática ao endereço da conversa é descartada como automático (F15-86).
- **Triagem (F15h; F15-20, F15-24 a F15-26, F15-70, F15-103; RF-SOL-15; design D10 e D11; ADR 0016, item 4):** o e-mail ao endereço da empresa (sem `+token`) de remetente **não identificado** vira um item da triagem da empresa (`ItemTriagemEmail`), nunca uma solicitação nem uma mensagem, e nada é respondido ao remetente nem avisado (sem *backscatter*). O item guarda o remetente (o endereço do `From` normalizado, quando há um só, e o nome que vem com ele), o assunto como veio, numa linha (até 998), o texto como a descrição da abertura (até 10.000), o instante da recepção, os anexos pela mesma política um por um (os válidos no storage na **chave da triagem**, `{tenantId}/triagem/{itemId}/{anexoId}`, segurança §7; os recusados com o motivo, no próprio item, sem nota do sistema) e o **motivo**, nesta ordem: `DESCONHECIDO` (nenhum contato da empresa com aquele e-mail, inclusive o contato de outra empresa, F15-20, ou o `From` sem um endereço só; vale com ou sem a autenticidade); `REMETENTE_NAO_CONFIRMADO` (há contato com o e-mail, mas `X-Email-Autenticidade` não é `pass`, F15-26); `MAIS_DE_UM_CLIENTE` (contatos ativos de dois ou mais clientes ativos, com os clientes possíveis, F15-24); `CONTATO_INATIVO` (só contatos inativos ou de clientes inativos, F15-25). `NAO_CONTATO_DA_SOLICITACAO` é da resposta ao endereço da conversa de quem não é contato do cliente dela (F15-39), e o item dela guarda a solicitação respondida (`solicitacaoRespondidaId`; também no `REMETENTE_NAO_CONFIRMADO` de uma resposta) e o texto novo, sem a citação. O item é da empresa (só leitura: a guarda recusa), sem cliente: o contato do portal nunca o vê. A equipe o lê e o trata pelas rotas da triagem (abaixo).
- **Limites (F15n; F15-90 a F15-92; pergunta 10 do G2; D12; ADR 0016, item 9):** contados pelo registro de entrada da empresa (pelos filtros do tenant: uma empresa nunca conta o que é de outra), em janelas que terminam na recepção:
  - **por empresa** (F15-91): até `EmailEntrada__PorEmpresaPorDia` (padrão 300) e-mails nas últimas 24 horas, contando os que criaram algo (`SOLICITACAO`, `MENSAGEM`, `TRIAGEM`); conferido logo depois do automático, do laço e do filtro, antes de tudo o mais;
  - **por remetente** (F15-90): até `EmailEntrada__NovasPorRemetentePorHora` (padrão 10) e-mails novos (`SOLICITACAO` e `TRIAGEM`) do mesmo remetente (pelo hash do `From`) na empresa, na última hora; conferido antes de abrir a solicitação ou de ir à triagem, inclusive a continuação da encerrada (F15-33) e a triagem da resposta de quem não é contato (F15-39). Sem um endereço só no `From`, não há remetente a contar;
  - **por solicitação** (F15-92): até `EmailEntrada__RespostasPorSolicitacaoPorHora` (padrão 30) respostas que entraram na conversa da solicitação (`MENSAGEM`) na última hora; conferido antes de a resposta entrar (depois de quem responde e da resposta vazia).

  O excedente fica só no registro, como `RETIDO`: nada é criado (nem solicitação, nem mensagem, nem nota do sistema, nem item da triagem, nem arquivo no storage) e nada é respondido nem avisado ao remetente; a resposta é o mesmo `202`. O `IGNORADO` e o `RETIDO` não contam em limite nenhum. O primeiro `RETIDO` da hora cheia (UTC) na empresa avisa no sino quem tem `solicitacao.criar` (categoria `NOVA_SOLICITACAO`, sem link e sem nada do e-mail: "E-mails recebidos foram retidos pelo limite de recebimento: não abriram solicitação nem foram à triagem"), no máximo uma vez por hora, qualquer que seja o limite que reteve (a chave do sino tem a hora: dois "primeiros" ao mesmo tempo não duplicam). Sem e-mail à equipe.
- **Retenção** (F15-108, F15-77, F15-107; D6, D10 e D16): o passo `expurgo-email-entrada` do diário apaga o `EmailRecebido` com mais de `EmailEntrada__DiasRegistro` dias (padrão 7, de 1 a 90) e o item da triagem não tratado com mais de `EmailEntrada__DiasTriagem` dias (padrão 30, de 1 a 90), com os anexos (os do banco em cascata; os do storage depois, em melhor esforço), em todas as empresas, inclusive as só leitura; as contagens saem em `emailsRecebidosRemovidos` e `triagemRemovida` (deploy-ci §5). O expurgo não vai à trilha.
- Nada do endereço, do assunto nem do conteúdo vai ao log da API ou do Worker: só a contagem por desfecho (convenções §5), com `Automatica`, `Laco` e `Filtrada` para os descartes do F15e, `Aberta` para a solicitação aberta, `Respondida` para a resposta que entrou na conversa (F15i), `Triagem` para o item da triagem (F15h e a resposta de quem não é contato do cliente, F15j), `RespostaVazia` para a resposta só com a citação (F15-36) e `RetidaPeloRemetente`, `RetidaPelaEmpresa` e `RetidaPelaSolicitacao` para o excedente dos limites (F15n). Todo e-mail que chega à rota com o token certo deixa uma linha (`Entrada por e-mail: {desfecho}.`), inclusive o `413` pelo tamanho declarado, antes de ler (F15-109).

### Triagem dos e-mails não identificados (`/api/v1/triagem-email`; RF-SOL-15; design do F15, D10 e §1.2; F15k a F15m)

Só a equipe (o contato do portal, conta ou link, recebe `403`, como nas outras rotas internas; F15-79) e só com `solicitacao.criar` (sem ela, `403 sem-permissao`, também no Leitor; F15-72). Pelos filtros do tenant: o item de outra empresa não aparece na lista e, pelo id, é `404` (F15-78). A leitura segue igual na empresa só leitura; converter, juntar e descartar são gravação da empresa (`422 empresa-somente-leitura`, nada muda; F15-80).

| Método | Rota | Descrição | Permissão |
|---|---|---|---|
| GET | `/triagem-email` | Itens da empresa, do mais novo (`?pagina=&tamanhoPagina=`, §1). | `solicitacao.criar` |
| GET | `/triagem-email/resumo` | `{ pendentes }`: quantos itens aguardam (a contagem da casca). | `solicitacao.criar` |
| GET | `/triagem-email/{id}` | O item inteiro. `404` se não existe na empresa (de outra, já tratado ou apagado pelo diário). | `solicitacao.criar` |
| GET | `/triagem-email/{id}/anexos/{anexoId}` | `{ url }` assinada de 5 minutos, como `/anexos/{id}/download` (§7). `404` se o anexo não é daquele item da empresa. | `solicitacao.criar` |
| POST | `/triagem-email/{id}/conversao` | Converte em solicitação (F15-73, F15-74), abaixo. `201 { solicitacaoId }`, com o `Location` da solicitação. | `solicitacao.criar`; com `cadastrarRemetente`, também `cliente.gerenciar` |
| POST | `/triagem-email/{id}/juncao` | Junta a uma solicitação aberta à conversa (F15-75), abaixo. `201 { interacaoId }`, com o `Location` da conversa da solicitação. | `solicitacao.criar` e `solicitacao.comentar` |
| DELETE | `/triagem-email/{id}` | Descarta: apaga o item e os anexos (os arquivos saem do storage depois do commit), sem responder ao remetente (F15-76); trilha `triagem.descarte` (§11a). `204`. | `solicitacao.criar` |

```json
// GET /triagem-email → 200
{ "itens": [ { "id": "01b2...", "remetenteEmail": "pedro@outro.com.br", "remetenteNome": "Pedro Araújo",
               "assunto": "Orçamento do forno", "recebidoEm": "2026-12-04T13:05:00Z", "motivo": "DESCONHECIDO",
               "quantidadeAnexos": 1 } ],
  "pagina": 1, "tamanhoPagina": 50, "total": 1 }

// GET /triagem-email/resumo → 200
{ "pendentes": 1 }

// GET /triagem-email/{id} → 200
{ "id": "01b2...", "remetenteEmail": "pedro@outro.com.br", "remetenteNome": "Pedro Araújo",
  "assunto": "Orçamento do forno", "texto": "Quanto custa a troca da resistência?", "recebidoEm": "2026-12-04T13:05:00Z",
  "motivo": "MAIS_DE_UM_CLIENTE",
  "clientesPossiveis": [ { "id": "c1...", "nome": "Padaria Bom Grão" }, { "id": "c2...", "nome": "Mercado Central" } ],
  "solicitacaoRespondida": null,
  "anexos": [ { "id": "a1...", "nomeArquivo": "foto-do-forno.png", "tipoConteudo": "image/png", "tamanhoBytes": 48213 } ],
  "recusados": [ { "nomeArquivo": "programa.exe", "motivo": "TIPO_NAO_PERMITIDO" } ] }
```
- `remetenteEmail` e `remetenteNome` nulos quando o `From` não tinha um endereço só; `assunto` e `texto` nulos sem eles. `motivo`: `DESCONHECIDO`, `CONTATO_INATIVO`, `MAIS_DE_UM_CLIENTE`, `REMETENTE_NAO_CONFIRMADO`, `NAO_CONTATO_DA_SOLICITACAO` (acima). `clientesPossiveis` só no `MAIS_DE_UM_CLIENTE`, com os clientes que ainda existem; `solicitacaoRespondida` (`{ id, numero, titulo }`) na resposta de quem não é contato do cliente, nula se ela não existe mais.
- **Converter** (`POST /triagem-email/{id}/conversao`, F15-73, F15-74): corpo `{ "clienteId": "c1...", "contatoId": "k1..." }` (um contato ativo do cliente) **ou** `{ "clienteId": "c1...", "cadastrarRemetente": true }` (o remetente vira contato novo do cliente, com o nome e o e-mail do `From`; sem nome, a parte do e-mail antes do `@`). A solicitação nasce como a aberta por e-mail (§18, acima; F15-10): origem `EMAIL`, o próximo protocolo, o assunto sem os prefixos como título (F15-11; "E-mail sem assunto" sem ele), o texto como descrição, o contato escolhido, prioridade `MEDIA`, sem responsável, o contrato como no portal; os anexos do item, copiados para a chave da solicitação, viram a primeira mensagem EXTERNA do contato no canal `EMAIL`, e os recusados na chegada, a nota do sistema (§7). O item e os anexos dele saem da triagem na mesma gravação (os arquivos, depois do commit). Avisos como na abertura por e-mail: o de recebida ao contato escolhido, só com a empresa liberada (RF-AUT-06; F15-105), sem o fio do e-mail (o item não guarda o `Message-ID`); o da equipe como no F15-17. Trilha `triagem.conversao` (§11a). Recusas, nesta ordem: `403 sem-permissao` (sem `solicitacao.criar`, ou sem `cliente.gerenciar` com `cadastrarRemetente: true`; F15-82) → `404` (item que não existe na empresa: de outra, já tratado ou apagado; F15-78, F15-83) → `400 validacao` com `errors` no campo (sem `clienteId`; nem `contatoId` nem `cadastrarRemetente: true`, ou os dois) → `404` (cliente que não existe na empresa) → `400` no `contatoId` (inativo, de outro cliente ou que não existe) → `422 transicao-invalida` (cliente inativo, F15-84; `cadastrarRemetente` num item sem remetente) → `422 validacao` (o e-mail do remetente já é de um contato ativo do cliente, como no cadastro do contato, RF-CLI-02, também quando outra pessoa o grava no mesmo instante, #401; F15-99) → `422 empresa-somente-leitura` → `409 triagem-ja-tratada`. Nada da conversão recusada fica: nem solicitação, nem contato, nem cópia de anexo, e o item continua na triagem.
- **Juntar** (`POST /triagem-email/{id}/juncao`, F15-75): corpo `{ "solicitacaoId": "s1...", "contatoId": "k1..." }` (um contato ativo do cliente da solicitação: o dela ou um colega, como na resposta por e-mail, F15-38). O texto e os anexos do item entram na conversa como mensagem EXTERNA desse contato, no canal `EMAIL`, como uma resposta por e-mail (§18, acima; F15-30 a F15-32): AGUARDANDO_CLIENTE volta a EM_ANDAMENTO, RESOLVIDA continua RESOLVIDA, o contato da solicitação não muda; os anexos do item, copiados para a chave da solicitação; os recusados na chegada, a nota do sistema (§7). O item e os anexos dele saem da triagem na mesma gravação (os arquivos, depois do commit). Avisos como na resposta por e-mail (F15-106): nenhum ao contato (a mensagem é dele, F15-56); o responsável e os seguidores no sino sempre e por e-mail pela preferência (RF-NOT-04) e pela liberação (RF-AUT-06). Trilha `triagem.juncao` (§11a). Recusas, nesta ordem: `403 sem-permissao` (sem `solicitacao.criar` ou sem `solicitacao.comentar`) → `404` (item que não existe na empresa; F15-83) → `400 validacao` com `errors` no campo (sem `solicitacaoId` ou sem `contatoId`) → `404` (solicitação que não existe na empresa; F15-101) → `400` no `contatoId` (inativo, de outro cliente ou que não existe; F15-102) → `422 transicao-invalida` (cliente da solicitação inativo; item sem texto nem anexo) → `409 solicitacao-encerrada` (FECHADA ou CANCELADA, RF-SOL-13; F15-100) → `422 empresa-somente-leitura` → `409 triagem-ja-tratada`. Nada da junção recusada fica: nem mensagem, nem nota, nem cópia de anexo, e o item continua na triagem.
- **Sem `If-Match`** (D10): o item não tem estado que mude; ele existe, intacto, ou já saiu. Duas pessoas que tratam o mesmo item ao mesmo tempo: a que perde a corrida recebe `409 triagem-ja-tratada` e nada dela é gravado; quem chega depois de o item sair recebe `404` (F15-81, F15-83). Na conversão e na junção, a cópia dos anexos que falha porque quem tratou antes já apagou os arquivos do item também é a corrida (`409`), não um erro interno.
- **Ordem das conferências** (contrato §2, D10): permissão (`403`) → item (`404`) → corpo, cliente ou solicitação e contato (na conversão e na junção, acima) → regras → só leitura na gravação (`422 empresa-somente-leitura`) → versão no SQL (`409 triagem-ja-tratada`).
