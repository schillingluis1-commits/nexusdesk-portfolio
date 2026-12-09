# NexusDesk

**Multi-tenant business management for small German companies: customers, products, and invoices that meet
German law, including e-invoices (XRechnung / ZUGFeRD).** Built as a production-grade modular monolith with
Angular 21, ASP.NET Core on .NET 10, EF Core and PostgreSQL 18.

![Invoice list with drafts, open, partly paid, paid and cancelled invoices](docs/images/invoices.png)

## Try it

Needs only Docker (ports 80 and 443 free):

```bash
git clone https://github.com/schillingluis1-commits/nexusdesk-portfolio.git
cd nexusdesk-portfolio && ./deploy/demo-up.sh
```

Open **https://localhost**. Your browser will warn about the certificate: it comes from Caddy's local certificate
authority, so accept the warning. Then sign in as `demo@nexusdesk.example` / `nexusdesk-demo-2026`.
The demo organization has customers, products and invoices in every state. Remove everything with
`cd deploy && docker compose down -v`.

## Features

- **Invoices that meet German law:** gap-free numbering (§ 14 UStG) and issued invoices that can't change
  (GoBD): you correct one by cancelling it. Partial payments are supported, as are VAT special cases: small
  business (§ 19), reverse charge, intra-EU supply and export. Invoices are written in German or English.
- **E-invoices:** a ZUGFeRD PDF/A-3 file with embedded EN 16931 XML, and XRechnung 3.0 (CII). The PDF is
  generated on the server; once stored, an issued invoice's documents never change.
- **Customers and products:** contacts, archiving, per-tenant customer numbers, and UN/ECE units as
  e-invoices require.
- **Teams:** organizations with Owner, Admin and Member roles, using cookie sessions with CSRF protection.
- **Audit log:** a history of who changed what, with old and new values, on every record and organization-wide.

| | |
|---|---|
| ![Draft invoice editor](docs/images/invoice-draft.png) | ![Generated ZUGFeRD invoice PDF](docs/images/invoice-pdf.png) |
| Draft editor: product and free-text lines, VAT treatment, invoice language | The generated PDF (ZUGFeRD, German) |
| ![Customer details with contacts](docs/images/customer.png) | ![Activity log](docs/images/activity-log.png) |
| Customer with contacts and history | Audit log: every change, old → new |

## Technical highlights

- **Modular monolith.** Identity, CRM, Catalog, Billing and Audit modules each own their own PostgreSQL schema,
  DbContext and migrations. Modules talk to each other only through `Contracts` projects. Architecture tests
  enforce the boundaries, and Clean Architecture keeps EF Core and ASP.NET Core out of the domain.
- **Two walls between tenants.** EF Core query filters are the first. PostgreSQL row-level security on every
  table with tenant data is the second. The API logs in as a restricted role that can't change tables or
  bypass the security policies, so even a missing filter can't leak another company's data. Tests attack the
  database directly to prove this.
- **Audit log in the same transaction.** A shared EF Core `SaveChangesInterceptor` records every change in the
  transaction that makes it, so no change is missed and rolled-back changes leave no entry.
- **Correctness under concurrency.** Optimistic locking uses PostgreSQL `xmin`, exposed as `ETag` /
  `If-Match`. Invoice numbers come from a row-locked counter, because PostgreSQL sequences can leave gaps.
  Lists use keyset pagination.
- **An API contract that can't drift.** The OpenAPI document is generated at build time, and the frontend's
  TypeScript types are generated from it. CI fails if either is out of date.
- **Production setup.** A Docker Compose stack runs Caddy (automatic HTTPS, HSTS, a strict Content Security
  Policy), a chiseled non-root API image, migrations as a separate step, an internal-only database network,
  rate limits, and daily backups with a tested restore.
- **Tested at every level.** About 350 backend tests (unit, architecture, and integration against real
  PostgreSQL via Testcontainers), Vitest for the frontend, and Playwright end-to-end tests. In CI, a
  smoke test of the full production stack covers HTTPS, sessions across restarts, and backup → restore.

```mermaid
flowchart LR
    Browser -->|HTTPS| Caddy["Caddy<br/>TLS, security headers,<br/>Angular app"]
    Caddy -->|/api| API["ASP.NET Core API<br/>Identity · CRM · Catalog · Billing · Audit"]
    API -->|"nexusdesk_app<br/>(row-level security)"| DB[(PostgreSQL 18<br/>one schema per module)]
    Migrate["migrate step<br/>(owner)"] --> DB
    Backup["daily pg_dump"] --> DB
```

More detail: [architecture and decision log](docs/architecture.md) · [deployment guide](docs/deployment.md).

## Repository layout

```
├── src/
│   ├── frontend/          Angular app
│   └── backend/           ASP.NET Core API, shared kernel and modules
├── tests/                 Unit, architecture, integration and Playwright e2e tests
├── deploy/                Production: compose.yaml (Caddy, API, database, backups), demo data, smoke test
├── docker/                Container config (Postgres init scripts)
├── docs/                  Architecture, decision log, deployment guide
└── docker-compose.yml     Local development database
```

## Development

### Prerequisites

- .NET SDK 10 (pinned in `global.json`)
- Node.js 22+ and npm
- Docker with Compose v2

### Getting started

```bash
# 1. Infrastructure
cp .env.example .env          # then set two local passwords
docker compose up -d          # PostgreSQL on 127.0.0.1:5432

# 2. Backend (once: store the dev connection strings outside the repo)
#    Two logins: the owner runs migrations; the API itself uses the restricted nexusdesk_app
#    (no table changes, row-level security), created by docker/postgres/init/02-app-role.sh.
dotnet user-secrets --project src/backend/NexusDesk.Api set ConnectionStrings:PostgresMigrations \
  "Host=localhost;Port=5432;Database=nexusdesk;Username=nexusdesk;Password=<POSTGRES_PASSWORD from .env>"
dotnet user-secrets --project src/backend/NexusDesk.Api set ConnectionStrings:Postgres \
  "Host=localhost;Port=5432;Database=nexusdesk;Username=nexusdesk_app;Password=<NEXUSDESK_APP_PASSWORD from .env>"
dotnet run --project src/backend/NexusDesk.Api   # http://localhost:5080 (applies DB migrations in Development)

# 3. Frontend (proxies /api and /health to the backend)
cd src/frontend
npm ci
npm start                     # http://localhost:4200
```

Open http://localhost:4200, click **Create an organization**, and you're signed in as its owner.

**Existing database from before Phase 6b?** The init script only runs for a new volume. Create the API's login once:
`docker compose exec postgres psql -U nexusdesk -d nexusdesk -c "CREATE ROLE nexusdesk_app LOGIN PASSWORD '<NEXUSDESK_APP_PASSWORD>'"`
(if the migrations already created it without login: `ALTER ROLE nexusdesk_app LOGIN PASSWORD '…'`).

### Database migrations

Each module owns its schema and migration history. `dotnet-ef` is pinned as a local tool:

```bash
dotnet tool restore           # once
dotnet ef migrations add <Name> \
  --project src/backend/Modules/<Module>/NexusDesk.<Module>.Infrastructure \
  --output-dir Persistence/Migrations
```

Migrations run automatically on startup **only** in Development (`Database:MigrateOnStartup`), with the
`PostgresMigrations` (owner) connection string. Production applies them as a deployment step.

A migration that adds a table must also grant `nexusdesk_app` its rights on it and, if the table holds tenant data,
enable row-level security (see `AddAuditAndRowLevelSecurity` in any module). An integration test fails otherwise.

Useful endpoints in development:

| URL | Purpose |
|---|---|
| `GET /health/live` | Process is up |
| `GET /health/ready` | Database reachable |
| `GET /openapi/v1.json` | OpenAPI document |
| `POST /api/v1/auth/register` · `/login` · `/logout`, `GET /api/v1/auth/me` | Session (cookie) |
| `GET /api/v1/tenant/members` | Members of the current organization |
| `GET/PUT /api/v1/tenant/company` | Company details printed on invoices (PUT: owner/admin) |
| `GET/POST /api/v1/customers`, `GET/PUT /api/v1/customers/{id}`, `…/archive`, `…/reactivate`, `…/contacts` | CRM |
| `GET/POST /api/v1/products`, `GET/PUT /api/v1/products/{id}`, `…/archive`, `…/reactivate` | Catalog |
| `GET/POST /api/v1/invoices`, `GET/PUT/DELETE /api/v1/invoices/{id}`, `…/lines`, `…/issue`, `…/payments`, `…/cancel` | Billing |
| `GET /api/v1/invoices/{id}/pdf` (ZUGFeRD; `?download=true`), `GET /api/v1/invoices/{id}/xrechnung` | Invoice documents |
| `GET /api/v1/audit?entityType=&entityId=` | Audit log: who changed what (owner/admin) |

### API contract (backend → frontend types)

The frontend's API types are generated, never written by hand:

```bash
dotnet build src/backend/NexusDesk.Api     # writes src/frontend/openapi/nexusdesk-api.json
cd src/frontend && npm run generate:api    # writes src/app/core/api/schema.d.ts
```

Commit both files with the API change; CI fails if they are out of date.

### Tests

```bash
dotnet test                   # unit, architecture and integration tests (Docker required)
cd src/frontend && npx ng test --watch=false

# End-to-end: real browser, real API, real database (starts or reuses API on :5080 and frontend on :4200)
cd tests/e2e
npm ci && npx playwright install chromium   # once
npx playwright test
```

Integration tests start their own PostgreSQL 18 container via Testcontainers; they don't touch
the docker-compose database.

### Production

Step-by-step guide: [docs/deployment.md](docs/deployment.md). In short:

```bash
cd deploy && cp .env.example .env     # domain + two passwords
docker compose up -d --build          # https://localhost locally, or your domain on a server
./smoke-test.sh                       # localhost only: checks HTTPS, sessions, backup and restore
```

`dotnet NexusDesk.Api.dll migrate` applies the migrations and exits (the `migrate` container); the API
itself never migrates in production. To run the browser tests against it: `E2E_BASE_URL=https://localhost
npx playwright test` in `tests/e2e`.

### Conventions

- Feature branches and pull requests only; nothing is pushed to `main` directly.
- [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `chore:`, …).
- Architecture and decisions: [docs/architecture.md](docs/architecture.md).
