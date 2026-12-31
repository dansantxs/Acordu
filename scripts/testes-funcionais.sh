#!/usr/bin/env bash
# Roda um lote da suíte funcional (Acordu.Api.FunctionalTests), que sozinha ocupava quase todo o tempo da CI (#409).
# A CI roda os lotes em paralelo, um por job. Os lotes saem da lista de testes do próprio projeto: classe nova entra
# sozinha. No fim, confere que o lote executou tantos testes quantos a lista tem para ele.
#
# Uso: scripts/testes-funcionais.sh <lote> <total de lotes>     (de 1 a total; o projeto já compilado em Release)
#      scripts/testes-funcionais.sh --dividir <total de lotes>  (lista de testes na entrada; imprime "lote testes classe")
set -euo pipefail

projeto=tests/Acordu.Api.FunctionalTests
prefixo=Acordu.Api.FunctionalTests.
resultados=TestResults

inteiro() { [[ "$1" =~ ^[1-9][0-9]*$ ]] || { echo "Informe um inteiro a partir de 1: '$1'" >&2; exit 2; }; }

# Classes da maior para a menor (empate pelo nome), em vai e volta pelos lotes (1 2 3 3 2 1), para ficarem parecidos.
dividir() {
    LC_ALL=C sed -E 's/\(.*//; s/\.[^.]+$//' | LC_ALL=C sort | uniq -c | LC_ALL=C sort -k1,1nr -k2,2 |
        awk -v t="$1" '{ p = (NR - 1) % (2 * t); print (p < t ? p + 1 : 2 * t - p), $1, $2 }'
}

if [[ "${1:-}" == --dividir ]]; then
    inteiro "${2:-}"
    dividir "$2"
    exit 0
fi

lote="${1:-}"
total="${2:-}"
inteiro "$lote"
inteiro "$total"
[[ "$lote" -le "$total" ]] || { echo "Lote $lote de $total não existe." >&2; exit 2; }

# Nome por linha, com recuo; o resto da saída é cabeçalho.
saida="$(dotnet test "$projeto" --configuration Release --no-build --list-tests)" || { echo "$saida" >&2; exit 1; }
testes="$(grep -F "    $prefixo" <<< "$saida" | sed -E 's/^ +//')" || {
    echo "::error::Nenhum teste funcional listado."
    exit 1
}
# Nome livre (DisplayName) ou outro namespace não cabe na divisão por classe: falha, em vez de ficar de fora.
if fora="$(grep -E '^    ' <<< "$saida" | grep -vF "    $prefixo")"; then
    echo "::error::Teste fora de $prefixo* na lista: $(head -1 <<< "$fora" | sed -E 's/^ +//')"
    exit 1
fi
divisao="$(dividir "$total" <<< "$testes")"
esperados="$(awk -v l="$lote" '$1 == l { s += $2 } END { print s + 0 }' <<< "$divisao")"
filtro="$(awk -v l="$lote" '$1 == l { printf "%sFullyQualifiedName~%s.", (n++ ? "|" : ""), $3 }' <<< "$divisao")"
[[ -n "$filtro" ]] || { echo "::error::Lote $lote de $total sem nenhuma classe."; exit 1; }
echo "Lote $lote de $total: $esperados de $(wc -l <<< "$testes") testes, em $(awk -v l="$lote" '$1 == l' <<< "$divisao" | wc -l) classes."

trx="funcionais-$lote-de-$total.trx"
rm -f "$resultados/$trx"
codigo=0
dotnet test "$projeto" --configuration Release --no-build --filter "$filtro" \
    --logger "trx;LogFileName=$trx" --results-directory "$resultados" || codigo=$?

# Teste que a lista não mostra, ou que o filtro perde, não pode sumir em silêncio.
executados="$(grep -oE '<Counters total="[0-9]+"' "$resultados/$trx" | grep -oE '[0-9]+' || echo 0)"
if [[ "$executados" != "$esperados" ]]; then
    echo "::error::Lote $lote de $total executou $executados testes; a lista tem $esperados."
    exit 1
fi
exit "$codigo"
