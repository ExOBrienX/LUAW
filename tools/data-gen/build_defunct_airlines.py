"""Arma data/world/defunct-airlines.csv: códigos OACI de aerolíneas que ya no vuelan (ADR-188).

Dos fuentes públicas:
- Wikidata (CC0): P230 "ICAO airline designator", con la disolución de la aerolínea (P576) o el fin del uso del código
  (calificador P582). Un código "terminó" si TODAS las aerolíneas que lo tienen ahí están disueltas o dejaron de usarlo.
- FAA JO 7340.2 (Contractions), cap. 3 secc. 3, los designadores de tres letras asignados hoy (dominio público de EE. UU.).

Un código queda como cerrado solo si terminó en Wikidata y además:
- "unassigned": la FAA ya no lo tiene asignado a nadie; o
- "same-airline": la FAA todavía lo tiene a nombre de esa misma aerolínea (OACI tarda en retirar códigos) y terminó hace
  más de MIN_YEARS años y después de ADSB_FROM (la base de rutas es de ADS-B: si terminó antes, sus rutas son de otra
  aerolínea con el mismo nombre o el código siguió en uso, como PDT de Piedmont).
Si la FAA lo tiene a nombre de otra aerolínea (código reasignado: AYN FlyArystan, AZV Azur Air, JEC JetSMART Colombia), sigue
activo. El error posible es dejar una vieja, nunca sacar una activa.

Uso: python -I tools/data-gen/build_defunct_airlines.py [--check data/world/routes.csv.gz] [salida.csv]
"""
import csv
import datetime
import gzip
import html
import json
import os
import re
import sys
import urllib.parse
import urllib.request
from collections import Counter, defaultdict

WIKIDATA = "https://query.wikidata.org/sparql"
FAA = "https://www.faa.gov/air_traffic/publications/atpubs/cnt_html/chap3_section_3.html"
AGENT = "LUAW-data-gen/1.0 (open source flight simulator tool)"
MIN_YEARS = 2
ADSB_FROM = "2012-01-01"
QUERY = """
SELECT ?item ?itemLabel ?code ?dissolved ?codeEnd WHERE {
  ?item p:P230 ?st .
  ?st ps:P230 ?code .
  OPTIONAL { ?st pq:P582 ?codeEnd }
  OPTIONAL { ?item wdt:P576 ?dissolved }
  SERVICE wikibase:label { bd:serviceParam wikibase:language "en". }
}
"""
# Palabras que no distinguen una aerolínea de otra al comparar nombres.
GENERIC = {"AIR", "AIRLINE", "AIRLINES", "AIRWAYS", "AVIATION", "INC", "LTD", "LIMITED", "GMBH", "SA", "SAS", "S", "A", "P",
           "AG", "AB", "AS", "ASA", "PLC", "LLC", "CO", "CORP", "COMPANY", "THE", "OF", "DE", "DEL", "LA", "LINHAS", "AEREAS",
           "LINEAS", "TRANSPORT", "TRANSPORTES", "INTERNATIONAL", "AIRLIFT", "CARGO", "EXPRESS", "D", "B", "DBA"}


def get(url, accept):
    req = urllib.request.Request(url, headers={"User-Agent": AGENT, "Accept": accept})
    with urllib.request.urlopen(req, timeout=180) as r:
        return r.read().decode("utf-8", errors="replace")


def words(name):
    return {w for w in re.sub(r"[^A-Z0-9 ]", " ", name.upper()).split() if w not in GENERIC and len(w) > 1}


def wikidata(today):
    data = json.loads(get(WIKIDATA + "?" + urllib.parse.urlencode({"query": QUERY, "format": "json"}),
                          "application/sparql-results+json"))
    holders = defaultdict(dict)
    names = {}
    for b in data["results"]["bindings"]:
        code = b["code"]["value"].strip().upper()
        if not re.fullmatch(r"[A-Z]{3}", code):
            continue
        item = b["item"]["value"].rsplit("/", 1)[-1]
        names[item] = b.get("itemLabel", {}).get("value", "")
        ends = [b[k]["value"][:10] for k in ("dissolved", "codeEnd") if k in b and b[k]["value"][:1] in "12"]
        end = min(ends) if ends else None
        if end is not None and end > today:
            end = None  # un fin previsto todavía no cierra nada
        prev = holders[code].get(item, "unset")
        holders[code][item] = None if prev is None or end is None else (end if prev == "unset" else max(prev, end))
    ended = {}
    for code, items in holders.items():
        if items and all(e is not None for e in items.values()):
            item, end = max(items.items(), key=lambda kv: kv[1])
            ended[code] = (names.get(item, ""), end, item, [names.get(i, "") for i in items])
    return ended


def faa():
    text = get(FAA, "text/html")
    assigned = {}
    for row in re.findall(r"<tr[^>]*>(.*?)</tr>", text, re.S):
        cells = [html.unescape(re.sub(r"<[^>]+>", "", c)).strip() for c in re.findall(r"<t[dh][^>]*>(.*?)</t[dh]>", row, re.S)]
        if len(cells) >= 2 and re.fullmatch(r"[A-Z]{3}", cells[0]):
            assigned[cells[0]] = cells[1]
    if len(assigned) < 3000:
        raise SystemExit(f"La tabla de la FAA vino incompleta ({len(assigned)} códigos): no se genera nada.")
    return assigned


def main():
    args = sys.argv[1:]
    check = None
    if "--check" in args:
        i = args.index("--check")
        check = args[i + 1]
        del args[i:i + 2]
    out = args[0] if args else os.path.join(os.path.dirname(__file__), "..", "..", "data", "world", "defunct-airlines.csv")
    today = datetime.date.today()
    limit = (today - datetime.timedelta(days=365 * MIN_YEARS)).isoformat()
    ended = wikidata(today.isoformat())
    assigned = faa()

    rows = []
    for code, (name, end, item, all_names) in sorted(ended.items()):
        holder = assigned.get(code)
        if holder is None:
            rows.append((code, name, end, item, "unassigned"))
        elif ADSB_FROM <= end <= limit and any(words(n) and words(n) <= words(holder) for n in all_names):
            rows.append((code, name, end, item, "same-airline"))
    with open(out, "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["ICAO", "Name", "Ended", "Wikidata", "Reason"])
        w.writerows(rows)
    print(f"Wikidata: {len(ended)} códigos terminados; FAA: {len(assigned)} asignados; cerrados: {len(rows)} -> {out} ({today})")

    if check:
        legs = Counter()
        with gzip.open(check, "rt", encoding="utf-8") as f:
            next(f)
            for line in f:
                legs[line[:3]] += 1
        print("Cerrados con rutas en la base (para revisar):")
        for n, code, name, end, reason in sorted(((legs[r[0]], r[0], r[1], r[2], r[4]) for r in rows if legs[r[0]]), reverse=True)[:70]:
            print(f"  {code} {n:6}  {end}  {reason:12}  {name}")
        kept = sorted(((legs[c], c, v[0], v[1], assigned[c]) for c, v in ended.items() if c in assigned and legs[c]
                       and c not in {r[0] for r in rows}), reverse=True)[:40]
        print("Terminados en Wikidata pero siguen (la FAA los asigna):")
        for n, code, name, end, holder in kept:
            print(f"  {code} {n:6}  {end}  {name}  ->  FAA: {holder[:60]}")


if __name__ == "__main__":
    main()
