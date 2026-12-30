# F22a — notas do testador

30/12/2026. Só o que não se lê nos testes.

- **R1, rotas fora da varredura.** Conferido no código: detalhes de contrato (e extrato do portal), projeto, recorrência, apontamento e categoria só leem nome de equipe ou de cliente; o SSE leva tipo e Id; a agenda, nomes da equipe; a área de operação, a criadora da empresa. O item da triagem mostra o remetente do próprio e-mail, que fica de propósito (F22-35).
- **Demonstração (vizinho do R6).** `EmpresaDeDemonstracao.IndicarAsync` e a semeadura criam vínculo de equipe sem convite aceito. Uma conta que foi contato anonimizado na demonstração e depois é indicada como equipe dela teria, na trilha e no feed, as ações de equipe com o rótulo, porque o último convite aceito é o do portal. Só na demonstração; sem teste.
- **`DesempenhoNomeDeAutorTests`** não foi rodado aqui (roda à mão).
