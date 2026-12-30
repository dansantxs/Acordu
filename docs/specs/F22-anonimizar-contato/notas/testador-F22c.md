# Notas do testador — F22c

- **Mutações (30/12/2026), desfeitas por cópia:** sem a `TravarAsync` das candidatas no `NucleoDaAnonimizacao`, falham os testes das duas anonimizações ao mesmo tempo (ninguém espera na trava); sem o filtro do EF no `ComposicaoLogs`, falha o do log do console (o SQL com `usuarios` sai em `Information`).
- **Guia, conferido contra o código:** argumentos, variáveis, códigos de saída, `ENTRYPOINT` da imagem, campos `eventId`/`categoria`/`message` do log e `ACORDU_CONNECTION` batem. Nada foi executado de novo (Neon e `gcloud` fora de alcance).
- **Ressalva do guia (passo 4, linha montada à mão):** não diz o formato de `em=`. O comando só aceita o formato "O" do .NET, com sete casas e sem espaço (`2026-12-30T12:34:56.1234560+00:00`); o que o SQL Editor mostra (`2026-12-30 12:34:56.123456+00`) é recusado como linha fora do formato, com código 1 e sem mudar nada.
- **Sem teste de corrida, de propósito:** logout junto da anonimização (premissa do desenvolvedor: `409` e repete) e o `ApagadorDeEmpresa` no mesmo instante (falha do job, refeito no dia seguinte).
