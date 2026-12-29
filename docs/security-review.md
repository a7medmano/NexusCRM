# Security review

A review of the code as it is, not of what it intends to be. Written 2026-12-29 against commit
`94c74f1` plus the .NET 11 upgrade. Each finding says what was checked, what holds, and what is
still open.

## What holds, and how it was checked

**Tenant isolation is enforced in the data layer.** `AppDbContext` applies a global query filter to
every `ITenantScoped` entity against `CurrentTenantId`, which is `Guid.Empty` when no tenant is set.
`SaveChanges` refuses to insert a row for another tenant and refuses to move an existing row between
tenants. Proven by `TenantIsolationTests` (integration, over HTTP, two real workspaces) and
`The_tenant_cannot_be_chosen_by_the_client`, which sends tenant ids in a header, a query string and
the body and shows none of them changes the outcome.

**Authorization is permission-based and tested in the refusal direction.** Endpoints require a
permission policy, never a role. `RolePermissionMatrixTests` walks all 4 roles × 12 permissions and
asserts both grant and refusal; `RbacIntegrationTests` asserts the 403s over HTTP. The last owner
cannot be demoted or deactivated.

**Passwords** are PBKDF2 (ASP.NET Core Identity's `PasswordHasher`, HMAC-SHA512, 210k iterations,
128-bit salt). Plaintext is never logged; the password is not echoed in any response.

**Refresh tokens** are random 256-bit values; only their SHA-256 hash is stored, and they rotate on
use (the previous token is revoked). Proven by `A_refresh_token_rotates_and_the_old_one_stops_working`.

**SQL injection**: every query is LINQ through EF Core. There is no string-concatenated SQL and no
`FromSqlRaw` in the codebase (checked with `grep -rn "FromSqlRaw\|ExecuteSqlRaw" src`).

**Mass assignment**: requests are bound to explicit `record` contracts, not to entities. A client
cannot set `TenantId`, `Id`, `CreatedAt`, `ClosedAt` or `Role` by adding a field to the body; unknown
fields are ignored and the listed ones are not part of any request contract.

**Over-posting on roles**: `PATCH /users/{id}` accepts a role from a fixed enum and refuses to
demote the last owner.

**Money**: `long` minor units plus a currency code. No `double`/`float`/`decimal`-to-JSON rounding
path exists, so there is no representation error to exploit.

**Errors**: the global handler turns unexpected exceptions into a generic problem-details response.
Stack traces and connection strings do not reach the client in Production.

**Rate limiting**: three fixed-window policies keyed on client address (auth 10/min, writes 60/min,
reads 300/min). `ForwardedHeaders` only trusts proxies named in `Proxy:KnownProxies`, so a client
cannot forge `X-Forwarded-For` to escape the partition. This is deliberately the safe default: with
no proxy configured the header is ignored, which means on a reverse-proxied host every request looks
like it comes from the proxy until the proxy address is configured. That is a correctness caveat for
the limiter, not a security hole.

**Transport**: HSTS outside Development; HTTPS is terminated by the host. `UseHttpsRedirection` is
not used because the container and the test host speak plain HTTP behind the proxy.

**Headers**: no custom CSP is set. The API returns JSON and a static landing page with no third-party
scripts, so the default protection is acceptable; a CSP would be the next step if the page grows.

**Secrets**: the JWT signing key is validated at startup (length ≥ 32) and comes from configuration
(`JWT__SIGNINGKEY`). No secret is committed: `.env.example` contains placeholders only, and `.env`
is git-ignored.

**Dependencies**: on .NET 11 with ASP.NET Core / EF Core 11.0.1 and
`Npgsql.EntityFrameworkCore.PostgreSQL` 11.0.0. `dotnet list package --vulnerable` reports no known
vulnerable package in the direct graph at the time of writing.

## What is open

1. **No token revocation list for access tokens.** An access token stays valid for its 15 minutes
   after logout. Refresh tokens are revoked, so the exposure window is bounded but not zero.
2. **No account lockout or per-account throttle.** The rate limiter is per address; a distributed
   credential-stuffing attempt against one account is only slowed, not stopped. Lockout with
   backoff is the fix.
3. **No email verification.** Anyone can register any address; the address is unique platform-wide
   but not proven to belong to the person registering.
4. **Audit trail is append-only in code, not in the database.** The app never updates or deletes
   `audit_events`, but a database user with write access could.
5. **No RLS in PostgreSQL.** EF's query filter is the enforcement point; raw SQL would bypass it.
   No endpoint uses raw SQL today.
6. **CORS is origin-allowlisted** (`Cors:AllowedOrigins`). On the demo host the list is empty, so
   no browser origin is allowed; that is safe, and it also means a browser front-end cannot call the
   API until an origin is added.
7. **Redis is optional.** Without it the queue and cache are in-process, which is correct for one
   instance and wrong for two (each instance would have its own queue). The deployment runs a single
   instance on purpose.
