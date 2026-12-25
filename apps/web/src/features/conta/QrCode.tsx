import { encode } from 'uqr'

/**
 * O QR da ativação (D8 do F20), desenhado como `<svg>` do React: sem `<style>`, `data:` nem serviço externo, então a CSP
 * não muda. Preto no branco nos dois temas: é o que a câmera lê. Carregado sob demanda (`SegundoFator`): é o único lugar
 * que importa o `uqr`.
 */
export default function QrCode({ uri, nome }: { uri: string; nome: string }) {
    const { data, size } = encode(uri, { ecc: 'M', border: 4 })
    const caminho = data.flatMap((linha, y) => linha.map((escuro, x) => (escuro ? `M${x} ${y}h1v1h-1z` : ''))).join('')
    return (
        <svg
            role="img"
            aria-label={nome}
            viewBox={`0 0 ${size} ${size}`}
            shapeRendering="crispEdges"
            className="aspect-square w-56 max-w-full rounded-couro border border-linha"
        >
            <path fill="#fff" d={`M0 0h${size}v${size}H0z`} />
            <path fill="#000" d={caminho} />
        </svg>
    )
}
