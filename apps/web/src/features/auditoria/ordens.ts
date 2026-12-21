/**
 * Colunas ordenáveis da tabela da auditoria e o campo de `ordem` na API (design do F19, §1.2): Quando. Num arquivo só
 * dele porque o `validateSearch` da rota o lê, e a rota fica na entrada do app (o `consultas.ts` iria junto).
 */
export const ORDENS_AUDITORIA = { ocorridoEm: 'ocorridoEm' } as const
