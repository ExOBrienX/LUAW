#!/bin/bash
# Corre varios escenarios del Headless en paralelo y resume cada corrida en una línea (rama experimental 0.9.8).
# Uso (Git Bash, desde la raíz del repo):
#   tools/headless-batch.sh "kmia-busy lemd-busy" "1 2 3" "nuevo=" "antes=--turn"
#   - escenarios separados por espacio ("auto" = todos los que usan reparto automático, "busy" = todos los *-busy)
#   - semillas separadas por espacio
#   - una o más variantes "nombre=argumentos extra"
# Variables: JOBS (paralelos, por defecto núcleos - 2), SPEED (por defecto 500), OUT (carpeta de resultados).
set -u
cd "$(dirname "$0")/.."
SCEN="${1:-auto}"
SEEDS="${2:-1 2 3}"
shift 2 2>/dev/null || shift $#
VARIANTS=("$@")
[ ${#VARIANTS[@]} -eq 0 ] && VARIANTS=("actual=")
JOBS="${JOBS:-$(( $(nproc) - 2 ))}"
SPEED="${SPEED:-500}"
OUT="${OUT:-$(mktemp -d)}"
EXE=tools/SimATC.Headless/bin/Release/net10.0/SimATC.Headless.exe
DIR=tools/SimATC.Headless/Scenarios

dotnet build tools/SimATC.Headless -c Release 2>&1 | grep -E " error |rror\(s\)" && exit 1

case "$SCEN" in
  auto) SCEN=$(cd $DIR && grep -l '"runways": \["auto"\]' *.json | sed 's/.json//' | tr '\n' ' ') ;;
  busy) SCEN=$(cd $DIR && ls *-busy*.json | sed 's/.json//' | tr '\n' ' ') ;;
esac

# Una línea por corrida: escenario, semilla, variante y las métricas principales.
run_one() {
  local sc=$1 seed=$2 name=$3 extra=$4
  # Cada corrida en su propia carpeta: el Headless escribe headless-<escenario>.json en la carpeta actual.
  local work="$OUT/$sc-$seed-$name"
  mkdir -p "$work"
  local r
  r=$(cd "$work" && "$OLDPWD/$EXE" --scenario "$sc" --speed "$SPEED" --seed "$seed" $extra 2>&1)
  printf '%-18s s%-2s %-10s dep=%-4s land=%-4s ga=%-3s hold=%-3s blk=%-3s los=%-3s p90=%-5s %s | %s\n' \
    "$sc" "$seed" "$name" \
    "$(echo "$r" | grep -oE '[0-9]+ despegaron' | grep -oE '^[0-9]+')" \
    "$(echo "$r" | grep -oE '[0-9]+ aterrizaron' | grep -oE '^[0-9]+')" \
    "$(echo "$r" | grep -oE '[0-9]+ motor y al aire' | grep -oE '^[0-9]+')" \
    "$(echo "$r" | grep -oE '[0-9]+ esperas' | grep -oE '^[0-9]+')" \
    "$(echo "$r" | grep -oE '[0-9]+ sin resolver' | grep -oE '^[0-9]+')" \
    "$(echo "$r" | grep -oE '< 45 m\): [0-9]+' | grep -oE '[0-9]+$')" \
    "$(echo "$r" | grep -oE 'p90 [0-9,]+ min' | sed -E 's/p90 ([0-9,]+) min/\1/')" \
    "$(echo "$r" | grep -oE 'RESULTADO: .*' | sed 's/RESULTADO: //')" \
    "$(echo "$r" | grep -oE 'reparto: [^(]*' | head -1 | sed -E 's/reparto: [^:]*: //')" > "$work/line.txt"
}
export -f run_one
export OUT EXE SPEED

for sc in $SCEN; do for seed in $SEEDS; do for v in "${VARIANTS[@]}"; do
  printf '%s\t%s\t%s\t%s\n' "$sc" "$seed" "${v%%=*}" "${v#*=}"
done; done; done | xargs -P "$JOBS" -d '\n' -I{} bash -c 'IFS=$'"'"'\t'"'"' read -r a b c d <<< "{}"; run_one "$a" "$b" "$c" "$d"'

cat "$OUT"/*/line.txt | sort
echo "Resultados en $OUT"
