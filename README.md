# ProtectYou Claims Workbench

A local demo of a motor and property claims workbench for insurance adjusters and a read-only Claims Manager. It is a pure .NET 11 web API plus an Angular single-page app, built with Spec-Driven Development (SDD) for the hiring panel. All data is synthetic. Payments and letters are simulated.

> This README describes the merged MVP plus the four stretch features: Manager dashboard (S1), payment approval (S2), claimant email (S3) and the India surveyor advisory (S4). Claimant email (S3) is on its own branch until merged; its rows are marked below.

## What is built today

| Area | State |
|---|---|
| Solution, layering, build settings, CI | Built |
| PostgreSQL schema, migrations, `migrate` verb | Built |
| Domain rules, letters, audit summaries | Built |
| API host: environment allow-list, loopback-only binding, error model, security headers, request log, configuration seam, resources | Built |
| Users, password verifier, seed-if-empty, `reseed` verb | Built |
| Sign-in, role policies, 40 endpoints (reference, caseload, claim reads, commands, notes, documents, messages) | Built |
| Rate limiting and request timeouts (H54) | Built |
| Seed claims (parts 1 and 2) | Built |
| Angular app: sign-in, caseload lists, claim page, dialogs, documents, messages | Built |
| Demo-mode build served by the API, Playwright E2E, timing checks | Built |
| S1 Manager dashboard (E41, Dashboard tab, ageing buckets, per-currency totals) | Built |
| S2 Payment approval (E42-E44, thresholds, Manager approval queue, seed claims UK-MOT-000193 and UK-MOT-000194) | Built |
| S3 Claimant email (E45, simulated, "Claimant emails" thread, migration `0005_S3_ClaimantEmail`) | Built |
| S4 India motor surveyor advisory chip | Built |
| T8.10 stress dataset D2 (`reseed --dataset d2`), report-only performance tests | Built |

## Prerequisites (Windows)

- .NET SDK 11.0.101 or a later patch (pinned in `global.json`).
- Node.js 26 and npm 11 (the lock file is `src/frontend/package-lock.json`).
- PostgreSQL 18 on `localhost:5432`, with `psql` on your `PATH` (add your PostgreSQL bin folder, for example `C:\Program Files\PostgreSQL\18\bin`).
- PowerShell. All commands below are PowerShell, run from the repository root.

## Set-up (one time)

### 1. Database login and databases

An administrator creates a dedicated non-superuser login that owns both databases. The demo never uses `postgres` (SEC-16). Run as `postgres`, replacing the placeholder with a password you choose:

```powershell
psql -h localhost -U postgres -d postgres -c "CREATE ROLE protectyou LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '<your-local-password>'"
psql -h localhost -U postgres -d postgres -c "CREATE DATABASE protectyou OWNER protectyou"
psql -h localhost -U postgres -d postgres -c "CREATE DATABASE protectyou_test OWNER protectyou"
```

Never reuse the throwaway passwords in `.github/workflows/ci.yml` for this login (SEC-18).

### 2. `pg_hba.conf`

Confirm that `pg_hba.conf` accepts the `protectyou` login only from `127.0.0.1/32` and `::1/128`, with `scram-sha-256`. The Windows installer often sets `listen_addresses='*'`, so this file is what limits network access:

```
host  protectyou       protectyou  127.0.0.1/32  scram-sha-256
host  protectyou       protectyou  ::1/128       scram-sha-256
host  protectyou_test  protectyou  127.0.0.1/32  scram-sha-256
host  protectyou_test  protectyou  ::1/128       scram-sha-256
```

Reload PostgreSQL after editing it.

### 3. `pgpass.conf`

So that `psql -w` can run without a prompt, add one line to `%APPDATA%\postgresql\pgpass.conf` (create the folder and file if missing):

```
localhost:5432:*:protectyou:<your-local-password>
```

### 4. User-secrets

Secrets are never committed. Store the connection string and the shared demo password with `dotnet user-secrets`. The connection string host must be loopback, the user `protectyou`, and it must not contain `Include Error Detail`:

```powershell
dotnet user-secrets set "ConnectionStrings:Workbench" "Host=localhost;Port=5432;Database=protectyou;Username=protectyou;Password=<your-local-password>" --project src/backend/ProtectYou.Api
dotnet user-secrets set "Demo:Password" "<demo-password>" --project src/backend/ProtectYou.Api
```

Environment variables `ConnectionStrings__Workbench` and `Demo__Password` override user-secrets. The API refuses to start if either value is missing or invalid.

### 5. Front end

```powershell
npm ci --prefix src/frontend
```

## Running

There is no `launchSettings.json`. Every `dotnet run` uses `--no-launch-profile` and sets the environment explicitly. The API starts only as `Development` or `Demo`, listens on `http://localhost:5080` only, and refuses any non-loopback binding.

### Host verbs

`migrate` applies the migrations and exits. `reseed` empties the database and seeds the demo data again, then exits (add `--dataset d2` for the 5,000-claim stress dataset, see "Stress dataset D2"); it runs only in an allowed environment against a loopback database. On a normal start an empty database (no staff user) is seeded automatically (seed-if-empty).

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/backend/ProtectYou.Api --no-launch-profile -- migrate
dotnet run --project src/backend/ProtectYou.Api --no-launch-profile -- reseed
```

Adding a migration (developers only; `dotnet-ef` is pinned in the root `.config/dotnet-tools.json`):

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/backend/ProtectYou.Infrastructure --startup-project src/backend/ProtectYou.Api --output-dir Persistence/Migrations
```

Run `reseed` before every walkthrough so the demo claims start in their documented state and their dates are relative to today.

### Stress dataset D2

```powershell
dotnet run --project src/backend/ProtectYou.Api --no-launch-profile -- reseed --dataset d2
```

Adds about 5,000 claims (about 50 events each) after the demo seed; any other `--dataset` value is refused before anything is touched. Do not use it for the walkthrough. The D2 performance tests (`Performance.StressPerformanceTests`, traits `Category=Performance` and `Dataset=D2`) are report-only: they assert no timing and write p95 and p99 to the test output.

```powershell
dotnet test tests/backend/ProtectYou.Api.IntegrationTests --filter "Dataset=D2"
```

### Development (two processes)

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/backend/ProtectYou.Api --no-launch-profile
# second terminal
npm start --prefix src/frontend
```

`npm start` serves the SPA with `ng serve` and proxies `/api` to `http://localhost:5080` (`src/frontend/proxy.conf.json`).

### Demo (one process, production build)

Build order matters: the SPA first (it writes into the API web root), then the Release API build, then `reseed`, then run.

```powershell
npm run build --prefix src/frontend
dotnet build src/backend/ProtectYou.Api -c Release
$env:ASPNETCORE_ENVIRONMENT = 'Demo'
dotnet run --project src/backend/ProtectYou.Api -c Release --no-build --no-launch-profile -- reseed
dotnet run --project src/backend/ProtectYou.Api -c Release --no-build --no-launch-profile
```

Open `http://localhost:5080/`. The API serves the built SPA from `src/backend/ProtectYou.Api/wwwroot` and falls back to `index.html` for client routes. Anything under `/api` that is not an endpoint returns a `ROUTE_NOT_FOUND` `ProblemDetails`, never the SPA.

### Tests

```powershell
dotnet test tests/backend/ProtectYou.Domain.Tests
dotnet test tests/backend/ProtectYou.Api.IntegrationTests
npm test --prefix src/frontend
```

The integration tests need the `protectyou_test` database. Running the whole integration project in one `dotnet test` can stall on the shared test database; run it in groups with `--filter`, for example `--filter "FullyQualifiedName~Commands."`, then `Documents.`, `Caseload.`, `Auth.`.

Playwright E2E runs against the `Demo` host, locally only (not in CI). Build the SPA and the Release API first (see "Demo"). Playwright's global set-up runs `reseed` and its web server starts the API, so nothing else must be listening on port 5080. The demo password comes from the environment, not from a file:

```powershell
$env:Demo__Password = '<demo-password>'
cd src/frontend
npx playwright install chromium
npx playwright test
```

`npx playwright test --project=chromium` runs one browser. `tests/e2e/timing.spec.ts` prints the front-end timing checks (INP, navigation, action-to-view). Lighthouse LCP and cold start are measured by hand.

Source checks used by CI, runnable locally:

```powershell
node src/frontend/scripts/check-no-literal-text.mjs
node src/frontend/scripts/check-message-keys.mjs
node src/frontend/scripts/check-no-raw-html.mjs
node src/frontend/scripts/check-api-models.mjs
node scripts/check-deny-list.mjs
```

## Demo accounts

Three seeded accounts share one public demo password (the `Demo:Password` value you set). This is not real security.

| Username | Role | May do |
|---|---|---|
| `adjuster.a` | Adjuster | Pick up, reserve, approve, pay, close, reopen, take over; add notes, messages, documents |
| `adjuster.b` | Adjuster | Same, as a second person for the two-window scenarios |
| `manager` | Claims Manager | Read-only: "All open claims", "Closed claims", search, claim detail and history |

The walkthrough script is `docs/walkthrough.md`. The API usage guide is `docs/claims-workbench.md`.

## Configuration

| Setting | Where | Notes |
|---|---|---|
| `ConnectionStrings:Workbench` | user-secrets or environment | Required. Loopback host, no `Include Error Detail` |
| `Demo:Password` | user-secrets or environment | Required |
| `Kestrel:Endpoints:Http:Url` | `appsettings.json` | `http://localhost:5080`. `ASPNETCORE_URLS` and `--urls` are ignored |
| `Auth:TokenLifetime` | `appsettings.json` | 8 hours |
| `RateLimiting:*` | `appsettings.json` | Token buckets for `SignIn`, `Commands`, `Reads` and `NotFound`; `Uploads:PermitLimit`; `Global:PermitLimit`. Positive whole numbers; permissive local defaults |
| `RequestTimeouts:*` | `appsettings.json` | Seconds: `DefaultSeconds` 30, `UploadSeconds` 120, `DownloadSeconds` 300 |
| `Seeding:SeedOnStart` | `appsettings.json` | Seed-if-empty on a normal start |
| `Documents:RootPath` | `appsettings.json` | Default `%LOCALAPPDATA%\ProtectYou\documents` |
| `BusinessDefaults:*` | `appsettings.json` | Markets, currencies, thresholds (pick-up 48 h, payment needs action 48 h), text lengths, decline reasons, document types and limits |
| `BusinessDefaults:AgeingBuckets` | `appsettings.json` | S1 dashboard ageing buckets in days since report: 0-7, 8-30, 31-90, 91 and over (last `ToDays` is `null`) |
| `BusinessDefaults:ApprovalThresholds` | `appsettings.json` | S2 per-currency large-payment threshold: GBP 5,000.00, EUR 6,000.00, INR 500,000.00, AUD 10,000.00, USD 7,500.00 (illustrative demo values) |
| `BusinessDefaults:InMotorSurveyorThreshold` | `appsettings.json` | S4 advisory shows on an open IN motor claim whose Indemnity reserve plus excess is above INR 50,000.00 |
| `Localization:SupportedLanguages` | `appsettings.json` | First entry is the default; only `en` today |

### Adding a language and changing labels

All user-displayed text lives in resource files, not code (ADR-0015, HLD-6.15). To add a language, add a sibling resource file for each resource family (`.resx` satellites in the API and Infrastructure, and a `<lang>.json` for the SPA) and add the language code to `Localization:SupportedLanguages`. The API refuses to start if any family lacks the language. No code change is needed. Changing a label, or adding a decline reason, document type or market, needs a configuration entry **and** a resource entry, plus a rebuild.

## Repository layout

```
src/
  backend/                    .NET 11 solution (ProtectYou.slnx)
    ProtectYou.Domain/            domain model, rules and state machines (no framework code)
    ProtectYou.Application/       use cases, ports, the command pipeline
    ProtectYou.Infrastructure/    EF Core persistence, document store, seeding, configuration
    ProtectYou.Api/               minimal API endpoints, ProblemDetails, auth, limits; serves the SPA in Demo
  frontend/                   Angular app (one package.json; Playwright runs from here)
    src/              application code; user-facing text in the messages file (H52)
    scripts/          text, message-key, raw-HTML and API-model checks
tests/
  backend/
    ProtectYou.Domain.Tests/          fast tests of Domain and Application (no database)
    ProtectYou.Api.IntegrationTests/  API tests against protectyou_test; Unit/ holds the DB-free ones
  e2e/                        Playwright end-to-end tests (config in src/frontend/playwright.config.ts)
Directory.Build.props         build properties for every .NET project under src/ and tests/
Directory.Packages.props      central NuGet version pins
global.json                   .NET SDK pin
.config/dotnet-tools.json     pins dotnet-ef (used by CI; not needed to run the app)
docs/                         API guide, walkthrough script, adr/ (architecture decisions)
specs/                        SDD requirements, design and tasks
scripts/                      repository-wide checks (deny list)
.github/workflows/            CI
```

Each test folder mirrors a feature folder of the code it tests (for example `Commands/`, `Documents/`, `Caseload/`).

## Architecture and design decisions

Modular monolith with light domain-driven layering (Domain, Application, Infrastructure, Api) and an Angular SPA, served from one origin on loopback. Full design: `specs/features/claims-workbench/design.md`.

| ADR | Decision |
|---|---|
| [0001](docs/adr/0001-modular-monolith-light-ddd.md) | Modular monolith with light DDD |
| [0002](docs/adr/0002-demo-authentication-bearer-tokens.md) | Demo authentication with bearer tokens |
| [0003](docs/adr/0003-optimistic-concurrency-and-idempotency-ordering.md) | Optimistic concurrency and idempotency ordering |
| [0004](docs/adr/0004-same-transaction-append-only-audit.md) | Same-transaction append-only audit |
| [0005](docs/adr/0005-local-disk-document-storage.md) | Local disk document storage |
| [0006](docs/adr/0006-flags-computed-on-read.md) | Needs-attention flags computed on read |
| [0007](docs/adr/0007-postgresql-database.md) | PostgreSQL |
| [0008](docs/adr/0008-simulated-payments-and-letters.md) | Simulated payments and letters |
| [0009](docs/adr/0009-problem-details-error-model.md) | ProblemDetails error model |
| [0010](docs/adr/0010-utc-time-and-clock-abstraction.md) | UTC time and a clock abstraction |
| [0011](docs/adr/0011-money-value-object-and-wire-format.md) | Money value object, decimal strings on the wire |
| [0012](docs/adr/0012-business-defaults-configuration-seam.md) | One configuration seam for business defaults |
| [0013](docs/adr/0013-single-origin-local-hosting.md) | Single-origin local hosting |
| [0014](docs/adr/0014-ci-on-github-actions.md) | CI on GitHub Actions |
| [0015](docs/adr/0015-user-displayed-text-in-resource-files.md) | User-displayed text in resource files |
| [0016](docs/adr/0016-cross-cutting-runtime-concerns.md) | Cross-cutting runtime concerns |

## API

The API has 40 endpoints under `/api`, all JSON except document upload (`multipart/form-data`) and download (the file bytes). The list and examples are in [`docs/claims-workbench.md`](docs/claims-workbench.md). The machine-readable contract is `artifacts/openapi/v1.json`; it is generated, not committed. To regenerate it:

```powershell
dotnet test tests/backend/ProtectYou.Api.IntegrationTests -c Release --filter "FullyQualifiedName~Contract.OpenApiExport"
```

Conventions in short:

- Sign in with `POST /api/auth/sign-in`, then send `Authorization: Bearer <accessToken>`.
- Every claim command (not the two preview calls) needs an `Idempotency-Key` header and, except notes, documents and messages, an `If-Match` header holding the claim's current `ETag` (from `GET /api/claims/{claimNumber}`).
- Errors are RFC 9457 `ProblemDetails` with a stable `code` member (for example `STALE_VERSION` 412, `RATE_LIMITED` 429, `REQUEST_TIMEOUT`, `REQUEST_TOO_LARGE` 413).
- Monetary amounts are decimal strings.

## Known gaps

### Demo security: not production

The demo is a local single-machine build. One line per gap on what production would do (SEC-OQ-3, `security-review.md`):

1. **Transport:** plain HTTP on loopback, no TLS, no HSTS. Production: TLS 1.2+ at a gateway, HSTS, managed certificates.
2. **Authentication:** seeded accounts with one shared public password; no SSO, MFA, password policy or lockout on sign-in. Sign-in has one shared anonymous rate-limit bucket, which is not a brute-force defence. Production: OIDC SSO with MFA and per-account, per-address throttling.
3. **Session tokens:** opaque bearer tokens in `sessionStorage`; 8 hours, no revocation, no rotation. Production: short-lived tokens or a BFF with `HttpOnly` cookies, CSRF protection and revocation.
4. **Key management:** the data-protection key ring is in the user profile (DPAPI). Production: a shared, protected key store with rotation.
5. **Authorization:** every signed-in user can read every claim; no market-scoped access or authority limits. Production: market scoping and authority matrices.
6. **Reads are not audited:** only changes are recorded.
7. **Database privileges:** one login owns the schema and can truncate or disable the append-only triggers; migrations run from the developer machine. Production: separate migrator, application and read-only roles, migrations from a pipeline, audit copied to tamper-evident storage.
8. **Secrets:** plain-text user-secrets or environment variables. Production: a vault or managed identity.
9. **Documents:** file-signature check only; no malware scanning, no encryption at rest.
10. **Personal data:** synthetic only; no retention, erasure or subject-access handling, no database encryption at rest.
11. **Availability and rate limit:** the RK-7 partial reversal (H54). Rate limiting is now built, with per-person and global limits and permissive local defaults. On loopback every caller is `127.0.0.1`, so these limits stop a runaway client and are **not** abuse or brute-force protection. Limiter state is in memory in one process. There is no backup or restore. Production would add distributed limits at the gateway, per client address and per tenant, edge DDoS protection, and backup and restore.
12. **Monitoring:** console logging only; no central log store or alerting.
13. **Delivery pipeline:** CI builds, tests and audits only; no SAST, secret, dependency or container scanning gates.
14. **Browser hardening, CSP `'unsafe-inline'` styles (SEC-OQ-2):** `style-src 'self' 'unsafe-inline'` lets Angular and Angular Material inject styles. `script-src 'self'` stays strict, which protects the token. Production: nonce-based styles.
15. **Payments and letters:** simulated only; no bank data, sanctions or KYC, no real channels.

TLS, SSO, least-privilege roles and key management stay declared, not built.

### Runtime-async is off

`runtime-async` is a preview feature of .NET 11, so it is not enabled (product owner, 2026-12-16). Revisit trigger: Microsoft drops the preview label for the SDK band in `global.json`. The code is written so the switch can be flipped without code changes.

### Product gaps

The domain gaps S2-S24 in `specs/00-domain-rules.md` section 6 apply (for example no new-claim intake, no reporting-currency view, only three letters, no repair-route and invoice matching), as do the regulatory notes there (market rules are researched defaults, not claimed compliance).

## Measured performance (NFR-12)

Measured by `tests/e2e/timing.spec.ts` on the Demo host (seeded D1 data, warm, one worker, local machine), 2026-12-18. Figures are the 75th percentile.

| Measure | Budget | Chromium | Edge |
|---|---|---|---|
| NFR-12f INP, read-only session | 200 ms | 32 ms | 48 ms |
| NFR-12g navigation between caseload tabs | 500 ms | 114 ms | 151 ms |
| NFR-12g opening a claim | 500 ms | 138 ms | 130 ms |
| NFR-12h Refresh to updated view | 500 ms | 136 ms | 127 ms |
| NFR-12h list filter (includes opening the select) | 500 ms | 364 ms | 397 ms |
| NFR-12h claim section change | 500 ms | 68 ms | 74 ms |
| Sign-in form visible (cold page load) | (recorded) | 217 ms | 175 ms |
| First and largest contentful paint (Playwright) | (recorded) | 208 ms | 160 ms |

NFR-12i (Lighthouse LCP) and NFR-12l (API cold start) are manual checks and are not in this table: the paint figures above come from Playwright, not Lighthouse.

## Time spent

Brief target 2-3 h with a 5 h hard cap. The build deliberately exceeds it and the excess is declared (H31, product owner).

| Item | Estimate |
|---|---|
| Build (H31) | about 8-9.5 h |
| Text in resource files (H52, RK-8) | about 3-5 h extra |
| Runtime concerns (H54, RK-9) | about 2-3.5 h extra |
| Cumulative build estimate | about 13-18 h of effort |

The H53 parallel engineer team shortens elapsed time, not effort. Elapsed calendar time, from git: the project started on 2026-12-13, design was approved on 2026-12-15, and implementation (Phase 3) ran from 2026-12-16 to 2026-12-18. Effort is not measured; see `AI_JOURNAL.md` for the decisions made along the way.

## What next

Priority list from the domain rules: market-scoped access, reassignment and a team-lead view, Void payment and the `Sent` payment state, authority limits, real repairer and letter delivery, catastrophe events. Also dark mode. The four stretches (Manager dashboard, payment approval, claimant email, India surveyor advisory) are built.
