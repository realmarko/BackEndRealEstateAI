# Roads import (OpenStreetMap) — replaces the INEGI-sourced vialidades-principales import

Populates `road_network_segments` (`name`, `classification`, `path`) — the same table
`../vialidades-principales/` already populates, behind `GeomarketingController.GetRoads` (`GET
/api/geomarketing/roads`), the "Vialidades principales y secundarias" map layer
(`map-view.component.ts`). This import **replaces** that one's INEGI-sourced rows with
OpenStreetMap's, using the exact same table/columns — no backend or frontend code change needed,
only the data.

## Why switch away from INEGI (`../vialidades-principales/`)

`../vialidades-principales/README.md`'s own caveat: INEGI's `TIPOVIAL` field is a **naming
convention** (what the street is literally called — Avenida/Calzada/Boulevard = kept as
"principal"; everything else, including "Prolongación", dropped), not a real traffic-importance
hierarchy. Found 2026-12-15: a user flagged "Prol. de la 14 Sur" in Puebla as a street they
believed was at least secondary — the map layer showed nothing there because `TIPOVIAL` =
"Prolongación" is explicitly excluded. Checked against Google Maps's own rendering at that
location: it draws the street with the same thin, unhighlighted line as every ordinary
residential street around it — so in that specific case INEGI's exclusion happened to be right,
but only by the naming heuristic's luck, not because it actually encodes importance. The
underlying problem stands: any genuinely important street named "Calle", "Privada", "Prolongación"
etc. is permanently invisible to the INEGI-based layer, and conversely a quiet residential street
a developer named "Boulevard" for marketing is permanently included.

OpenStreetMap's `highway=*` tag (Geofabrik's `fclass` in the shapefile export) is the fix: it's a
real traffic-role classification assigned by human mappers from the street's actual function
(motorway/trunk/primary/secondary/tertiary/residential/...), independent of its name.

## Source

[Geofabrik](https://download.geofabrik.de/north-america/mexico.html)'s free Shapefile export of
all of Mexico (OpenStreetMap data, ODbL license): `mexico-latest-free.shp.zip` (~1.3 GB
compressed) — same file `../osm-water-railways/` already pulls 3 other layers from; see that
folder's README for why this isn't a live Overpass query (the 3 public mirrors are unreliable) and
why there's no per-state extract to download instead. Only one layer is used here:

- `gis_osm_roads_free_1.*` — every mapped road/path/track in Mexico, `fclass` holding OSM's
  `highway=*` value (`motorway`, `trunk`, `primary`, `secondary`, `tertiary`, `residential`,
  `service`, `track`, `footway`, ... plus each class's own `_link` ramp variant).

`convert.js` keeps only:
- **"Avenida/carretera principal"**: `motorway`, `motorway_link`, `trunk`, `trunk_link`,
  `primary`, `primary_link`.
- **"Avenida secundaria"**: `secondary`, `secondary_link`, `tertiary`, `tertiary_link`.

Everything else (`residential`, `unclassified`, `living_street`, `service`, `track`, `path`,
`footway`, `cycleway`, `pedestrian`, `steps`, `construction`, `proposed`, ...) is skipped — same
intent as the INEGI import (principal/secondary reference layer, not every mapped street).
`tertiary` is included in "secundaria" deliberately: OSM's own definition ("a road connecting
smaller settlements... or the local centres of a large town", busier than a plain residential
street) is the closest real-hierarchy match to what "avenida secundaria" means here — closer than
INEGI's Circuito/Circunvalación-only bucket ever was.

Already WGS84 (EPSG:4326), same as `../osm-water-railways/` — no reprojection of the OSM geometry
itself is needed, only the municipio clipping polygons (see below).

## Clipping to Puebla/Tlaxcala/Querétaro

Same approach as `../osm-water-railways/convert.js` (see that file's own comment for why a
bounding box isn't precise enough and a municipio-polygon point-in-polygon test is used instead):
keeps only road features whose first coordinate falls inside `../municipal-boundaries/<prefix>mun.shp`
(21=Puebla, 22=Querétaro, 29=Tlaxcala).

## Replacing `road_network_segments`' existing rows

This is a full source swap, not an incremental update: `import.sql` opens with
`DELETE FROM road_network_segments;` before inserting OSM's rows. Unlike `../osm-water-railways/`
(which has `osm_id` as a natural key for `ON CONFLICT ... DO UPDATE`), this table's schema (from
the INEGI-era `AddRoadNetworkSegments` migration) only has a plain serial `id` — there's no
natural key to upsert against, and there's no reason to keep INEGI's rows alongside OSM's once
this import runs once.

## Regenerating `import.sql` from a fresh download

Raw shapefiles aren't checked in (see `.gitignore`) — only `import.sql` is.

1. Download `mexico-latest-free.shp.zip` from the URL above (~1.3 GB — resume-friendly download
   recommended, e.g. `curl -L -C - -o mexico-free.shp.zip <url>`).
2. Extract just the roads layer into this directory (no need to unpack the rest of the country's
   data):
   `unzip mexico-free.shp.zip "gis_osm_roads_free_1.*" -d .`
3. `npm install` (installs `shapefile` + `proj4`, same as `../osm-water-railways/`).
4. `node convert.js` — logs how many features were read and kept, split principal/secundaria,
   then writes `import.sql`.

## Running the import

`psql $DATABASE_URL -f import.sql` (or via `../apply-sql/` — see that folder's own README). Not
idempotent to re-run blindly against a database that already has OTHER sources' rows mixed in
(there are none here, since the `DELETE` at the top of the file clears the table first) — but
running this import.sql twice in a row is safe and just re-does the same replace.
