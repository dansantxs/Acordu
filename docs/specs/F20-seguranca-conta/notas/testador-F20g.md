# Notas do testador — F20g

Parecer: reprovado.

## Defeito: Enter repetido envia o código duas vezes (F20-43, F20-49)

Com o envio em andamento, o `Button` do React Aria (`isPending`) passa de `submit` para `button`. Num formulário de um campo só, o navegador envia no Enter mesmo sem botão de envio (conferido num Chromium com uma página mínima: dois Enter, dois envios).

- `PassoDoAplicativo` (`features/conta/SegundoFator.tsx`): a segunda confirmação recebe `422` (já ligado), e `aoMudarSituacao` volta ao começo da seção. A lista de códigos de recuperação some, com o fator ligado, e eles não voltam.
- `EtapaDoCodigo` (`features/sessao/FormularioEntrar.tsx`): o mesmo código vai duas vezes à API.
- O passo que só pede a senha (ligar) tem a mesma forma; sem teste.

Testes que falham: `SegundoFator_EnterDuasVezesNoCodigo_EnviaUmaVezEOsCodigosFicam` e `EtapaDoCodigo_EnterDuasVezes_EnviaUmaVez`.

## Limite do jsdom

Depois de uma recusa do servidor num campo, o Enter do user-event não dispara o `change` que o navegador dispara antes de enviar, e o formulário fica inválido. Os testes de teclado reenviam pelo botão (Tab e Enter). O Enter no campo depois da recusa está coberto no E2E (etapa do QR).

## Rodada 2

Parecer: aprovado. O envio repetido foi corrigido (`shared/ui/useEnvioUnico.ts`), e os dois testes que falhavam passam sem edição.

Acrescentados: reenvio depois de `429`, de falha de rede e de desafio vencido (etapa do código), e depois de `429` e falha de rede (gerar códigos e trocar senha), para a trava não ficar presa.
