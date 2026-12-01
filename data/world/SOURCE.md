# Source of data/world

- Routes by callsign and airports: [vradarserver/standing-data](https://github.com/vradarserver/standing-data),
  **CC0 1.0** (public domain). Copy from 2026-11-01.
- Generated with `python -I tools/data-gen/build_world.py <folder> <date>`.
- `tools/data-gen/clean_routes.py` removes code-share numbers inside the USA and Canada.
- Airline callsigns only (3-letter ICAO + number), with all their airports in ICAO and with coordinates.
- 625,774 routes, 3,790 airports.
- Airlines that no longer fly: `defunct-airlines.csv` (ICAO,Name,Ended,Wikidata,Reason), generated on 2026-11-30 with
  `python -I tools/data-gen/build_defunct_airlines.py` from [Wikidata](https://www.wikidata.org) (**CC0**: ICAO airline
  designator P230 with dissolution P576 or end of the code P582) checked against the three-letter designators assigned
  today in FAA JO 7340.2, chapter 3 section 3 (US public domain). A code reassigned to another airline is never listed.
  709 codes.
