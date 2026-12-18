# ProtectYou Claims Workbench

A claims workbench for motor and property insurance claims. Adjusters use it to take a claim from first notice to closure; a Claims Manager uses it to oversee the open book and approve large payments. It runs locally as one .NET 11 web API that also serves an Angular single-page app, on PostgreSQL. It was built with Spec-Driven Development (SDD) for the hiring panel.

All data is synthetic. Payments, letters and emails are simulated: nothing leaves the machine.

**Contents:** [The product](#the-product) · [Technology](#technology) · [Solution structure](#solution-structure) · [Prerequisites](#prerequisites-windows) · [Set-up](#set-up-one-time) · [Running the application](#running-the-application) · [Demo accounts](#demo-accounts) · [Testing](#testing) · [Configuration](#configuration) · [API](#api) · [Answers to the guiding questions](#answers-to-the-guiding-questions) · [Architecture and design decisions](#architecture-and-design-decisions) · [Known gaps](#known-gaps) · [Measured performance](#measured-performance-nfr-12)

## The product

### Who uses it

| Role | What they do in the workbench |
|---|---|
| **Adjuster** | Owns claims day to day: picks up new claims, assesses cover, sets reserves, pays, writes to repairers and claimants, and closes or reopens claims. |
| **Claims Manager** | Oversees the work: sees every open and closed claim, the exposure per currency, a dashboard of workload, ageing and service levels, and approves or rejects large payments. A Manager never changes a claim's handling directly. |

### What a claim goes through

A claim moves through `Lodged → InAssessment ⇄ AwaitingInformation → Approved → Closed`, and a closed claim can be reopened. Along the way the workbench supports:

- **Caseload:** "My open claims" with flagged claims first, the unassigned list, search, and "All open claims" and "Closed claims" for the Manager. Needs-attention flags (for example a claim not picked up within 48 hours, or a payment waiting too long) are worked out on every read.
- **Triage and ownership:** pick up an unassigned claim, ask for information, take over a colleague's claim, and set a follow-up date.
- **Coverage decision:** approve or decline. Approving against an active coverage alert needs an override reason. Each decision produces the matching letter.
- **Reserves:** per cost type (Indemnity, Expense). A reserve below what is already paid is refused.
- **Payments:** request a payment to the claimant, a repairer or a vendor. The dialog shows gross, excess and net before you confirm. You can then send it, simulate a bank rejection, retry or cancel it.
- **Payment approval:** a payment over a per-currency threshold, or one that takes the claim's total over it, waits for the Claims Manager to approve or reject it with a reason.
- **Communication and records:** repairer message threads, simulated claimant emails, file notes, document upload and download, generated letters, and a full history built from an append-only audit trail.
- **Closing:** close with an outcome once nothing is outstanding; any unused reserve is released.
- **Manager dashboard:** workload, ageing buckets, service levels, quality and per-currency money totals, filtered by market, line, adjuster and period.
- **India motor surveyor advisory:** an informational chip on an open India motor claim whose Indemnity reserve plus excess is above INR 50,000.

**Built-in safeguards:**
- Two people changing the same claim cannot overwrite each other: the second change is refused and the updated claim is shown.
- A retried request is never applied twice.
- Every change is audited in the same transaction.

**Markets and money:**
- Six markets: UK, IE, FR, AU, US and IN.
- Five currencies, with exact decimal money and no conversion between currencies.

**Text and languages:** all user-facing text lives in resource files, ready for more languages. Only English is provided today.

The walkthrough script (presentation, Q&A crib sheet, stakeholder scenario and questions for the panel) is [`docs/walkthrough.md`](docs/walkthrough.md). The API guide is [`docs/claims-workbench.md`](docs/claims-workbench.md).

## Technology

| Layer | Choice |
|---|---|
| Back end | .NET 11 (SDK pinned in `global.json`), ASP.NET Core minimal APIs, EF Core 11 with Npgsql |
| Database | PostgreSQL 18 |
| Front end | Angular 22 with Angular Material, standalone components, signals, OnPush |
| Tests | xUnit v3 (domain and API integration), Vitest (front-end unit), Playwright with axe-core (end to end and accessibility) |
| CI | GitHub Actions (`.github/workflows/ci.yml`): build, tests, front-end checks, vulnerability audits |

## Solution structure

```
ProtectYou/
├─ src/
│  ├─ backend/                         .NET solution: ProtectYou.slnx
│  │  ├─ ProtectYou.Domain/            the business model and rules
│  │  ├─ ProtectYou.Application/       use cases and the command pipeline
│  │  ├─ ProtectYou.Infrastructure/    database, files, seeding, configuration
│  │  └─ ProtectYou.Api/               HTTP endpoints; serves the built SPA
│  └─ frontend/                        Angular app (package.json, angular.json, playwright.config.ts)
│     ├─ src/app/                      application code (core/, shared/, features/)
│     └─ scripts/                      source checks used by CI
├─ tests/
│  ├─ backend/
│  │  ├─ ProtectYou.Domain.Tests/          fast tests, no database
│  │  └─ ProtectYou.Api.IntegrationTests/  API tests against the protectyou_test database
│  └─ e2e/                             Playwright end-to-end specs
├─ docs/                               API guide, walkthrough script, adr/ (decision records)
├─ specs/                              SDD requirements, design and tasks
├─ scripts/                            repository-wide checks (AI-SDK deny list)
├─ Directory.Build.props               build settings for every .NET project
├─ Directory.Packages.props            central NuGet version pins
├─ global.json                         .NET SDK pin
└─ .config/dotnet-tools.json           pins dotnet-ef (migrations)
```

### Back end: four layers

The back end is a modular monolith with light domain-driven layering ([ADR-0001](docs/adr/0001-modular-monolith-light-ddd.md)). Dependencies point inwards only: `Api → Application → Domain`, and `Infrastructure → Application → Domain`. Only `Api/Program.cs` references Infrastructure, to wire everything together, and architecture tests enforce this.

| Project | Responsibility | Folders (one per business area) |
|---|---|---|
| **Domain** | The claim aggregate, its state machine and every business rule: payments, reserves, flags, letters, audit facts, money. No framework or database code. | `Claims`, `Policy`, `RepairerNetwork`, `Documents`, `Communications`, `Identity`, `Audit`, `SharedKernel` |
| **Application** | One use case per command or query. Ports (interfaces) for storage and clocks. The command pipeline: authorisation, idempotency, optimistic concurrency, one transaction per command. | `Claims`, `Caseload`, `Approvals`, `Communications`, `Documents`, `Identity`, `Reference`, `Common` |
| **Infrastructure** | The ports implemented: EF Core persistence and migrations (`Persistence/Migrations`), read queries, local-disk document store, demo seeding, configuration validation, resource text. | `Persistence`, `Caseload`, `Documents`, `Seeding`, `Configuration`, `Identity`, `Payments`, `Logging`, `Text`, `Resources` |
| **Api** | Minimal-API endpoints, request and response contracts (DTOs), sign-in and role policies, RFC 9457 `ProblemDetails`, rate limits, timeouts, security headers. In `Demo` mode it also serves the built SPA. | `Claims`, `Caseload`, `Dashboard`, `Approvals`, `Communications`, `Documents`, `Identity`, `Reference`, `Common` |

How a change flows:
1. An endpoint binds the request.
2. The Application pipeline checks role, idempotency key and claim version.
3. It loads the claim aggregate and calls a Domain method, which enforces the rules and records audit facts.
4. Infrastructure saves the changes and the audit trail in one transaction.
5. The endpoint returns the updated claim summary.

### Front end

The Angular app lives in `src/frontend/src/app`:
- **`core/`:** cross-cutting services: the API client and models, the session, route guards, the command helper (idempotency keys, `If-Match`), formatting and the message catalogue (`core/i18n/messages/en.json`).
- **`shared/`:** reusable UI pieces such as money fields, chips, tables, the error summary and the stale-change panel.
- **`features/`:** one folder per screen area: `auth`, `caseload`, `claim` (the claim page and its dialogs), `dashboard`, `approvals`, `system`.

The production build is written into `src/backend/ProtectYou.Api/wwwroot`, so the API serves the app and the API from one origin ([ADR-0013](docs/adr/0013-single-origin-local-hosting.md)).

### Tests

Each test folder mirrors the feature folder of the code it tests, for example `Commands/`, `Documents/`, `Caseload/`, `Approvals/`. `ProtectYou.Api.IntegrationTests/Unit/` holds the tests that need no database (architecture rules, text and resource checks, EF query translation).

## Prerequisites (Windows)

- .NET SDK 11.0.101 or a later patch (pinned in `global.json`).
- Node.js 26 and npm 11 (the lock file is `src/frontend/package-lock.json`).
- PostgreSQL 18 on `localhost:5432`, with `psql` on your `PATH` (add your PostgreSQL bin folder, for example `C:\Program Files\PostgreSQL\18\bin`).
- PowerShell. All commands below are PowerShell, run from the repository root.

## Set-up (one time)

### 1. Database login and databases

An administrator creates a dedicated non-superuser login that owns both databases. The application never uses `postgres` (SEC-16). Run this as `postgres`, replacing the placeholder with a password you choose:

```powershell
psql -h localhost -U postgres -d postgres -c "CREATE ROLE protectyou LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '<your-local-password>'"
psql -h localhost -U postgres -d postgres -c "CREATE DATABASE protectyou OWNER protectyou"
psql -h localhost -U postgres -d postgres -c "CREATE DATABASE protectyou_test OWNER protectyou"
```

`protectyou` holds the demo data; `protectyou_test` is used only by the integration tests. Never reuse the throwaway passwords in `.github/workflows/ci.yml` for this login (SEC-18).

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

### 4. Secrets (user-secrets)

Secrets are never committed. Store the connection string and the shared demo password with `dotnet user-secrets`. The connection string host must be loopback, the user `protectyou`, and it must not contain `Include Error Detail`:

```powershell
dotnet user-secrets set "ConnectionStrings:Workbench" "Host=localhost;Port=5432;Database=protectyou;Username=protectyou;Password=<your-local-password>" --project src/backend/ProtectYou.Api
dotnet user-secrets set "Demo:Password" "<demo-password>" --project src/backend/ProtectYou.Api
```

The environment variables `ConnectionStrings__Workbench` and `Demo__Password` override user-secrets. The API refuses to start if either value is missing or invalid.

### 5. Packages and database schema

```powershell
dotnet restore src/backend/ProtectYou.slnx
npm ci --prefix src/frontend
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/backend/ProtectYou.Api --no-launch-profile -- migrate
```

`migrate` applies all migrations to `protectyou` and exits.

## Running the application

There is no `launchSettings.json`. Every `dotnet run` uses `--no-launch-profile` and sets the environment explicitly. The API starts only as `Development` or `Demo`, listens on `http://localhost:5080` only, and refuses any non-loopback binding.

### Quick start: the demo build (one process)

This is how the application is shown. Build order matters: the SPA first (it writes into the API's web root), then the Release API, then reset the demo data, then run.

```powershell
npm run build --prefix src/frontend
dotnet build src/backend/ProtectYou.slnx -c Release
$env:ASPNETCORE_ENVIRONMENT = 'Demo'
dotnet run --project src/backend/ProtectYou.Api -c Release --no-build --no-launch-profile -- reseed
dotnet run --project src/backend/ProtectYou.Api -c Release --no-build --no-launch-profile
```

Open `http://localhost:5080/` and sign in with a [demo account](#demo-accounts).
- The API serves the SPA from `src/backend/ProtectYou.Api/wwwroot` and falls back to `index.html` for client routes.
- Anything under `/api` that is not an endpoint returns a `ROUTE_NOT_FOUND` `ProblemDetails`, never the SPA.

### Development (two processes, live reload)

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/backend/ProtectYou.Api --no-launch-profile
# in a second terminal
npm start --prefix src/frontend
```

`npm start` serves the SPA with `ng serve` on its own port and proxies `/api` to `http://localhost:5080` (`src/frontend/proxy.conf.json`).

### Host verbs: `migrate` and `reseed`

| Command (after `--`) | What it does |
|---|---|
| `migrate` | Applies pending migrations, then exits. |
| `reseed` | Empties the database and seeds the demo users, reference data and 31 demo claims again, then exits. Run it before every walkthrough: the seed dates are relative to today, so flags and ages come out as documented. |
| `reseed --dataset d2` | Seeds the demo data plus about 5,000 stress claims (about 50 events each). For performance tests only, not for the walkthrough. Any other `--dataset` value is refused before anything is touched. |

Both verbs run only in an allowed environment against a loopback database. On a normal start, an empty database (no staff user) is seeded automatically.

### Adding a migration (developers)

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/backend/ProtectYou.Infrastructure --startup-project src/backend/ProtectYou.Api --output-dir Persistence/Migrations
```

The current migrations are `0001_InitialSchema`, `0002_AppendOnlyTriggers`, `0002a_PolicySumInsuredCurrency`, `0004_S2_PaymentApproval` and `0005_S3_ClaimantEmail`.

## Demo accounts

Three seeded accounts share one demo password: the `Demo:Password` value you set. This is not real security.

| Username | Role | May do |
|---|---|---|
| `adjuster.a` | Adjuster | Pick up, ask for information, approve or decline, set reserves, request, send, retry and cancel payments, close, reopen, take over; add notes, messages, claimant emails and documents |
| `adjuster.b` | Adjuster | The same, as a second person for the two-window scenarios |
| `manager` | Claims Manager | All open and closed claims, search, claim detail and history, the Dashboard, and the Approvals queue (approve or reject waiting payments). No other claim changes |

Useful seeded claims (after `reseed`):
- **UK-MOT-000150:** an unassigned claim past its 48-hour pick-up deadline.
- **UK-MOT-000123:** an approved claim ready for reserves and payments.
- **UK-MOT-000193** and **UK-MOT-000194:** payments waiting for approval.
- **IN-MOT-000201:** shows the surveyor advisory.

The walkthrough lists more.

## Testing

| Suite | What it covers | Needs | Command |
|---|---|---|---|
| Domain tests | Business rules, state machines, money, letters (about 1,500 tests) | nothing | `dotnet test tests/backend/ProtectYou.Domain.Tests` |
| API integration tests | Every endpoint: happy paths, validation, authorisation, concurrency, idempotency, rate limits, migrations, seeding (about 1,800 tests) | `protectyou_test` database | see below |
| DB-free unit subset | Architecture rules, resource text, EF query translation | nothing | `dotnet test tests/backend/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~.Unit.&FullyQualifiedName!~EfUnitOfWork"` |
| Front-end unit tests | Components, stores, dialogs (about 970 tests, Vitest) | nothing | `npm test --prefix src/frontend -- --watch=false` |
| End to end | Real browser flows in Chromium and Edge, accessibility (axe), timing budgets (322 tests) | Demo build, `protectyou` database, port 5080 free | see below |
| Source checks | No hard-coded UI text, message keys exist, no raw HTML, API models match the OpenAPI contract, no AI SDKs | nothing | see below |

### Integration tests

The integration tests reset and migrate `protectyou_test` themselves, and take a database lock so that only one run uses it at a time. The whole project can run in one go:

```powershell
dotnet test tests/backend/ProtectYou.Api.IntegrationTests --filter "Category!=Performance"
```

On a busy machine, running it in groups gives faster feedback and isolates failures. Use `--filter` on the test namespaces, for example:

```powershell
$t = 'tests/backend/ProtectYou.Api.IntegrationTests'
dotnet test $t --filter "FullyQualifiedName~ProtectYou.Api.IntegrationTests.Commands."
dotnet test $t --filter "FullyQualifiedName~ProtectYou.Api.IntegrationTests.Documents."
dotnet test $t --filter "FullyQualifiedName~ProtectYou.Api.IntegrationTests.Claims.|FullyQualifiedName~ProtectYou.Api.IntegrationTests.Caseload."
dotnet test $t --filter "FullyQualifiedName~ProtectYou.Api.IntegrationTests.Auth.|FullyQualifiedName~ProtectYou.Api.IntegrationTests.Limits.|FullyQualifiedName~ProtectYou.Api.IntegrationTests.Contract."
dotnet test $t --filter "FullyQualifiedName~ProtectYou.Api.IntegrationTests.Approvals.|FullyQualifiedName~ProtectYou.Api.IntegrationTests.Dashboard."
dotnet test $t --filter "FullyQualifiedName~ProtectYou.Api.IntegrationTests.Migrations.|FullyQualifiedName~ProtectYou.Api.IntegrationTests.Seeding."
```

**Performance tests** (`Category=Performance`) are report-only. They write p95 and p99 timings to the test output and are left out of CI. The D2 stress tests seed about 5,000 claims, which takes about 3 minutes, so give them a long hang timeout:

```powershell
dotnet test tests/backend/ProtectYou.Api.IntegrationTests --filter "Dataset=D2" --blame-hang-timeout 600s
```

### End-to-end tests (Playwright)

The E2E tests run against the `Demo` host, locally only (not in CI). Their global set-up runs `reseed` on `protectyou`, and their web server starts the API, so nothing else may listen on port 5080. Build in this order first: the SPA, then the Release API.

```powershell
npm run build --prefix src/frontend
dotnet build src/backend/ProtectYou.slnx -c Release
$env:Demo__Password = '<demo-password>'
cd src/frontend
npx playwright install chromium     # first time only; Edge uses the installed browser
npx playwright test                 # all specs, Chromium and Edge (about 20 minutes)
npx playwright test payments.spec.ts --project=chromium   # one spec in one browser
```

The specs live in `tests/e2e/`; the configuration is `src/frontend/playwright.config.ts`. `tests/e2e/timing.spec.ts` prints the front-end timing checks (INP, navigation, action to view).

### Source checks (also run by CI)

```powershell
node src/frontend/scripts/check-no-literal-text.mjs
node src/frontend/scripts/check-message-keys.mjs
node src/frontend/scripts/check-no-raw-html.mjs
node src/frontend/scripts/check-api-models.mjs   # needs artifacts/openapi/v1.json, see "API"
node scripts/check-deny-list.mjs
```

### What CI runs

On every push and pull request, `.github/workflows/ci.yml` does the following:
1. Starts a PostgreSQL 18 service container.
2. Restores packages in locked mode and builds in Release with warnings as errors.
3. Runs the domain and integration tests (performance excluded).
4. Builds and unit-tests the front end and runs the source checks.
5. Audits NuGet and npm packages for known vulnerabilities, and checks for AI SDKs and raw SQL.

Playwright and the performance tests stay local ([ADR-0014](docs/adr/0014-ci-on-github-actions.md)).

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
| `BusinessDefaults:AgeingBuckets` | `appsettings.json` | Dashboard ageing buckets in days since report: 0-7, 8-30, 31-90, 91 and over (last `ToDays` is `null`) |
| `BusinessDefaults:ApprovalThresholds` | `appsettings.json` | Per-currency large-payment threshold: GBP 5,000.00, EUR 6,000.00, INR 500,000.00, AUD 10,000.00, USD 7,500.00 (illustrative demo values) |
| `BusinessDefaults:InMotorSurveyorThreshold` | `appsettings.json` | The surveyor advisory shows on an open IN motor claim whose Indemnity reserve plus excess is above INR 50,000.00 |
| `Localization:SupportedLanguages` | `appsettings.json` | First entry is the default; only `en` today |

The API validates the whole configuration at start-up and refuses to start with a clear message if anything is missing or inconsistent.

### Adding a language or changing labels

All user-displayed text lives in resource files, not code ([ADR-0015](docs/adr/0015-user-displayed-text-in-resource-files.md)). To add a language:
1. Add a sibling resource file for each resource family: `.resx` satellites in the API and Infrastructure, and a `<lang>.json` for the SPA.
2. Add the language code to `Localization:SupportedLanguages`.

The API refuses to start if any family lacks the language. No code change is needed.

Changing a label, or adding a decline reason, document type or market, needs a configuration entry **and** a resource entry, plus a rebuild.

## API

The API has 45 endpoints under `/api`. All are JSON except document upload (`multipart/form-data`) and download (the file bytes). The full list, with errors and worked examples, is in [`docs/claims-workbench.md`](docs/claims-workbench.md).

The machine-readable contract is `artifacts/openapi/v1.json`. It is generated, not committed. To regenerate it:

```powershell
dotnet test tests/backend/ProtectYou.Api.IntegrationTests -c Release --filter "FullyQualifiedName~Contract.OpenApiExport"
```

Conventions in short:

- Sign in with `POST /api/auth/sign-in`, then send `Authorization: Bearer <accessToken>`.
- Every claim command (not the two preview calls) needs an `Idempotency-Key` header. Except for notes, documents and messages, it also needs an `If-Match` header holding the claim's current `ETag` (from `GET /api/claims/{claimNumber}`).
- Errors are RFC 9457 `ProblemDetails` with a stable `code` member, for example `STALE_VERSION` (412), `RATE_LIMITED` (429), `REQUEST_TIMEOUT`, `REQUEST_TOO_LARGE` (413).
- Monetary amounts are decimal strings with an ISO currency code.

## Answers to the guiding questions

Short answers; the links lead to the detail. `design.md` is [`specs/features/claims-workbench/design.md`](specs/features/claims-workbench/design.md), `ui-spec.md` is [`specs/features/claims-workbench/ui-spec.md`](specs/features/claims-workbench/ui-spec.md), and the domain rules are [`specs/00-domain-rules.md`](specs/00-domain-rules.md).

**1. What are the core entities?**
The claim is the aggregate. It owns the claimant, the reserve movements per cost type, the payments and their state changes, file notes, and the follow-up date. Around it sit the policy and policyholder (reference data, never changed here), repairers and vendors, documents, repairer messages and claimant emails, letters, and the append-only audit events that the history is built from. The loss event (what happened, when, where) is recorded on the claim, not held as a separate entity; a catastrophe event linking many claims is a known gap (S17).
Detail: [glossary](specs/00-domain-rules.md#2-glossary), [ER model](specs/features/claims-workbench/design.md#er-model).

**2. What does an adjuster need to see?**
"My open claims": flagged claims first, then by follow-up date, with status, flags, claim age, follow-up date and outstanding, and an outstanding total per currency. Flags (for example pick-up overdue, reply owed, payment needs action, no reserve set) are computed on every read, so they are never stale ([ADR-0006](docs/adr/0006-flags-computed-on-read.md)). The claim page shows status, flags and only the actions this person may take, then Summary, Financials, Payments, Documents, Messages, File notes, Letters and History. The Manager starts on "All open claims" with the exposure summary per currency, and also has Closed claims, the Dashboard and the Approvals queue.
Detail: [flag rules](specs/00-domain-rules.md#413-caseload-and-needs-attention-flags), [S-03](specs/features/claims-workbench/ui-spec.md#s-03-my-open-claims-adjuster-start-page), [S-05](specs/features/claims-workbench/ui-spec.md#s-05-all-open-claims-manager-start-page-also-adjusters), [S-08](specs/features/claims-workbench/ui-spec.md#s-08-claim-detail).

**3. What is synchronous and what is asynchronous?**
Everything is synchronous. Each command is one short transaction that writes the change, its audit event, any letter and the idempotency record, and the response carries the updated claim. There is no message broker, outbox or background worker ([HLD-5.7](specs/features/claims-workbench/design.md#hld-57-what-we-are-deliberately-not-doing)). The only work outside a request is start-up housekeeping, run in sequence in the same process: purging expired idempotency records and sweeping orphan document files. The bank transfer is simulated synchronously ([ADR-0008](docs/adr/0008-simulated-payments-and-letters.md)). In production, a real bank would be asynchronous, with a `Sent` payment state (What next), and real letter and email delivery would go through an outbox and an asynchronous sender. The audit record stays in the transaction either way ([ADR-0004](docs/adr/0004-same-transaction-append-only-audit.md) rejects an asynchronous audit).

**4. One service or more? What is the contract, and who defines it?**
One deployable: a modular monolith in four layers, with one module per business area ([ADR-0001](docs/adr/0001-modular-monolith-light-ddd.md)), serving the SPA and the API from one origin ([ADR-0013](docs/adr/0013-single-origin-local-hosting.md)). The contract is designed first: every route and DTO is defined in the low-level design ([endpoint catalogue](specs/features/claims-workbench/design.md#endpoint-catalogue)) before code. The server owns it. The OpenAPI document is generated from the running API, and `check-api-models.mjs` fails CI when the TypeScript interfaces and the OpenAPI schemas differ in property names. It compares names only, not types or nullability.
Detail: [HLD-6.13](specs/features/claims-workbench/design.md#hld-613-api-contract-principles-b5-b17-b23).

**5. How is outstanding liability exposure represented?**
Per claim and per cost type (Indemnity, Expense):
- reserve;
- paid (Confirmed payments only, net of excess);
- waiting (payments Requested or Authorised: committed but not paid);
- outstanding = reserve − paid;
- available to pay = outstanding − waiting;
- incurred = paid + outstanding;
- the reserve floor = paid + waiting.

The excess and the remaining excess are shown alongside. Exposure is outstanding summed over open claims per currency, then market, line and cost type; currencies are never added together and there is no grand total ([ADR-0011](docs/adr/0011-money-value-object-and-wire-format.md)). All of these figures are derived, never stored.
Detail: [reserves](specs/00-domain-rules.md#45-reserves), [money and currencies](specs/00-domain-rules.md#49-money-currencies-and-markets), [S-05b exposure summary](specs/features/claims-workbench/ui-spec.md#s-05b-exposure-summary).

**6. What happens on failure: partial writes, stale data, slow responses?**
- **Partial writes:** the change, its audit event and any letter commit together or not at all ([ADR-0004](docs/adr/0004-same-transaction-append-only-audit.md)). A letter that fails to compose does not block the action; a `NotificationFailed` event is recorded instead. A document file is written before its row commits and stays invisible until then; the start-up sweep removes orphans ([ADR-0005](docs/adr/0005-local-disk-document-storage.md)).
- **Retries:** every write carries an idempotency key, checked before the version, so a repeated request returns the original result and is never applied twice ([ADR-0003](docs/adr/0003-optimistic-concurrency-and-idempotency-ordering.md)).
- **Stale data:** versioned commands send `If-Match`. A stale one gets 412 `STALE_VERSION` with who changed the claim and when. The SPA then offers "Reload claim" and keeps the dialog's input. Lists show an "as of" time; there is no polling.
- **Errors:** every error is RFC 9457 `ProblemDetails` with a stable code ([ADR-0009](docs/adr/0009-problem-details-error-model.md)).
- **Slow responses:** server time limits are 30 s, 120 s for uploads and 300 s for downloads, then 504 `REQUEST_TIMEOUT`. Rate limits answer 429 at once, with no queue ([ADR-0016](docs/adr/0016-cross-cutting-runtime-concerns.md)). In the SPA a command button shows a spinner and ignores further clicks, and loading lists show skeleton rows. The SPA never retries by itself. A lost or timed-out command shows "Outcome not known yet" with "Check status", which resends the same request with the same key ([SQ-11](specs/features/claims-workbench/design.md#sq-11-failed-request-outcome-unknown-in-the-browser-fr-62-ui-spec-p8)). A failed read shows "Check again".
- **Measured speed:** see [Measured performance](#measured-performance-nfr-12).

**7. What would you do next?**
See [What next](#what-next) and [Known gaps](#known-gaps).

## Architecture and design decisions

A modular monolith with light domain-driven layering and an Angular SPA, served from one origin on loopback. The full design (HLD, LLD and UML) is in [`specs/features/claims-workbench/design.md`](specs/features/claims-workbench/design.md), and the requirements are in the same folder. Each ADR lists the options it rejected; the main one is below.

| ADR | Decision | Main alternative and why not |
|---|---|---|
| [0001](docs/adr/0001-modular-monolith-light-ddd.md) | Modular monolith with light DDD | Microservices per bounded context: network calls and distributed transactions for a one-user local demo |
| [0002](docs/adr/0002-demo-authentication-bearer-tokens.md) | Demo authentication with bearer tokens | Cookie authentication: one identity per browser profile breaks the two-window demo, and needs anti-forgery handling |
| [0003](docs/adr/0003-optimistic-concurrency-and-idempotency-ordering.md) | Optimistic concurrency and idempotency ordering | Pessimistic locks: cannot be held across the user's think time over HTTP, and short locks do not detect a stale view |
| [0004](docs/adr/0004-same-transaction-append-only-audit.md) | Same-transaction append-only audit | Asynchronous audit through an outbox: a change could exist for a while without its record |
| [0005](docs/adr/0005-local-disk-document-storage.md) | Local disk document storage | Files in the database (`bytea`): buffers 10 MB values through EF Core and bloats the database |
| [0006](docs/adr/0006-flags-computed-on-read.md) | Needs-attention flags computed on read | Flags stored and updated per command: they go stale as time passes and need a scheduler |
| [0007](docs/adr/0007-postgresql-database.md) | PostgreSQL | SQLite: weak concurrency and no exact `numeric` type |
| [0008](docs/adr/0008-simulated-payments-and-letters.md) | Simulated payments and letters | Real or sandbox providers: need credentials and network, and add asynchronous failure modes |
| [0009](docs/adr/0009-problem-details-error-model.md) | ProblemDetails error model | One status (400 or 422) for every refusal: loses the auth, not-found and stale semantics |
| [0010](docs/adr/0010-utc-time-and-clock-abstraction.md) | UTC time and a clock abstraction | Per-market time zones now: zone and daylight-saving rules for no requested benefit |
| [0011](docs/adr/0011-money-value-object-and-wire-format.md) | Money value object, decimal strings on the wire | JSON numbers: parsed as doubles in JavaScript; integer minor units: every boundary must know the scale |
| [0012](docs/adr/0012-business-defaults-configuration-seam.md) | One configuration seam for business defaults | Database tables: editable at run time, but need admin screens and their own audit |
| [0013](docs/adr/0013-single-origin-local-hosting.md) | Single-origin local hosting | Two origins with CORS: extra configuration and preflight requests, easy to misconfigure |
| [0014](docs/adr/0014-ci-on-github-actions.md) | CI on GitHub Actions | End-to-end tests in CI: needs the demo host, browsers and a seeded database on every push |
| [0015](docs/adr/0015-user-displayed-text-in-resource-files.md) | User-displayed text in resource files | Angular built-in i18n: one build per language, no run-time switch, English text stays in templates |
| [0016](docs/adr/0016-cross-cutting-runtime-concerns.md) | Cross-cutting runtime concerns | Rate limiting left as a declared gap (overruled by the product owner); Polly, Serilog and OpenTelemetry are packages outside the agreed set |

**Why Angular.** Angular was fixed by the repository rules (constraint K1 in [HLD-1.2](specs/features/claims-workbench/design.md#hld-12-constraints-fixed-not-chosen)), not chosen against React or another framework, so no framework comparison was made. It suits the adjuster's work, which is dense paged tables, many confirmation dialogs and forms. Angular Material and the CDK provide accessible tables, dialogs and focus management for WCAG 2.1 AA. Signals hold the state without a store library: NgRx was rejected as boilerplate for a few screens ([HLD-8.1](specs/features/claims-workbench/design.md#hld-81-choices-within-the-fixed-stack)).

**Why PostgreSQL.** The brief left the database free but asked for a reason. The workbench needs real transactions with concurrency tokens, exact `numeric` money, `date` and `timestamptz`, triggers that block changes to append-only tables, and partial indexes for the flag queries. PostgreSQL has all of these, was already installed, and lets the integration tests run on the same engine as the demo. SQLite was rejected for weak concurrency and no exact decimals. SQL Server LocalDB was not installed, and the product owner chose PostgreSQL (H15) ([ADR-0007](docs/adr/0007-postgresql-database.md)).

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
11. **Availability and rate limit:** rate limiting is built, with per-person and global limits and permissive local defaults (H54, a partial reversal of RK-7). On loopback every caller is `127.0.0.1`, so these limits stop a runaway client and are **not** abuse or brute-force protection. Limiter state is in memory in one process. There is no backup or restore. Production would add distributed limits at the gateway, per client address and per tenant, edge DDoS protection, and backup and restore.
12. **Monitoring:** console logging only; no central log store or alerting.
13. **Delivery pipeline:** CI builds, tests and audits only; no SAST, secret, dependency or container scanning gates.
14. **Browser hardening, CSP `'unsafe-inline'` styles (SEC-OQ-2):** `style-src 'self' 'unsafe-inline'` lets Angular and Angular Material inject styles. `script-src 'self'` stays strict, which protects the token. Production: nonce-based styles.
15. **Payments, letters and emails:** simulated only; no bank data, sanctions or KYC, no real channels.

TLS, SSO, least-privilege roles and key management stay declared, not built.

### Runtime-async is off

`runtime-async` is a preview feature of .NET 11, so it is not enabled (product owner, 2026-12-16). Revisit it when Microsoft drops the preview label for the SDK band in `global.json`. The code is written so the switch can be flipped without code changes.

### Product gaps

The domain gaps S2-S24 in `specs/00-domain-rules.md` section 6 apply. For example: no new-claim intake, no reporting-currency view, only three letters, no repair-route and invoice matching. The regulatory notes there apply too: market rules are researched defaults, not claimed compliance.

## Measured performance (NFR-12)

Measured by `tests/e2e/timing.spec.ts` on the Demo host (seeded demo data, warm, one worker, local machine), 2026-12-18. Figures are the 75th percentile.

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

The paint figures above come from Playwright, not Lighthouse.

### First load and cold start (NFR-12i, NFR-12l)

These are manual measurements, taken on the same local Windows 11 laptop on 2026-12-18. They use the Release build, the Demo host and the production front end served by the API.

| Measure | Budget | Result |
|---|---|---|
| NFR-12i LCP, sign-in page, cold (Lighthouse, desktop preset, median of 3) | 2.5 s | **0.85 s** |
| NFR-12i LCP, sign-in page, warm (Lighthouse, median of 3) | 1.5 s | **0.81 s** |
| NFR-12i LCP, signed-in caseload, cold (Playwright, same throttling, median of 3) | 2.5 s | **0.94 s** |
| NFR-12i LCP, signed-in caseload, warm (Playwright, median of 6) | 1.5 s | **0.85 s** |
| NFR-12l cold start: process start to first answered request (5 runs) | 5 s (report only) | **6.0 s median, 6.3 s max: over the target** |

- **Lighthouse:**
  - Version 12, headless Chrome, `--preset=desktop` with its default simulated throttling (40 ms round trip, about 10 Mbit/s).
  - Performance score 0.99, total blocking time 0 ms, sign-in page transfer 563 KiB.
  - Without throttling, the sign-in LCP is 0.50 s.
- **Cold and warm runs:**
  - "Cold" is a new browser profile with nothing cached.
  - "Warm" reuses the same browser process and profile.
  - Every response, static files included, is sent with `Cache-Control: no-store`, so even a warm page downloads the bundle again. NFR-04 requires `no-store` on API responses; see What next.
- **Signed-in page:** the session token lives in the tab's `sessionStorage`, so Lighthouse cannot sign in. The signed-in page is measured instead with a `PerformanceObserver` in Playwright, under the same network throttling.
- **Cold-start method:**
  - Start `ProtectYou.Api.dll` directly with PostgreSQL already running, then call `POST /api/auth/sign-in` every 50 ms until the first 200.
  - Sign-in is the only anonymous endpoint that reads the database.
- **Where the cold start goes:**
  - Host and configuration: 0.7 s.
  - First database connection, EF Core model, start-up checks, seed-if-empty and idempotency purge: about 3.4 s.
  - Orphan sweep and Kestrel start: about 0.7 s.
  - The server listens at about 4.8 s.
  - The first sign-in then takes about 1.1 s; a later sign-in takes 0.15–0.2 s.
  - Under other load on the machine, the median rose to 7.2 s.

## Time spent

The brief targeted 2-3 hours with a 5-hour hard cap. The build deliberately exceeds it, and the excess is declared (H31, product owner).

| Item | Estimate |
|---|---|
| Build (H31) | about 8-9.5 h |
| Text in resource files (H52, RK-8) | about 3-5 h extra |
| Runtime concerns (H54, RK-9) | about 2-3.5 h extra |
| Cumulative build estimate | about 13-18 h of effort |

The H53 parallel engineer team shortens elapsed time, not effort. Elapsed calendar time, from git: the project started on 2026-12-13, the design was approved on 2026-12-15, and implementation (Phase 3) ran from 2026-12-16 to 2026-12-18. Effort is not measured; see `AI_JOURNAL.md` for the decisions made along the way.

### Commit history

The history follows the phases:

| Date | Phase |
|---|---|
| 2026-12-13 to 2026-12-14 | SDD agent tooling and repository set-up |
| 2026-12-15 | Domain rules (phase 0), requirements (phase 1), design, UI specification and tasks (phase 2), each approved |
| 2026-12-18 | Implementation (phase 3), one commit |
| 2026-12-18 | Review and fixes after implementation |

Implementation ran from 2026-12-16 to 2026-12-18 and covered 168 tasks. Parallel agent engineers built them in separate worktrees, merged one at a time. At the product owner's request, the phase was squashed into one commit (`feat(phase-3): Claims Workbench implementation`) to keep `main` readable. The cost is that the per-task commits are gone from git. The per-task record is kept in [`tasks.md`](specs/features/claims-workbench/tasks.md): each task, its proof command and result, and the check-off and audit notes. The commits after the squash show the review-and-fix cycle: final-audit findings fixed, QA coverage gaps closed, and CI flakes fixed.

## What next

The priority list from the domain rules:
- market-scoped access;
- reassignment and a team-lead view;
- Void payment and the `Sent` payment state;
- authority limits;
- real repairer and letter delivery;
- catastrophe events;
- dark mode.

Two performance follow-ups come from the measurements above. Both are design changes:
- **Cold start (NFR-12l):** warm up the EF Core model and the database connection pool during start-up, or use a compiled model, so the first request does not pay for them.
- **Static file caching:** send `no-store` only on API responses, and let the hashed static bundles be cached (`Cache-Control: public, max-age=31536000, immutable`). The `material-symbols` icon font alone is 318 KiB of the 563 KiB on the sign-in page.
