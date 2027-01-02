# TaskFlow

[![CI](https://github.com/M7MHM/TaskFlow/actions/workflows/ci.yml/badge.svg)](https://github.com/M7MHM/TaskFlow/actions/workflows/ci.yml)
[![CD](https://github.com/M7MHM/TaskFlow/actions/workflows/cd.yml/badge.svg)](https://github.com/M7MHM/TaskFlow/actions/workflows/cd.yml)

TaskFlow is a multi-tenant project and task management API on .NET 10. A company registers as a tenant, gets an
admin account, adds members, and manages projects and their tasks. When a task is completed, a separate
Notifications service receives an integration event over RabbitMQ and records a notification for that tenant.

## Architecture

```mermaid
flowchart LR
    client([Client])

    subgraph api[TaskFlow.Api]
        ctrl[Controllers + middleware<br/>JWT, tenant resolution, rate limiting]
        app[Application<br/>MediatR handlers, validators]
        dom[Domain<br/>aggregates, value objects, events]
        infra[Infrastructure<br/>EF Core, HybridCache, outbox]
        ctrl --> app --> dom
        app --> infra
    end

    subgraph notif[TaskFlow.Notifications]
        cons[Consumer + inbox]
        nap[GET /api/notifications]
    end

    pg[(PostgreSQL<br/>taskflow)]
    pgn[(PostgreSQL<br/>taskflow_notifications)]
    redis[(Redis<br/>L2 cache)]
    mq{{RabbitMQ}}
    mig[[migrator<br/>EF migration bundles]]

    client -->|JWT| ctrl
    client -->|same JWT| nap
    infra --> pg
    infra --> redis
    infra -->|outbox: TaskCompleted| mq
    mq --> cons --> pgn
    nap --> pgn
    nap -->|tenant active?| ctrl
    mig -.->|before start| pg
    mig -.->|before start| pgn
```

| Project | Role |
| --- | --- |
| `TaskFlow.Domain` | Aggregates (Tenant, User, Project, TaskItem), value objects, domain events, `Result`/`Error` |
| `TaskFlow.Application` | Commands/queries (MediatR), validation (FluentValidation), caching contracts |
| `TaskFlow.Infrastructure` | EF Core (Catalog + Tenant contexts), tenant guards, JWT, HybridCache, MassTransit outbox, health checks |
| `TaskFlow.Api` | ASP.NET Core host: controllers, tenant resolution, problem details, rate limiting, health endpoints |
| `TaskFlow.Contracts` | Integration events shared by the API and Notifications |
| `TaskFlow.Notifications` | Separate service: consumes `TaskCompleted` (with an inbox), serves notifications per tenant |

## Run everything with Docker (one command)

Requires Docker with Compose v2.

```bash
cp .env.example .env        # then set JWT_SECRET in .env (generation one-liners are in the file)
docker compose up --build
```

Compose starts PostgreSQL, Redis and RabbitMQ, runs the `migrator` (all EF Core migrations, then exits), and only
then starts the API and the Notifications service. All configuration is passed as environment variables; the only
required value is `JWT_SECRET`, which compose refuses to run without.

| URL | What |
| --- | --- |
| http://localhost:8080/health/ready, `/health/live` | API readiness (503 only when a database is down; Redis or broker down is `Degraded`, still 200) and liveness |
| http://localhost:8081/health/ready, `/health/live` | Notifications readiness and liveness |
| http://localhost:8080/api/... | API (`POST /api/auth/register-tenant` to start) |
| http://localhost:8081/api/notifications | Notifications for the caller's tenant |
| http://localhost:15672 | RabbitMQ management UI (`taskflow` / `taskflow` unless overridden in `.env`) |
| http://localhost:18888 | Aspire dashboard: traces and logs of both services |

The containers run in `Production`, where Swagger is off. Swagger UI is available with `dotnet run` (below) at
http://localhost:5214/swagger.

`deploy/smoke-test.sh` runs the full flow against the running system (register tenant, create project, add task,
complete it, wait for the notification): `bash deploy/smoke-test.sh`. `docker compose down -v` stops everything and
deletes the database volume.

## Local development (`dotnet run`)

1. Set the JWT secret once per service with user-secrets (never in appsettings). PowerShell:

   ```powershell
   $b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
   $secret = [Convert]::ToBase64String($b)
   dotnet user-secrets set "Jwt:Secret" $secret --project src/TaskFlow.Api
   dotnet user-secrets set "Jwt:Secret" $secret --project src/TaskFlow.Notifications
   ```

2. Start only the infrastructure (compose still needs a `.env` with `JWT_SECRET`, see above):

   ```bash
   docker compose up -d postgres redis rabbitmq dashboard
   ```

3. Apply the migrations:

   ```bash
   dotnet tool restore
   dotnet ef database update --project src/TaskFlow.Infrastructure --startup-project src/TaskFlow.Api --context CatalogDbContext
   dotnet ef database update --project src/TaskFlow.Infrastructure --startup-project src/TaskFlow.Api --context TenantDbContext
   dotnet ef database update --project src/TaskFlow.Notifications --startup-project src/TaskFlow.Notifications --context NotificationsDbContext
   ```

   The Notifications service also migrates itself on start in `Development` (only there; elsewhere the migrator
   does it).

4. Run the services:

   ```bash
   dotnet run --project src/TaskFlow.Api              # http://localhost:5214 (Swagger: /swagger)
   dotnet run --project src/TaskFlow.Notifications    # http://localhost:5215
   ```

## Design decisions

- **Shared database, `TenantId` column.** All tenants share one schema; every tenant-owned row carries `TenantId`.
  It is cheaper to run and migrate than database-per-tenant, and the isolation is enforced in code by the guards
  below rather than left to each query.
- **Tenant guards.** Four independent layers, so one mistake does not leak data:
  1. A global EF Core query filter on every `ITenantEntity` in `TenantDbContext` (reads).
  2. `TenantSaveChangesInterceptor` stamps the current tenant on new rows and blocks any update or delete of a row
     that belongs to another tenant (writes).
  3. `TenantEntitiesOnlyConvention` fails model building if `TenantDbContext` maps any type that is not an
     `ITenantEntity` (except MassTransit's outbox/inbox tables), so no unfiltered type can be added by accident.
  4. A database check constraint on every tenant table rejects an all-zero `TenantId`, even from raw SQL.

  On top of that, the tenant comes only from the validated token, and the tenant-resolution middleware checks on
  every authenticated request that the token's tenant still exists and is active (cached for 30 s). The Notifications
  service asks the API the same question on every read (`GET /api/tenants/current/status`, with the caller's token), so
  both reject a deactivated tenant with the same answer and the same delay.
- **Tenant-safe cache keys.** Handlers use `ITenantCache`, which prefixes every key and tag with the current tenant
  (keys themselves never contain a tenant id), so one tenant can never be served another tenant's cached result,
  and a write invalidates only its own tenant's entries by tag. Keys include the query parameters, such as the page.
- **Outbox and inbox.** Integration events are written to a MassTransit transactional outbox in the same database
  transaction as the change that raised them, then delivered to RabbitMQ; the Notifications consumer uses an inbox,
  so redelivered messages are processed once.
- **Domain events dispatch before the commit.** `DomainEventsDispatcherInterceptor` runs handlers in `SavingChanges`,
  so anything they stage (most importantly the outbox rows) is committed atomically with the change: no change
  without its event, no event without its change. Handlers therefore must not have external side effects; that work
  belongs in integration-event consumers.
- **`Result` for expected failures, exceptions for bugs.** Validation, not-found, conflict and authorization outcomes
  are `Result` errors mapped to RFC 7807 problem details with a stable `code`. Exceptions are reserved for broken
  invariants and infrastructure faults (unique-constraint races and concurrent updates are mapped to 409, everything else is a 500 with a
  `traceId` and no internal detail).
- **One trace per request, across both services.** OpenTelemetry traces HTTP requests, database commands and messages,
  so one trace follows a request from "complete task" through the outbox and RabbitMQ to the stored notification. Spans
  carry the tenant and user ids, never names, titles or emails. Health checks and the background polling of the outbox
  and inbox are left out, because they would bury the real requests. The Aspire dashboard keeps its data in memory only,
  so a restart clears it.

## Testing

```bash
dotnet test --solution TaskFlow.slnx
```

| Project | Tests | What |
| --- | ---: | --- |
| `TaskFlow.Domain.UnitTests` | 161 | Aggregates, value objects, invariants |
| `TaskFlow.Api.IntegrationTests` | 128 | HTTP API against real PostgreSQL: tenancy, auth, caching, paging, rate limiting, health |
| `TaskFlow.Notifications.Tests` | 20 | Notifications API, consumer, inbox, health |
| `TaskFlow.EndToEndTests` | 5 | API and Notifications together over a real RabbitMQ |

Integration and end-to-end tests use Testcontainers (Docker is required). The security-critical tests were also
mutation-checked: each guard was disabled by hand and the tests were confirmed to fail, then it was restored.

CI (`ci.yml`) checks formatting, builds with warnings as errors and runs all tests. CD (`cd.yml`) runs the compose
smoke test and publishes `taskflow-api`, `taskflow-notifications` and `taskflow-migrator` to GitHub Container
Registry.

## Known limitations

- Reading notifications needs the API: while it is unreachable, `GET /api/notifications` answers 503. Consuming events
  does not depend on it.
- Changes to the tasks of one project are serialized: of two that overlap, one gets a 409 and has to be retried, even
  when they touch different tasks.
- The API is meant to run as a single instance for now. With more than one, a cached read can be stale for up to
  5 minutes (`Caching:Expiration`) after a change made through another instance, because HybridCache reads a tag's
  invalidation time from Redis only once per process
  ([dotnet/extensions#7411](https://github.com/dotnet/extensions/issues/7411)).
- `register-tenant` still tells callers when an email is already in use. Hiding that needs email verification, which
  does not exist yet; the endpoint is rate limited.
- `AllowedHosts` must be set per environment (`ALLOWED_HOSTS` in `.env`, default `localhost`).
- No refresh tokens: clients log in again when the access token expires.
