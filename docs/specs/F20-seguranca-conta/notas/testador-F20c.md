# Notas do testador — F20c (troca de senha)

Parecer: reprovado (um defeito de foco na tela). Os cenários F20-01 a F20-09 e F20-40 têm teste que verifica o "então".

## Defeito

- **Foco perdido depois da troca.** `apps/web/src/features/conta/senha.test.tsx › TrocaDeSenha_Concluida_FocoNaoSePerdeNoCorpoDaPagina` (F20-01). Esperado: depois do sucesso, o foco continua na seção "Senha" (título, campo ou botão), como nas sessões abertas (convenções §4: o foco vai para o título da seção quando o que tinha o foco sai). Veio: `document.activeElement` é o `body`. Causa provável: o `key={versao}` remonta o formulário e destrói o botão focado (`TrocaDeSenha.tsx`).

## Testes que entraram

- API (`TrocaDeSenhaTests`): outra conta da mesma empresa não perde sessão nem senha (F20-02); 5 senhas erradas pela troca bloqueiam a troca e o login (F20-03, F20-04); contato do portal recebe o e-mail, no fuso do prestador (F20-07, F20-40); o `429` vem antes da validação (F20-08).
- Web (`senha.test.tsx`): foco depois do sucesso (falha); corrigir a senha atual depois da recusa e enviar de novo (F20-03).

## Já cobertos pelo desenvolvedor

Limite real por conta e por IP com Api própria (leituras fora), ordem das conferências, outras sessões encerradas com a atual mantida, e-mail com o canal do fornecedor pelos marcadores, trilha `conta.senha.troca`, sessão por link `403`, operação `404` e sem sessão `401` (`RotasDaContaTests`), empresa só leitura.

## Observação (não bloqueia)

- A recusa de campo do servidor (senha atual errada, conta bloqueada) fica no campo, sem anúncio próprio para leitor de tela; é o padrão dos outros formulários do app, não verificado aqui no navegador.
