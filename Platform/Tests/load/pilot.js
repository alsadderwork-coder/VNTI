// Load test for the pilot stack (k6). Synthetic data only; never point it at a live deployment.
//   docker run --rm --network host -v "$PWD":/load grafana/k6 run /load/pilot.js
// Environment: HOME (the JM home service, default http://localhost:5101), NODE (http://localhost:5202), SIM (http://localhost:5300),
// COUNTRY (TT), OFFICER_TOKEN (optional bearer token of an officer for the case queue scenario).
import http from 'k6/http';
import { check } from 'k6';

const HOME = __ENV.HOME || 'http://localhost:5101';
const NODE = __ENV.NODE || 'http://localhost:5202';
const SIM = __ENV.SIM || 'http://localhost:5300';
const COUNTRY = __ENV.COUNTRY || 'TT';
const OFFICER_TOKEN = __ENV.OFFICER_TOKEN || '';

const scenarios = {
  // Public catalogue and carrier policies, as portals and carriers read them.
  catalogue: { executor: 'constant-arrival-rate', exec: 'catalogue', rate: 50, timeUnit: '1s', duration: '1m', preAllocatedVUs: 20 },
  // Carrier checks through the simulated carrier client: token exchange (private_key_jwt) plus check at the node.
  carrier: { executor: 'constant-arrival-rate', exec: 'carrier', rate: 20, timeUnit: '1s', duration: '1m', preAllocatedVUs: 20 },
  // Wallets and verifiers refreshing the signed status list.
  statusList: { executor: 'constant-arrival-rate', exec: 'statusList', rate: 30, timeUnit: '1s', duration: '1m', preAllocatedVUs: 10 },
};
if (OFFICER_TOKEN) {
  scenarios.queue = { executor: 'constant-vus', exec: 'queue', vus: 5, duration: '1m' };
}

export const options = {
  scenarios,
  thresholds: {
    'http_req_failed{scenario:catalogue}': ['rate<0.01'],
    'http_req_duration{scenario:catalogue}': ['p(95)<300'],
    'http_req_failed{scenario:carrier}': ['rate<0.01'],
    'http_req_duration{scenario:carrier}': ['p(95)<800'],
    'http_req_failed{scenario:statusList}': ['rate<0.01'],
    'http_req_duration{scenario:statusList}': ['p(95)<300'],
  },
};

export function catalogue() {
  const a = http.get(`${HOME}/catalogue`);
  const b = http.get(`${HOME}/carrier-policies`);
  check(a, { 'catalogue 200': (r) => r.status === 200 });
  check(b, { 'carrier policies 200': (r) => r.status === 200 });
}

export function carrier() {
  const doc = `LT${Math.floor(1000000 + Math.random() * 8999999)}`;
  const r = http.post(`${SIM}/verifier/v1/check`, JSON.stringify({ clientId: `carrier-${COUNTRY.toLowerCase()}`, documentNumber: doc, issuingCountry: 'JOR' }), {
    headers: { 'content-type': 'application/json' },
  });
  check(r, { 'carrier answered': (res) => res.status === 200 && /"result"/.test(res.body) });
}

export function statusList() {
  const r = http.get(`${NODE}/statuslists/1`, { headers: { accept: 'application/statuslist+jwt' } });
  check(r, { 'status list 200': (res) => res.status === 200 });
}

export function queue() {
  const r = http.get(`${NODE}/api/countries/${COUNTRY}/applications`, { headers: { authorization: `Bearer ${OFFICER_TOKEN}` } });
  check(r, { 'queue 200': (res) => res.status === 200 });
}
