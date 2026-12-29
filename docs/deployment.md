# Deployment

## What the app needs

| Need | Required | Notes |
| --- | --- | --- |
| PostgreSQL 14+ | yes | Neon works; connection string in `ConnectionStrings__Default` |
| .NET runtime | yes | The app targets **net11.0**, so the host must have the .NET 11 runtime (or build with the .NET 11 SDK) |
| Redis | no | Without it the queue and the report cache fall back to in-process implementations |
| JWT signing key | yes | ≥ 32 characters, `Jwt__SigningKey` |

## Environment variables

Names use the ASP.NET Core `Section__Key` convention.

| Variable | Example | Notes |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` | |
| `ConnectionStrings__Default` | `Host=…;Database=nexuscrm;Username=…;Password=…;SSL Mode=Require` | Neon pooler string |
| `ConnectionStrings__Redis` | `host:6379,password=…` | optional |
| `Jwt__Issuer` / `Jwt__Audience` | `NexusCRM` / `NexusCRMClient` | |
| `Jwt__SigningKey` | 48 random bytes, base64 | ≥ 32 chars, validated at startup |
| `Database__MigrateOnStartup` | `true` | runs the EF migrations on boot |
| `Seed__Enabled` | `true` | seeds the demo workspace (needs `Seed__DemoPassword`) |
| `Seed__DemoPassword` | `DemoPass!123` | demo owner's password |
| `Cors__AllowedOrigins__0` | `https://app.example.com` | optional; empty means no browser origin |
| `Proxy__KnownProxies__0` | the reverse proxy's IP | so the rate limiter sees the real client address |

## MonsterASP (Git deploy)

1. **Websites → Add website → Free plan → free subdomain → EU datacenter → My own application.**
2. **Manage → Git deploy:** repository `https://github.com/a7medmano/NexusCRM`, branch `main`.
   The repo is public, so no credentials are stored on the host.
3. **Manage → Settings → Environment variables:** the table above. At minimum the connection string,
   the JWT key, `Database__MigrateOnStartup=true`.
4. **Git deploy → Pull latest → Build & publish.** The host builds
   `src/NexusCRM.Api/NexusCRM.Api.csproj` from source, so its build server's SDK decides whether the
   project can be compiled at all.
5. Verify (below). The free plan recycles the app pool when idle, so the first request after a quiet
   period is slow.

### .NET 11 on this host (checked 2026-12-29)

The control panel's ASP.NET setting still offers `.NET 10.x/9.x/.../Core` and has no .NET 11 entry,
but the Git-deploy build server does have the .NET 11 SDK: a `net11.0` solution builds and publishes
there (build log: `NexusCRM.Api -> ...\bin\Release\net11.0\NexusCRM.Api.dll`, `Publish OK`). The
label is stale; the runtime is not. If a future publish ever fails on the target framework, the
first thing to check is the SDK version in the build log.

### Live instance

- Address: `http://nexuscrm.tryasp.net` (the Free plan needs a manual support ticket before a
  Let's Encrypt certificate is issued; the request is open)
- Configuration lives in **Scripting → Environment variables** on the host, not in a file in the
  repository: `ASPNETCORE_ENVIRONMENT`, `ConnectionStrings__Default`, `Jwt__SigningKey`,
  `Database__MigrateOnStartup`, `Seed__Enabled`, `Seed__DemoPassword`.
- `scripts/e2e.sh http://nexuscrm.tryasp.net` passes 22/22 against it.

## Docker

```bash
cp .env.example .env      # then edit the secrets
docker compose up --build
curl -s localhost:8081/health/ready
```

The image is multi-stage (`sdk:11.0` → `aspnet:11.0`), runs as a non-root user on port 8080, and
reads the same environment variables. Compose brings up PostgreSQL 16 and Redis 7 alongside.

## Verify a deployment

```bash
BASE=https://<host>
curl -s -o /dev/null -w '%{http_code}\n' $BASE/health/live          # 200
curl -s $BASE/health/ready                                          # {"status":"Healthy",...}
curl -s $BASE/api/v1/meta                                           # environment + version
scripts/e2e.sh $BASE                                                # the whole product, end to end
```

`scripts/e2e.sh` registers a workspace, signs in, writes with an idempotency key and replays it,
moves a deal through the pipeline, reads the report, and then proves a second workspace cannot see
any of it. It exits non-zero on the first mismatch.
