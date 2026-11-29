# NutritionApi

Production-ready backend for a calories & macro tracker. Clients: web app, Telegram/WhatsApp bots, mobile apps.

**Stack:** .NET 10 (LTS) · ASP.NET Core Web API (controllers) · EF Core + Npgsql/PostgreSQL 16 ·
StackExchange.Redis (cache) · Hangfire on Postgres (queues) · S3-compatible storage (MinIO locally, AWS S3 / Cloudflare R2 in prod) ·
Swashbuckle OpenAPI at `/swagger` · FluentValidation · Polly retries for external HTTP · Serilog ·
xUnit + WebApplicationFactory + Testcontainers.

> **Data attribution:** product data may come from **Open Food Facts** (© Open Food Facts contributors, [ODbL](https://opendatacommons.org/licenses/odbl/))
> and **USDA FoodData Central** (public domain). External lookups are cached into the local `Products` table and tagged with `Source`.

## Projects

```
├── src/NutritionApi          Web host: controllers, middleware, auth, swagger, Hangfire server (dev)
├── src/NutritionApi.Data     Entities, AppDbContext, EF migrations, seed
├── src/NutritionApi.Worker   Hangfire host for production job processing (queues: ai-jobs, health-sync, health-export)
└── tests/NutritionApi.Tests  xUnit: unit (macros, OFF/FDC mapping) + integration (WebApplicationFactory + Testcontainers)
```

## Quick start (docker)

```bash
cp .env.example .env        # fill in JWT_KEY, AES_KEY_BASE64, ...
docker compose up --build
# API:      http://localhost:5080  (Swagger: http://localhost:5080/swagger, Hangfire: /hangfire)
# MinIO:    http://localhost:9001 (minioadmin / from .env)
# Postgres: localhost:5432, Redis: localhost:6379
```

## Quick start (local)

```bash
docker compose up -d postgres redis minio minio-setup   # infra only
cd src/NutritionApi
dotnet run          # http://localhost:5080/swagger  (dev: Hangfire embedded, seed on, mock OIDC/OTP)
cd src/NutritionApi.Worker && dotnet run                 # optional separate worker
```

Migrations run automatically at startup (`MigrateAsync`); to manage manually:

```bash
dotnet tool run dotnet-ef migrations add <Name> --project src/NutritionApi.Data --startup-project src/NutritionApi
dotnet tool run dotnet-ef database update --project src/NutritionApi.Data --startup-project src/NutritionApi
```

## Configuration

Config comes from `appsettings.json` + environment variables (see `.env.example`; `__` = `:` in env vars, e.g. `ConnectionStrings__Default`).

| Key | Purpose |
|---|---|
| `ConnectionStrings:Default` | Postgres connection string |
| `ConnectionStrings:Redis` | Redis; `disabled` → in-memory fallback |
| `Jwt:Key` | HMAC signing key (dev). Asymmetric/KMS in prod |
| `Aes:KeyBase64` | 32-byte base64 key, AES-256-GCM for integration tokens (KMS in prod) |
| `S3:*` | Endpoint (empty = AWS), keys, bucket. `S3:UseFake=true` for tests |
| `ExternalApis:UsdaApiKey` | api.data.gov key for USDA FDC |
| `Auth:MockOidc` / `Auth:MockOtp` | **dev only** mocks for OIDC id_tokens and OTP delivery |
| `Hangfire:RunServerInWeb` | run Hangfire inside the web host (dev) |
| `Health:PushSignatureSecret` | HMAC secret for `/v1/health/push` signatures |

## API overview (all under `/v1`)

- **Auth** — `POST /auth/google|/auth/apple` (OIDC id_token), `POST /auth/email` + `/auth/email/verify` (OTP),
  `POST /auth/phone/otp` + `/auth/phone/verify`, `POST /auth/refresh` (rotation, SHA-256-hashed in DB), `POST /auth/logout`.
  Issues JWT pair: 15-min access + 30-day refresh.
- **Me** — `GET/PUT /me`, `GET/PUT /me/profile`, `GET/PUT /me/goals`, `DELETE /me` (GDPR erasure: DB cascade + S3 objects + audit record).
- **Products** — `GET /products?barcode=` (chain: local → Open Food Facts v3 → USDA FDC; 404 → create flow),
  `GET /products/search?q=` (chain: local trgm → Open Food Facts v3 search → USDA FDC; external hits cached as `Product`),
  `GET /products/off-search?q=&page=` (live Open Food Facts v3 search, not persisted),
  `POST /products`, `GET/PUT /products/{id}`, `POST /products/{id}/photos` (presigned S3 PUT + OCR job).
- **Scan/AI** — `POST /scan/barcode`, `POST /scan/label` (presign → Hangfire `AiJob` type=Label), `GET /ai-jobs/{id}`,
  `POST /diary/parse` (LLM proposes items for confirm), `POST /diary/entries/quick-add` (parse+log, bots), `POST /diary/entries/confirm`.
- **Diary** — `GET /diary?date=` (cursor pagination), `POST /diary/entries` (idempotent via `ClientId` + `Idempotency-Key`),
  `PUT/DELETE /diary/entries/{id}` (soft delete). Items store a macro **snapshot** at log time.
- **Recipes** — CRUD `/recipes`, `POST /recipes/{id}/items` (recomputes `Total`/`PerServing` jsonb), `POST /recipes/{id}/log`.
- **Meal plans** — CRUD `/meal-plans`, `PUT /meal-plans/{id}/items`, `POST /meal-plans/{id}/grocery-list` (aggregates by product, sums grams).
- **Grocery** — CRUD `/grocery-lists`, `POST /grocery-lists/{id}/items`, `PATCH /grocery-items/{id}`.
- **Health** — `GET/POST /weight` (`unique(UserId, ClientId)`), `GET/POST /activities` (`unique(Source, ExternalId)`),
  `POST /health/push` (on-device Apple/Samsung/Huawei push, HMAC-signed).
- **Integrations** — `GET /integrations/providers`, `POST/GET /integrations/{p}/connect|callback`, `POST /integrations/{p}/sync`,
  `POST /integrations/{p}/export` → `GET /exports/{id}` (FHIR-style bundle: energy/protein/carbs/fat/fiber/sugar/sodium observations,
  body-weight samples, active-energy; uploaded to S3, presigned download).
- **Stats** — `GET /stats/daily?from=&to=`, `GET /stats/weight` (7-day moving average), `GET /stats/progress?period=week|month`.

Cross-cutting: cursor pagination (`cursor`/`limit`/`nextCursor`), `Idempotency-Key` middleware on writes (24 h replay),
rate limiting (stricter on `/auth/*` and `/diary/parse`), FluentValidation on all inputs, `AuditLog` on sensitive actions,
soft deletes + `client_id` unique constraints for sync.

## Background jobs (Hangfire, Postgres storage)

| Queue | Jobs |
|---|---|
| `ai-jobs` | label OCR (vision behind `IVisionOcrService`, mock in dev), text/voice parse (`ILlmService`, mock in dev) |
| `health-sync` | recurring (30 min) pull of weight/activities from ServerOAuth providers (google_fit, garmin, fitbit) |
| `health-export` | build FHIR-style export bundle → S3 → mark `Export` done |

Retries via `[AutomaticRetry]`; failures land in Hangfire's failed/dead states (dashboard at `/hangfire` in dev).

## Tests

```bash
dotnet test                                    # unit + integration (integration needs Docker for Testcontainers)
dotnet test --filter "Category!=Integration" # unit only
```

Integration tests spin up Postgres via Testcontainers and stub Open Food Facts / USDA FDC with a local HTTP server.

## Security notes

- JWT bearer; refresh tokens stored hashed (SHA-256) with rotation + revocation.
- Integration OAuth tokens encrypted at rest with AES-256-GCM (key from env; KMS in prod).
- Presigned S3 uploads with size + content-type limits; no direct S3 access from clients.
- `Auth:MockOidc` / `Auth:MockOtp` must stay `false` outside local dev.
- No secrets in git: `.env` is gitignored, `.env.example` has placeholders only.
