# NexusDesk Architecture

Status: **approved** (2026-12-04). Changes to anything below need a new entry in
the decision log at the bottom.

## 1. Style: modular monolith + Clean Architecture

One deployable ASP.NET Core host (`NexusDesk.Api`) composes independent modules.

```
src/backend/
├── NexusDesk.Api/              composition root, auth, middleware, OpenAPI
├── NexusDesk.SharedKernel/     Entity, AggregateRoot, Result, Money, TenantId, IDomainEvent
└── Modules/<Module>/
    ├── <Module>.Core            domain + application (use cases, ports) – no EF/ASP.NET refs
    ├── <Module>.Infrastructure  DbContext, EF config, migrations, repositories, endpoints
    └── <Module>.Contracts       public surface: integration events, query interfaces
tests/
├── NexusDesk.ArchitectureTests
├── Modules/<Module>.UnitTests
├── NexusDesk.IntegrationTests  WebApplicationFactory + Testcontainers PostgreSQL
└── e2e/                        Playwright
```

Rules (enforced by the compiler where possible, by architecture tests otherwise):

- `Core` never references EF Core, Npgsql or ASP.NET Core.
- Domain types do not depend on application types.
- A module references another module **only** through its `Contracts`.
- Endpoints are thin: bind → call use-case handler → map to DTO. No business logic.

## 2. Key decisions

| # | Decision | Rationale |
|---|---|---|
| D1 | Minimal APIs grouped per module (`MapGroup`) | Less ceremony than controllers; .NET 10 built-in validation |
| D2 | No MediatR; plain handler classes injected into endpoints | Avoids a commercial dependency and indirection |
| D3 | One database, one schema + DbContext + migration history per module | Real boundaries without operating several databases |
| D4 | Shared-DB multi-tenancy: `tenant_id` on every row, EF global query filters + Postgres RLS (Phase 6b) | Cheapest model that scales to many small tenants; RLS as defense-in-depth |
| D5 | UUIDv7 ids generated in the app (`Guid.CreateVersion7()`) | Time-ordered → no index fragmentation; enables keyset pagination |
| D6 | Optimistic concurrency via Postgres `xmin`, exposed as `ETag` / `If-Match` (412 if outdated, 428 if missing where required) | No extra column; prevents lost updates |
| D7 | RFC 9457 Problem Details for errors; `Result` type for domain failures | Standard error contract; exceptions only for bugs |
| D8 | Keyset (cursor) pagination for lists | Constant cost independent of page depth |
| D9 | Money as `numeric(19,4)` + ISO-4217 currency; never floating point | Exact arithmetic |
| D10 | Status columns as `text` + `CHECK`, not PG enums | Easier migrations, simpler EF mapping |
| D11 | Gap-free invoice numbers via `number_sequences` row lock in the issuing transaction | Legal requirement; PG sequences can leave gaps |
| D12 | Frontend: standalone components, signals, zoneless, lazy feature routes, API types generated from OpenAPI | Modern Angular defaults; DTOs cannot drift |

## 3. MVP modules

- **Identity & Tenancy** – Tenant, User, Membership (Owner/Admin/Member)
- **CRM** – Customer (aggregate) with Contacts; status Active/Archived
- **Catalog** – Product (SKU, unit, unit price, tax rate)
- **Billing** – Invoice (aggregate) with Lines and Payments; Draft → Issued → PartiallyPaid/Paid, Cancelled.
  Issued invoices are immutable; lines snapshot product data; customer data is snapshotted on issue.

## 4. API conventions

- Base path `/api/v1`; DTOs only; tenant always from the authenticated session.
- State transitions are explicit actions (`POST /invoices/{id}/issue`), not status PATCHes.
- Health: `/health/live`, `/health/ready`.

## 5. Roadmap

| Phase | Scope |
|---|---|
| 0 | Repo foundation: layout, ignore rules, CLAUDE.md, SDK pin, Docker Compose Postgres |
| 1 | Backend skeleton, test harness, CI |
| 2 | Identity & tenancy |
| 3 | CRM – reference vertical slice (template for all modules) |
| 4 | Catalog |
| 5 | Billing |
| 6a | Invoices for real use: e-invoices (XRechnung, ZUGFeRD), server-side PDF, VAT special cases, invoice language |
| 6b | Security hardening: RLS, audit log, rate limiting (outbox moved to the first feature that sends messages) |
| 6c | Deployment: Docker Compose stack with Caddy (HTTPS), migration step, daily backups, monitoring basics – see docs/deployment.md |

## 6. Open questions

- ~~Authentication~~ – decided 2026-12-08: ASP.NET Core Identity + HTTP-only cookies (see decision log).
- ~~Target market~~ – decided 2026-12-08: Germany (§ 14 UStG, GoBD). E-invoicing (XRechnung/ZUGFeRD) follows in Phase 6.

## Decision log

- 2026-12-04 – Initial architecture approved; Minimal APIs chosen over controllers; MVP scope confirmed.
- 2026-12-04 – Phase 1: stay on .NET 10 LTS (not .NET 11 STS); Microsoft/Npgsql packages pinned to 10.x.
  Tests run on Microsoft.Testing.Platform (xUnit v3), opted in via `global.json`.
  Architecture tests use reflection on assembly references; a type-level rules library (ArchUnitNET)
  is deferred until the first module needs intra-module rules.
  Postgres readiness check is a small in-house class instead of a third-party health-check package.
  Dev connection string lives in user-secrets, never in appsettings.
- 2026-12-08 – Phase 2 (Identity & tenancy):
  - **Auth:** ASP.NET Core Identity (users only, no global roles) + HTTP-only, SameSite=Strict session cookie
    (8 h sliding). No tokens in JavaScript. Roles are per tenant (`Membership`) and travel as claims.
  - **CSRF:** ASP.NET Core Antiforgery, double-submit via `XSRF-TOKEN` cookie / `X-XSRF-TOKEN` header
    (Angular's built-in names); validated for every non-GET under `/api/v1`; rotated on sign-in/out.
  - **Secure by default:** fallback authorization policy requires a signed-in user with a tenant claim;
    public endpoints opt out with `AllowAnonymous()`. Consequence: anonymous requests to unknown routes get 401, not 404.
  - **Tenant isolation:** EF Core global query filters on every tenant-owned entity, reading the tenant from
    `ICurrentUser` (SharedKernel) per query. Cross-tenant reads must use `IgnoreQueryFilters()` explicitly
    (today: login and slug uniqueness only).
  - **Passwords:** min. 12 characters, no composition rules (NIST SP 800-63B); lockout after 5 failures for 15 min;
    unknown emails cost the same time as wrong passwords (no account enumeration).
  - **Rate limiting:** login/register limited per IP (default 10/min, configurable).
  - **Reads vs writes:** writes go endpoint → handler → aggregate → repository; reads project straight
    from the DbContext into DTOs (no domain objects, no tracking).
  - **Strongly typed ids in EF:** value converters for `TenantId`/`UserId`. EF can't model a relationship from a
    typed id to Identity's `Guid` key, so `memberships.user_id → users.id` is added by hand in the migration.
  - **New shared project `NexusDesk.Http`:** Result → Problem Details, antiforgery filter, rate-limit policy names.
  - **No `Identity.Contracts` project yet:** no other module needs anything from Identity beyond `ICurrentUser`.
  - **New dependencies:** EF Core + Npgsql provider, ASP.NET Core Identity EF stores, EFCore.NamingConventions
    (snake_case), EF Core Design + `dotnet-ef` local tool (design time only).
- 2026-12-08 – Phase 3 (CRM, the reference slice for all modules):
  - **Write side per aggregate:** one command class per aggregate (`CustomerCommands`), one method per use case;
    always validate → load → change → save. Validation lives in value objects (`CustomerDetails`, `Address`, …).
  - **Optimistic concurrency (D6) implemented:** `xmin` as EF row version (shadow property, domain stays clean),
    exposed as a strong `ETag` and a `version` field. `If-Match` is **required** for replacing master data
    (missing → 428) and optional for small actions (archive, contacts). Outdated → 412 with code
    `Crm.Customer.Modified`. Every aggregate change touches the root's `updated_at`, so the root row is always
    written and the version covers the whole aggregate. Shared helpers: `EntityTags` in `NexusDesk.Http`,
    `ErrorType.PreconditionFailed` in SharedKernel.
  - **Every change returns the updated resource** (with new ETag), so clients never reload after saving.
  - **Customer numbers:** `C-00001` per tenant via one atomic `INSERT … ON CONFLICT DO UPDATE … RETURNING` on a
    counter table. Outside the save transaction, so numbers can have gaps: acceptable for customers, **not** for
    invoices (Billing keeps D11).
  - **Keyset pagination (D8) implemented:** order `(sort_name, number)` with a matching index; opaque base64url
    cursor; `limit` 1–100 (default 25). Search: `LIKE` on a lower-cased generated `search_text` column with a
    trigram GIN index (wildcards in user input are escaped).
  - **"One primary contact" in the database:** deferred exclusion constraint (added by hand in the migration),
    because a partial unique index can't be deferred and EF may write the two UPDATEs of a primary switch in
    either order.
  - **API contract (D12) implemented:** Debug builds write the OpenAPI document to `src/frontend/openapi/`
    (`Microsoft.Extensions.ApiDescription.Server`); `openapi-typescript` generates `schema.d.ts`. Both files are
    committed; CI fails when either is stale. JSON number handling is strict, so numbers are typed `number`.
  - **No `Crm.Contracts` yet:** nothing outside CRM needs customer data until Billing (Phase 5). An architecture
    test now enforces that modules reference each other only through `*.Contracts` assemblies.
  - **All members may manage customers;** role-based restrictions come when a real need appears.
  - **E2E:** Playwright in `tests/e2e` (own `package.json`, keeps the app's dependencies lean), Chromium only,
    each test registers its own organization. CI runs it against a PostgreSQL service container.
- 2026-12-08 – Phase 4 (Catalog), built along the CRM template without deviations:
  - **Product = one aggregate without children;** archived products are read-only (same rule as customers).
  - **SKU:** required, chosen by the tenant, normalized to upper case, `[A-Z0-9-_./]{1,40}`, unique per tenant.
    Uniqueness is decided by the unique index alone (violation → 409 `Catalog.Product.Sku.Taken`), not by a
    "does it exist?" query first: only the index is also correct under concurrent saves, and it saves a query.
  - **Prices are net**, `Money` mapped as an EF complex type to `unit_price numeric(19,4)` + `currency char(3)` (D9);
    up to 4 decimals, 0 ≤ price ≤ 1 000 000 000. Each product stores its currency; the UI pre-fills the tenant's
    default currency. Billing will require an invoice's lines to share its currency.
  - **Tax rate as a plain percentage** `numeric(5,2)`. Tax *categories* (standard, zero-rated, reverse charge …)
    that e-invoices need are deferred to Phase 5/6 together with the target-market decision.
  - **Units as UN/ECE Rec. 20 codes** from a fixed list (code + DB check constraint), not free text: e-invoices
    (EN 16931) require these codes. Display names live in the frontend; adding a unit needs a migration.
  - **Shared list helpers:** cursor encoding, LIKE escaping, status-filter parsing and page-size clamping moved from
    `CrmQueries` into `NexusDesk.Http.ListQueries` now that two modules use them (no behaviour change for CRM).
  - **No `Catalog.Contracts` yet:** Billing (Phase 5) will add it with a product lookup for invoice lines.
  - **Frontend:** one page for create/edit/archive (a product has no children, so no separate detail page).
    JSON carries prices as numbers; up to 4 decimals and 1 billion stay exact in a JavaScript double, and all
    calculations happen in the backend.
- 2026-12-08 – Phase 5 (Billing), target market **Germany**:
  - **First `*.Contracts` projects:** `Identity.Contracts` (`ICompanyDirectory`), `Crm.Contracts` (`ICustomerDirectory`),
    `Catalog.Contracts` (`IProductCatalog`). Plain records + one interface each, no dependencies; each owning module
    implements and registers its own. Billing.Core references only these, never another module's Core or tables
    (architecture test). Billing copies what it needs at the moment of use instead of joining across schemas.
  - **Company profile in Identity:** the tenant's address, VAT ID / tax number and bank details are a complex
    property of `Tenant` (`company_*` columns). Editing needs the new `ManageOrganization` policy (Owner/Admin);
    the tenant row now has an `xmin` version, so the CRM concurrency rules apply.
  - **Invoice = one aggregate** (lines and payments are children). Status `Draft → Issued → PartiallyPaid → Paid`,
    or `Cancelled`. Only drafts can be edited or deleted; issued invoices are immutable (GoBD).
  - **Gap-free numbers (D11):** `RE-{year}-{00001}` per tenant and calendar year, from a counter row updated by
    `INSERT … ON CONFLICT DO UPDATE … RETURNING` **inside the same transaction** that issues the invoice. The row
    lock serialises concurrent issues; a failed or rolled-back issue gives its number back, so there are no gaps.
    All checks that can fail (`CanIssue`) run before a number is taken. Tested with 10 parallel issues.
  - **Snapshots:** issuing copies the recipient (customer) and issuer (company) into the invoice. Later edits to the
    customer or company never change an issued invoice. Drafts keep the recipient up to date.
  - **German invoice content (§ 14 Abs. 4 UStG):** issuing requires the full issuer address, VAT ID or tax number,
    the recipient's address, a service date (or period), at least one line and a positive total.
  - **Corrections by cancellation (Storno):** an unpaid issued invoice is cancelled by issuing a cancellation invoice
    with the next number and negated lines; the original is marked `Cancelled` and both link to each other. A paid
    invoice can't be cancelled yet (refunds/payment reversal come later).
  - **Money:** line net = quantity × unit price, rounded to cents; VAT per tax rate on the group's net sum
    (not per line), half away from zero, as German practice expects. All lines share the invoice currency.
  - **Dates in German time:** issue/due/payment dates use `Europe/Berlin` (`BillingCalendar`), not UTC, so an invoice
    issued at 00:30 local time gets today's date. The runtime image is now `noble-chiseled-extra`, which
    includes time-zone data (and ICU); the plain chiseled image has neither.
  - **Payments:** recorded manually (amount ≤ amount due, date not in the future); the status follows the sum.
  - **List:** keyset on the invoice id (UUIDv7 = creation order, newest first); filters all/draft/open/paid/cancelled.
  - **`UnitCodes` moved to SharedKernel:** Catalog and Billing validate the same UN/ECE list.
  - **Printing:** the issued invoice renders as a document page with print CSS; "Save as PDF" in the browser.
    Server-side PDF and XRechnung/ZUGFeRD come in Phase 6. Labels are English for now; German document labels
    are a Phase 6 decision together with localisation.
  - **Not yet supported (needs tax categories, Phase 6):** reverse charge, intra-EU supplies, small-business
    exemption (§ 19 UStG), partial credit notes.
- 2026-12-09 – Phase 6 split into 6a (invoices for real use), 6b (security hardening) and 6c (deployment), one PR each.
  Phase 6a decisions:
  - **E-invoice XML written in-house** (`CiiInvoiceWriter`, UN/CEFACT CII D16B, EN 16931), no library: ~250 lines with
    the business terms (BT-…) annotated, full control over the rules below. One writer, two profiles: EN 16931 core
    (embedded in ZUGFeRD) and XRechnung 3.0 (German CIUS: BT-23 process, contact data, electronic addresses).
  - **ZUGFeRD = PDF/A-3b + factur-x.xml + XMP** (profile EN 16931). **QuestPDF** renders the PDF and attaches the XML
    (`DocumentOperation`). New dependency, justified because .NET has no PDF support; its **Community license** is free
    only while annual gross revenue is below USD 1M (accepted by the project owner 2026-12-09) – re-check when that changes.
  - **Documents are stored on first download** (`billing.invoice_documents`, bytes + SHA-256) and served unchanged
    afterwards (GoBD: the original must not change, even when the layout code does). Concurrent first downloads:
    the unique key decides, the loser reads the winner's copy. Drafts get an unsaved preview PDF marked "ENTWURF".
  - **The issued invoice page shows the PDF itself** (iframe); the HTML document and print CSS of Phase 5 are gone,
    so there is one layout, not two.
  - **VAT treatment per invoice** (not per line): Standard (S/Z), SmallBusiness § 19 UStG (E), ReverseCharge (AE),
    IntraCommunitySupply (K), Export (G). Lines keep their own rate; only Standard charges it, so switching back
    restores the rates. Issue checks: § 19 exactly when the company uses it; AE/K need both VAT IDs and a customer
    in another EU country; G a customer outside the EU and the seller's VAT ID. Each exemption prints its legal note
    and carries the VATEX code in the XML. Not supported: services to non-EU customers (category O), § 13b
    domestic reverse charge, mixed treatments on one invoice.
  - **Cancellation in the e-invoice = credit note (381) with positive amounts** + reference to the original (BT-25);
    the PDF shows the familiar negative Stornorechnung. Discount lines become negative quantities (EN 16931 forbids
    negative prices).
  - **Language per customer** (`de`/`en`, CRM), copied to the draft and changeable there; documents use German or
    English texts, number and date formats. The app UI stays English.
  - **XRechnung needs more than § 14 UStG:** seller email + phone, IBAN and the customer's email. Missing data blocks
    only the XRechnung download (409 with the list), never issuing; the ZUGFeRD PDF works without them.
    BT-10 (buyer reference) falls back to the customer number; without a VAT ID the tax number becomes BT-29.
  - **Runtime image:** QuestPDF's native qpdf part needs zlib, which the chiseled image lacks – verified that it crashes
    without it. The Dockerfile copies Ubuntu noble's own `libz.so.1` from the build stage (`LD_LIBRARY_PATH`) instead
    of giving up the chiseled image.
  - **Validation:** integration tests save every generated e-invoice when `EINVOICE_SAMPLES_DIR` is set, for the
    official validators (KoSIT + XRechnung configuration, Mustang). Running them in CI is pending a decision (they are
    third-party Java tools downloaded at test time).
- 2026-12-09 – Phase 6b (security hardening):
  - **Two database logins.** RLS doesn't apply to superusers or table owners, and the API used to log in as the owner.
    Now migrations run as the owner (`ConnectionStrings:PostgresMigrations`) and the API as `nexusdesk_app`
    (`ConnectionStrings:Postgres`): may read/write rows, but not change tables. Migrations create the role if missing
    (without login) and grant rights **table by table** – no default privileges, so a new table is unreachable until
    its migration grants it. Least privilege where the domain allows: payments, stored invoice documents and audit
    entries are insert-only; customers, products and users can't be deleted.
  - **Row-level security** on every table with tenant data outside Identity: policy `tenant_isolation` compares
    `tenant_id` with the session setting `app.tenant_id`; unset → no rows (fail closed). `TenantSessionInterceptor`
    (EF `DbConnectionInterceptor`) sets it on every opened connection from `ICurrentUser` – one extra round trip per
    connection. Session-level, not `SET LOCAL`, because EF runs most queries without a transaction; it is reset on
    every open, and Npgsql resets pooled connections. Not `FORCE`d, so the owner (data migrations) still sees all rows.
  - **Identity tables without RLS:** login reads a user's memberships before a tenant exists in the session, and
    registration creates the tenant. Their isolation stays with the query filters; this is documented, not hidden.
  - **Audit log:** one table `audit.entries`, owned by a new **Audit module** (Infrastructure only: no business rules,
    so no Core). Every module DbContext maps it with `ExcludeFromMigrations()` and writes entries through the shared
    `AuditInterceptor` (EF `SaveChangesInterceptor`) **in the same transaction** as the change: no missed changes,
    no entries for rolled-back ones. Each module declares what is audited (`AuditMap`): aggregate roots as records,
    children as parts of their root (contact → customer, line/payment/document → invoice). Stored: who (user id +
    login name snapshot), when, record + label snapshot, action, changed fields with old/new value (as stored in the
    database, invariant format). Not stored: ids, tenant, timestamps, row versions, generated columns, binary content
    (stored PDFs appear with their SHA-256), Identity's user table (password hashes). One generic interceptor instead
    of code in every command, so new use cases can't forget it. Changes by anonymous requests (only registration,
    which creates the tenant) are not recorded.
  - **Single table vs. one per module:** one table makes the organization-wide log a single indexed query; a
    per-module table would need a cross-module union. The cost is one shared mapping, kept in `NexusDesk.Persistence`.
  - **Audit API:** `GET /api/v1/audit` (filter by entity type/id, keyset pagination by bigint id, newest first),
    owners and admins only. Policy name moved to `NexusDesk.Http.AuthorizationPolicies` so any module can use it.
  - **New shared project `NexusDesk.Persistence`:** tenant session, audit writer, `MigrateAsync` (as owner),
    `NoCurrentUser` for design-time factories. Referenced by every module's Infrastructure (architecture test).
  - **Rate limiting extended:** every `/api` request limited per signed-in user, else per IP (default 300/min);
    PDF/XRechnung per user (30/min); login/registration per IP as before (10/min). 429 answers are Problem Details
    with `code` `RateLimit.Exceeded` and `Retry-After`. Per-IP limits need forwarded headers behind a proxy (6c).
  - **Outbox deferred:** nothing sends messages yet; it comes with the first feature that does
    (e.g. emailing invoices), so it is tested by real use.
  - **Tests run as `nexusdesk_app`:** the whole integration suite now proves the API works with exactly the granted
    rights; extra tests attack RLS directly with SQL (other tenant, no tenant, forbidden statements) and check that
    every tenant table has a policy.
- 2026-12-09 – Phase 6c (deployment, provider-neutral; no live server):
  - **One Docker Compose stack** (`deploy/compose.yaml`) instead of Kubernetes or a platform service: one small
    server is enough for the MVP, the setup runs identically on a laptop, and it stays provider-neutral (any EU
    server with Docker). Separate project name `nexusdesk-prod`, so it never touches the development database.
  - **Caddy as the public web server** (official image, no new code dependency): automatic Let's Encrypt
    certificates with renewal, HTTP→HTTPS, HTTP/3, serves the Angular build and proxies `/api` + `/health` – one
    origin, so cookies stay `SameSite=Strict` and no CORS is needed. Security headers there: HSTS, CSP (`script-src
    'self'`; `style-src` needs `'unsafe-inline'` for Angular component styles), `X-Frame-Options SAMEORIGIN` (the app
    frames its own invoice PDFs), no `Server` header. Angular's critical-CSS inlining is off because it uses an inline
    `onload` handler, which the CSP blocks. Hashed assets cached for a year, `index.html` never.
  - **Migrations as a deployment step:** `dotnet NexusDesk.Api.dll migrate` (same image) applies them as the owner and
    exits; the `api` container starts only after it succeeded and receives only the restricted login's password.
  - **Forwarded headers:** the API trusts `X-Forwarded-For/-Proto` only from the proxy network
    (`ForwardedHeaders:KnownNetworks`, a fixed subnet) – so per-IP rate limits see real clients and cookies know the
    request was HTTPS. Anyone else's forwarded headers are ignored.
  - **Data protection keys on a volume** (`DataProtection:KeysPath`): session and anti-forgery cookies stay valid
    across updates. Stored unencrypted on the server's disk; acceptable while the server itself is trusted.
  - **Networks:** the database network is `internal` (no internet, no published port); only Caddy publishes ports.
  - **Backups:** a `postgres` container runs a small script – daily `pg_dump` (custom format, written under a
    temporary name, then renamed), 14 days retention, `umask 077`; restore with `pg_restore --clean --single-transaction`
    (RLS policies and grants are part of the dump). Off-site copies are documented but not automated (needs a storage
    provider decision).
  - **Monitoring kept minimal:** JSON logs with size limits, restart policies, and `/health/ready` for an external
    uptime monitor. No metrics stack yet – one server doesn't need it.
  - **Tested in CI:** the `Production stack` job builds both images, starts the stack at `https://localhost`, runs
    `deploy/smoke-test.sh` (HTTPS, headers, sessions across restarts, proxy trust, backup → restore) and then the
    Playwright suite through Caddy (`E2E_BASE_URL`). It replaces the former image-only build job.
- 2026-12-09 – Showcase: `deploy/demo-up.sh` starts the production stack locally with demo data, loaded through the
  public API (`deploy/demo/seed-demo.mjs`, no packages), so it follows the same validation and audit rules as real
  use. CI runs exactly this command, so the README's "Try it" can't break silently. README screenshots are generated
  by `tests/e2e/screenshots.mjs` from that demo.
