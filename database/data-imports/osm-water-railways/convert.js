// Reads OpenStreetMap's Geofabrik "free" shapefile export for Mexico (waterways, water bodies,
// railways — see README.md for where this comes from and why), clips it to the Puebla/Tlaxcala/
// Querétaro municipio polygons this project already has imported geometry for
// (../municipal-boundaries/<prefix>mun.shp), and writes import.sql. Same "static reference data,
// imported once, not queried live" shape as ../vialidades-principales/ — built for exactly the
// same reason: Overpass (OpenStreetMap's live query API) proved unreliable for this project
// (see ../vialidades-principales/README.md), and there is no per-state OSM extract to download
// directly — Geofabrik only publishes Mexico as a single whole-country file.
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

// Standard ray-casting point-in-polygon, outer ring only — good enough for this screening job
// (deciding which OSM features are worth importing at all); holes in INEGI municipio polygons
// are essentially nonexistent, and a feature that's a few meters off a hole boundary is harmless
// here (the real per-listing distance checks, once built, work off the imported geometry's own
// coordinates, not off this screening step).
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
  if (geom.type === "Polygon") return geom.coordinates[0][0];
  if (geom.type === "MultiPolygon") return geom.coordinates[0][0][0];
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

// OSM coordinates are already WGS84 (confirmed via the .prj files — GCS_WGS_1984) — no
// reprojection needed here, unlike the municipio polygons above.
function ringToWkt(ring) {
  return `(${ring.map(([lng, lat]) => `${lng} ${lat}`).join(", ")})`;
}

function geometryToWkt(geometry) {
  switch (geometry.type) {
    case "LineString":
      return `LINESTRING${ringToWkt(geometry.coordinates)}`;
    case "MultiLineString":
      return `MULTILINESTRING(${geometry.coordinates.map(ringToWkt).join(", ")})`;
    case "Polygon":
      return `POLYGON(${geometry.coordinates.map(ringToWkt).join(", ")})`;
    case "MultiPolygon":
      return `MULTIPOLYGON(${geometry.coordinates.map((poly) => `(${poly.map(ringToWkt).join(", ")})`).join(", ")})`;
    default:
      throw new Error(`Unexpected geometry type: ${geometry.type}`);
  }
}

// One pass per source shapefile: read every feature, keep only the ones inside the coverage
// polygons, and emit one INSERT per kept row. `tableName`'s schema (osm_id/name/fclass/geom) is
// the same shape for all three layers — only the geometry column name and the source file differ.
async function convertLayer(baseName, tableName, geomColumn, polygons, lines) {
  // The .cpg sidecar for all 3 Geofabrik layers says UTF-8 — passed explicitly because the
  // `shapefile` package's own default produced mojibake on accented names (confirmed on "Río
  // Atoyac" round-tripping as "RÃ­o Atoyac" without this).
  const source = await shapefile.open(path.join(__dirname, `${baseName}.shp`), path.join(__dirname, `${baseName}.dbf`), { encoding: "utf-8" });
  let total = 0, kept = 0;
  let result;
  while (!(result = await source.read()).done) {
    total++;
    const f = result.value;
    const coord = firstCoord(f.geometry);
    if (!coord) continue;
    const [lng, lat] = coord;
    if (!pointInAnyPolygon(lng, lat, polygons)) continue;
    kept++;
    const wkt = geometryToWkt(f.geometry);
    lines.push(
      `INSERT INTO ${tableName} (osm_id, name, fclass, ${geomColumn}) VALUES (` +
        `${sqlString(f.properties.osm_id)}, ${sqlString(f.properties.name)}, ${sqlString(f.properties.fclass)}, ` +
        `ST_SetSRID(ST_GeomFromText(${sqlString(wkt)}), 4326)) ` +
        `ON CONFLICT (osm_id) DO UPDATE SET name = EXCLUDED.name, fclass = EXCLUDED.fclass, ${geomColumn} = EXCLUDED.${geomColumn};`
    );
  }
  console.log(`  ${baseName}: ${total} features total, ${kept} inside Puebla/Tlaxcala/Querétaro`);
}

async function main() {
  console.log("Loading municipio polygons for Puebla (21), Querétaro (22), Tlaxcala (29)...");
  const polygons = await loadCoveragePolygons();

  const lines = [];
  lines.push("BEGIN;");
  lines.push("");
  lines.push("CREATE TABLE IF NOT EXISTS water_features (");
  lines.push("  osm_id bigint PRIMARY KEY,");
  lines.push("  name text NULL,");
  lines.push("  fclass text NOT NULL, -- river | canal | stream | drain");
  lines.push("  path geometry NOT NULL -- LineString/MultiLineString, SRID 4326");
  lines.push(");");
  lines.push("");
  lines.push("CREATE TABLE IF NOT EXISTS water_bodies (");
  lines.push("  osm_id bigint PRIMARY KEY,");
  lines.push("  name text NULL,");
  lines.push("  fclass text NOT NULL, -- water | reservoir | riverbank | wetland* | glacier | dock");
  lines.push("  boundary geometry NOT NULL -- Polygon/MultiPolygon, SRID 4326");
  lines.push(");");
  lines.push("");
  lines.push("CREATE TABLE IF NOT EXISTS railway_segments (");
  lines.push("  osm_id bigint PRIMARY KEY,");
  lines.push("  name text NULL,");
  lines.push("  fclass text NOT NULL, -- rail | light_rail | narrow_gauge | ... (subway/monorail/tram excluded, see README)");
  lines.push("  path geometry NOT NULL -- LineString/MultiLineString, SRID 4326");
  lines.push(");");
  lines.push("");

  console.log("Converting layers...");
  await convertLayer("gis_osm_waterways_free_1", "water_features", "path", polygons, lines);
  await convertLayer("gis_osm_water_a_free_1", "water_bodies", "boundary", polygons, lines);
  // Only rail/light_rail/narrow_gauge — subway/monorail/tram/funicular/miniature_railway are
  // urban-transit infrastructure (Mexico City's own metro shows up in the raw file despite the
  // municipio clip rejecting most of it — a stray CDMX subway segment can still poke across the
  // Puebla border on paper) and aren't the derecho-de-vía hazard this layer exists to flag.
  const railSource = await shapefile.open(
    path.join(__dirname, "gis_osm_railways_free_1.shp"),
    path.join(__dirname, "gis_osm_railways_free_1.dbf"),
    { encoding: "utf-8" }
  );
  let railTotal = 0, railKept = 0;
  let railResult;
  const railAllowedFclass = new Set(["rail", "light_rail", "narrow_gauge"]);
  while (!(railResult = await railSource.read()).done) {
    railTotal++;
    const f = railResult.value;
    if (!railAllowedFclass.has(f.properties.fclass)) continue;
    const coord = firstCoord(f.geometry);
    if (!coord) continue;
    const [lng, lat] = coord;
    if (!pointInAnyPolygon(lng, lat, polygons)) continue;
    railKept++;
    const wkt = geometryToWkt(f.geometry);
    lines.push(
      `INSERT INTO railway_segments (osm_id, name, fclass, path) VALUES (` +
        `${sqlString(f.properties.osm_id)}, ${sqlString(f.properties.name)}, ${sqlString(f.properties.fclass)}, ` +
        `ST_SetSRID(ST_GeomFromText(${sqlString(wkt)}), 4326)) ` +
        `ON CONFLICT (osm_id) DO UPDATE SET name = EXCLUDED.name, fclass = EXCLUDED.fclass, path = EXCLUDED.path;`
    );
  }
  console.log(`  gis_osm_railways_free_1: ${railTotal} features total, ${railKept} inside Puebla/Tlaxcala/Querétaro (rail/light_rail/narrow_gauge only)`);

  lines.push("");
  lines.push("SELECT");
  lines.push("  (SELECT count(*) FROM water_features) AS water_features_count,");
  lines.push("  (SELECT count(*) FROM water_bodies) AS water_bodies_count,");
  lines.push("  (SELECT count(*) FROM railway_segments) AS railway_segments_count;");
  lines.push("COMMIT;");

  fs.writeFileSync(path.join(__dirname, "import.sql"), lines.join("\n"), "utf8");
  console.log(`\nWrote import.sql (${lines.length} lines)`);
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
