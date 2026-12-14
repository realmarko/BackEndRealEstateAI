# Vialidades principales y secundarias import

Populates `road_network_segments` (`name`, `classification`, `path`) — the data behind
`GeomarketingController.GetRoads` (`GET /api/geomarketing/roads`), the "Vialidades principales y
secundarias" map layer (`map-view.component.ts`). Replaces what used to be a live Overpass
(OpenStreetMap) query at request time — the 3 free public Overpass mirrors proved too unreliable
(independent 502s/429s/backend errors observed from all 3 at once, 2026-12-14) for a layer users
toggle on directly. This import reads from an internal, indexed table instead, same pattern as
`../ageb-boundaries/`.

Does **not** touch `IRoadNetworkService`'s other two methods (`FindMajorRoadsNearbyAsync`,
`FindTransitNearbyAsync`) — those back the single-property "nearest road"/"nearest transit"
lookups (`ViabilityAnalysisService`, `ResidentialAnalysisService`, `AppreciationPotentialService`,
`OportunidadSignalCalculator`) and still hit Overpass live. Only the whole-viewport
`FindMajorAndSecondaryRoadsInBoundsAsync` method was removed, since this import replaces it.

## Source

INEGI's Marco Geoestadístico (same product, same ZIP, as `../ageb-boundaries/`):
https://www.inegi.org.mx/app/biblioteca/ficha.html?upc=889463807469 — direct files
`21_puebla.zip` (~152 MB), `29_tlaxcala.zip` (~53 MB), `22_queretaro.zip` (~63 MB). Each ZIP's
`conjunto_de_datos/<code>e.*` is the "Ejes de vialidad" (street-centerline) layer — a different
shapefile from the same bundle `../ageb-boundaries/` already pulls `<code>a.shp` from.

Fields used (per `catalogos/contenido.txt`): `NOMVIAL` (road name) and `TIPOVIAL` (road-name
classification: Avenida, Calle, Privada, Boulevard, Carretera, Circuito, ...).

**Important caveat**: `TIPOVIAL` is a naming-convention classification (what the street is
literally called), not a traffic-importance hierarchy like OSM's `highway=primary/secondary`
(which OSM mappers assign from actual road significance). It's a reasonable visual proxy — in
Mexican urban naming, "Avenida"/"Calzada"/"Boulevard" usually are the wider/major streets — but
not a guarantee: a developer can name an internal fraccionamiento street "Boulevard" for
marketing. Good enough for a reference layer; don't treat it as equivalent to OSM's classification.

`convert.js` keeps only:
- **"Avenida/carretera principal"**: Avenida, Calzada, Boulevard, Carretera, Autopista,
  Periférico, Viaducto, Eje Vial.
- **"Avenida secundaria"**: Circuito, Circunvalación.

Everything else (Calle, Privada, Andador, Callejón, Cerrada, Peatonal, Retorno, Pasaje, Diagonal,
Prolongación, Continuación, Ampliación, Corredor) is skipped — INEGI's name for every ordinary
street, hundreds of thousands of segments nationwide, not what "principales y secundarias" means
here. No `AMBITO` (Urbana/Rural) filter — `Carretera` instances are themselves usually rural/
inter-city, which is exactly the kind of segment worth keeping in this layer.

Same reprojection (Lambert Conformal Conic, ITRF2008/GRS80 → WGS84) as `../ageb-boundaries/`.

## Regenerating `import.<code>.sql` from a fresh download

Raw shapefiles aren't checked in (see `../.gitignore`) — only the derived `import*.sql` files are.

1. Download `<code>_<name>.zip` from the URL above; extract
   `conjunto_de_datos/<code>e.cpg/.dbf/.prj/.shp/.shx` into this directory.
2. `npm install` (installs `shapefile` + `proj4`, same as `../ageb-boundaries/`).
3. `node convert.js <code>` (e.g. `node convert.js 22` for Querétaro; defaults to `21`/Puebla,
   which writes plain `import.sql` instead of `import.21.sql` — same convention as
   `../ageb-boundaries/convert.js`). Logs how many segments were read, kept, and skipped per
   `TIPOVIAL`.

## Running the import

Requires the `AddRoadNetworkSegments` migration to already be applied.

```bash
psql -U <user> -h <host> -d <db> -f import.22.sql
```

(If `psql` isn't available, `../apply-sql/` is a tiny `dotnet run -- <path-to-sql-file>` helper
that resolves the same connection string `src/RealEstate.Api` itself uses — appsettings + user
secrets + env vars — so the DB password never needs to be typed or hardcoded.)

**Not idempotent on content changes** — unlike `ageb_populations` (upserts on `cvegeo`),
`road_network_segments` has no natural unique key per segment (INEGI's own `CVEVIAL`+`CVESEG`
isn't unique across states, and a `MultiLineString` feature is split into several rows here). Each
run just `INSERT`s. Re-running the same state's import twice duplicates its rows — if you need to
reload a state, `DELETE FROM road_network_segments WHERE ...` (by name prefix or a spatial filter)
first, or truncate the whole table and re-run every state's import.

## States imported so far

Puebla (`21`), Tlaxcala (`29`), Querétaro (`22`) — matching the 3 states `../ageb-boundaries/` and
the rest of the app already cover. A viewport over any other state returns an empty list from
`/api/geomarketing/roads`, same coverage gap the AGEB/appreciation layers already have.
