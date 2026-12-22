# Load tests — RealEstateApp API

k6 scripts for the two highest-traffic read paths: `/api/listings` (search + detail) and
`/api/geomarketing/oportunidad` (the map's per-viewport opportunity layer). Both are anonymous
endpoints, so no auth setup is needed to run these against dev/staging.

## Running

```powershell
# install k6: https://k6.io/docs/get-started/installation/
$env:BASE_URL = "https://api-dev.espacial.com.mx"
k6 run load-tests/listings-search.js
k6 run load-tests/map-opportunity.js
```

Never run these against prod without the user's explicit go-ahead — `spike` deliberately pushes
to 400 concurrent VUs.

## SLAs

| Endpoint | p95 | p99 | Error rate | Why |
|---|---|---|---|---|
| `GET /api/listings` (search) | < 400 ms | < 800 ms | < 1% | Paged, indexed query; this is the page every visitor lands on first. |
| `GET /api/listings/{id}` (detail) | < 250 ms | < 500 ms | < 1% | Single-row lookup by PK; should be the fastest page in the app. |
| `GET /api/geomarketing/oportunidad` | < 1200 ms | < 2500 ms | < 2% | Geometry aggregation + possible live Overpass call on a cache miss — looser budget on purpose. |

A **soak** run (30 min, moderate constant load) additionally must show **flat** p95 and **flat**
process memory/EF connection-pool usage over the run — a slow upward drift in either is the soak
test's actual pass/fail signal, not a fixed number.

## Diagnostic queries to run during/after a load test

Against the Postgres instance under test (not prod) while a run is in progress:

```sql
-- Longest-running queries right now — the first thing to check during a load test, not after.
SELECT pid, now() - query_start AS duration, state, query
FROM pg_stat_activity
WHERE state != 'idle' AND query NOT ILIKE '%pg_stat_activity%'
ORDER BY duration DESC
LIMIT 20;

-- Connection count vs. the pool/instance ceiling — EF's default Npgsql pool is 100; RDS's own
-- max_connections caps lower. A load test that saturates this explains timeouts better than
-- application logs will.
SELECT count(*), state FROM pg_stat_activity GROUP BY state;

-- Sequential scans on a table that should be index-served — the listings_search index exists
-- (see ApplicationDbContext's composite index on Status/ListingType/PropertyType/CreatedAt), so a
-- climbing seq_scan count here under load means a query path isn't using it.
SELECT relname, seq_scan, idx_scan, n_live_tup
FROM pg_stat_user_tables
WHERE relname IN ('listings', 'listing_images', 'listing_viability_matches', 'ageb_populations')
ORDER BY seq_scan DESC;

-- Cache hit ratio — should stay above ~99% for a working set this app's size; a drop under load
-- means Postgres is spilling to disk reads, not serving from shared_buffers.
SELECT sum(heap_blks_hit) / nullif(sum(heap_blks_hit) + sum(heap_blks_read), 0) AS cache_hit_ratio
FROM pg_statio_user_tables;
```

And from the app side: `GET /api/eb-feature-flags` (admin) and the EB environment's own CloudWatch
dashboard for CPU/memory, plus `preview_logs`/CloudWatch for `Npgsql.NpgsqlException` or
`TimeoutException` spikes, which point at pool exhaustion rather than a slow query.

## What these scripts don't cover

- Authenticated write paths (Create/Update listing, inquiries) — these need a seeded test account
  and are lower-traffic than the public read paths above; worth a separate, smaller-scale script
  if write throughput specifically becomes a concern.
- A true multi-region/CDN test — these scripts hit the API origin directly, bypassing CloudFront.
