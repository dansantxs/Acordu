#!/usr/bin/env bash
# Testes da divisão da suíte funcional em lotes (#409). Rodar: bash scripts/testes-funcionais.test.sh
set -euo pipefail
aqui="$(cd "$(dirname "$0")" && pwd)"
script="$aqui/testes-funcionais.sh"
falhas=0
igual() {
    if [[ "$2" == "$3" ]]; then echo "ok   $1"; else echo "FALHOU $1: esperado '$2', veio '$3'"; falhas=$((falhas + 1)); fi
}

p=Acordu.Api.FunctionalTests
lista="$(
    for i in 1 2 3 4 5; do echo "$p.GrandeTests.Metodo$i"; done
    for i in 1 2 3; do echo "$p.MediaTests.Metodo(valor: $i, texto: \"a.b (c)\")"; done
    echo "$p.Pasta.OutraTests.Um"
    echo "$p.Pasta.OutraTests.Dois"
    echo "$p.PequenaTests.Um"
)"
divisao="$(bash "$script" --dividir 3 <<< "$lista")"

igual "da maior para a menor, em vai e volta; parâmetro com ponto e parêntese não vira classe" \
    "1 5 $p.GrandeTests/2 3 $p.MediaTests/3 2 $p.Pasta.OutraTests/3 1 $p.PequenaTests" "$(paste -sd/ - <<< "$divisao")"
igual "a ordem da lista não muda a divisão" "$divisao" "$(tac <<< "$lista" | bash "$script" --dividir 3)"
igual "um lote só leva tudo" "1" "$(bash "$script" --dividir 1 <<< "$lista" | cut -d' ' -f1 | sort -u)"

for total in 1 2 3 4 7; do
    d="$(bash "$script" --dividir "$total" <<< "$lista")"
    igual "com $total lote(s), cada classe em um só e nenhum teste de fora" "4 11" \
        "$(cut -d' ' -f3 <<< "$d" | sort -u | wc -l | tr -d ' ') $(awk '{ s += $2 } END { print s }' <<< "$d")"
done

# O lote inteiro com um dotnet falso: DOTNET_EXECUTA é quantos testes ele diz ter executado.
pasta="$(mktemp -d)"
trap 'rm -rf "$pasta"' EXIT
mkdir "$pasta/bin"
cat > "$pasta/bin/dotnet" <<'SH'
#!/usr/bin/env bash
if [[ " $* " == *" --list-tests "* ]]; then echo "The following Tests are available:"; sed 's/^/    /' lista.txt; exit 0; fi
mkdir -p TestResults
for a in "$@"; do [[ "$a" == trx\;LogFileName=* ]] && trx="${a#*=}"; [[ "$a" == FullyQualifiedName* ]] && echo "$a" > filtro.txt; done
echo "<Counters total=\"$DOTNET_EXECUTA\" executed=\"0\" />" > "TestResults/$trx"
exit "${DOTNET_CODIGO:-0}"
SH
chmod +x "$pasta/bin/dotnet"
printf '%s\n' "$lista" > "$pasta/lista.txt"
roda() { (cd "$pasta" && PATH="$pasta/bin:$PATH" DOTNET_EXECUTA="$1" DOTNET_CODIGO="$2" bash "$script" "$3" "$4" > saida.txt 2>&1); echo $?; }

igual "lote que executou tudo passa" 0 "$(roda 3 0 3 3)"
igual "o filtro traz só as classes do lote" "FullyQualifiedName~$p.Pasta.OutraTests.|FullyQualifiedName~$p.PequenaTests." "$(cat "$pasta/filtro.txt")"
igual "teste a menos que a lista falha" 1 "$(roda 2 0 3 3)"
igual "teste que falhou derruba o lote" 1 "$(roda 3 1 3 3)"
igual "lote sem classe falha" 1 "$(roda 0 0 6 6)"
igual "lote maior que o total é recusado" 2 "$(roda 3 0 4 3)"
printf '%s\n' "$lista" "Nome livre do teste" > "$pasta/lista.txt"
igual "teste com nome livre falha, em vez de ficar de fora" 1 "$(roda 3 0 3 3)"
printf '%s\n' "$lista" "Acordu.Api.Outro.XTests.Um" > "$pasta/lista.txt"
igual "teste em outro namespace falha" 1 "$(roda 3 0 3 3)"
: > "$pasta/lista.txt"
igual "lista vazia falha" 1 "$(roda 0 0 1 3)"

[[ $falhas -eq 0 ]] || { echo "$falhas falha(s)"; exit 1; }
