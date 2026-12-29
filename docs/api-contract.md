# API contract

Base URL: the deployed host (see `docs/deployment.md`) · API prefix `/api/v1` · JSON in, JSON out.
Machine-readable version: `/openapi/v1.json` · browsable: `/scalar/v1`.

## Conventions

- **Auth**: `Authorization: Bearer <access token>` on everything except `/api/v1/auth/register`,
  `/api/v1/auth/login`, `/api/v1/auth/refresh`, `/health/live`, `/health/ready`, `/api/v1/meta`.
- **Idempotency**: `Idempotency-Key: <uuid>` is **required** on `POST /contacts`, `POST /deals` and
  `POST /deals/{id}/stage`. Same key + same body replays the stored response with
  `Idempotent-Replay: true`; same key + different body is `409 idempotency_conflict`; a missing key
  is `400 idempotency_key_required`.
- **Correlation**: send `X-Correlation-Id` and it is echoed back and logged; otherwise one is
  minted. Every error body repeats it as `traceId`.
- **Errors** are RFC 7807 `application/problem+json`:
  ```json
  { "type": "...", "title": "Conflict", "status": 409, "detail": "This deal is already closed.",
    "instance": "/api/v1/deals/…/stage", "traceId": "0HN…", "code": "deal_already_closed" }
  ```
  `code` is stable and meant for clients; `title`/`detail` are for humans.
- **Enums are strings**: `"Negotiation"`, not `4`.
- **Lists** answer `{ "items": [...], "page": 1, "pageSize": 20, "totalItems": 41, "totalPages": 3 }`
  with `?page=&pageSize=` (pageSize max 100).
- **Money** is `amountMinor` (integer minor units) + `currency` (ISO-4217, upper-cased). There is no
  floating-point amount anywhere in the contract. `amountFormatted` is presentation only.

## Auth

| Method | Path | Permission | Notes |
| --- | --- | --- | --- |
| POST | `/auth/register` | anonymous | Creates a workspace **and** its owner in one transaction |
| POST | `/auth/login` | anonymous | Email + password |
| POST | `/auth/refresh` | anonymous | Rotates the refresh token; the old one stops working |
| POST | `/auth/logout` | bearer | Revokes one refresh token |
| GET | `/auth/me` | bearer | Profile, workspace, role and the permission list |

`POST /auth/register`
```json
{ "tenantName": "Acme", "tenantSlug": "acme", "email": "owner@acme.test",
  "password": "DemoPass!123", "fullName": "Acme Owner" }
```
`tenantSlug` is optional (derived from the name). Response `201`:
```json
{ "accessToken": "eyJ…", "accessTokenExpiresAt": "2026-12-29T19:00:00Z",
  "refreshToken": "…", "user": { "id": "…", "tenantId": "…", "tenantName": "Acme",
  "tenantSlug": "acme", "email": "owner@acme.test", "fullName": "Acme Owner",
  "role": "Owner", "permissions": ["ContactsRead", "ContactsWrite", "..."] } }
```
The client renders buttons from `permissions`; the server still enforces each one.

## Contacts

| Method | Path | Permission |
| --- | --- | --- |
| GET | `/contacts` | `ContactsRead` |
| GET | `/contacts/{id}` | `ContactsRead` |
| POST | `/contacts` | `ContactsWrite` + `Idempotency-Key` |
| PATCH | `/contacts/{id}` | `ContactsWrite` |
| DELETE | `/contacts/{id}` | `ContactsWrite` |

```json
{ "fullName": "Mona Adel", "email": "mona@acme.test", "phone": "+201000000000",
  "company": "Acme", "jobTitle": "Buyer", "notes": "Met at Cairo ICT" }
```
`ownerUserId` defaults to the caller and must be an active user of the same workspace.

## Deals

| Method | Path | Permission |
| --- | --- | --- |
| GET | `/deals` | `DealsRead` |
| GET | `/deals/{id}` | `DealsRead` |
| POST | `/deals` | `DealsWrite` + `Idempotency-Key` |
| PATCH | `/deals/{id}` | `DealsWrite` |
| POST | `/deals/{id}/stage` | `DealsWrite` + `Idempotency-Key` |
| DELETE | `/deals/{id}` | `DealsWrite` |

```json
{ "title": "Acme annual licence", "contactId": "…", "amountMinor": 1250000,
  "currency": "EGP", "expectedCloseDate": "2027-01-15" }
```
Stages: `Lead → Qualified → Proposal → Negotiation → Won | Lost`. Moving to `Won` stamps
`closedAt`, queues the `deal.won.notification` job and makes the deal read-only (`409
deal_already_closed` on any further edit or move). Moving to `Lost` also closes it. Reopening goes
back to `Negotiation` and clears `closedAt`.

## Activities

| Method | Path | Permission |
| --- | --- | --- |
| GET | `/activities` | `ActivitiesRead` |
| POST | `/activities` | `ActivitiesWrite` |
| POST | `/activities/{id}/complete` | `ActivitiesWrite` |

Types: `Call`, `Email`, `Meeting`, `Task`, `Note`. An activity must point at a deal or a contact.
Completing twice is not an error: the first completion time is kept.

## Reports, jobs, audit, workspace, people

| Method | Path | Permission | Notes |
| --- | --- | --- | --- |
| GET | `/reports/pipeline` | `ReportsRead` | Totals by stage and currency; cached per workspace, invalidated by writes |
| GET | `/jobs` | `JobsRead` | Background jobs for this workspace |
| GET | `/audit` | `AuditRead` | Newest first |
| GET | `/tenant` | `UsersRead` | Current workspace |
| PATCH | `/tenant` | `TenantManage` | Rename or change plan (Owner only) |
| GET | `/users` | `UsersRead` | People in this workspace |
| POST | `/users` | `UsersManage` | Add a person |
| PATCH | `/users/{id}` | `UsersManage` | Change role or deactivate; the last owner cannot be demoted |

## Host endpoints (no auth)

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/` | Landing page: what this is, where the docs are, how to try it |
| GET | `/health/live` | Liveness: process is up |
| GET | `/health/ready` | Readiness: database reachable (`Healthy` / `Unhealthy`) |
| GET | `/api/v1/meta` | Environment, version, links |
| GET | `/openapi/v1.json` | OpenAPI document |
| GET | `/scalar/v1` | Scalar API reference UI |

## Rate limits

Fixed window per client address: auth `10/min`, writes `60/min`, reads `300/min`. Over the limit:
`429` problem details with a `retryAfter` extension.

## Tenant isolation, as the client sees it

A token belongs to exactly one workspace. Every read and write is scoped to it by the data layer.
Another workspace's id returns `404`, not `403` - the API does not confirm that a row exists
elsewhere. There is no header, query parameter or body field that selects a workspace.
