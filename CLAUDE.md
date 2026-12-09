# NexusDesk - Project Instructions

## Project Overview
NexusDesk is a professional business management
system built as a modular monolith.

See `docs/architecture.md` for the approved architecture, domain model,
schema and roadmap.

## Tech Stack
- Frontend: Angular + TypeScript (`src/frontend`)
- Backend: C# / ASP.NET Core Minimal APIs on .NET 10 (`src/backend`)
- ORM: Entity Framework Core
- Database: PostgreSQL 18
- Testing: xUnit + Testcontainers (backend), Vitest (frontend unit), Playwright (e2e)
- Infrastructure: Docker

## Architecture
- Follow Clean Architecture principles.
- Keep Domain independent from Infrastructure.
- Use Dependency Injection.
- Separate business logic from endpoints (Minimal APIs; endpoints stay thin).
- Use DTOs for API communication.
- Modules: Identity, Crm, Catalog, Billing. Each = `Core` / `Infrastructure` / `Contracts`.
- Audit module (Infrastructure only) owns `audit.entries`; every module writes it via `NexusDesk.Persistence`.
- Database security: the API logs in as `nexusdesk_app`. A migration that adds a table must grant that role
  exactly the rights it needs and, for tenant data, enable row-level security (see `AddAuditAndRowLevelSecurity`).
- Modules talk to each other only via `Contracts`. No cross-module DB foreign keys.
- One PostgreSQL schema and one DbContext per module.
- API contract: after changing endpoints or DTOs, `dotnet build src/backend/NexusDesk.Api` and
  `npm run generate:api` (in `src/frontend`); commit `openapi/` and `core/api/schema.d.ts`. Never edit them by hand.
- Follow the CRM module as the template for new modules (see the Phase 3 entry in docs/architecture.md).
- Production: `deploy/` (compose.yaml, Caddy, backups; docs/deployment.md). A new backend project must also be
  copied in `src/backend/NexusDesk.Api/Dockerfile`; CI's "Production stack" job builds and smoke-tests it all.

## Coding Standards
- Use strict TypeScript.
- Prefer async/await.
- Avoid unnecessary database queries.
- Consider performance and algorithmic complexity.
- Write maintainable and testable code.
- Avoid unnecessary abstractions.

## Testing
- Write unit tests for business logic.
- Write integration tests for API endpoints.
- Test important frontend workflows.

## Git
- Use Conventional Commits.
- Never commit secrets.
- Never push directly to main.
- Use feature branches.

## Important
- Understand existing code before changing it.
- Explain architectural decisions.
- Never introduce dependencies without justification.
- Ask before destructive operations.
