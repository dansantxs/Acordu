# ADR 0021 — Segundo fator por aplicativo (TOTP) na conta e obrigatório na área de operação

- **Status:** Proposto (design do F20, D5 a D9 e D12; vale com o merge do G2 do F20 e entra no código pelo F20e, que registra este ADR na lista do `README.md` e do `CLAUDE.md`). A parte da área de operação já foi aprovada pelo Daniel no chat em 23/12/2026 ("Aceitar as 11", pergunta 7 da spec do F20) e vale a partir do F20h.
- **Data:** 23/12/2026
- **Contexto do projeto:** Acordu (marco F20, issue #317; RF-AUT-15, RF-NEB-01)
- **Emenda:** [ADR 0014](0014-area-da-nebrys-sessao-de-operacao.md), item 2 (a abertura da sessão de operação pede o código, e o operador precisa ter o segundo fator ligado) e riscos aceitos ("sem segundo fator" deixa de valer); RF-NEB-01 ganha uma ação sobre a conta (desligar o segundo fator de quem perdeu o aplicativo e os códigos). **Complementa:** ADR 0001 (Identity, bloqueio), ADR 0008 (trilha) e ADR 0010 (configuração só por variável de ambiente, sem SDK de provedor).

## Contexto

Até o F19, a senha é a única barreira da conta, inclusive da área de operação, onde "sem segundo fator" ficou como risco aceito do F14. O F20 traz o segundo fator por aplicativo autenticador (TOTP, RFC 6238), opcional por conta, com códigos de recuperação, e o torna obrigatório para os operadores (decisões 7, 9 e 10 do Daniel, 23/12/2026).

O Identity tem um provedor de TOTP pronto, mas guarda a chave do aplicativo e os códigos de recuperação em claro na tabela de tokens, não impede que o mesmo código entre duas vezes e não separa o bloqueio da etapa do código da do login. O Acordu não usa as chaves do DataProtection (somem a cada container novo; segurança §4).

## Decisão

1. **TOTP próprio, sem biblioteca:** RFC 6238 com HMAC-SHA1 do .NET, 6 dígitos, passo de 30 s, segredo de 20 bytes aleatórios (base32 no QR e no texto), aceitando o passo atual e um de cada lado (relógio do celular). A conta guarda o último passo aceito e só aceita um passo maior: o código já usado não entra de novo (nem num login simultâneo, pela gravação condicional). Os vetores de teste do RFC entram nos testes de unidade. No aplicativo, emissor `Acordu` e o e-mail da conta (o nome do produto, não o do fornecedor).
2. **Segredo cifrado com chave fora do banco:** AES-256-GCM, chave de 32 bytes em `Conta__ChaveSegundoFator` (secret `API_SEGUNDO_FATOR_CHAVE`). O texto cifrado começa pelo id da chave: `Conta__ChaveSegundoFatorAnterior` (opcional) decifra o que foi cifrado com a anterior, e o próximo código aceito regrava com a atual, então a chave pode girar. Fora de desenvolvimento e testes, a API não sobe sem a chave, e o `deploy.yml` para antes de publicar. Perder a chave tranca todas as contas com o segundo fator ligado; ela fica no GitHub e numa cópia fora dele com o Daniel.
3. **Códigos de recuperação:** 10 por vez, de uso único, com 12 símbolos de um alfabeto sem caracteres ambíguos (60 bits), mostrados uma vez e guardados só como SHA-256, uma linha por código; o uso é uma gravação condicional (dois usos simultâneos: um passa). Gerar novos apaga os anteriores. Normalizados antes do hash (maiúsculas, sem espaços nem hífens).
4. **Bloqueio único:** os erros de código contam no mesmo bloqueio do Identity que os de senha (5 falhas, 15 min). Com o segundo fator ligado, a senha certa **não zera** a contagem: só o código certo zera. A conta bloqueada é recusada na etapa do código sem conferi-lo. Código fora do formato não conta.
5. **Login em duas etapas:** a senha certa de uma conta com o segundo fator devolve um **desafio** em vez da sessão: token assinado com a chave do JWT, com audiência própria (não serve como access token), a conta, o carimbo de segurança do Identity e validade de 5 min. A segunda etapa recebe o desafio e o código. Trocar a senha, ligar ou desligar o segundo fator muda o carimbo e invalida os desafios abertos. Senha errada responde como hoje, sem revelar o segundo fator. Renovar e trocar de empresa não pedem o código. O aceite de convite com conta existente recebe o código no mesmo pedido da senha.
6. **Ações que pedem o fator:** ligar pede a senha; desligar e gerar códigos novos pedem a senha e o código; as trocas de senha e de e-mail, com ele ligado, pedem também o código. A redefinição de senha pelo "esqueci" **não** desliga o segundo fator.
7. **Área de operação** (emenda ao ADR 0014, item 2): `POST /operacao/sessao` confere a senha e a lista, e o operador precisa ter o segundo fator ligado; com ele, a resposta é o desafio, e `POST /operacao/sessao/codigo` abre a sessão de 30 min de hoje. Sem o segundo fator ligado, código errado, desafio vencido e qualquer outra recusa respondem o mesmo `404`, com o motivo na trilha sem tenant (`operacao.sessao.falha`). O restante do ADR 0014 continua.
8. **Recuperação pela operação** (amplia o RF-NEB-01): quem perdeu o aplicativo e os códigos fala com o fornecedor, que confere fora do sistema que é a pessoa e desliga o segundo fator pela área, pelo e-mail da conta (ação sobre entidade global, como o ADR 0014, item 5, permite; sem dado de negócio). A conta recebe e-mail; a ação vai à trilha sem tenant (`operacao.conta.segundo-fator.desligamento`, alvo a conta, sem código). O Dono de uma empresa não desliga o de ninguém (a conta é de todas as empresas da pessoa).

## Consequências

**Positivas**
- O segundo fator protege também contra quem toma o e-mail da conta (a redefinição não o desliga).
- A área de operação, a de mais poder, deixa de depender só da senha.
- Sem dependência nova na API; a cifra e o TOTP usam só o .NET.

**Negativas / riscos**
- Um segredo novo a guardar e, se perdido, todas as contas com o fator trancadas até a operação desligar uma por uma.
- O operador que perde o aplicativo e os códigos não abre a área para desligar o próprio (design do F20, D16, escolhida (a) em 23/12/2026: os códigos de recuperação são o caminho, e a exceção é um procedimento manual no `docs/setup-infra-acordu.md`, fora do sistema).
- Bloqueio provocado: quem sabe a senha de alguém bloqueia a conta pela etapa do código, como já podia pela senha (segurança §5.5).
- Recuperação depende da conferência humana fora do sistema, que pode ser enganada; a trilha e o e-mail à conta são o rastro.

## Alternativas consideradas

- **Provedor de TOTP do Identity:** pronto, mas chave e códigos em claro no banco, sem bloqueio do código já usado. Rejeitado.
- **Otp.NET** (MIT): pequena e boa, mas a janela, o último passo e o formato ficam conosco de qualquer jeito, e o RFC cabe em poucas linhas com vetores de teste. Rejeitado; volta se o TOTP próprio der defeito.
- **Segredo pelo DataProtection** ou cifra com KMS do provedor: o primeiro perde as chaves com o container ou as guarda no mesmo banco; o segundo exige SDK (ADR 0010). Rejeitados.
- **Códigos de recuperação com o hash de senha (PBKDF2):** conferir 10 códigos custaria 10 hashes lentos por tentativa. Com 60 bits por código, o SHA-256 basta.
- **"Esqueci minha senha" desliga o segundo fator:** quem toma o e-mail toma a conta. Rejeitado pelo Daniel (pergunta 9).
- **Cloudflare Access na área de operação:** já rejeitado no ADR 0014 (dependência de provedor).
