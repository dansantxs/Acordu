import { createHmac } from 'node:crypto'

/** O código do aplicativo autenticador (RFC 6238: SHA-1, 6 dígitos, 30 s) para a chave em base32 e o passo dados. */
export function codigoDoAplicativo(chave: string, passo: number): string {
    const bits = [...chave]
        .map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0'))
        .join('')
    const segredo = Buffer.from((bits.match(/.{8}/g) ?? []).map((b) => parseInt(b, 2)))
    const contador = Buffer.alloc(8)
    contador.writeBigUInt64BE(BigInt(passo))
    const hmac = createHmac('sha1', segredo).update(contador).digest()
    const inicio = hmac[19]! & 15
    return String((hmac.readUInt32BE(inicio) & 0x7fffffff) % 1_000_000).padStart(6, '0')
}
