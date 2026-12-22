// k6 load test — GET /api/geomarketing/oportunidad, the map's per-viewport "opportunity" layer.
// Unlike listings-search.js's simple paged query, this endpoint aggregates AGEB geometry rows,
// a Postgres-backed cache (DENUE/Places), and an Overpass road-network lookup per AGEB with a
// null VialidadScore — it's the heaviest read path in the app and the one most likely to show
// external-dependency pressure under load (see ExternalApiResilienceExtensions' circuit breaker).
//
// Run: BASE_URL=https://api-dev.espacial.com.mx k6 run load-tests/map-opportunity.js
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const errorRate = new Rate('errors');

// A handful of real-looking Puebla-area viewport boxes at typical map-zoom span (~0.02-0.05°) —
// GetOportunidad rejects anything wider than MaxAgebBoundsSpanDegrees, so these mimic actual
// zoomed-in map usage, not an unrealistic whole-city viewport.
const VIEWPORTS = [
  { swLat: 19.02, swLng: -98.22, neLat: 19.06, neLng: -98.18 },
  { swLat: 19.05, swLng: -98.25, neLat: 19.09, neLng: -98.21 },
  { swLat: 18.98, swLng: -98.20, neLat: 19.02, neLng: -98.16 },
];
const GIROS = ['farmacia', 'gimnasio', 'oxxo', 'gasolinera', 'tienda 3b'];

export const options = {
  scenarios: {
    ramp_up: {
      executor: 'ramping-vus',
      stages: [
        { duration: '2m', target: 20 },
        { duration: '3m', target: 60 },
        { duration: '2m', target: 60 },
        { duration: '1m', target: 0 },
      ],
    },
    spike: {
      executor: 'ramping-vus',
      startTime: '8m30s',
      stages: [
        { duration: '10s', target: 150 },
        { duration: '1m', target: 150 },
        { duration: '20s', target: 0 },
      ],
    },
    soak: {
      executor: 'constant-vus',
      vus: 15,
      duration: '30m',
      startTime: '10m',
    },
  },
  thresholds: {
    // Looser than listings-search's SLA on purpose — this endpoint does real geometry/aggregation
    // work and (on a cache miss) a live external call, not a plain indexed row lookup.
    http_req_duration: ['p(95)<1200', 'p(99)<2500'],
    errors: ['rate<0.02'],
  },
};

export default function () {
  const vp = VIEWPORTS[Math.floor(Math.random() * VIEWPORTS.length)];
  const giro = GIROS[Math.floor(Math.random() * GIROS.length)];
  const qs = new URLSearchParams({ giro, ...vp });

  const res = http.get(`${BASE_URL}/api/geomarketing/oportunidad?${qs.toString()}`);
  const ok = check(res, {
    'status is 200 or 400 (oversized viewport)': (r) => r.status === 200 || r.status === 400,
    'status is not 5xx': (r) => r.status < 500,
  });
  errorRate.add(!ok);

  sleep(Math.random() * 2 + 1); // pan/zoom think time
}
