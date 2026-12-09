// Fills NexusDesk with a demo organization: company details, customers, products and invoices in every state.
// Uses only the public API (same rules, validation and audit log as a person clicking through the app).
// No packages needed: Node's own http/https modules.
//
//   With the production stack:  cd deploy && docker compose run --rm seed-demo
//   Any other running NexusDesk:  node deploy/demo/seed-demo.mjs <base URL>
//
// All names, addresses and numbers are made up; the IBAN is the standard documentation example.
import http from 'node:http';
import https from 'node:https';

const base = new URL(process.argv[2] ?? 'https://localhost');
// Inside Docker the API is reached as http://api:8080, but it only answers requests for the configured domain.
const hostHeader = process.env.SEED_HOST_HEADER || base.host;

const DEMO_EMAIL = 'demo@nexusdesk.example';
const DEMO_PASSWORD = 'nexusdesk-demo-2026';

const cookies = new Map();

function request(method, path, { body, headers = {} } = {}) {
  const url = new URL(path, base);
  const client = url.protocol === 'https:' ? https : http;
  const payload = body === undefined ? undefined : JSON.stringify(body);
  const xsrf = cookies.get('XSRF-TOKEN');
  return new Promise((resolve, reject) => {
    const req = client.request(
      url,
      {
        method,
        // Caddy's certificate for "localhost" comes from its own local authority.
        rejectUnauthorized: base.hostname !== 'localhost',
        headers: {
          Host: hostHeader,
          Accept: 'application/json',
          Cookie: [...cookies].map(([k, v]) => `${k}=${v}`).join('; '),
          ...(payload ? { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(payload) } : {}),
          ...(xsrf && method !== 'GET' ? { 'X-XSRF-TOKEN': xsrf } : {}),
          ...headers,
        },
      },
      (res) => {
        for (const line of res.headers['set-cookie'] ?? []) {
          const [pair] = line.split(';');
          const i = pair.indexOf('=');
          cookies.set(pair.slice(0, i), pair.slice(i + 1));
        }
        let text = '';
        res.on('data', (chunk) => (text += chunk));
        res.on('end', () => {
          const json = /json/.test(res.headers['content-type'] ?? '');
          resolve({ status: res.statusCode, etag: res.headers.etag, body: json && text ? JSON.parse(text) : text });
        });
      },
    );
    req.on('error', reject);
    if (payload) req.write(payload);
    req.end();
  });
}

async function call(method, path, body, headers) {
  const res = await request(method, path, { body, headers });
  if (res.status >= 400) {
    throw new Error(`${method} ${path} → ${res.status}: ${JSON.stringify(res.body)}`);
  }
  return res;
}

async function waitUntilReady() {
  for (let i = 0; i < 60; i++) {
    try {
      if ((await request('GET', '/health/ready')).status === 200) return;
    } catch {
      // not up yet
    }
    await new Promise((r) => setTimeout(r, 1000));
  }
  throw new Error(`NexusDesk at ${base} did not become ready.`);
}

const daysAgo = (n) => new Date(Date.now() - n * 86_400_000).toISOString().slice(0, 10);

await waitUntilReady();
await call('GET', '/api/v1/auth/antiforgery');

const register = await request('POST', '/api/v1/auth/register', {
  body: { organizationName: 'Nordlicht Studio GmbH', displayName: 'Mia Demo', email: DEMO_EMAIL, password: DEMO_PASSWORD },
});
if (register.status === 409) {
  console.log(`The demo organization already exists. Sign in as ${DEMO_EMAIL} / ${DEMO_PASSWORD}`);
  process.exit(0);
}
if (register.status !== 201) throw new Error(`Registration failed: ${register.status} ${JSON.stringify(register.body)}`);
await call('GET', '/api/v1/auth/antiforgery'); // the token is bound to the user: fetch it again after sign-up

// ---- Company details (needed to issue invoices) ----
const company = await call('GET', '/api/v1/tenant/company');
await call(
  'PUT',
  '/api/v1/tenant/company',
  {
    name: 'Nordlicht Studio GmbH',
    street: 'Musterstraße 12',
    postalCode: '20095',
    city: 'Hamburg',
    country: 'DE',
    vatId: 'DE123456789',
    email: 'rechnung@nordlicht-studio.example',
    phone: '+49 40 1234567',
    iban: 'DE89370400440532013000',
    bic: 'COBADEFFXXX',
    bankName: 'Demo Bank',
    smallBusiness: false,
  },
  { 'If-Match': company.etag },
);

// ---- Customers ----
const customers = {};
for (const c of [
  { key: 'bakery', kind: 'Company', name: 'Bäckerei Sonnenkorn GmbH', vatId: 'DE987654321', email: 'buchhaltung@sonnenkorn.example', city: 'Hamburg', postalCode: '22765', street: 'Ottenser Hauptstraße 8', country: 'DE', language: 'de' },
  { key: 'bikes', kind: 'Company', name: 'Velo Werk Berlin UG', email: 'office@velowerk.example', city: 'Berlin', postalCode: '10997', street: 'Wrangelstraße 40', country: 'DE', language: 'de' },
  { key: 'agency', kind: 'Company', name: 'Fjord Digital AS', vatId: 'NO123456789MVA', email: 'invoices@fjord-digital.example', city: 'Oslo', postalCode: '0150', street: 'Karl Johans gate 5', country: 'NO', language: 'en' },
  { key: 'person', kind: 'Person', name: 'Jonas Beispiel', email: 'jonas@beispiel.example', city: 'Lübeck', postalCode: '23552', street: 'Königstraße 3', country: 'DE', language: 'de' },
  { key: 'clinic', kind: 'Company', name: 'Praxis am Stadtpark', email: 'verwaltung@praxis-stadtpark.example', city: 'Hamburg', postalCode: '22303', street: 'Jarrestraße 20', country: 'DE', language: 'de' },
]) {
  const res = await call('POST', '/api/v1/customers', {
    kind: c.kind,
    name: c.name,
    vatId: c.vatId,
    email: c.email,
    billingAddress: { street: c.street, postalCode: c.postalCode, city: c.city, country: c.country },
    language: c.language,
  });
  customers[c.key] = res.body.id;
}
await call('POST', `/api/v1/customers/${customers.bakery}/contacts`, {
  firstName: 'Lena', lastName: 'Korn', email: 'lena@sonnenkorn.example', phone: '+49 40 555 010', position: 'Managing director', isPrimary: true,
});

// ---- Products ----
const products = {};
for (const p of [
  { key: 'design', sku: 'DES-H', name: 'Design work', unit: 'HUR', unitPrice: 95, taxRate: 19 },
  { key: 'dev', sku: 'DEV-H', name: 'Web development', unit: 'HUR', unitPrice: 110, taxRate: 19 },
  { key: 'hosting', sku: 'HOST-M', name: 'Website hosting', unit: 'MON', unitPrice: 29, taxRate: 19 },
  { key: 'workshop', sku: 'WS-D', name: 'Brand workshop', unit: 'DAY', unitPrice: 1200, taxRate: 19 },
  { key: 'print', sku: 'PRT-LS', name: 'Print layout', unit: 'LS', unitPrice: 450, taxRate: 19 },
  { key: 'book', sku: 'BOOK', name: 'Style guide booklet', unit: 'H87', unitPrice: 24.9, taxRate: 7 },
]) {
  const res = await call('POST', '/api/v1/products', { ...p, currency: 'EUR', description: null });
  products[p.key] = res.body.id;
}

// ---- Invoices ----
async function invoice(customer, lines, { serviceDate, notes, vatTreatment, issue = true } = {}) {
  let res = await call('POST', '/api/v1/invoices', { customerId: customer });
  const id = res.body.id;
  for (const line of lines) {
    res = await call('POST', `/api/v1/invoices/${id}/lines`, line);
  }
  if (serviceDate || notes || vatTreatment) {
    res = await call(
      'PUT',
      `/api/v1/invoices/${id}`,
      { customerId: customer, serviceDate, paymentTermDays: 14, notes, vatTreatment },
      { 'If-Match': res.etag },
    );
  }
  if (issue) res = await call('POST', `/api/v1/invoices/${id}/issue`, undefined, { 'If-Match': res.etag });
  return res.body;
}
const pay = (inv, amount, paidOn, reference) =>
  call('POST', `/api/v1/invoices/${inv.id}/payments`, { amount, paidOn, method: 'BankTransfer', reference });

const website = await invoice(customers.bakery, [
  { productId: products.design, quantity: 12 },
  { productId: products.dev, quantity: 18.5 },
], { serviceDate: daysAgo(40), notes: 'Relaunch of sonnenkorn.example' });
await pay(website, website.totalGross, daysAgo(20), website.number);

const hosting = await invoice(customers.bakery, [{ productId: products.hosting, quantity: 12 }], { serviceDate: daysAgo(30) });
await pay(hosting, hosting.totalGross, daysAgo(12), hosting.number);

const workshop = await invoice(customers.bikes, [
  { productId: products.workshop, quantity: 2 },
  { productId: products.book, quantity: 20 },
], { serviceDate: daysAgo(14) });
await pay(workshop, 1000, daysAgo(5), 'First instalment');

await invoice(customers.agency, [{ productId: products.dev, quantity: 32 }], {
  serviceDate: daysAgo(10), vatTreatment: 'Export', notes: 'Checkout integration, sprint 3',
});

const flyer = await invoice(customers.person, [{ productId: products.print, quantity: 1 }], { serviceDate: daysAgo(8) });
await call('POST', `/api/v1/invoices/${flyer.id}/cancel`);
await invoice(customers.person, [{ productId: products.print, quantity: 1, unitPrice: 380 }], {
  serviceDate: daysAgo(8), notes: 'Replaces the cancelled invoice: agreed discount',
});

await invoice(customers.clinic, [
  { productId: products.design, quantity: 6 },
  { description: 'Stock photo licences', quantity: 3, unit: 'H87', unitPrice: 39, taxRate: 19 },
], { issue: false });

console.log(`Demo data ready. Sign in at ${base.origin === 'http://api:8080' ? 'https://localhost' : base.origin}`);
console.log(`  Email:    ${DEMO_EMAIL}`);
console.log(`  Password: ${DEMO_PASSWORD}`);
