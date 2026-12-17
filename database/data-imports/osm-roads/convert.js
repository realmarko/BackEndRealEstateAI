// Reads OpenStreetMap's Geofabrik "free" shapefile export for Mexico (roads layer — see
// README.md for where this comes from and why), clips it to the Puebla/Tlaxcala/Querétaro
// municipio polygons this project already has imported geometry for
// (../municipal-boundaries/<prefix>mun.shp), maps OSM's real `highway=*` hierarchy (fclass here)
// onto this project's existing "Avenida/carretera principal"/"Avenida secundaria" labels, and
// writes import.sql. Replaces ../vialidades-principales/'s INEGI-sourced rows in the same
// road_network_segments table — same schema (name/classification/path), so no backend/frontend
// code change is needed for this swap, only the data.
//
// Usage: node convert.js
const shapefile = require("shapefile");
const proj4 = require("proj4");
const fs = require("fs");
const path = require("path");

const MUNI_DIR = path.join(__dirname, "..", "municipal-boundaries");

// Exact params from municipal-boundaries/convert.js's own comment (21mun.prj, Lambert_Conformal_
// Conic, ITRF2008/GRS80) — the municipio polygons need reprojecting to WGS84 before they can be
// compared against OSM's already-WGS84 coordinates below.
const SOURCE_PROJ =
  "+proj=lcc +lat_1=17.5 +lat_2=29.5 +lat_0=12 +lon_0=-102 +x_0=2500000 +y_0=0 " +
  "+ellps=GRS80 +units=m +no_defs";
const TARGET_PROJ = "+proj=longlat +datum=WGS84 +no_defs";
const reproject = proj4(SOURCE_PROJ, TARGET_PROJ);

function reprojectRing(ring) {
  return ring.map(([x, y]) => reproject.forward([x, y]));
}

function ringBbox(ring) {
  let minLat = Infinity, maxLat = -Infinity, minLng = Infinity, maxLng = -Infinity;
  for (const [lng, lat] of ring) {
    if (lat < minLat) minLat = lat;
    if (lat > maxLat) maxLat = lat;
    if (lng < minLng) minLng = lng;
    if (lng > maxLng) maxLng = lng;
  }
  return { minLat, maxLat, minLng, maxLng };
}

// Standard ray-casting point-in-polygon, outer ring only — same screening-only approach as
// ../osm-water-railways/convert.js (see that file's own comment for why this is good enough here).
function pointInRing(lng, lat, ring) {
  let inside = false;
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const [xi, yi] = ring[i];
    const [xj, yj] = ring[j];
    const intersect = yi > lat !== yj > lat && lng < ((xj - xi) * (lat - yi)) / (yj - yi) + xi;
    if (intersect) inside = !inside;
  }
  return inside;
}

async function loadStatePolygons(statePrefix) {
  const shpPath = path.join(MUNI_DIR, `${statePrefix}mun.shp`);
  const dbfPath = path.join(MUNI_DIR, `${statePrefix}mun.dbf`);
  const source = await shapefile.open(shpPath, dbfPath, { encoding: "latin1" });
  const polygons = [];
  let result = await source.read();
  while (!result.done) {
    const { geometry } = result.value;
    const polys = geometry.type === "Polygon" ? [geometry.coordinates] : geometry.coordinates;
    for (const poly of polys) {
      const ring = reprojectRing(poly[0]);
      polygons.push({ ring, bbox: ringBbox(ring) });
    }
    result = await source.read();
  }
  return polygons;
}

async function loadCoveragePolygons() {
  const all = [];
  for (const prefix of ["21", "22", "29"]) {
    const polys = await loadStatePolygons(prefix);
    console.log(`  state ${prefix}: ${polys.length} municipio polygons`);
    all.push(...polys);
  }
  return all;
}

function firstCoord(geom) {
  if (geom.type === "LineString") return geom.coordinates[0];
  if (geom.type === "MultiLineString") return geom.coordinates[0][0];
  return null;
}

function pointInAnyPolygon(lng, lat, polygons) {
  for (const p of polygons) {
    if (lat < p.bbox.minLat || lat > p.bbox.maxLat || lng < p.bbox.minLng || lng > p.bbox.maxLng) continue;
    if (pointInRing(lng, lat, p.ring)) return true;
  }
  return false;
}

function sqlString(value) {
  if (value === null || value === undefined) return "NULL";
  return `'${String(value).replace(/'/g, "''")}'`;
}

// COPY TEXT format's own escaping (distinct from SQL string literals above): backslash, tab,
// newline and carriage return each need a backslash escape, and a NULL value is the literal
// two-character token \N instead of an empty string. Street names are plain text so this almost
// never bites, but a few OSM entries do contain a literal tab/newline in the raw data.
function copyText(value) {
  if (value === null || value === undefined) return "\\N";
  return String(value).replace(/\\/g, "\\\\").replace(/\t/g, "\\t").replace(/\n/g, "\\n").replace(/\r/g, "\\r");
}

// OSM coordinates are already WGS84 (confirmed via the .prj file, same as
// ../osm-water-railways/) — no reprojection needed here, unlike the municipio polygons above.
function ringToWkt(ring) {
  return `(${ring.map(([lng, lat]) => `${lng} ${lat}`).join(", ")})`;
}

function geometryToWkt(geometry) {
  switch (geometry.type) {
    case "LineString":
      return `LINESTRING${ringToWkt(geometry.coordinates)}`;
    case "MultiLineString":
      return `MULTILINESTRING(${geometry.coordinates.map(ringToWkt).join(", ")})`;
    default:
      throw new Error(`Unexpected geometry type: ${geometry.type}`);
  }
}

// Maps OSM's real highway-importance tag (Geofabrik's `fclass`, straight from OSM's own
// `highway=*`) onto the two labels road_network_segments/the frontend already use. This is the
// whole point of the OSM switch (see README.md): OSM's hierarchy reflects a street's actual
// traffic role (humans mapped it that way), unlike INEGI's TIPOVIAL, which is just a naming
// convention ("Avenida"/"Prolongación"/...) that a street like "Prol. de la 14 Sur" can defeat
// despite genuinely being an ordinary residential street (confirmed against Google Maps's own
// rendering, 2026-12-15 — see that day's conversation). `_link` variants (the ramp connecting two
// classed roads) are kept at their parent class rather than dropped — a motorway_link is still
// clearly "principal", not a residential street.
const PRINCIPAL_FCLASS = new Set(["motorway", "motorway_link", "trunk", "trunk_link", "primary", "primary_link"]);
const SECONDARY_FCLASS = new Set(["secondary", "secondary_link", "tertiary", "tertiary_link"]);

function classify(fclass) {
  if (PRINCIPAL_FCLASS.has(fclass)) return "Avenida/carretera principal";
  if (SECONDARY_FCLASS.has(fclass)) return "Avenida secundaria";
  return null;
}

async function main() {
  console.log("Loading municipio polygons for Puebla (21), Querétaro (22), Tlaxcala (29)...");
  const polygons = await loadCoveragePolygons();

  const lines = [];
  lines.push("BEGIN;");
  lines.push("");
  // Full replace, not an upsert — unlike osm-water-railways (which has osm_id as a natural key),
  // road_network_segments' schema (from the INEGI-era migration) only has a plain serial id, and
  // this import is a wholesale source swap (OSM replacing INEGI for this table), not an
  // incremental update sitting alongside existing rows. See README.md's "Running the import".
  lines.push("DELETE FROM road_network_segments;");
  lines.push("");

  // COPY FROM STDIN, not one INSERT per row (32k+ of them here) — found 2026-12-17: against the
  // real RDS instance (not local), running 32k individual round-trip INSERTs over the network
  // took long enough that the connection got dropped partway through ("server closed the
  // connection unexpectedly") on more than one attempt, at a different row each time — pointing at
  // total duration, not any particular row's data. A single COPY stream finishes in seconds
  // instead of minutes, which sidesteps the problem rather than chasing its exact cause (some
  // network path's connection-duration limit, unrelated to this data). The geometry column's text
  // input accepts EWKT directly ("SRID=4326;LINESTRING(...)"), so no ST_GeomFromText() wrapper is
  // needed in COPY's TEXT format — unlike the VALUES(...) form this replaced.
  lines.push("COPY road_network_segments (name, classification, path) FROM stdin;");

  console.log("Converting gis_osm_roads_free_1...");
  const source = await shapefile.open(
    path.join(__dirname, "gis_osm_roads_free_1.shp"),
    path.join(__dirname, "gis_osm_roads_free_1.dbf"),
    { encoding: "utf-8" }
  );
  let total = 0, kept = 0;
  const byClassification = { "Avenida/carretera principal": 0, "Avenida secundaria": 0 };
  let result;
  while (!(result = await source.read()).done) {
    total++;
    const f = result.value;
    const classification = classify(f.properties.fclass);
    if (!classification) continue;
    const coord = firstCoord(f.geometry);
    if (!coord) continue;
    const [lng, lat] = coord;
    if (!pointInAnyPolygon(lng, lat, polygons)) continue;
    kept++;
    byClassification[classification]++;
    const wkt = geometryToWkt(f.geometry);
    lines.push(
      `${copyText(f.properties.name)}\t${copyText(classification)}\tSRID=4326;${wkt}`
    );
  }
  lines.push("\\.");
  console.log(`  gis_osm_roads_free_1: ${total} features total, ${kept} inside Puebla/Tlaxcala/Querétaro`);
  console.log(`    Avenida/carretera principal: ${byClassification["Avenida/carretera principal"]}`);
  console.log(`    Avenida secundaria: ${byClassification["Avenida secundaria"]}`);

  lines.push("");
  lines.push("SELECT classification, count(*) FROM road_network_segments GROUP BY classification;");
  lines.push("COMMIT;");

  fs.writeFileSync(path.join(__dirname, "import.sql"), lines.join("\n"), "utf8");
  console.log(`\nWrote import.sql (${lines.length} lines)`);
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
