import { ComboBox, FieldError, Input, ListBox, ListBoxItem, Popover, Text, TextField } from 'react-aria-components'
import { contem } from '@/shared/format/texto'
import { estiloEntrada } from '@/shared/ui/CampoTexto'
import { Rotulo } from '@/shared/ui/Rotulo'

/** O limite da etiqueta do cliente (RF-CLI-07); a API confere de novo (F18-03). */
const MAXIMO = 30

interface Props {
    valor: string
    aoMudar: (valor: string) => void
    /** Etiquetas em uso na empresa; `null` sem `cliente.ver`: o campo vira texto simples, sem sugestões (F18-62). */
    sugestoes: string[] | null
    descricao: string
    /**
     * Etiqueta vazia ao enviar, ou erro da API em `etiqueta`: o da prévia do alvo, e o do envio até a etiqueta mudar
     * (quem usa o campo limpa o do envio no `aoMudar`, como o `validationErrors` faz nos outros campos).
     */
    erro?: string
}

/**
 * A etiqueta do alvo da recorrência (F18-60): uma só, digitada ou escolhida entre as em uso. Aceita etiqueta que
 * nenhum cliente tem (pergunta 3 do F18). Sem `name`: o valor vai pelo estado do formulário e o erro pela prop, para o
 * erro do envio e o da prévia saírem no mesmo lugar.
 */
export function CampoEtiquetaAlvo({ valor, aoMudar, sugestoes, descricao, erro }: Props) {
    // `aria`: o erro marca o campo sem travar o envio que o corrige; o vazio o formulário confere. A descrição e o erro
    // ficam no `aria-describedby` do campo pelos slots do react-aria, no ComboBox e no TextField.
    const comum = {
        isRequired: true,
        isInvalid: Boolean(erro),
        validationBehavior: 'aria' as const,
        className: 'flex flex-col gap-1',
    }
    const rodape = (
        <>
            <Text slot="description" className="text-xs text-suave">
                {descricao}
            </Text>
            <FieldError className="text-sm text-vermelho">{erro}</FieldError>
        </>
    )
    if (sugestoes === null)
        return (
            <TextField {...comum} value={valor} onChange={aoMudar} maxLength={MAXIMO}>
                <Rotulo texto="Etiqueta" obrigatorio />
                <Input className={estiloEntrada} />
                {rodape}
            </TextField>
        )
    return (
        <ComboBox
            {...comum}
            allowsCustomValue
            inputValue={valor}
            onInputChange={aoMudar}
            defaultItems={sugestoes.map((e) => ({ id: e }))}
            defaultFilter={(texto, digitado) => contem(texto, digitado)}
            menuTrigger="focus"
        >
            <Rotulo texto="Etiqueta" obrigatorio />
            <Input maxLength={MAXIMO} className={estiloEntrada} />
            {rodape}
            <Popover className="max-h-72 min-w-[--trigger-width] overflow-y-auto rounded-couro border border-linha bg-superficie p-1 shadow-lg">
                <ListBox<{ id: string }> className="outline-none">
                    {(item) => (
                        <ListBoxItem
                            id={item.id}
                            textValue={item.id}
                            className="cursor-default rounded-couro px-3 py-2 text-sm outline-none data-[focused]:bg-trilho data-[selected]:font-semibold"
                        >
                            {item.id}
                        </ListBoxItem>
                    )}
                </ListBox>
            </Popover>
        </ComboBox>
    )
}
