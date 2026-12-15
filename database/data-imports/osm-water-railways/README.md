# Water bodies + railways import (OpenStreetMap)

Populates `water_features` (rivers/canals/streams/drains, LineString), `water_bodies` (lakes/
reservoirs/wetlands, Polygon/MultiPolygon) and `railway_segments` (rail/light_rail/narrow_gauge,
LineString) — the data behind the CONAGUA-buffer and derecho-de-vía deal-breaker checks planned
for `ViabilityAnalysisService` (see `docs/gemini-code-1797282605652.md`).

The EF entities (`WaterFeature`, `WaterBody`, `RailwaySegment`) and migration
(`AddWaterAndRailwayLayers`) now exist and match this script's schema exactly — but **nothing
reads them yet**: no check in `ViabilityAnalysisService` queries these tables. That's a separate,
later step (new `ST_DWithin`/`ST_Intersects` checks feeding `hardBlockers`/`sizeDisqualifiers`,
same mechanism the flood-risk/legal-issue checks already use there).

## Why not Overpass (live OpenStreetMap queries)

`../vialidades-principales/README.md` already explains why the live road-network layer moved off
Overpass (`OverpassRoadNetworkService`) — the 3 free public mirrors proved unreliable under this
project's own traffic. Checked again live on 2026-12-14 while building this import:
`overpass-api.de` returned **"Your queries are permanently banned... install your own Overpass API
or use a commercial service"**, `overpass.kumi.systems` returned an internal server error (its own
database file missing), and `overpass.openstreetmap.fr` returned 403. None of the 3 mirrors were
usable at all, not just slow/flaky — confirming this has to be a static import, the same as the
road layer, not a live per-request lookup.

## Source

[Geofabrik](https://download.geofabrik.de/north-america/mexico.html)'s free Shapefile export of
all of Mexico (OpenStreetMap data, ODbL license): `mexico-latest-free.shp.zip` (~1.3 GB
compressed). Geofabrik does **not** publish a per-state extract for Mexico — only the whole
country — unlike INEGI's Marco Geoestadístico (`../ageb-boundaries/`, `../vialidades-principales/`)
which ships one ZIP per state. Only 3 of the zip's many layers are used here:

- `gis_osm_waterways_free_1.*` — rivers/canals/streams/drains (`fclass`: river, canal, stream,
  drain). LineStrings.
- `gis_osm_water_a_free_1.*` — water body polygons (`fclass`: water, reservoir, riverbank,
  wetland*, glacier, dock).
- `gis_osm_railways_free_1.*` — all rail-like infrastructure, filtered at import time to
  `fclass` in (`rail`, `light_rail`, `narrow_gauge`) only. Geofabrik's raw file also includes
  `subway`, `monorail`, `tram`, `funicular`, `miniature_railway` — urban transit infrastructure,
  not the derecho-de-vía hazard this layer exists to flag (confirmed in the raw, unclipped
  national file: 1,318 `subway` + 167 `light_rail` + a handful of others nationwide, almost all of
  it Mexico City's Metro/Metrobús/Tren Ligero, which has nothing to do with a rural lot's railway
  setback).

Already WGS84 (EPSG:4326) per each layer's own `.cpg`/`.prj` — unlike the INEGI imports elsewhere
in this folder, **no reprojection of the OSM geometry itself is needed**. The `.dbf`s are UTF-8
(their `.cpg` says so); `shapefile.open(...)` needs `{ encoding: "utf-8" }` passed explicitly —
its own default produced mojibake on accented names (confirmed on "Río Atoyac" round-tripping as
"RÃ­o Atoyac" without it).

## Clipping to Puebla/Tlaxcala/Querétaro

The whole-Mexico file is only locally present (`.gitignore`d, same convention as every other
folder here) — never committed. `convert.js` keeps only features that fall inside this project's
own `../municipal-boundaries/<prefix>mun.shp` municipio polygons (21=Puebla, 22=Querétaro,
29=Tlaxcala) — **not** a bounding-box filter. A rectangular lat/lng box covering these 3 states
also covers Mexico City, the State of Mexico, Hidalgo, Veracruz, Oaxaca, Guerrero and Morelos
(confirmed: an early bbox-only attempt pulled in 1,041 CDMX Metro `subway` segments and Mexico
City-area water features that have nothing to do with this project's coverage area) — real
municipio polygons were necessary to get a correct count.

Only a feature's first coordinate is tested against the municipio polygons (ray-casting,
screening-only — see the function's own comment in `convert.js`); a river/railway that crosses
the state border on paper may be slightly over- or under-included at the edge, which is harmless
for this purpose.

Result (2026-12-14 Geofabrik edition): 7,047 of 135,568 waterway features, 1,674 of 68,565 water-
body features, and 999 of 17,869 railway features (after the fclass filter above) fall inside the
3 states.

## Regenerating `import.sql` from a fresh download

Raw shapefiles aren't checked in (see `.gitignore`) — only `import.sql` is.

1. Download `mexico-latest-free.shp.zip` from the URL above (~1.3 GB — resume-friendly download
   recommended, e.g. `curl -L -C - -o mexico-free.shp.zip <url>`).
2. Extract just the 3 layers into this directory (no need to unpack the rest of the country's
   data — it's everything from buildings to POIs):
   `unzip mexico-free.shp.zip "gis_osm_waterways_free_1.*" "gis_osm_water_a_free_1.*" "gis_osm_railways_free_1.*" -d .`
3. `npm install` (installs `shapefile` + `proj4`, same as `../municipal-boundaries/`).
4. `node convert.js` — logs how many features were read and kept per layer, then writes
   `import.sql`.

## Running the import

`psql $DATABASE_URL -f import.sql` (or via whatever this project's other `import.sql` files are
normally applied with — see `../apply-sql/`). Idempotent: `ON CONFLICT (osm_id) DO UPDATE`, same
upsert-by-natural-key convention as `../municipal-boundaries/`'s `cvegeo`. The tables are created
`IF NOT EXISTS` by this script itself rather than by an EF migration — **a future migration that
formalizes these as real entities must match this exact schema** (table/column names, geometry
SRID 4326) or the already-imported rows won't line up with it.
