// k6 load test — Listings.Search (GET /api/listings) and Listings.GetById (GET /api/listings/{id}),
// the two highest-traffic read endpoints (public map/search browsing, no auth required).
//
// Run:
//   BASE_URL=https://api-dev.espacial.com.mx k6 run load-tests/listings-search.js
//   k6 run --out json=results.json load-tests/listings-search.js   # for later analysis
//
// Scenarios (see SLAs in load-tests/README.md):
//   ramp_up — normal daytime traffic growing from 0 to a realistic peak, to find the first
//             knee in the p95 latency curve (the point where it stops being flat).
//   spike   — a sudden burst (a shared listing going viral, a bot re-crawl) to check the app
//             degrades gracefully (slower, rate-limited) instead of falling over.
//   soak    — sustained moderate load for an extended period, to catch what ramp-up/spike can't:
//             connection-pool exhaustion, memory growth, IMemoryCache/connection leaks that only
//             show up after sustained use.
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';

const errorRate = new Rate('errors');
const searchDuration = new Trend('search_duration', true);
const detailDuration = new Trend('detail_duration', true);

const CITIES = ['puebla', 'tlaxcala', 'cholula', 'atlixco'];
const PROPERTY_TYPES = ['', 'House', 'Apartment', 'Land', 'Commercial'];

export const options = {
  scenarios: {
    ramp_up: {
      executor: 'ramping-vus',
      exec: 'browseAndView',
      startVUs: 0,
      stages: [
        { duration: '2m', target: 50 },   // normal daytime traffic
        { duration: '3m', target: 150 },  // busy evening peak
        { duration: '2m', target: 150 },  // hold at peak
        { duration: '1m', target: 0 },
      ],
      gracefulRampDown: '30s',
    },
    spike: {
      executor: 'ramping-vus',
      exec: 'browseAndView',
      startVUs: 0,
      startTime: '8m30s', // runs after ramp_up finishes
      stages: [
        { duration: '10s', target: 400 }, // a listing goes viral / a crawler hits the site
        { duration: '1m', target: 400 },
        { duration: '20s', target: 0 },
      ],
    },
    soak: {
      executor: 'constant-vus',
      exec: 'browseAndView',
      vus: 40,
      duration: '30m',
      startTime: '10m',
    },
  },
  thresholds: {
    // SLAs — see README.md for the reasoning behind each number.
    'http_req_duration{endpoint:search}': ['p(95)<400', 'p(99)<800'],
    'http_req_duration{endpoint:detail}': ['p(95)<250', 'p(99)<500'],
    errors: ['rate<0.01'], // < 1% error rate across the whole run
    http_req_failed: ['rate<0.01'],
  },
};

function randomCity() {
  return CITIES[Math.floor(Math.random() * CITIES.length)];
}

function randomPropertyType() {
  return PROPERTY_TYPES[Math.floor(Math.random() * PROPERTY_TYPES.length)];
}

export function browseAndView() {
  const page = Math.floor(Math.random() * 10) + 1; // first 10 pages — realistic browsing depth
  const city = randomCity();
  const propertyType = randomPropertyType();
  const qs = new URLSearchParams({ page: String(page), pageSize: '20', city });
  if (propertyType) qs.set('propertyType', propertyType);

  const searchRes = http.get(`${BASE_URL}/api/listings?${qs.toString()}`, {
    tags: { endpoint: 'search' },
  });
  searchDuration.add(searchRes.timings.duration);
  const searchOk = check(searchRes, {
    'search status is 200': (r) => r.status === 200,
    'search returns items array': (r) => {
      try {
        return Array.isArray(JSON.parse(r.body).items);
      } catch {
        return false;
      }
    },
  });
  errorRate.add(!searchOk);

  if (searchOk) {
    const body = JSON.parse(searchRes.body);
    const items = body.items || [];
    if (items.length > 0) {
      // Simulates a visitor clicking into one of the search results — the realistic next request.
      const picked = items[Math.floor(Math.random() * items.length)];
      sleep(Math.random() * 2 + 0.5); // think time before clicking through
      const detailRes = http.get(`${BASE_URL}/api/listings/${picked.id}`, {
        tags: { endpoint: 'detail' },
      });
      detailDuration.add(detailRes.timings.duration);
      const detailOk = check(detailRes, { 'detail status is 200': (r) => r.status === 200 });
      errorRate.add(!detailOk);
    }
  }

  sleep(Math.random() * 3 + 1); // think time before the next search
}
