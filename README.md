# NexusCRM

A multi-tenant CRM API. One database, many workspaces, and a hard rule that a workspace can never
read or write another one's rows - enforced by the data access layer, not by a `where` clause
somebody has to remember.

.NET 11 · ASP.NET Core Minimal APIs · EF Core 11 · PostgreSQL · Redis · xUnit

**Status:** the API builds clean on **.NET 11** (SDK 11.0.101, warnings as errors), 78 unit
tests and 19 integration tests pass against a real PostgreSQL (Neon). CI is committed but has not
run yet: GitHub Actions minutes on this account are exhausted until 2027-01-01. Live deployment is
described in `docs/deployment.md`.

---

## What this project is for

A CRM is the natural home for the three things that break in a real multi-tenant SaaS:

1. **Leaking one customer's data to another.** The usual cause is a `WHERE TenantId = @tenantId`
   that somebody forgot on one query out of two hundred.
2. **Permissions that are only tested in the "allow" direction.** A viewer who can't see the button
   can still call the endpoint.
3. **Writes that happen twice.** The client times out, retries, and now there are two deals with
   the same name and two notification emails.

NexusCRM answers each one where it can be enforced, and then proves it with a test that runs the
bad case instead of describing it.

## The four decisions that carry the design

**1. The tenant lives in the token, and the query filter enforces it.**
`AppDbContext` applies a global query filter to every entity that implements `ITenantScoped`. The
filter compares against `CurrentTenantId`, which is `Guid.Empty` when no tenant is set - so the
failure mode is *no rows*, never *all rows*. `SaveChanges` refuses to write a row for another
tenant and refuses to move a row between tenants. A client cannot choose a tenant: there is no
header, query string or body field for it. See `docs/architecture.md`.

**2. Endpoints ask for a permission, never a role.**
`RolePermissions` holds the whole matrix in one table. Endpoints call
`RequireAuthorization(RolePermissions.Policy(Permission.DealsWrite))`. The unit suite walks every
(role, permission) pair and asserts both the grant and the refusal; the integration suite asserts
the 403s over HTTP.

**3. Critical writes need an `Idempotency-Key`.**
Creating a contact, creating a deal and moving a deal's stage. Same key and same body returns the
stored response with `Idempotent-Replay: true` and creates nothing; the same key with a different
body is a 409.

**4. The database is the queue's source of truth.**
A job is a row (`jobs`) plus an id in Redis. The worker sets the tenant from the message before it
touches anything, retries with exponential backoff, and on startup re-enqueues every queued row -
so a flushed Redis loses time, not work. Without Redis the app still runs: the queue and the
report cache fall back to in-process implementations.

## Roles

| Role | Can | Cannot |
| --- | --- | --- |
| Owner | everything, including the workspace name and plan | - |
| Admin | people, contacts, deals, activities, reports, audit, jobs | rename the workspace or change its plan |
| SalesRep | contacts, deals, activities, reports | manage people, read the audit trail, read jobs |
| Viewer | read contacts, deals, activities, reports | write anything |

Only an owner can create or demote another owner, and the last active owner cannot be removed:
that request is a 409 `last-owner`.

## Run it

```bash
cp .env.example .env      # fill in JWT__SIGNINGKEY and SEED__DEMOPASSWORD
docker compose up --build
```

API on <http://localhost:5081>, landing page at `/`, interactive reference at `/scalar/v1`,
OpenAPI document at `/openapi/v1.json`, readiness at `/health/ready`.

Without Docker:

```bash
export CONNECTIONSTRINGS__DEFAULT="Host=...;Database=nexuscrm;Username=...;Password=..."
export JWT__SIGNINGKEY="$(openssl rand -base64 48)"
export SEED__ENABLED=true SEED__DEMOPASSWORD='DemoPass!123'
dotnet run --project src/NexusCRM.Api
```

The seeder creates two workspaces: `acme` (owner, admin, rep and viewer accounts at
`@acme.test`) and `globex` (`owner@globex.test`), each with its own contacts, deals and activities.
Sign in as both and the two lists never mix.

## Two minutes, by hand

```bash
# 1. create a workspace - the first account is its owner
curl -sX POST http://localhost:5081/api/v1/auth/register \
  -H 'Content-Type: application/json' \
  -d '{"tenantName":"Acme Robotics","email":"you@example.com","password":"Sup3rSecret!42","fullName":"Your Name"}'

# 2. create a contact - the key makes the write safe to retry
curl -sX POST http://localhost:5081/api/v1/contacts \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -H 'Idempotency-Key: 8f14e45f-ea3a-4b7a-9d1c-1c2a3b4c5d6e' \
  -d '{"fullName":"Hassan Ibrahim","email":"hassan@cairometal.test","company":"Cairo Metal Works"}'

# 3. the same request again: 200, Idempotent-Replay: true, still one contact
```

## Money

Deal amounts are integers in the currency's minor unit: `125000` is `1,250.00`. The pipeline report
groups totals per currency, because adding EGP to USD is not a number.

## Tests

```bash
dotnet test tests/NexusCRM.Tests -c Release --filter Category=Unit

TEST_DATABASE_CONNECTION="Host=...;Database=postgres;Username=...;Password=..." \
  dotnet test tests/NexusCRM.Tests -c Release --filter Category=Integration
```

The integration suite creates a database of its own, migrates it with the real migrations, runs
against the real HTTP pipeline, and drops it afterwards. When `TEST_DATABASE_CONNECTION` is not
set those tests are skipped rather than passing against nothing.

What the suite asserts, in the cases that matter:

- workspace B cannot list, read, update or delete workspace A's contact or deal, cannot attach a
  deal or an activity to A's rows, and cannot see A's audit trail or jobs;
- the tenant cannot be chosen by a header or a query string;
- a viewer gets 403 on every write, a sales rep gets 403 on people/audit/jobs, an admin gets 403 on
  the workspace itself, and the last owner cannot be demoted;
- a replayed `Idempotency-Key` returns the first response and creates one row; the same key with a
  different body is a 409;
- winning a deal closes it, edits and further moves are 409, and the queued notification job runs
  to `Succeeded` through the production processor;
- the report is served from cache on the second read and recomputed after a write.

## Layout

```
src/NexusCRM.Domain            entities and rules, no framework references at all
src/NexusCRM.Infrastructure    EF Core, tenancy, security, Redis queue and cache
src/NexusCRM.Api               endpoints, contracts, application services, landing page
src/NexusCRM.Migrations.PostgreSql   the schema history
tests/NexusCRM.Tests           unit + integration
docs/                          architecture, requirements, API contract, security review, read-first
scripts/                       end-to-end check against a running instance
```

## License

MIT. See `LICENSE`.
