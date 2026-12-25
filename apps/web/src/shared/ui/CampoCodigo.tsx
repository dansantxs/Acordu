import { useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import { BotaoTexto } from './Botao'
import { CampoTexto } from './CampoTexto'

/**
 * Código do segundo fator (F20g; design do F20, §1.2 "Front"): os 6 dígitos do aplicativo autenticador ou, pelo botão, um
 * código de recuperação. No `FormData` do formulário, o campo é `codigo`, o nome da API. `soAplicativo`: a confirmação da
 * ativação não aceita código de recuperação. Trocar o tipo esvazia o campo e leva o foco a ele; `aoTrocar` serve para o
 * formulário limpar a recusa do código anterior. O formato quem confere é a API, sem contar para o bloqueio (F20-59).
 */
export function CampoCodigo({
    descricao,
    soAplicativo = false,
    autoFocus,
    aoTrocar,
}: {
    descricao?: string
    soAplicativo?: boolean
    autoFocus?: boolean
    aoTrocar?: () => void
}) {
    const [recuperacao, setRecuperacao] = useState(false)
    const [valor, setValor] = useState('')
    const entrada = useRef<HTMLInputElement>(null)
    return (
        <div className="flex flex-col items-start gap-2">
            <CampoTexto
                name="codigo"
                rotulo={recuperacao ? 'Código de recuperação' : 'Código do aplicativo autenticador'}
                descricao={
                    recuperacao
                        ? 'Um dos códigos que você guardou ao ligar o segundo fator. Cada um vale uma vez.'
                        : descricao
                }
                autoComplete={recuperacao ? 'off' : 'one-time-code'}
                inputMode={recuperacao ? undefined : 'numeric'}
                autoCorrect="off"
                spellCheck="false"
                className="w-full"
                value={valor}
                onChange={setValor}
                refEntrada={entrada}
                autoFocus={autoFocus}
                isRequired
            />
            {!soAplicativo && (
                <BotaoTexto
                    onPress={() => {
                        // O rótulo novo já está no campo quando o foco chega: o leitor de tela lê o que ele pede agora.
                        flushSync(() => {
                            setRecuperacao(!recuperacao)
                            setValor('')
                            aoTrocar?.()
                        })
                        entrada.current?.focus()
                    }}
                    className="text-sm text-acento-texto underline-offset-4 hover:underline"
                >
                    {recuperacao ? 'Usar o código do aplicativo' : 'Usar um código de recuperação'}
                </BotaoTexto>
            )}
        </div>
    )
}
