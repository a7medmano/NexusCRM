# Architecture

NexusCRM is one deployable process and one PostgreSQL database. Inside it, four projects with a
one-way dependency chain:

```
NexusCRM.Api  ──▶  NexusCRM.Infrastructure  ──▶  NexusCRM.Domain
      │                     │
      └──────────▶  NexusCRM.Migrations.PostgreSql
```

- **Domain** has no package references at all. Entities, the role/permission matrix, money and
  slug rules live here, and a `using Microsoft.EntityFrameworkCore` in this project is a bug.
- **Infrastructure** owns EF Core, the tenancy filter, JWT issuing, password hashing, the Redis
  queue and cache, and the job worker.
- **Api** owns endpoints, request/response contracts, the application services (one per use case)
  and the landing page.
- **Migrations.PostgreSql** is the schema history, separate so the API never references the
  provider's design-time pieces at runtime.

The API is Minimal APIs with endpoint groups; there are no controllers.

## The request pipeline

Order is deliberate:

1. `UseForwardedHeaders` restores the client address, but only for proxies named in
   `Proxy:KnownProxies`. With nothing configured, `X-Forwarded-For` is ignored, so a client cannot
   spoof its address to escape the rate limiter.
2. `CorrelationIdMiddleware` reads or mints `X-Correlation-Id` and puts it on the response and the
   log scope. Every error body carries the same value as `traceId`.
3. `UseExceptionHandler` with a `GlobalExceptionHandler` that turns domain exceptions into
   RFC 7807 `application/problem+json` with a stable `code` (`deal_already_closed`,
   `idempotency_conflict`, ...) instead of a stack trace.
4. HSTS outside Development, then static files. The landing page on `/` is served before the rate
   limiter on purpose: a page hit is not API traffic.
5. CORS (configured origins only), rate limiter, authentication, authorization, endpoints.

OpenAPI is generated at `/openapi/v1.json` and the Scalar reference UI is served on `/scalar/v1`
in every environment, because the document is public anyway and a reviewer should be able to read
the contract without cloning the repo.

## Tenancy: enforced in the data layer, not in a `where` clause

Every tenant-owned entity implements `ITenantScoped`. `AppDbContext` applies a global query filter
to each of them:

```csharp
builder.Entity<Contact>().HasQueryFilter(entity => entity.TenantId == _tenant.CurrentTenantId);
```

`CurrentTenantId` comes from the JWT's `tenant` claim, set once per request by `TenantContext`.
When no tenant is set it is `Guid.Empty`, which matches no row. The failure mode is therefore
**no rows**, never **all rows** - the opposite of the usual accident.

Writes are guarded too: `SaveChanges` stamps `TenantId` on new `ITenantScoped` rows, throws if a
row carries a different tenant, and throws if an existing row's tenant changed. A client cannot
choose a workspace: there is no header, query-string parameter or body field for it, and the
integration test `The_tenant_cannot_be_chosen_by_the_client` proves that adding one changes nothing.

## Roles and permissions

Endpoints never ask for a role. They ask for a permission:

```csharp
.RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))
```

`RolePermissions` holds the whole matrix in one table (`Permissions.cs`). Roles: Owner, Admin,
SalesRep, Viewer. Permissions: Contacts/Deals/Activities read and write, ReportsRead, UsersRead,
UsersManage, TenantManage, AuditRead, JobsRead.

The unit suite walks **every** (role, permission) pair and asserts both directions - granted and
refused - so a permission cannot silently widen. The integration suite asserts the refusals over
HTTP: a viewer gets 403 on every write, a sales rep on people/audit/jobs, an admin on the workspace
itself, and the last owner cannot be demoted or removed.

## Tokens

- Access token: HS256 JWT, 15 minutes, claims `sub`, `tenant`, `role`, `email`, plus one claim per
  permission. Signing key must be at least 32 characters and is validated at startup.
- Refresh token: 7 days, random 256-bit value. Only its SHA-256 hash is stored (`refresh_tokens`),
  and it rotates on every use - the old one stops working, which the integration suite asserts.
- Passwords: PBKDF2 via ASP.NET Core Identity's `PasswordHasher` (HMAC-SHA512, 210k iterations),
  behind an `IPasswordHasher` seam so a future algorithm change has one place to land.

## Idempotency

Critical writes - create contact, create deal, move a deal's stage - require an `Idempotency-Key`
header. The filter stores the key, a hash of the request the endpoint actually received, and the
response body.

- Same key, same body: the stored response is returned with `Idempotent-Replay: true` and nothing
  is created.
- Same key, different body: `409 idempotency_conflict`.
- No key on a critical write: `400 idempotency_key_required`.

The hash is taken from the bound request DTO, not the raw body stream: endpoint filters run after
model binding, so a raw-stream hash would see an empty body and treat every replay as a conflict.
That bug was found by the integration suite and fixed in `94c74f1`.

## Background jobs

A job is a row in `jobs` **and** a message on the queue. The row is the source of truth:

- `JobDispatcher` inserts the row and enqueues its id (Redis list when configured, in-process
  channel otherwise).
- `JobWorker` pops an id, loads the row, sets the tenant from the row **before** touching any
  entity, runs the handler, and marks the row `Succeeded` or reschedules it with exponential
  backoff up to `Jobs:MaxAttempts`.
- On startup the worker re-enqueues every row still `Queued` or due, so flushing Redis loses time,
  not work.
- `MaintenanceScheduler` sweeps for stale rows every `Jobs:SweepIntervalMinutes`.

Handlers are dispatched by name (`deal.won.notification`), so the queue message stays a plain id
and the payload lives in the database.

## Caching

The pipeline report is cached per tenant in Redis (`DashboardCache`), keyed by tenant id, and
invalidated by every deal/contact/activity write in that tenant. Without Redis the cache falls back
to an in-process implementation with the same interface, so the app runs unchanged on a host with
no Redis.

## Rate limiting

Three fixed-window policies, partitioned by client address: auth 10/min, writes 60/min, reads
300/min. Rejections are `429` problem details with a `retryAfter` extension.

## Schema

Nine tables: `tenants`, `users`, `refresh_tokens`, `contacts`, `deals`, `activities`,
`audit_events`, `idempotency_records`, `jobs`. Money is stored as `bigint` minor units plus a
three-letter currency - never a floating-point type. Timestamps are `timestamptz` in UTC.

## .NET version

The solution targets **net11.0** (SDK 11.0.101). It was built on .NET 10 and moved to 11 on
2026-12-29: package lines went to ASP.NET Core / EF Core 11.0.1 and
`Npgsql.EntityFrameworkCore.PostgreSQL` 11.0.0, and no source change was needed - the build is
clean with warnings as errors and the full test suite passes on the new runtime.

## What this design does not do

- No row-level security in PostgreSQL. Tenancy is enforced by the EF query filter and the
  `SaveChanges` guard. Raw SQL that bypasses EF would bypass both, which is why no endpoint uses
  raw SQL.
- No distributed lock on the job queue. Two workers can pick the same id after a Redis failure;
  the row's state transition is the arbiter, so the second one is a no-op rather than a duplicate.
- No soft delete. A deleted contact is gone; the audit trail records that it happened.
