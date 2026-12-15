# Claims Workbench: Tasks

> Status: **APPROVED by the product owner at the Phase 2 gate (2026-12-16).** Author: `project-manager`; audited by `lead-engineer` with `/code-review-audit` (audit, re-audit and closure: PASS). Production code may now be written, one task at a time (`.claude/rules/sdd-workflow.md`).
>
> Order strictly: DB migration → .NET backend → unit/integration tests → Angular UI → Playwright E2E. Every task has a `**Proof:**` CLI command.
>
> Inputs: `design.md` (HLD, LLD revision 6 with SAR-3-06, the Q-answers and SAR-4-01…04), `requirements.md` rev 2.1 (US-01…US-69), `ui-spec.md` and `wireframes/`, ADR-0001…0014, `specs/00-system-design-notes.md` §6–§7, `specs/00-domain-rules.md` §4.19, §6, §8.

## How to use this file

- **One task at a time** (`full-stack-engineer`): implement the lowest-numbered unchecked task whose dependencies are all checked, run its Proof, check it off (`[x]`), then run `/verify-sdd-slice`. Never start a Stretch task before every MVP task is checked.
- **Each task lists:** ID and goal; **Design** (sections and LD / INV / T / P / SQ / CP / E IDs); **Satisfies** (US / FR / AC / NFR / SEC); **Files**; **Depends on**; **Acceptance**; **Proof**.
- **Scope:** a task adds nothing that `design.md` does not name: no package, DTO field, column, endpoint, configuration key or script beyond it. A gap found while implementing is a blocker: stop and escalate (low-level → `lead-engineer`, high-level → `solution-architect`; `software-architect` re-reviews).
- **Size:** each task is meant for one focused session of about 30–90 minutes.
- **Endpoint tests (G3, G5–G7, `dotnet-backend.md`):** every endpoint task tests, for each endpoint it adds: the happy path; 400 `VALIDATION_FAILED` (or the relevant 400 code) wherever the endpoint takes a body, query or header input; 401 `UNAUTHENTICATED` without a token; and 403 where a role policy applies. The task's Acceptance lists them explicitly (audit TA-06).
- **Read records and wire records (G3, G5):** Application query contracts return Application read records (the LINQ projection targets); each Api endpoint maps them to its `*Dto` with a static `From(...)`, field for field, no logic (design: API DTOs "Where records live"; audit TA-14).

### How the strict layer order is applied (and where it bends)

The groups run in the template order: **G1 database → G2–G7 backend → G8 cross-cutting tests → G9 Angular → G10 Playwright → G11 docs**. Inside each layer, tasks are ordered by dependency and grouped into vertical slices that can be verified through the API.

Three deliberate interpretations, each forced by a rule:
1. **Entity shapes before the first migration (G1).** Migrations are EF Core code-first (LLD-1, migration plan), so the Domain entity *shapes* (state, private setters, private constructors, no behaviour) and the Fluent configurations must exist before `0001_InitialSchema` can be generated. Behaviour is added later in G2 with its unit tests.
2. **Tests next to the code they prove.** `dotnet-backend.md` requires every endpoint to ship with its `WebApplicationFactory` test (happy path, validation failure, unauthorized), and every Domain method needs its unit tests to be provable. So each backend task writes its own unit or endpoint tests, after the code, inside the same task, and its Proof runs them. G8 holds only the **cross-cutting** suites that enumerate every endpoint or need the whole backend (AUTH matrix, privacy, log capture, fault injection, OpenAPI export, seed integrity, performance).
3. **Tooling in G0 spans both stacks.** The Angular workspace, vendored fonts and CI must exist before any layer, because lock files, pins and the CI gate apply from the first commit (SEC-14, ADR-0014). G0 adds no feature code.

### Proof conventions (Windows 11, PowerShell 7, run from the repository root)

- Backend tests: `dotnet test <project> --filter "<expr>"`. Integration tests need the local PostgreSQL 18 service, the `protectyou` role and the `protectyou_test` database (Task T0.07).
- `dotnet ef` always runs with `$env:ASPNETCORE_ENVIRONMENT='Development'` (SAR-3-03, SEC-22), from `backend/` (where `.config/dotnet-tools.json` lives).
- Front-end unit tests: `npm test --prefix frontend -- --watch=false [--include <glob>]` (Angular CLI default runner, Vitest).
- **Every `dotnet run`** uses `--no-launch-profile` and sets the environment explicitly first (`$env:ASPNETCORE_ENVIRONMENT='Development'` or `'Demo'`); the Api has no `Properties/launchSettings.json` (design: Security "Demo build and Playwright host"; audit TA-04).
- **`psql` never prompts:** every call uses `-w` and reads the password from `%APPDATA%\postgresql\pgpass.conf` (created in T0.07, outside the repository) or from `$env:PGPASSWORD` set in the session by the engineer. No password is ever written into a committed file or a proof command (audit TA-11).
- **Integration-test database:** the fixture derives the `protectyou_test` connection from `ConnectionStrings:Workbench` (design: Security "Environments" step 4, Q-01); no extra configuration is needed.
- **Vulnerable-package gate:** `dotnet list package --vulnerable` exits 0 even when it finds something, so every gate parses its output: `$v = dotnet list backend/ProtectYou.slnx package --vulnerable --include-transitive; $v; if ($v -match 'has the following vulnerable packages') { throw 'vulnerable packages' }` (audit TA-12).
- Playwright: the `Demo` build steps run first, then the spec: `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test <spec>; Pop-Location`. The config starts the `Demo` host itself and stops it at the end (Task T10.01).
- After every task: `/verify-sdd-slice` (build, tests, `dotnet restore --locked-mode`, audits, deny-list, raw-SQL grep, raw-HTML check, model check).

---

## MVP

### G0 Solution skeleton (tooling only, no feature code)

- [ ] Task T0.01: Repository hygiene and SDK pin.
  - **Design:** Security "Repository hygiene" (SEC-17); Supply chain (`global.json`, SEC-14); HLD-4 prerequisites (SDK 11.0.101); HLD-10 RK-1 / OQ-HLD-1.
  - **Satisfies:** NFR-16, NFR-17; SEC-14, SEC-17.
  - **Files:** `.gitignore`; `global.json` (repository root, see Q-11).
  - **Depends on:** — (precondition: product owner decision on OQ-HLD-1, moving the working copy out of OneDrive, Q-12).
  - **Acceptance:** `.gitignore` adds exactly `backend/src/ProtectYou.Api/wwwroot/`, `appsettings.*.local.json`, `.env.*`, `*.pfx`, `*.pem`, `*.key`, `TestResults/`, `artifacts/` to the existing entries; `global.json` pins SDK `11.0.101` with no roll-forward to another feature band.
  - **Proof:** `dotnet --version; git check-ignore -v backend/src/ProtectYou.Api/wwwroot/index.html artifacts/x TestResults/x a.pfx a.pem a.key .env.demo appsettings.Demo.local.json` (prints `11.0.101` and one rule per path).

- [ ] Task T0.02: Central build properties, exact package pins and the local `dotnet-ef` tool.
  - **Design:** HLD-8.2 dependency envelope and "Exact pins"; Supply chain and CI "Pins and audits"; Security "SQL guard rails" (EF1001–EF1003); HLD-4 step 2; RK-4.
  - **Satisfies:** NFR-17; SEC-13, SEC-14, SAR-3-04.
  - **Files:** `backend/Directory.Build.props` (`net11.0`, `Nullable=enable`, `NuGetAudit=true`, `NuGetAuditMode=all`, `RestorePackagesWithLockFile=true`, `WarningsAsErrors` `NU1903;NU1904;EF1001;EF1002;EF1003`); `backend/Directory.Packages.props` (central management, one exact version each for exactly the HLD-8.2 packages: `Npgsql.EntityFrameworkCore.PostgreSQL` 11.0.0, `Microsoft.EntityFrameworkCore.Design` 11.0.x with `PrivateAssets="all"` (referenced by Infrastructure **and by Api**, HLD-8.2 / HLD-5.3, TA-01), `Microsoft.AspNetCore.OpenApi` 11.0.x, `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `Microsoft.AspNetCore.Mvc.Testing` 11.0.x, `Microsoft.Extensions.TimeProvider.Testing`); `backend/.config/dotnet-tools.json` (`dotnet-ef` exact 11.0.x).
  - **Depends on:** T0.01.
  - **Acceptance:** no floating or wildcard version anywhere; no package outside HLD-8.2; `Microsoft.Extensions.ApiDescription.Server` absent.
  - **Design reference (TA-01, decided):** HLD-8.2 / HLD-5.3: `ProtectYou.Api` references `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"` (same pinned version) as a design-time reference, because `dotnet ef … --startup-project src/ProtectYou.Api` needs it and no design-time factory is used (SAR-3-03).
  - **Proof:** `Push-Location backend; dotnet tool restore; dotnet tool run dotnet-ef --version; Pop-Location; Select-String -Path backend/Directory.Packages.props -Pattern '\*|\[|ApiDescription' ` (ef prints 11.0.x; the `Select-String` prints nothing).

- [ ] Task T0.03: Solution, four layer projects, two test projects and NuGet lock files.
  - **Design:** HLD-5.1, HLD-5.2 layout, HLD-5.3 reference rules; LLD-1 code structure (module folders `SharedKernel`, `Claims`, `Policy`, `RepairerNetwork`, `Documents`, `Communications`, `Audit`, `Identity`, `Reference`, `Caseload`, `Common`); ADR-0001.
  - **Satisfies:** NFR-17; ADR-0014 point 6.
  - **Files:** `backend/ProtectYou.slnx`; `backend/src/ProtectYou.{Domain,Application,Infrastructure,Api}/*.csproj`; `backend/tests/ProtectYou.Domain.Tests/*.csproj`; `backend/tests/ProtectYou.Api.IntegrationTests/*.csproj`; every `packages.lock.json`.
  - **Depends on:** T0.02.
  - **Acceptance:** Domain references nothing; Application references Domain only; Infrastructure references Domain and Application (+ EF Core, Npgsql, ASP.NET Core shared framework, `Microsoft.EntityFrameworkCore.Design` private); Api references all three (+ `Microsoft.AspNetCore.OpenApi`, and `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"`, HLD-8.2 / HLD-5.3); Domain.Tests references Domain (and Application only if the architecture test needs its assembly); IntegrationTests references Api; lock files committed; build has zero warnings.
  - **Proof:** `dotnet restore backend/ProtectYou.slnx --locked-mode; dotnet build backend/ProtectYou.slnx -c Release --no-restore -warnaserror`

- [ ] Task T0.04: Architecture boundary test.
  - **Design:** HLD-8.3 "Architecture" row; HLD-5.3; HLD-9.1, HLD-9.18; ADR-0001.
  - **Satisfies:** NFR-17; HLD-9 constraints 1, 2.
  - **Files:** `backend/tests/ProtectYou.Domain.Tests/Architecture/LayerReferenceTests.cs`, `ModuleBoundaryTests.cs`.
  - **Depends on:** T0.03.
  - **Acceptance:** reflection-only (no package); fails if Domain or Application references any assembly outside the BCL (EF Core, ASP.NET Core, Npgsql, `Microsoft.Extensions.*` logging/configuration); fails if Domain uses `DateTime.Now`/`UtcNow` or `DateTimeOffset.Now`/`UtcNow` (IL scan or call-site check); fails if a module type depends on a non-public type of another module; verified once by a deliberate temporary violation (then reverted).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Architecture"`

- [ ] Task T0.05: Host skeleton with the environment allow-list, explicit user-secrets and fail-fast configuration.
  - **Design:** Security "Environments, binding and start-up checks" steps 1–3 (`EnvironmentGuard` reads `builder.Environment.EnvironmentName`, SEC-22); HLD-4 "Environments, binding and secrets"; LLD-1 `Program.cs`; Other controls "Transport and headers" (no HTTPS redirection, no HSTS, SAR-1-04).
  - **Satisfies:** NFR-11, NFR-16; SEC-02, SEC-22.
  - **Files:** `backend/src/ProtectYou.Api/Program.cs`, `Common/EnvironmentGuard.cs`, `appsettings.json` (no credentials), `appsettings.Development.json`, `ProtectYou.Api.csproj` (`UserSecretsId`); `backend/tests/ProtectYou.Api.IntegrationTests/Startup/EnvironmentGuardTests.cs`, `Infrastructure/WorkbenchFactory.cs` (`WebApplicationFactory<Program>`, `Development`).
  - **Depends on:** T0.03.
  - **Acceptance:** start-up refused (exit code 1, clear message) for `Production`, `Staging` and any name other than `Development` / `Demo`, whichever source sets it; `AddUserSecrets<Program>(optional: true)` in both environments, then environment variables; missing `ConnectionStrings:Workbench` or `Demo:Password` stops the host with a clear message (no built-in default); no `UseHttpsRedirection`, no `UseHsts`, no developer exception page; **no `Properties/launchSettings.json`** (deleted if the template creates one; every documented `dotnet run` uses `--no-launch-profile`, TA-04).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Startup.EnvironmentGuard"; if (Test-Path backend/src/ProtectYou.Api/Properties/launchSettings.json) { throw 'launchSettings.json must not exist' }`

- [ ] Task T0.06: Loopback-only binding and host filtering.
  - **Design:** Security "Environments…" step 5 (`Kestrel:Endpoints:Http:Url` = `http://localhost:5080`, `LoopbackBindingCheck` as `IHostedLifecycleService.StartedAsync`, `AllowedHosts` = `localhost;127.0.0.1;[::1]`); HLD-4 SEC-01; ADR-0013.
  - **Satisfies:** NFR-11; SEC-01.
  - **Files:** `backend/src/ProtectYou.Api/Common/LoopbackBindingCheck.cs`, `appsettings.json`; `backend/tests/ProtectYou.Api.IntegrationTests/Startup/LoopbackBindingTests.cs`, `HostFilteringTests.cs`.
  - **Depends on:** T0.05.
  - **Acceptance:** a non-loopback address (`http://0.0.0.0:5080`, `http://*:5080`) in `IServerAddressesFeature` stops the host with exit code 1; `localhost`, `127.0.0.1`, `[::1]` pass; `Host: evil.example` → 400 (early form of AUTH-HOST; the named set is re-asserted in T8.03).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Startup.LoopbackBinding|FullyQualifiedName~Startup.HostFiltering"`

- [ ] Task T0.07: Local database role, databases and user-secrets (one-time machine set-up).
  - **Design:** HLD-4 "Database login" (SEC-16), SA-Q3 one role / one connection string, `pg_hba.conf` note; Security "Database access" (no `Include Error Detail`); HLD-8.3 `protectyou_test`.
  - **Satisfies:** NFR-16; SEC-02, SEC-11, SEC-16.
  - **Files:** none in the repository (secrets stay in the user-secrets store). The exact commands used are recorded in the task's check-off note for T11.01 (README).
  - **Depends on:** T0.05.
  - **Acceptance:** an administrator (as `postgres`) creates `protectyou` `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE` and databases `protectyou` and `protectyou_test` owned by it; `pg_hba.conf` accepts only `127.0.0.1/32` and `::1/128` with `scram-sha-256` for this role; `dotnet user-secrets` holds `ConnectionStrings:Workbench` (host `localhost`, database `protectyou`, user `protectyou`, never `postgres`, no `Include Error Detail`) and `Demo:Password`; `%APPDATA%\postgresql\pgpass.conf` holds the `protectyou` login for `localhost:5432` so every `psql` proof runs with `-w` without prompting (TA-11); nothing is committed.
  - **Proof:** `& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -w -h localhost -U protectyou -d protectyou_test -tAc "select rolsuper, rolcreatedb, rolcreaterole from pg_roles where rolname = current_user"; (dotnet user-secrets list --project backend/src/ProtectYou.Api | Select-String 'ConnectionStrings:Workbench|Demo:Password').Count` (prints `f|f|f` and `2`).

- [ ] Task T0.08: Angular 22 workspace with exact pins, lock file and build settings.
  - **Design:** HLD-8.1 front-end row; HLD-8.2 front-end rows and "Exact pins"; HLD-6.14 (zoneless, standalone, strict, lazy routes, budgets initial ≤ 1 MB raw); LD-20 (`optimization.styles.inlineCritical: false`, `autoCsp` off); HLD-4 dev server (`/api` proxy to `:5080`, `ng serve` defaults, never `--host 0.0.0.0` / `--disable-host-check`); `angular-frontend.md`.
  - **Satisfies:** NFR-16, NFR-17, NFR-12i; SEC-01, SEC-14, BF-02.
  - **Files:** `frontend/package.json` (exact versions: `@angular/*` 22.x, `@angular/material`, `@angular/cdk` 22.x, `rxjs`, `tslib`; dev: CLI defaults incl. Vitest, `@playwright/test`, `@axe-core/playwright`), `frontend/package-lock.json`, `frontend/angular.json`, `frontend/tsconfig*.json` (`strict: true`), `frontend/proxy.conf.json`, `frontend/src/main.ts` (`provideZonelessChangeDetection`), `frontend/src/app/app.config.ts`, `app.routes.ts` (empty lazy route table).
  - **Depends on:** T0.01.
  - **Acceptance:** no `^` or `~` in `package.json`; installs only via `npm ci`; `npm start` = `ng serve --proxy-config proxy.conf.json` with default host; production build passes budgets; no package outside HLD-8.2.
  - **Proof:** `npm ci --prefix frontend; npm run build --prefix frontend; npm test --prefix frontend -- --watch=false; Select-String -Path frontend/package.json -Pattern '"[\^~]'` (last command prints nothing).

- [ ] Task T0.09: Vendored fonts with licences, provenance and SHA-256.
  - **Design:** Angular "Fonts and icons" (OQ-UI-07, SA-01); HLD-6.14; HLD-8.2 vendored assets and "Vendored fonts"; ui-spec §8.3.
  - **Satisfies:** NFR-01, NFR-17; SEC-14.
  - **Files:** `frontend/public/fonts/roboto/roboto-latin-400.woff2`, `-500.woff2`, `-700.woff2`, `LICENSE`; `frontend/public/fonts/material-symbols/material-symbols-outlined.woff2`, `LICENSE`; `frontend/public/fonts/PROVENANCE.md` (source URL, version, download date, subset, licence, SHA-256 per file).
  - **Depends on:** T0.08.
  - **Acceptance:** Roboto Latin subset (OFL or Apache 2.0) and Material Symbols Outlined, one style with fixed axes (Apache 2.0); no npm font package; every hash in `PROVENANCE.md` matches the file.
  - **Proof:** `Get-ChildItem frontend/public/fonts -Recurse -Filter *.woff2 | ForEach-Object { $h=(Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(); if (-not (Select-String -Path frontend/public/fonts/PROVENANCE.md -Pattern $h -Quiet)) { throw "hash missing for $($_.Name)" } }; 'ok'`

- [ ] Task T0.10: Deny-list and raw-HTML check scripts, audits baseline.
  - **Design:** Supply chain and CI "Checks" (`scripts/check-deny-list.mjs`, `frontend/scripts/check-no-raw-html.mjs`, raw-SQL grep, NuGet and npm audits); HLD-8.2 AI-SDK deny-list (K4); Security "SPA hygiene" (SEC-15), "SQL guard rails" (SEC-13).
  - **Satisfies:** NFR-17; SEC-13, SEC-14, SEC-15.
  - **Files:** `scripts/check-deny-list.mjs` (plain Node: every `.csproj`, `Directory.Packages.props`, `package.json`; names `Microsoft.Extensions.AI*`, `Microsoft.SemanticKernel*`, `OpenAI`, `Azure.AI.OpenAI`, `LangChain*`, `openai`, `@langchain/*`, `@anthropic-ai/*`); `frontend/scripts/check-no-raw-html.mjs` (fails on `[innerHTML]`, `innerHTML =`, `outerHTML`, `insertAdjacentHTML`, `bypassSecurityTrust`, `document.write` in `frontend/src`).
  - **Depends on:** T0.03, T0.08.
  - **Acceptance:** both scripts exit 0 on the clean tree and non-zero on a temporary planted violation (checked once, reverted); the raw-SQL check is an inline command, not a file (Q-09 confirmed): `FromSqlRaw(`, `ExecuteSqlRaw(` or `SqlQueryRaw(` followed by `$"` in any `.cs` file under `backend/` fails (recursive, TA-05); the vulnerable-package check fails on its output, not its exit code (TA-12); both audits run clean.
  - **Proof:** `node scripts/check-deny-list.mjs; node frontend/scripts/check-no-raw-html.mjs; if (Get-ChildItem backend -Recurse -Filter *.cs | Select-String -Pattern '(FromSqlRaw|ExecuteSqlRaw|SqlQueryRaw)\(\s*\$"') { throw 'raw SQL interpolation' }; $v = dotnet list backend/ProtectYou.slnx package --vulnerable --include-transitive; $v; if ($v -match 'has the following vulnerable packages') { throw 'vulnerable packages' }; npm audit --prefix frontend --omit=dev --audit-level=high`

- [ ] Task T0.11: CI workflow per ADR-0014.
  - **Design:** ADR-0014 (points 1–6); HLD-4 "Continuous integration"; Supply chain and CI "Workflow" table (triggers, permissions, runner, service `postgres:18@sha256:…`, job environment, steps 1–13, not run, actions pinned by SHA, passwords); HLD-8.2 CI actions allow-list.
  - **Satisfies:** NFR-17; SEC-OQ-1, SEC-14, SEC-18.
  - **Files:** `.github/workflows/ci.yml`.
  - **Depends on:** T0.06, T0.08, T0.10.
  - **Acceptance:** triggers `push` and `pull_request` only (never `pull_request_target`); `permissions: contents: read`; no secrets; one job `build-and-test`, `ubuntu-latest`, `timeout-minutes: 30`; only `actions/checkout` (with `persist-credentials: false`), `actions/setup-dotnet` (`global.json`) and `actions/setup-node` (Node 26, npm cache), each `@<40-hex SHA>` with the version in a comment; PostgreSQL service by digest with `pg_isready`; `psql` step creates role `protectyou` (non-superuser) and `protectyou_test`; job env `ASPNETCORE_ENVIRONMENT=Development`, `ConnectionStrings__Workbench` (throwaway password), `Demo__Password=demo`, `Documents__RootPath` under `${{ runner.temp }}`; steps 1–13 as listed, except that step 11 runs only `node frontend/scripts/check-no-raw-html.mjs` for now (`check-api-models.mjs` joins step 11 in T9.01, when the script exists; TA-12); step 12's `dotnet list package --vulnerable` fails the job when its output contains "has the following vulnerable packages" (exit code alone never gates, TA-12); step 13's raw-SQL grep is `grep -rnE --include='*.cs' '(FromSqlRaw|ExecuteSqlRaw|SqlQueryRaw)\(\s*\$"' backend && exit 1 || true`; tests run with `--filter Category!=Performance`; no Playwright.
  - **Proof:** `$y = Get-Content .github/workflows/ci.yml -Raw; if ($y -match 'pull_request_target') { throw 'pr_target' }; if (($y | Select-String -Pattern 'uses:\s*\S+@(?![0-9a-f]{40}\b)' -AllMatches).Matches.Count) { throw 'unpinned action' }; foreach ($p in 'persist-credentials: false','timeout-minutes: 30','contents: read','Category!=Performance','--locked-mode','npm ci','check-deny-list.mjs','check-no-raw-html.mjs','has the following vulnerable packages') { if (-not $y.Contains($p)) { throw "missing $p" } }; 'ok'` (the green run itself is confirmed by the human after the first push).

### G1 Database schema and migrations

- [ ] Task T1.01: Shared-kernel and supporting-module persistence shapes.
  - **Design:** LLD-2.1 (`Money`, `Currency`, `MarketCode`, enums `LineOfBusiness`, `CostType`, `Role`), LLD-2.3 (`Policy`, `Policyholder`, `RiskObject`, `Repairer`, `Vendor`, `DocumentRecord`, `Message`, `Letter`, `AuditEvent`, `AuditSummary`, `User`, supporting enums), LLD-2.2 enumeration table; LD-15 (private setters and private parameterless constructor as the only EF accommodation); HLD-9.11 (enums as text).
  - **Satisfies:** HLD-9 constraints 1, 11; DOM-10, DOM-15.
  - **Files:** `backend/src/ProtectYou.Domain/SharedKernel/*.cs`, `Policy/*.cs` (incl. `RiskObjectKind`), `RepairerNetwork/*.cs` (incl. `RepairerType`, `VendorType`), `Documents/DocumentRecord.cs`, `DocumentType.cs`, `DetectedFileKind.cs`, `Communications/Message.cs`, `MessageDirection.cs`, `Letter.cs`, `RecipientType.cs`, `LetterTemplateKey.cs`, `Audit/AuditEvent.cs`, `AuditSummary.cs`, `AuditEventType.cs`, `Identity/User.cs`.
  - **Depends on:** T0.04.
  - **Acceptance:** state only (properties, constructors needed by EF); every enum these shapes use is created here, before first use (`DocumentType`, `DetectedFileKind`, `MessageDirection`, `RecipientType`, `LetterTemplateKey`, `RiskObjectKind`, `RepairerType`, `VendorType`, `AuditEventType` MVP values; TA-13); no behaviour methods yet (added in G2 with tests); no Stretch members (LD-18); architecture test still green.
  - **Proof:** `dotnet build backend/ProtectYou.slnx -c Release; dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Architecture"`

- [ ] Task T1.02: Claims-module persistence shapes.
  - **Design:** LLD-2.2 class diagram (`Claim`, `ClaimNumber`, `Claimant`, `LossEvent`, `ClosureDetails`, `ReserveMovement`, `Payment`, `PaymentStateChange`, `FileNote`; enums `ClaimStatus`, `ClosureOutcome`, `ReserveMovementKind`, `PaymentStatus` MVP values, `PayeeType`, `ExpenseLabel`); LD-02 (`Payment.Number`); LD-04 (Guid v7 ids); LD-15.
  - **Satisfies:** DOM-05, DOM-10, DOM-35; FR-68.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/*.cs`.
  - **Depends on:** T1.01.
  - **Acceptance:** collections exposed as `IReadOnlyList`; `Version` property present; no `RequiresApproval` or other S2 member; no behaviour.
  - **Proof:** `dotnet build backend/ProtectYou.slnx -c Release; dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Architecture"`

- [ ] Task T1.03: `WorkbenchDbContext`, naming convention and reference-schema configurations.
  - **Design:** LLD-1 Persistence (`WorkbenchDbContext`, `NamingConvention`, `Configurations/<Module>/*`); LD-15 (snake_case loop in `OnModelCreating`, no naming package); Database "Tables" for schemas `identity` (`users`, `ux_users_username` on `lower(username)`), `policy` (`policyholders`, `policies` with `ck_policies_line`, `ck_policies_dates`, `ck_policies_excess`, `ck_policies_risk`, `ux_policies_number`; no market check, SA-Q4), `repairer_network` (`repairers`, `vendors`, type checks, market indexes); Money mapping `numeric(18,4)` + `char(3)`.
  - **Satisfies:** DOM-19, DOM-23, DOM-54, DOM-55; HLD-9.1.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Persistence/WorkbenchDbContext.cs`, `NamingConvention.cs`, `Configurations/Identity/*`, `Configurations/Policy/*`, `Configurations/RepairerNetwork/*`; `ProtectYou.Api/Program.cs` (DbContext registration with `ConnectionStrings:Workbench`).
  - **Depends on:** T1.02, T0.07.
  - **Acceptance:** one `DbContext`; each module in its own PostgreSQL schema; names snake_case; enums stored as text.
  - **Proof:** `dotnet build backend/ProtectYou.slnx -c Release`

- [ ] Task T1.04: Claims-schema configurations.
  - **Design:** Database "Tables" schema `claims`: `claims` (all checks `ck_claims_*`, `version` concurrency token, indexes `ux_claims_number`, `ix_claims_assignee_status`, `ix_claims_status_reported`, partial `ix_claims_follow_up`, `ix_claims_policy`), `claimants` (`ux_claimants_claim`), `reserve_movements` (`ck_rm_*`, `ix_rm_claim_cost_time`), `payments` (`ux_payments_number`, `ux_payments_reference`, `ux_payments_retry_of`, `ck_pay_*`, `ix_payments_status_requested`, `ix_payments_claim`), `payment_state_changes`, `file_notes` (`ck_notes_len`); LD-02, LD-08; HLD-9.15.
  - **Satisfies:** DOM-02, DOM-05, DOM-35, DOM-71, DOM-87, DOM-99, DOM-107; FR-40, FR-48, FR-124.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Persistence/Configurations/Claims/*.cs`.
  - **Depends on:** T1.03.
  - **Acceptance:** every column, check and index of the table rows exactly; FKs `ON DELETE RESTRICT`; no derived column (HLD-9.8).
  - **Proof:** `dotnet build backend/ProtectYou.slnx -c Release`

- [ ] Task T1.05: Documents, communications, audit and platform configurations.
  - **Design:** Database "Tables": `documents.documents` (`ux_documents_storage_key`, `ck_doc_size`, `ck_doc_name_len`, `ck_doc_content_type`), `communications.messages` (`sequence` identity, `ux_messages_sequence`, `ix_messages_thread`), `message_attachments`, `letters` (`ux_letters_event_recipient`, channel and status checks), `audit.audit_events` (`sequence` identity LD-16, `ck_audit_type` MVP list, `ck_audit_actor`, `ix_audit_claim_time`, `ix_audit_claim_type_time`, partial `ux_audit_claim_version` LD-03, `summary jsonb` LD-12), `platform.idempotency_records` (`ux_idempotency_actor_key`, `ix_idempotency_created`; Infrastructure-only record type, no Domain type, LD-05).
  - **Satisfies:** DOM-26, DOM-39, DOM-42, DOM-45, DOM-75; FR-92, FR-109; SA-02, SA-Q1, SEC-08.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Persistence/Configurations/{Documents,Communications,Audit,Platform}/*.cs`, `Persistence/IdempotencyRecord.cs`.
  - **Depends on:** T1.04.
  - **Acceptance:** every column, check and index of the table rows exactly; FKs `ON DELETE RESTRICT`; 17 MVP tables in 8 schemas modelled; `idempotency_records` has no body, personal or free-text column (TA-13).
  - **Proof:** `dotnet build backend/ProtectYou.slnx -c Release`

- [ ] Task T1.06: Migration `0001_InitialSchema`.
  - **Design:** Migration plan row `0001_InitialSchema`; Database ER model and Tables; SAR-3-03 (`dotnet ef` with `Development`).
  - **Satisfies:** HLD-9.1, HLD-9.15; NFR-16.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Persistence/Migrations/*_0001_InitialSchema.cs` (+ designer, snapshot).
  - **Depends on:** T1.05.
  - **Acceptance:** generated, then reviewed line by line against the Tables section; applies to the empty `protectyou` database; 8 schemas, 17 tables. Uses the Api's design-time `Microsoft.EntityFrameworkCore.Design` reference (HLD-8.2 / HLD-5.3, T0.02).
  - **Proof:** `$env:ASPNETCORE_ENVIRONMENT='Development'; Push-Location backend; dotnet tool run dotnet-ef database update --project src/ProtectYou.Infrastructure --startup-project src/ProtectYou.Api; Pop-Location; $n = & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -w -h localhost -U protectyou -d protectyou -tAc "select count(*) from information_schema.tables where table_schema in ('identity','policy','repairer_network','claims','documents','communications','audit','platform') and table_type='BASE TABLE'"; $n; if ([int]$n -ne 17) { throw "expected 17 tables, got $n" }`

- [ ] Task T1.07: Migration `0002_AppendOnlyTriggers`.
  - **Design:** "Append-only enforcement" (`platform.reject_change()` on `reserve_movements`, `payment_state_changes`, `file_notes`, `documents`, `messages`, `message_attachments`, `letters`, `audit_events`; `claims.payments_guard()` per LD-08 with MVP successors; `claims_no_delete`; `claimants` reject update and delete); Migration plan row `0002` (raw SQL in `migrationBuilder.Sql` with `Down`); HLD-9.7; SEC-13 (constant SQL only).
  - **Satisfies:** DOM-10, DOM-26, DOM-31, DOM-41; FR-68; NFR-09; US-41, US-45, US-56.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Persistence/Migrations/*_0002_AppendOnlyTriggers.cs`.
  - **Depends on:** T1.06.
  - **Acceptance:** exactly **11** row triggers, one per table: the 8 append-only tables (`reject_change`), `payments` (`payments_guard`), `claims` (`claims_no_delete`) and `claimants` (reject update and delete); `Down` drops every function and trigger; `TRUNCATE` still works (statement level). Uses the Api's design-time EF Core reference (HLD-8.2 / HLD-5.3, T0.02).
  - **Proof:** `$env:ASPNETCORE_ENVIRONMENT='Development'; Push-Location backend; dotnet tool run dotnet-ef database update --project src/ProtectYou.Infrastructure --startup-project src/ProtectYou.Api; Pop-Location; $n = & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -w -h localhost -U protectyou -d protectyou -tAc "select count(*) from pg_trigger t join pg_class c on c.oid = t.tgrelid join pg_namespace n on n.oid = c.relnamespace where not t.tgisinternal and n.nspname in ('claims','documents','communications','audit')"; $n; if ([int]$n -ne 11) { throw "expected 11 triggers, got $n" }`

- [ ] Task T1.08: Host verb `migrate`, integration-test database fixture and migration/trigger tests.
  - **Design:** LLD-1 `Program.cs` host verbs; Migration plan (applied by `migrate`, run as `Development` or `Demo`; each migration migrates an empty database up and down); HLD-8.3 (`protectyou_test`, migrated once per run, serial); HLD-4 `reseed` guard note (fixture refuses any database but `protectyou_test`); RK-5.
  - **Satisfies:** NFR-09, NFR-16; SEC-02; VN-05 groundwork.
  - **Files:** `backend/src/ProtectYou.Api/Program.cs` (`migrate` verb, exits after migrating); `backend/tests/ProtectYou.Api.IntegrationTests/Infrastructure/TestDatabase.cs` (collection fixture, serial; Security "Environments" step 4, Q-01: reads `ConnectionStrings:Workbench` from the app's own sources (Api user-secrets, then environment variables), sets `Database = "protectyou_test"` with `NpgsqlConnectionStringBuilder` (idempotent in CI), asserts loopback host and that database name, and hands it to the factory with `UseSetting("ConnectionStrings:Workbench", …)`; no new key), `Infrastructure/WorkbenchFactory.cs` (uses it), `Migrations/MigrationUpDownTests.cs`, `Migrations/AppendOnlyTriggerTests.cs`.
  - **Depends on:** T1.07.
  - **Acceptance:** `dotnet run --no-launch-profile … -- migrate` works as `Development` and `Demo`, refused under any other name; the fixture throws if the derived connection's host is not loopback or its database is not `protectyou_test`; up/down test per migration; trigger tests: `UPDATE`/`DELETE` rejected on each append-only table, `payments` update allowed only for status/confirmation columns from `Requested` to a permitted successor, `claims` delete rejected, `TRUNCATE` allowed.
  - **Proof:** `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project backend/src/ProtectYou.Api --no-launch-profile -- migrate; dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Migrations"`

### G2 Domain (backend, BCL only; each task carries its unit tests)

- [ ] Task T2.01: `Money`, `Currency`, `CurrencyTable`.
  - **Design:** LLD-2.1 diagram and notes (`Parse` regex, at most 14 integer digits, scale vs minor units, cross-currency `InvalidOperationException`); INV-25; ADR-0011; HLD-6.7.
  - **Satisfies:** US-59, US-61; FR-120; DOM-14…DOM-17, DOM-100; NFR-08; AC-61.x.
  - **Files:** `backend/src/ProtectYou.Domain/SharedKernel/Money.cs`, `Currency.cs`, `CurrencyTable.cs`; `backend/tests/ProtectYou.Domain.Tests/SharedKernel/MoneyTests.cs`.
  - **Depends on:** T1.01.
  - **Acceptance:** tests for 0/2/3 minor units, 14 vs 15 integer digits, signs, spaces, separators, exponent, too many decimals (`AMOUNT_INVALID`), add/subtract/min/compare, cross-currency throws.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~SharedKernel.Money"`

- [ ] Task T2.02: Text values, results, error catalogue, defaults snapshot, business calendar.
  - **Design:** LLD-2.1 (`ReasonText`, `BoundedText`, `DomainError`, `Result<T>`, `DomainErrors` one factory per LLD-2.7 code with exact `detail` wording and extensions, `BusinessDefaultsSnapshot` MVP members, `MarketDefaults`, `LengthRule`, `DeclineReasonDefinition`, `BusinessCalendar.Today`, `Actor`); LLD-2.2 `CommandContext`, `ClaimNumber.Normalize` (LD-01); INV-36, INV-37; LLD-2.7 (incl. "Domain warnings" text); HLD-6.5.
  - **Satisfies:** US-12, US-27, US-62; FR-39, FR-123; DOM-57, DOM-101, DOM-107; NFR-03, NFR-13.
  - **Files:** `backend/src/ProtectYou.Domain/SharedKernel/*.cs`, `Claims/ClaimNumber.cs`, `Claims/CommandContext.cs`; tests `SharedKernel/ReasonTextTests.cs`, `BoundedTextTests.cs`, `DomainErrorsTests.cs`, `BusinessCalendarTests.cs`, `Claims/ClaimNumberTests.cs`.
  - **Depends on:** T2.01.
  - **Acceptance:** reason 10–1000 and text 1–4000 from `LengthRule` (no literal limits); every code of LLD-2.7 (MVP) has a factory and its wording is asserted; `Today` at 23:59:59 / 00:00:00 UTC boundaries; `Normalize` trims and upper-cases.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~SharedKernel|FullyQualifiedName~Claims.ClaimNumber"`

- [ ] Task T2.03: `ClaimLifecycle` and `AllowedActionsPolicy`.
  - **Design:** LLD-3.1 T1–T11 table; LLD-2.6 both tables (incl. `OpenTransferPage` only with a waiting payment, `CloseSettled` only in `Approved`, Retry disabled with `RETRY_INDEMNITY_NOT_APPROVED`, DQ-3; `RecordAsMadeInError` on `Confirmed`); INV-01; `ClaimAction`, `PaymentAction` MVP enums.
  - **Satisfies:** US-04, US-05, US-42; FR-07, FR-23; DOM-01, DOM-52, DOM-63; AC-05.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/ClaimLifecycle.cs`, `AllowedActionsPolicy.cs`, `ClaimAction.cs`, `PaymentAction.cs`; tests `Claims/ClaimLifecycleTests.cs`, `AllowedActionsPolicyTests.cs`.
  - **Depends on:** T2.02, T1.02.
  - **Acceptance:** every (status, action) pair allowed or refused per T1–T11; allowed set per actor kind (assignee, other adjuster, Manager = none) per status; payment actions per state.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.ClaimLifecycle|FullyQualifiedName~Claims.AllowedActionsPolicy"`

- [ ] Task T2.04: Guard order and the simple status commands.
  - **Design:** LLD-2.5 guard order; `Claim.EnsureAdjuster/EnsureOpen/EnsureAssignee/Touch`; `PickUp` (T1, INV-06), `AskForInformation` (T2, INV-07), `RecordInformationReceived` (T3, INV-08), `SetFollowUpDate` (INV-20); INV-02, INV-03, INV-04, INV-05, INV-35; `ClaimDomainEvent` subtypes `ClaimPickedUp`, `InformationRequested`, `InformationReceived`, `FollowUpDateSet`; LLD-3.1 side-effects table.
  - **Satisfies:** US-16, US-17, US-25, US-26, US-28; FR-24…FR-26, FR-37, FR-38, FR-40, FR-41; AC-16.x, AC-17.x, AC-26.x, AC-28.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Claim.cs`, `ClaimDomainEvent.cs` (+ subtypes); tests `Claims/PickUpTests.cs`, `AskForInformationTests.cs`, `FollowUpDateTests.cs`, `GuardOrderTests.cs`.
  - **Depends on:** T2.03.
  - **Acceptance:** each refusal returns its LLD-2.7 code in guard order (role → closed → assignee → status → inputs → figures); version + 1 exactly once per success; Domain never reads a clock.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.PickUp|FullyQualifiedName~Claims.AskForInformation|FullyQualifiedName~Claims.FollowUpDate|FullyQualifiedName~Claims.GuardOrder"`

- [ ] Task T2.05: `CoveragePolicy`, `Approve` and `BackToAssessment`.
  - **Design:** T4, T5; INV-09 (incl. H50 exception), INV-10, INV-11; `CoveragePolicy.IsAlertActive` (same rule as flag (e)); events `ClaimApproved` (with `ApprovedLetterFacts`), `MovedBackToAssessment`; SQ-02.
  - **Satisfies:** US-18, US-19, US-31; FR-27, FR-28, FR-46; DOM-22, DOM-73, DOM-81, H50; AC-18.1…18.6, AC-19.x, AC-31.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/CoveragePolicy.cs`, `Claim.cs`; tests `Claims/CoveragePolicyTests.cs`, `ApproveTests.cs`, `BackToAssessmentTests.cs`.
  - **Depends on:** T2.04, T2.06.
  - **Acceptance:** alert boundaries (loss before inception, after expiry, on expiry = covered, on/after cancellation); override reason only with an alert; H50 re-approval case; back to assessment refused while an Indemnity payment waits.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.CoveragePolicy|FullyQualifiedName~Claims.Approve|FullyQualifiedName~Claims.BackToAssessment"`

- [ ] Task T2.06: Derived financials, excess split and the H51 excess warning.
  - **Design:** LLD-2.2 "Derivations" (`Reserve`, `Paid`, `Waiting`, `Outstanding`, `AvailableToPay`, `Incurred`, `Floor`, `Total`, `RemainingExcess`, `ExcessNotYetDeducted`, `ReleasesOnClose`), `ClaimFinancials`, `CostTypeBalance`, `ExcessCalculator.Split`, `CostTypeRelease`; INV-24; LD-22; SAR-3-06; SME-08.
  - **Satisfies:** US-13, US-30, US-33; FR-53; DOM-06, DOM-08, DOM-68, DOM-80, DOM-87, DOM-88, DOM-91, H51; AC-30.2, AC-30.3, AC-33.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/ClaimFinancials.cs`, `CostTypeBalance.cs`, `ExcessCalculator.cs`, `Claim.cs` (`Financials`, `ReleasesOnClose`); tests `Claims/FinancialsTests.cs`, `ExcessCalculatorTests.cs`, `ExcessNotYetDeductedTests.cs`.
  - **Depends on:** T2.01, T1.02.
  - **Acceptance:** worked example of US-34; remaining excess is always the full excess or 0.00; **EXCESS-WARNING unit sequence (AC-30.3, SAR-3-06):** (1) A Requested with 500.00 excess; (2) B Requested with 0.00 excess; (3) A Failed → warning 500.00, B unchanged; (4) B Confirmed → warning still 500.00; plus: no Indemnity payment → none; excess applied on a waiting or Confirmed payment → none; Expense only → none. The warning is not a flag and never blocks.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.Financials|FullyQualifiedName~Claims.ExcessCalculator|FullyQualifiedName~Claims.ExcessNotYetDeducted"`

- [ ] Task T2.07: Reserves with floor and preview.
  - **Design:** `Claim.EvaluateReserve`, `PreviewReserve`, `SetReserve`; `ReservePreview`; INV-21 (same total = success, no movement, no event, no version change, after role/closed/assignee/status guards, SME-06), INV-22, INV-23; LD-19 (preview = command evaluation); event `ReserveSet`; SQ-03.
  - **Satisfies:** US-32; FR-49…FR-52; DOM-05, DOM-08, DOM-61, DOM-84; AC-32.x (incl. AC-32.9).
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Claim.cs`, `ReservePreview.cs`, `ReserveMovement.cs`; tests `Claims/SetReserveTests.cs`.
  - **Depends on:** T2.04, T2.06.
  - **Acceptance:** `Initial` first, then `Adjustment`; floor refusal with `floor` extension; negative input `AMOUNT_INVALID`; preview figures equal the recorded movement.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.SetReserve"`

- [ ] Task T2.08: Payment request, preview, payee rules and retry link.
  - **Design:** `Claim.EvaluatePayment`, `PreviewPayment`, `RequestPayment`; `PaymentInstruction`, `PayeeInfo`, `PaymentPreview` (MVP members), `PayeeRules.Check`; P1; INV-26…INV-30 (order inside `EvaluatePayment`: signed-negative → `PAYMENT_AMOUNT_NOT_POSITIVE`, malformed → `AMOUNT_INVALID`, zero → `PAYMENT_AMOUNT_NOT_POSITIVE`, within excess → `PAYMENT_WITHIN_EXCESS`, net > available → `PAYMENT_EXCEEDS_OUTSTANDING`); LD-02 numbering; LD-19; SME-02; event `PaymentRequested`.
  - **Satisfies:** US-34, US-35, US-36, US-39; FR-56…FR-62, FR-65; DOM-07, DOM-09, DOM-50, DOM-67, DOM-82, DOM-88, DOM-89; AC-34.x, AC-35.x, AC-36.x, AC-39.4.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Claim.cs`, `PaymentInstruction.cs`, `PayeeInfo.cs`, `PaymentPreview.cs`, `PayeeRules.cs`, `Payment.cs`; tests `Claims/RequestPaymentTests.cs`, `PayeeRulesTests.cs`.
  - **Depends on:** T2.06, T2.04.
  - **Acceptance:** every refusal in P1 order; Indemnity only in `Approved`; payee kind and market; retry only to an unretried `Failed` payment of the same claim; preview figures equal the recorded payment; payment numbers `#1`, `#2`…
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.RequestPayment|FullyQualifiedName~Claims.PayeeRules"`

- [ ] Task T2.09: Send, simulated rejection and cancel.
  - **Design:** P2, P3, P4 and final-state row; `Payment.Confirm/Fail/Cancel`, `IsWaiting`, `IsFinal`; `Claim.SendPayment` (re-check excluding own commitment, INV-29), `SimulateBankRejection`, `CancelPayment`; INV-31, INV-32, INV-34; LD-08, LD-09 (natural idempotency returns no event); events `PaymentSent` (with `PaymentConfirmedLetterFacts` for claimant or repairer, none for vendor), `PaymentFailed`, `PaymentCancelled`.
  - **Satisfies:** US-38, US-39, US-40, US-41; FR-64…FR-70; DOM-70…DOM-74; AC-38.x, AC-39.x, AC-40.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Payment.cs`, `PaymentStateChange.cs`, `Claim.cs`; tests `Claims/SendPaymentTests.cs`, `CancelPaymentTests.cs`, `SimulateBankRejectionTests.cs`.
  - **Depends on:** T2.08.
  - **Acceptance:** one state-change row per transition; `PAYMENT_INVALID_TRANSITION` from final states (second sentence only when final); Send on `Confirmed` / Cancel on `Cancelled` return no event and no version change; failed amount and excess freed (derived).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.SendPayment|FullyQualifiedName~Claims.CancelPayment|FullyQualifiedName~Claims.SimulateBankRejection"`

- [ ] Task T2.10: Close with outcomes, releases and duplicates.
  - **Design:** T6–T9; `Claim.Close`, `CloseRequest`, `ClosureDetails.CreateSettled/CreateDeclined/CreateWithdrawn/CreateDuplicate`, `DuplicateCandidate`; INV-12…INV-17; LLD-2.5 note (`PAYMENT_PENDING` before close details); event `ClaimClosed` (with `DeclinedLetterFacts` for Declined, releases, `DuplicateOriginal`); SQ-05.
  - **Satisfies:** US-20, US-21, US-22, US-23; FR-29…FR-33, FR-36; DOM-02, DOM-22, DOM-83, DOM-105, H42; AC-20.x…AC-23.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Claim.cs`, `ClosureDetails.cs`, `CloseRequest.cs`, `DuplicateCandidate.cs`; tests `Claims/CloseTests.cs`, `ClosureDetailsTests.cs`.
  - **Depends on:** T2.06, T2.05.
  - **Acceptance:** Settled only from `Approved` with net Confirmed Indemnity > 0 (incl. H50 path); other outcomes need it zero (`OUTCOME_MISMATCH`); one `Release` per cost type with outstanding > 0, no zero release; follow-up cleared; unassigned `Lodged` close sets the closer as assignee; IN excludes `InformationNotProvided` (configuration); `OutsidePolicyPeriod` only with alert; duplicate original rules; the H51 warning never blocks close.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.Close|FullyQualifiedName~Claims.ClosureDetails"`

- [ ] Task T2.11: Reopen, take over, lodge and claim age.
  - **Design:** T10 (INV-18), T11 (INV-19), `Claim.Lodge` (internal, INV-42, `LodgeFacts`), `ClaimAge.Days`; events `ClaimReopened`, `ClaimTakenOver`.
  - **Satisfies:** US-13, US-24, US-29, US-64; FR-15, FR-35, FR-42, FR-43, FR-48, FR-117; DOM-20, DOM-21, DOM-85, DOM-91, DOM-106, H33; AC-24.x, AC-29.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Claim.cs`, `LodgeFacts.cs`, `ClaimAge.cs`; tests `Claims/ReopenTests.cs`, `TakeOverTests.cs`, `LodgeTests.cs`, `ClaimAgeTests.cs`.
  - **Depends on:** T2.10.
  - **Acceptance:** reopen for every outcome incl. Duplicate, no movement, excess not reset; take over refused for Manager (`ROLE_NOT_PERMITTED`), closed / unassigned / self (`TAKE_OVER_NOT_ALLOWED`); `Lodge` rejects date-of-loss > reported > today and line/risk mismatch.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.Reopen|FullyQualifiedName~Claims.TakeOver|FullyQualifiedName~Claims.Lodge|FullyQualifiedName~Claims.ClaimAge"`

- [ ] Task T2.12: Needs-attention flag rules (in memory).
  - **Design:** LLD-2.8 (`ClaimFlagFacts` MVP members, `FlagEvaluationContext`, `FlagRules` one expression per flag, `PickUpCutoff`/`PaymentCutoff` conditional over snapshot markets, `IsFlagged` = OR of seven); `NeedsAttentionFlag`; LD-10; ADR-0006; HLD-6.8.
  - **Satisfies:** US-06, US-31, US-52; FR-96…FR-102; DOM-36, DOM-101, H50; AC-52.x; NFR-14; VN-02 (domain part).
  - **Files:** `backend/src/ProtectYou.Domain/Claims/Flags/*.cs`; tests `Claims/Flags/FlagRulesTests.cs`.
  - **Depends on:** T2.02.
  - **Acceptance:** each predicate compiled and run with a fixed clock: boundaries at exactly 48 h vs 48 h + 1 s, follow-up today vs yesterday, (g) H50 exception and handover rule, (b) on closed claims, (e) any status; thresholds only from the snapshot (24 h override turns (c) on at 25 h, VN-02).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.Flags"`

- [ ] Task T2.13: Letter composer.
  - **Design:** LLD-2.9; `ILetterComposer`, `LetterComposer`, `LetterFacts` subtypes, `LetterContent`, `LetterTemplateKey`; INV-40; HLD-6.9; DOM-75…DOM-78.
  - **Satisfies:** US-21, US-49, US-50; FR-86…FR-92; H39; AC-49.x, AC-50.x.
  - **Files:** `backend/src/ProtectYou.Domain/Communications/*.cs`; tests `Communications/LetterComposerTests.cs`.
  - **Depends on:** T2.02.
  - **Acceptance:** content limited to the listed facts; Approved letter states policy excess; Declined letter ends with the market's complaints body; repairer advice shows invoice (gross), paid (net) and balance to collect (excess); vendor gets none.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Communications.LetterComposer"`

- [ ] Task T2.14: Audit summaries without personal data.
  - **Design:** LLD-2.10 table; `AuditEvent`, `AuditSummary`, `AuditSummaryBuilder` (typed inputs only), `LinkedEntity`; LD-12, LD-14, LD-16; INV-41.
  - **Satisfies:** US-15, US-56; FR-108…FR-112; DOM-39, DOM-45; NFR-09, NFR-10.
  - **Files:** `backend/src/ProtectYou.Domain/Audit/*.cs`; tests `Audit/AuditSummaryBuilderTests.cs`.
  - **Depends on:** T2.02.
  - **Acceptance:** builder accepts only enums, money, dates, codes, numbers, references, staff ids (no `string` free-text overload); summary per event type matches LLD-2.10.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Audit"`

- [ ] Task T2.15: Append factories for file notes and repairer messages.
  - **Design:** `FileNote.Create`, `Message.CreateOutbound`, `Message.LogInbound`, `Message.CheckAttachmentCount`; INV-04 (each factory refuses a non-Adjuster first), INV-37, INV-38, INV-46; SAR-1-15.
  - **Satisfies:** US-46, US-47, US-48; FR-79…FR-85; DOM-30, DOM-31, DOM-53, H49; AC-46.1, AC-48.x.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/FileNote.cs`, `Communications/Message.cs` (behaviour; `MessageDirection` exists since T1.01); tests `Claims/FileNoteTests.cs`, `Communications/MessageTests.cs`.
  - **Depends on:** T2.02.
  - **Acceptance:** one role-refusal test per factory; text 1–4000; recipient must be a repairer of the claim's market (vendor sentence when a vendor id was sent); more than `MaxDocumentsPerMessage` → `MESSAGE_DOCUMENT_LIMIT_EXCEEDED`; appends allowed on closed claims.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.FileNote|FullyQualifiedName~Communications.Message"`

- [ ] Task T2.16: Document rules.
  - **Design:** `FileSignature.Detect` (PDF, JPEG, PNG magic bytes, else `Unknown`), `DocumentFileRules.Check`, `DocumentRecord.Create` (role, type, confirmed number), `DetectedFileKind` kind→MIME table; INV-39; LLD-7 bullet on sniffing; SAR-2-06(b).
  - **Satisfies:** US-43, US-44; FR-73…FR-75; DOM-25…DOM-27; AC-43.x, AC-44.x.
  - **Files:** `backend/src/ProtectYou.Domain/Documents/FileSignature.cs`, `DocumentFileRules.cs`, `DocumentRecord.cs` (behaviour; `DocumentType` and `DetectedFileKind` exist since T1.01, this task adds the kind→MIME table); tests `Documents/FileSignatureTests.cs`, `DocumentRecordTests.cs`.
  - **Depends on:** T2.02.
  - **Acceptance:** HEIC and renamed files are `Unknown`; size limit from snapshot; confirmed number compared via `ClaimNumber.Normalize`; empty or different → `CLAIM_NUMBER_CONFIRMATION_REQUIRED`; Manager refused.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Documents"`

### G3 Application and Api platform (backend)

- [ ] Task T3.01: `BusinessDefaults` configuration seam.
  - **Design:** LLD-4 (all MVP keys and validation rules; `ReplayWindowHours` ≥ `Auth:TokenLifetime`); `BusinessDefaultsOptions`, `BusinessDefaultsValidator` (`ValidateOnStart`), `BusinessDefaultsProvider` → `BusinessDefaultsSnapshot`, port `IBusinessDefaults`; `DocumentRootValidator` (LLD-7, SEC-06); HLD-6.6; ADR-0012; SA-Q4.
  - **Satisfies:** FR-125; NFR-15; VN-01, VN-03; SEC-02, SEC-06.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Configuration/*.cs`, `Documents/DocumentRootValidator.cs`; `backend/src/ProtectYou.Application/Common/IBusinessDefaults.cs`; `ProtectYou.Api/appsettings.json` (`BusinessDefaults` with [DR] §5 values labelled "SME default, to confirm"; `Documents:RootPath` default under `%LOCALAPPDATA%\ProtectYou\documents`; `Auth:TokenLifetime` 8 h); tests `IntegrationTests/Startup/BusinessDefaultsValidationTests.cs`.
  - **Depends on:** T0.05, T2.02.
  - **Acceptance:** each invalid case refuses start (duplicate codes, currency not listed, hours ≤ 0, min > max, unknown trigger, excluded market missing, replay window < token lifetime, root relative / drive root / profile folder / inside repo); `Documents:RootPath` (`%LOCALAPPDATA%\ProtectYou\documents`) passes through `Environment.ExpandEnvironmentVariables` before validation (LLD-7 root validation; CI's absolute path is unchanged; TA-14); no S1/S2/S4 keys yet; no market list in code.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Startup.BusinessDefaults"`

- [ ] Task T3.02: Error model, JSON options and the request-size limit.
  - **Design:** LLD-2.7 HTTP column; HLD-6.2, HLD-5.6; ADR-0009; `ProblemDetailsMapper`; Security "Error bodies" (SEC-11: fixed shape in every environment, `ThrowOnBadRequest` false, no echo in `VALIDATION_FAILED.errors`), "Route constraint" (`{claimNumber:maxlength(20):regex(^[A-Za-z0-9 -]+$)}`), "Non-API endpoints" (`MapFallback("/api/{**rest}")`, `ROUTE_NOT_FOUND`, fixed `CLAIM_NOT_FOUND`); status-code rules for 413 (`DOCUMENT_TOO_LARGE` on E38–E40, `REQUEST_TOO_LARGE` elsewhere, SAR-2-05); **API conventions: JSON camelCase and enums as strings (`JsonStringEnumConverter`) through `ConfigureHttpJsonOptions`; Security "Input limits": Kestrel `MaxRequestBodySize` 1 MB by default** (TA-15).
  - **Satisfies:** NFR-03; FR-128; SEC-03, SEC-11; AUTH-NONAPI (API part).
  - **Files:** `backend/src/ProtectYou.Api/Common/ProblemDetailsMapper.cs`, `GlobalExceptionHandler.cs`, `ApiFallback.cs`, `RouteConstraints.cs`, `Program.cs` (JSON options, Kestrel limit); tests `IntegrationTests/Unit/ProblemDetailsMapperTests.cs` (pure, no database), `Errors/ApiFallbackTests.cs`, `Errors/FaultInjectionTests.cs`, `Errors/JsonOptionsTests.cs`, `Errors/RequestSizeTests.cs`; `IntegrationTests/Infrastructure/ProbeWorkbenchFactory.cs` (test-only: a `WorkbenchFactory` variant whose test `IStartupFilter`, `Development` only, adds a small probe pipeline with its own routing, authentication and authorization: a probe that throws, a probe that returns a record with a PascalCase property and an enum, a probe that reads a JSON body; never part of the app, so never in AUTH-COVERAGE; TA-07).
  - **Depends on:** T0.06, T2.02.
  - **Acceptance:** mapping test covers every MVP code → status; `type` = `https://protectyou.local/problems/{kebab}`, `title`, `status`, `code`, `traceId`; unknown `/api/*` → 404 `ROUTE_NOT_FOUND` JSON, bad claim number → fixed detail not echoing the value; the throwing probe → 500 produced by the app's own `GlobalExceptionHandler` through the app's real pipeline (same `type`, `code` `INTERNAL_ERROR` and `traceId` shape as any 500), body without type names, stack, SQL or constraint names; the probes therefore sit behind the app's exception handler, authentication and authorization, never in a separate branch in front of them (TB-05); the record probe → camelCase names and enum values as strings; a 1.5 MB body to the JSON probe → 413 `REQUEST_TOO_LARGE` ProblemDetails.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Errors|FullyQualifiedName~Unit.ProblemDetailsMapper"`

- [ ] Task T3.03: Response headers, CSP, request logging and demo static hosting.
  - **Design:** Security "Environments…" step 6 middleware order; LD-20 (CSP on every `index.html` incl. fallback; API JSON `default-src 'none'; frame-ancestors 'none'`; COOP on all); "Transport and headers" (`nosniff`, `Referrer-Policy: no-referrer`, `Cache-Control: no-store`); `NoStoreHeaderMiddleware`; "Logging" (`RequestLogMiddleware` with route template, levels in `appsettings.json`, no `UseHttpLogging`, sensitive logging off); "Non-API endpoints" (`MapStaticAssets()` and `MapFallbackToFile("index.html")` in `Demo`, static assets in `Development` when present, `AllowAnonymous`; `MapOpenApi()` only in `Development`); HLD-6.11.
  - **Satisfies:** NFR-04, NFR-10; FR-128; SEC-03, SEC-04, SEC-07, SEC-12; BF-02.
  - **Files:** `backend/src/ProtectYou.Api/Common/SecurityHeadersMiddleware.cs`, `NoStoreHeaderMiddleware.cs`, `RequestLogMiddleware.cs`, `Program.cs`, `appsettings.json` (`Logging`); tests `IntegrationTests/Headers/SecurityHeadersTests.cs`.
  - **Depends on:** T3.02.
  - **Acceptance:** API responses carry `nosniff`, `no-referrer`, `no-store`, COOP and the API CSP; `/openapi/v1.json` mapped only in `Development`; request log line has method, route template, status, duration, trace id, user id only.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Headers"`

- [ ] Task T3.04: Users and reference seed, password verifier, seed-if-empty, `reseed` verb and guard.
  - **Design:** Seed outline "Users" and "Reference" rows (`adjuster.a`, `adjuster.b`, `manager`, fixed GUIDs in `SeedScenarioCatalogue`, password from `Demo:Password` hashed by `PasswordHasher<User>`; six markets, per market ≥ 2 partner repairers and one vendor of each type, fictional policies and policyholders); port `IPasswordVerifier` (Application) and `PlatformPasswordVerifier` (Infrastructure, fixed dummy hash for unknown users; moved here from sign-in so the port exists before its adapter, TA-07); `DemoSeeder` (seed only when empty), `ReseedCommand` (`TRUNCATE … RESTART IDENTITY CASCADE` with a constant table list, SEC-13), `ReseedGuard` (environment + loopback host, SEC-02); test fixture reseed restricted to `protectyou_test`; HLD-6.12; LD-05 cleanup at start-up and `reseed` (hook only; store in T3.09).
  - **Satisfies:** US-63, US-64; FR-127, FR-129…FR-131; DOM-43, DOM-59, DOM-66; NFR-19; VN-05.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Seeding/DemoSeeder.cs`, `SeedScenarioCatalogue.cs`, `ReseedCommand.cs`, `ReseedGuard.cs`; `backend/src/ProtectYou.Application/Identity/IPasswordVerifier.cs`; `backend/src/ProtectYou.Infrastructure/Identity/PlatformPasswordVerifier.cs`; `backend/src/ProtectYou.Api/Program.cs` (`reseed` verb); tests `IntegrationTests/Seeding/ReseedGuardTests.cs`, `Identity/PasswordVerifierTests.cs`, `Infrastructure/TestDatabase.cs` (reseed between test classes).
  - **Depends on:** T3.01, T1.08.
  - **Acceptance:** fresh database seeds on start; non-empty is untouched; `reseed` refused for a non-loopback host or a disallowed environment; the verifier accepts the seeded hash, refuses a wrong password, and runs against the dummy hash for an unknown user; demo password never in a committed file; all names fictional.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Seeding.ReseedGuard|FullyQualifiedName~Identity.PasswordVerifier"; $env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project backend/src/ProtectYou.Api --no-launch-profile -- reseed; $n = & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -w -h localhost -U protectyou -d protectyou -tAc "select count(*) from identity.users"; if ([int]$n -ne 3) { throw "expected 3 users, got $n" }`

- [ ] Task T3.05: Bearer authentication, current actor, sign-in (E01) and current user (E02).
  - **Design:** Security "Authentication" (built-in `BearerToken` scheme, `TimeProvider` option from DI, `OnChallenge` 401 `UNAUTHENTICATED` ProblemDetails, fallback policy `Authenticated`, no query-string tokens), LD-07 (`ITokenIssuer`, `BearerTokenIssuer`, own `SignInResponse`), `CurrentActorFromPrincipal` (user exists with the same role, else 401, SEC-10) behind `ICurrentActor`; `IUserDirectory`, `EfUserDirectory`; E01, E02; `SignIn`, `GetCurrentUser`; DTOs `SignInRequest`, `SignInResponse`, `UserDto` with `From(...)`; CP-1; HLD-6.1; ADR-0002.
  - **Satisfies:** US-01, US-02, US-03; FR-01…FR-05; DOM-40, DOM-62, DOM-64…DOM-66; AC-01.x; NFR-11; SEC-10.
  - **Files:** `backend/src/ProtectYou.Application/Identity/SignIn.cs`, `GetCurrentUser.cs`, `ITokenIssuer.cs`, `IUserDirectory.cs`; `backend/src/ProtectYou.Application/Common/ICurrentActor.cs`; `backend/src/ProtectYou.Infrastructure/Identity/BearerTokenIssuer.cs`, `EfUserDirectory.cs`; `backend/src/ProtectYou.Api/Common/CurrentActorFromPrincipal.cs`, `Identity/IdentityEndpoints.cs`, `Identity/Dtos.cs`, `Program.cs`; tests `IntegrationTests/Identity/SignInTests.cs`, `MeTests.cs`.
  - **Depends on:** T3.04, T3.02.
  - **Acceptance:** E01: happy path; 400 `VALIDATION_FAILED` for a malformed body; unknown user and wrong password both 401 `SIGN_IN_FAILED` with identical bodies. E02: 200 with the token's user; 401 `UNAUTHENTICATED` with a ProblemDetails body for no token, an expired token (`FakeTimeProvider`), a tampered token, and a token whose user was deleted or changed role.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Identity"`

- [ ] Task T3.06: Role policies and 403 ProblemDetails.
  - **Design:** Security "Authorization policies" (`AdjusterOnly`, `ManagerOnly`; custom `IAuthorizationMiddlewareResultHandler` `ProblemAuthorizationResultHandler` → `ROLE_NOT_PERMITTED` "Claims Managers have view-only access.", `MANAGER_ONLY`); CP-1; HLD-6.1 (two layers).
  - **Satisfies:** US-04; FR-06; DOM-63; AC-04.2; NFR-11.
  - **Files:** `backend/src/ProtectYou.Api/Common/AuthorizationPolicies.cs`, `ProblemAuthorizationResultHandler.cs`, `Program.cs`; tests `IntegrationTests/Auth/RolePolicyTests.cs` (through two probes in `ProbeWorkbenchFactory`, T3.02, requiring `AdjusterOnly` and `ManagerOnly`).
  - **Depends on:** T3.05.
  - **Acceptance:** Manager token on the `AdjusterOnly` probe → 403 `ROLE_NOT_PERMITTED` with the exact text; Adjuster on the `ManagerOnly` probe → 403 `MANAGER_ONLY`; both 403 bodies are produced by the app's `ProblemAuthorizationResultHandler` through the app's real authentication and authorization pipeline, not by the probe set-up (TB-05); never an empty 403; the real endpoints re-prove it in T5.03 and T8.02.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Auth.RolePolicy"`

- [ ] Task T3.07: Reference data endpoints (E03–E05).
  - **Design:** E03–E05; `ReferenceDataDto` (incl. `NoteText`, `MessageText`, `MaxDocumentsPerMessage`, `AllowedContentTypes` via the kind→MIME table), `CurrencyDto`, `MarketDto`, `DeclineReasonDto`, `LengthRuleDto`, `RepairerDto`, `VendorDto`; `GetReferenceData`, `IReferenceData`, `EfReferenceData`; HLD-9.12; SAR-1-06.
  - **Satisfies:** US-46, US-60, US-62; FR-56, FR-79, FR-117, FR-123, FR-125.
  - **Files:** `backend/src/ProtectYou.Application/Reference/*.cs`; `ProtectYou.Infrastructure/Persistence/EfReferenceData.cs`; `ProtectYou.Api/Reference/ReferenceEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Reference/ReferenceEndpointsTests.cs`.
  - **Depends on:** T3.06.
  - **Acceptance:** `businessToday` = UTC calendar date of the fake clock; repairers/vendors filtered by market; missing `market` → 400; 401 without token on E03, E04, E05; Application read records mapped with `From(...)`; no Stretch fields.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Reference"`

- [ ] Task T3.08: Claim store, unit of work, audit factory and letter writer.
  - **Design:** Application ports `IClaimStore` (`Load`, `FindDuplicateCandidate`, `LockDuplicateCandidate` `SELECT … FOR UPDATE`), `IUnitOfWork`; `EfClaimStore` (split query, CP-4), `EfUnitOfWork` (Read Committed); `AuditEventFactory` (`claim_version` = new version, LD-03), `LetterWriter` (configured triggers, `NotificationFailed` with no actor and `related_event_id` on compose failure, LD-14, LD-16); `IPaymentReferenceGenerator` + `BankTransferSimulator` (`SIM-…`); CP-7; ADR-0004; HLD-6.4.
  - **Satisfies:** US-51, US-56; FR-93, FR-109, FR-116; DOM-39, DOM-78; NFR-07, NFR-09.
  - **Files:** `backend/src/ProtectYou.Application/Common/IClaimStore.cs`, `IUnitOfWork.cs`, **`SaveOutcome.cs`** (`Saved`, `ConcurrencyConflict`, `DuplicateIdempotencyKey`; CP-8, TA-02), `IPaymentReferenceGenerator.cs`; `Application/Claims/AuditEventFactory.cs`, `LetterWriter.cs`; `Infrastructure/Persistence/EfClaimStore.cs`, `EfUnitOfWork.cs` (translation); `Infrastructure/Payments/BankTransferSimulator.cs`; tests `IntegrationTests/Persistence/EfUnitOfWorkTests.cs`.
  - **Depends on:** T2.13, T2.14, T2.11, T1.08, T3.01 (`LetterWriter` reads `IBusinessDefaults`, TA-10).
  - **Acceptance:** `IUnitOfWork.SaveAsync` and `CommitAsync` return `SaveOutcome`; `EfUnitOfWork` translates `DbUpdateConcurrencyException` → `ConcurrencyConflict`; a `DbUpdateException` whose inner `PostgresException` has `SqlState` 23505 on the version-derived uniques `ux_audit_claim_version` or `ux_payments_number` → `ConcurrencyConflict`; 23505 on `ux_idempotency_actor_key` → `DuplicateIdempotencyKey`; on every non-`Saved` outcome it rolls back **and calls `ChangeTracker.Clear()`** (SAR-4-01); every other exception propagates (CP-9 → 500). `EfUnitOfWorkTests` provokes, against `protectyou_test`: a stale `version` update; a duplicate `(claim_id, claim_version)` audit event; a duplicate `(claim_id, payment_number)` payment; two idempotency records with the same actor and key; and an unrelated constraint violation that must propagate. After each non-`Saved` case it asserts `ChangeTracker.Entries()` is empty and that a fresh load returns only committed state. The rest (`AuditEventFactory`, `LetterWriter`) is proven by T6.01 and T6.03 (no Application test project, Q-07 confirmed).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Persistence.EfUnitOfWork"; dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Architecture"`

- [ ] Task T3.09: Idempotency store, request fingerprint and header binders.
  - **Design:** LD-05; HLD-6.3; ADR-0003; CP-2 (`IdempotencyKeyBinder`: 1–100 printable ASCII; `IfMatchBinder`: quoted integer), CP-3 (`RequestFingerprint`: SHA-256 of method, route values and canonical JSON with sorted keys; multipart variant defined in T7.03); `IIdempotencyStore`, `EfIdempotencyStore` (outcome reference only); start-up and `reseed` cleanup older than `ReplayWindowHours`.
  - **Satisfies:** US-37, US-57; FR-61, FR-62, FR-113; DOM-11, DOM-58; NFR-05; SA-Q1.
  - **Files:** `backend/src/ProtectYou.Application/Common/IIdempotencyStore.cs`, `RequestFingerprint.cs`; `Infrastructure/Persistence/EfIdempotencyStore.cs`; `Api/Common/IdempotencyKeyBinder.cs`, `IfMatchBinder.cs`; `Program.cs` (cleanup at start-up); `Infrastructure/Seeding/ReseedCommand.cs` (cleanup call); tests `IntegrationTests/Unit/RequestFingerprintTests.cs` (pure, no database fixture; design note after CP-9, Q-07; TA-09).
  - **Depends on:** T3.08.
  - **Acceptance:** fingerprint stable under key reordering and whitespace, different for any value change; no body stored.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Unit.RequestFingerprint"` (store and binders are proven again in T6.01).

- [ ] Task T3.10: `CommandPipeline` (CP-1…CP-9).
  - **Design:** "Command pipeline" table CP-1…CP-9 (incl. CP-5 own-Send 412 variant DQ-5 / SAR-2-03, CP-6 refusals not stored, CP-7 no-change outcome opens no transaction and writes no record, CP-8 retry after concurrency or unique violation); `CommandPipeline.Execute<TCommand>(CommandEnvelope)`, `CommandEnvelope`, `CommandOutcome`; SQ-12; HLD-9.4, HLD-9.6.
  - **Satisfies:** US-37, US-57, US-58; FR-61, FR-62, FR-113, FR-114; DOM-11, DOM-49…DOM-51, DOM-58; NFR-05, NFR-06.
  - **Files:** `backend/src/ProtectYou.Application/Common/CommandPipeline.cs`, `CommandEnvelope.cs`, `CommandOutcome.cs`; `Api/Common/CommandResults.cs` (CP-9 mapping to `TypedResults`, `ETag`, `Location`).
  - **Depends on:** T3.09.
  - **Acceptance:** order fixed: key → version → domain; replay re-assembles the body from the current state with current `ETag`; CP-8 branches on `SaveOutcome` only and never references an EF Core or Npgsql type (TA-02; the architecture test enforces it); on either non-`Saved` outcome it deletes this request's written files, repeats CP-3 (replay if the twin committed) and otherwise returns `STALE_VERSION` from the now-current version, always after the unit of work has cleared the tracker (SAR-4-01); compiled and wired; behaviour proven in T6.01 and by RACE-PARALLEL in T6.05.
  - **Proof:** `dotnet build backend/ProtectYou.slnx -c Release -warnaserror; dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Architecture"`

### G4 Demo claims seed (backend)

- [ ] Task T4.01: Seed claims, part 1.
  - **Design:** Seed outline rows UK-MOT-000123, UK-MOT-000124, UK-MOT-000101, UK-MOT-000150, UK-MOT-000131, UK-PRP-000144, AU-PRP-000140, US-PRP-000160, FR-PRP-000210, IN-PRP-000301, IN-MOT-000201, IN-MOT-000202, AU-MOT-000123; seeding through `Claim.Lodge` and aggregate methods with back-dated `CommandContext`, `AuditEventFactory`, `LetterWriter`; FR-130 relative dates; FR-132 `Initial` Indemnity reserve.
  - **Satisfies:** US-64; FR-129, FR-130, FR-132; DOM-59; AC values named in the rows (AC-24.x, AC-34.x, AC-36.x, AC-22.x).
  - **Files:** `backend/src/ProtectYou.Infrastructure/Seeding/SeedScenarioCatalogue.cs`, `DemoSeeder.cs`.
  - **Depends on:** T3.04, T3.08, T2.11, T2.09, T2.10.
  - **Acceptance:** every row present with its status, figures and relative dates; every seeded record has its audit event; no S2 seed rows (LD-18).
  - **Proof:** `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project backend/src/ProtectYou.Api --no-launch-profile -- reseed; $n = & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -w -h localhost -U protectyou -d protectyou -tAc "select count(*) from claims.claims where claim_number in ('UK-MOT-000123','UK-MOT-000124','UK-MOT-000101','UK-MOT-000150','UK-MOT-000131','UK-PRP-000144','AU-PRP-000140','US-PRP-000160','FR-PRP-000210','IN-PRP-000301','IN-MOT-000201','IN-MOT-000202','AU-MOT-000123')"; if ([int]$n -ne 13) { throw "expected 13, got $n" }` (full assertions follow in T8.05).

- [ ] Task T4.02: Seed claims, part 2.
  - **Design:** Seed outline rows IE-MOT-000170, IE-MOT-000177, UK-MOT-000180 (H50), UK-MOT-000190, UK-MOT-000191/000192 (`DuplicateRecorded` on 000192), UK-PRP-000195, IE-PRP-000196, "excess fully used / untouched" (SME-08), "further claims" MVP items (Requested > 48 h, Failed not retried, Cancelled, taken over, close to using up reserve, `BelowExcess` decline, Approved with override and active alert, loss on expiry date, one letter of each template, open with no follow-up date).
  - **Satisfies:** US-64; FR-129…FR-132; DOM-59 (every bullet except S2 thresholds); H50.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Seeding/SeedScenarioCatalogue.cs`.
  - **Depends on:** T4.01.
  - **Acceptance:** each DOM-59 bullet has at least one named claim; up to 500 claims (D1).
  - **Proof:** `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project backend/src/ProtectYou.Api --no-launch-profile -- reseed; $n = & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -w -h localhost -U protectyou -d protectyou -tAc "select count(distinct closure_outcome) from claims.claims where status='Closed'"; if ([int]$n -ne 4) { throw "expected 4 outcomes, got $n" }` (full assertions in T8.05).

### G5 Read side (backend)

- [ ] Task T5.01: Flag facts in SQL (RK-2 prototype) with agreement test.
  - **Design:** LLD-2.8 facts projection and fallback order (step 1 `FromSql` fact, step 2 whole query; raise to `software-architect` before any fallback, SA-05); `IFlagFactsQuery`, `EfFlagFactsQuery`; LD-10 (`CASE` from expression tree); HLD-9.9; ADR-0006; SEC-13.
  - **Satisfies:** US-52; FR-96…FR-102; DOM-36; NFR-14; VN-02.
  - **Files:** `backend/src/ProtectYou.Application/Caseload/IFlagFactsQuery.cs`; `Infrastructure/Caseload/EfFlagFactsQuery.cs`; tests `IntegrationTests/Caseload/FlagAgreementTests.cs`.
  - **Depends on:** T4.02, T2.12.
  - **Acceptance:** for every seeded claim and boundary cases with a fake clock, SQL flag booleans equal the in-memory predicates; with pick-up threshold 24 h configured, a claim reported 25 h ago shows (c) (VN-02); any untranslatable fact is recorded in the task note and escalated before using a fallback.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Caseload.FlagAgreement"`

- [ ] Task T5.02: Claim summary (E11).
  - **Design:** E11; `ClaimSummaryDto` and nested DTOs (MVP fields only: `SectionCounts` LD-21, `ExcessNotYetDeducted` LD-22, `LastChange` LD-03, `PayeeMaskedLabel` LD-17, `RetryUnavailableReason` DQ-3, `ReleaseOnClose`); `GetClaimSummary`, `ClaimSummaryAssembler`, `IClaimReadModel`, `EfClaimReadModel` (five counts as correlated subqueries); LLD-6 E11 row; HLD-5.5 single-claim figures from the Domain; `ETag`; LD-01 (404 `CLAIM_NOT_FOUND` with the number).
  - **Satisfies:** US-05, US-12, US-13, US-14, US-30, US-31, US-33, US-58, US-63; FR-11, FR-18…FR-22, FR-45, FR-53, FR-63, FR-95; AC-12.x, AC-13.x, AC-30.x.
  - **Files:** `backend/src/ProtectYou.Application/Claims/GetClaimSummary.cs`, `ClaimSummaryAssembler.cs`, `Caseload/IClaimReadModel.cs`; `Infrastructure/Caseload/EfClaimReadModel.cs`; `Api/Claims/ClaimReadEndpoints.cs`, `Dtos.cs`, `Common/MoneyDtoMapping.cs`; tests `IntegrationTests/Claims/ClaimSummaryTests.cs`.
  - **Depends on:** T5.01, T3.07.
  - **Acceptance:** case-insensitive number; allowed actions per caller; amounts as decimal strings with the currency's minor units; masked label stable across reads; section counts match rows; the read record maps to `ClaimSummaryDto` with `From(...)`, field for field; Manager and Adjuster both 200; 401 without token; 404 for an unknown number; fixed statement count.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Claims.ClaimSummary"`

- [ ] Task T5.03: My open claims and Unassigned lists (E06, E07).
  - **Design:** E06, E07; `CaseloadQuery`, `CaseloadRowDto`, `PageDto`, `CurrencyTotalDto`; LLD-6 rows; LD-11 (three statements in one read-only `REPEATABLE READ` transaction); FR-13 order (flagged first, follow-up asc nulls last, reported asc); `pageSize` 1–50; `ICaseloadQueries`, `EfCaseloadQueries`; `ClaimAge`.
  - **Satisfies:** US-06, US-07, US-08, US-09, US-10, US-14; FR-08, FR-09, FR-12…FR-17; DOM-37; NFR-04, NFR-12a.
  - **Files:** `backend/src/ProtectYou.Application/Caseload/ICaseloadQueries.cs`, read DTO records; `Infrastructure/Caseload/EfCaseloadQueries.cs`; `Api/Caseload/CaseloadEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Caseload/MineAndUnassignedTests.cs`.
  - **Depends on:** T5.01, T3.07 (bearer auth and role policies via T3.05, T3.06; TB-01).
  - **Acceptance:** closed claims with reply owed appear in their last assignee's list; rows carry claimant name only; totals per currency over the whole filtered set; `asOf` present; read records mapped with `From(...)`; endpoint tests per E06 and E07: happy path, 400 (`pageSize=51`, unknown `status`), 401 without token, Manager 403 `ROLE_NOT_PERMITTED`.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Caseload.MineAndUnassigned"`

- [ ] Task T5.04: All open claims and open summary (E08, E09).
  - **Design:** E08, E09; `OpenClaimsQuery`, `OpenClaimRowDto`, `OpenSummaryDto`, `CurrencyExposureDto`, `ExposureLineDto`; LLD-6 rows; HLD-6.7 (no cross-currency field); DOM-86.
  - **Satisfies:** US-53, US-54, US-55; FR-103…FR-107; DOM-17, DOM-86; NFR-12c.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Caseload/EfCaseloadQueries.cs`; `Api/Caseload/CaseloadEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Caseload/OpenClaimsTests.cs`, `OpenSummaryTests.cs`.
  - **Depends on:** T5.03.
  - **Acceptance:** `assigneeId` filter; exposure per currency → market → line with Indemnity and Expense outstanding and incurred; counts by status, by flag and unassigned `Lodged`; both roles 200; endpoint tests: E08 happy path, 400 (`pageSize=0`, malformed `assigneeId`), 401; E09 happy path and 401 (it takes no input).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Caseload.OpenClaims|FullyQualifiedName~Caseload.OpenSummary"`

- [ ] Task T5.05: Closed claims list (E10).
  - **Design:** E10; `ClosedClaimsQuery`, `ClosedClaimRowDto`; LLD-6 row (closed instant from the latest `Closed` audit event, desc).
  - **Satisfies:** US-11; FR-10, FR-12; DOM-107.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Caseload/EfCaseloadQueries.cs`; `Api/Caseload/CaseloadEndpoints.cs`; tests `IntegrationTests/Caseload/ClosedClaimsTests.cs`.
  - **Depends on:** T5.03.
  - **Acceptance:** outcome and final paid per cost type; market filter; both roles 200; endpoint tests: happy path, 400 (`pageSize=51`), 401.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Caseload.ClosedClaims"`

- [ ] Task T5.06: History, reserve movements and payment details (E12–E14).
  - **Design:** E12 `GET …/history?order=&cursor=&limit=` (`order` = `newest` default: `occurred_at` desc, `sequence` desc; `oldest`: both asc; keyset `cursor` = `{order}|{occurredAt}|{sequence}` base64url of the last row, continuing in the chosen order (SAR-4-02); `limit` 1–50; LLD-6 History row, LD-16, OQ-UI-06; TA-14), E13, E14; `HistoryPageDto`, `AuditEventDto`, `AuditChangeDto`, `LinkDto`, `ReserveMovementDto`, `PaymentDetailDto`, `PaymentStateChangeDto`; `IHistoryQueries`, `EfHistoryQueries`.
  - **Satisfies:** US-15, US-32, US-41, US-51, US-56; FR-21, FR-49, FR-68, FR-108; DOM-42; NFR-09, NFR-12a.
  - **Files:** `backend/src/ProtectYou.Application/Caseload/IHistoryQueries.cs`; `Infrastructure/Caseload/EfHistoryQueries.cs`; `Api/Claims/ClaimReadEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Claims/HistoryTests.cs`, `ReserveMovementsTests.cs`, `PaymentDetailsTests.cs`.
  - **Depends on:** T5.02.
  - **Acceptance:** `order=newest` and `order=oldest` both page through the whole history without gaps or repeats, stable under equal instants; "System" actor for `NotificationFailed`; endpoint tests: happy path per endpoint; E12 400 `VALIDATION_FAILED` for an unknown `order`, a bad `cursor`, a cursor issued for the other order (newest cursor sent with `order=oldest`) and `limit=51`; 401 on E12, E13, E14; both roles 200.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Claims.History|FullyQualifiedName~Claims.ReserveMovements|FullyQualifiedName~Claims.PaymentDetails"`

- [ ] Task T5.07: Documents list, messages, notes and letters reads (E15, E17–E20).
  - **Design:** E15, E17, E18, E19, E20 (`LETTER_NOT_FOUND`); `DocumentDto`, `MessageThreadDto` (`AwaitingReply`), `MessageDto`, `FileNoteDto`, `LetterSummaryDto`, `LetterDto`; LD-13 ordering.
  - **Satisfies:** US-45, US-46, US-47, US-48, US-49, US-50; FR-78, FR-82, FR-84, FR-87…FR-91.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Caseload/EfClaimReadModel.cs`; `Api/Claims/ClaimReadEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Claims/DetailListsTests.cs`.
  - **Depends on:** T5.02.
  - **Acceptance:** threads grouped per repairer with attachments; a letter of claim B via claim A → 404; read records mapped with `From(...)`; endpoint tests per endpoint: happy path for both roles, 401 without token (these endpoints take no input beyond the route, so 400 does not apply; a bad claim number is the 404 of T3.02).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Claims.DetailLists"`

### G6 Versioned commands (backend; each task ships its endpoint tests)

- [ ] Task T6.01: Pick up (E23) and the pipeline proofs.
  - **Design:** E23; SQ-01; `PickUpClaim`; CP-1…CP-9; SQ-08 (stale, replay, race); status-code rules (replay, 428, 400 key).
  - **Satisfies:** US-16, US-37, US-57, US-58; FR-24, FR-61, FR-62, FR-113; DOM-11, DOM-49, DOM-58; AC-16.x, AC-57.x; NFR-05, NFR-06.
  - **Files:** `backend/src/ProtectYou.Application/Claims/PickUpClaim.cs`; `Api/Claims/ClaimCommandEndpoints.cs`; tests `IntegrationTests/Commands/PickUpTests.cs`, `Commands/PipelineTests.cs`.
  - **Depends on:** T3.10, T5.02.
  - **Acceptance:** 200 summary + `ETag`; replay same key → same status, current body, no second event; same key different body → 422 `IDEMPOTENCY_KEY_REUSED`; missing key → 400 `IDEMPOTENCY_KEY_REQUIRED`; missing `If-Match` → 428; stale → 412 naming who and when; refusal leaves no idempotency record; one audit event with `claim_version`; 401; Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.PickUp|FullyQualifiedName~Commands.Pipeline"`

- [ ] Task T6.02: Ask for information, information received, follow-up date (E24, E25, E31).
  - **Design:** E24, E25, E31; T2, T3; SQ-12; `AskForInformation`, `RecordInformationReceived`, `SetFollowUpDate` use cases; `AskForInformationRequest`, `FollowUpDateRequest`.
  - **Satisfies:** US-17, US-26, US-28; FR-25, FR-26, FR-38; AC-17.x, AC-26.x.
  - **Files:** `backend/src/ProtectYou.Application/Claims/*.cs`; `Api/Claims/ClaimCommandEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Commands/InformationTests.cs`, `FollowUpDateTests.cs`.
  - **Depends on:** T6.01.
  - **Acceptance:** happy paths; missing follow-up → 400 with `followUpDate` field error; past date → 422; non-assignee 403 `NOT_ASSIGNEE`; closed 409; 401; Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.Information|FullyQualifiedName~Commands.FollowUpDate"`

- [ ] Task T6.03: Approve with letters and back to assessment (E26, E27).
  - **Design:** E26, E27; SQ-02; T4, T5; `ApproveClaim`, `MoveBackToAssessment`; `ApproveRequest`, `ReasonRequest`; `LetterWriter` and `NotificationFailed` (LD-14).
  - **Satisfies:** US-18, US-19, US-31, US-49, US-51; FR-27, FR-28, FR-86, FR-88, FR-93; AC-18.x, AC-19.x, AC-51.1.
  - **Files:** `backend/src/ProtectYou.Application/Claims/ApproveClaim.cs`, `MoveBackToAssessment.cs`; `Api/Claims/ClaimCommandEndpoints.cs`; tests `IntegrationTests/Commands/ApproveTests.cs`, `BackToAssessmentTests.cs`.
  - **Depends on:** T6.01.
  - **Acceptance:** Approved letter row linked to the audit event; replay creates no second letter; failing composer (test double via DI) → command succeeds with a linked `NotificationFailed`; coverage override required with alert; H50 re-approval on UK-MOT-000180; `PAYMENT_PENDING` on back to assessment with a waiting Indemnity payment; endpoint tests per E26 and E27: happy path, 400 (malformed body, missing `Idempotency-Key`), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.Approve|FullyQualifiedName~Commands.BackToAssessment"`

- [ ] Task T6.04: Reserve preview and set reserve (E21, E32).
  - **Design:** E21, E32; SQ-03; LD-06, LD-19; `PreviewReserve`, `SetReserve` use cases; `ReservePreviewRequest`, `SetReserveRequest`, `ReservePreviewDto` (`NoChange`); CP-7 no-change path (200, unchanged `ETag`, no record).
  - **Satisfies:** US-32, US-61; FR-49…FR-52; AC-32.x; SEC-21.
  - **Files:** `backend/src/ProtectYou.Application/Claims/PreviewReserve.cs`, `SetReserve.cs`; `Api/Claims/ClaimCommandEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Commands/ReserveTests.cs`.
  - **Depends on:** T6.01.
  - **Acceptance:** preview saves nothing and needs no headers; preview by non-assignee → 403 `NOT_ASSIGNEE`; floor → 422 with `floor`; same total → 200, no event, no version change, no idempotency record; endpoint tests per E21 and E32: happy path, 400 (unknown `costType`, malformed body), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.Reserve"`

- [ ] Task T6.05: Payment preview and request (E22, E33).
  - **Design:** E22, E33 (201 + `Location`, replayed 201 with `Location` from `resource_ref`); SQ-04; P1; LD-02, LD-06, LD-19; `PreviewPayment`, `RequestPayment`; `PaymentRequest`, `PaymentPreviewDto` (MVP fields); SQ-08 race.
  - **Satisfies:** US-34, US-35, US-36, US-37, US-39; FR-56…FR-62, FR-65; DOM-50; AC-34.x, AC-35.x, AC-36.x, AC-37.4; NFR-05.
  - **Files:** `backend/src/ProtectYou.Application/Claims/PreviewPayment.cs`, `RequestPayment.cs`; `Api/Claims/ClaimCommandEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Commands/PaymentRequestTests.cs`, `ParallelPaymentTests.cs`.
  - **Depends on:** T6.04, T3.08 (tracker clear).
  - **Acceptance:** US-34 worked example on UK-MOT-000123 (gross, excess 500.00, net); every 422 with exact `detail` and money extensions; RACE-PARALLEL (SQ-08, SAR-4-01) in `ParallelPaymentTests.cs`, a `Barrier` so both requests pass CP-5 at the same version, each case run 20 times: (a) two different payment requests on one claim, (b) the same request with the same key twice; the loser receives either 412 `STALE_VERSION` naming the winner or a replay whose body matches the committed state (payment numbers, `version`, `ETag`), never 500; afterwards the claim has exactly one new version, one audit event per version and no orphan payment; retry link; preview by non-assignee 403; endpoint tests per E22 and E33: happy path, 400 (unknown `payeeType`, missing `grossAmount`), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.PaymentRequest|FullyQualifiedName~Commands.ParallelPayment"`

- [ ] Task T6.06: Send, simulate rejection, cancel (E34–E36).
  - **Design:** E34, E35, E36; SQ-04; P2–P4; LD-09; CP-5 own-Send variant (DQ-5); `SendPayment`, `SimulateBankRejection`, `CancelPayment`; `PAYMENT_NOT_FOUND`; payment-advice letters (LLD-2.9).
  - **Satisfies:** US-38, US-39, US-40, US-49, US-50; FR-64…FR-70, FR-90; AC-38.x, AC-39.x, AC-40.x, AC-49.7.
  - **Files:** `backend/src/ProtectYou.Application/Claims/SendPayment.cs`, `SimulateBankRejection.cs`, `CancelPayment.cs`; `Api/Claims/ClaimCommandEndpoints.cs`; tests `IntegrationTests/Commands/SendPaymentTests.cs`, `CancelPaymentTests.cs`, `SimulateRejectionTests.cs`.
  - **Depends on:** T6.05.
  - **Acceptance:** Send gives `SIM-` reference and the claimant or repairer advice (vendor none); repeat Send with a new key → 200, no event, no version change; stale own-Send → 412 with the DQ-5 text; failed payment frees excess; cancel needs a reason; unknown payment number → 404; endpoint tests per E34, E35, E36: happy path, 400 (missing `Idempotency-Key`; E36 malformed body), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.SendPayment|FullyQualifiedName~Commands.CancelPayment|FullyQualifiedName~Commands.SimulateRejection"`

- [ ] Task T6.07: Close (E28) with duplicate locking.
  - **Design:** E28; SQ-05 and its note; T6–T9; INV-16 (`LockDuplicateCandidate`, SAR-1-11); `CloseClaim`; `CloseRequestDto`; LD-16 (primary event first); Declined letter.
  - **Satisfies:** US-20, US-21, US-22, US-23, US-49; FR-29…FR-33, FR-36, FR-89; AC-20.x…AC-23.x.
  - **Files:** `backend/src/ProtectYou.Application/Claims/CloseClaim.cs`; `Api/Claims/ClaimCommandEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Commands/CloseTests.cs`, `DuplicateConcurrencyTests.cs`, `AuditOrderTests.cs`.
  - **Depends on:** T6.06.
  - **Acceptance:** each outcome; releases recorded and linked to the `Closed` event; `DuplicateRecorded` on the original without a version change; two claims closed as duplicates of each other in parallel → exactly one succeeds; `NotificationFailed` / `DuplicateRecorded` have a higher `sequence` than their primary event; IN claim refuses `InformationNotProvided`; endpoint tests: happy path, 400 (unknown `outcome`, malformed body), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.Close|FullyQualifiedName~Commands.DuplicateConcurrency|FullyQualifiedName~Commands.AuditOrder"`

- [ ] Task T6.08: Reopen and take over (E29, E30).
  - **Design:** E29, E30; SQ-06, SQ-07; T10, T11; `ReopenClaim`, `TakeOverClaim`.
  - **Satisfies:** US-24, US-29; FR-35, FR-42, FR-43; AC-24.x, AC-29.x.
  - **Files:** `backend/src/ProtectYou.Application/Claims/ReopenClaim.cs`, `TakeOverClaim.cs`; `Api/Claims/ClaimCommandEndpoints.cs`; tests `IntegrationTests/Commands/ReopenTests.cs`, `TakeOverTests.cs`.
  - **Depends on:** T6.07.
  - **Acceptance:** reopen IE-MOT-000170 by adjuster B → `InAssessment`, B assignee, flags (g) and (h) on; take over keeps payments, A's next command → 412 naming B; Manager 403; take over of closed → 409; endpoint tests per E29 and E30: happy path, 400 (malformed body, missing `Idempotency-Key`), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Commands.Reopen|FullyQualifiedName~Commands.TakeOver"`

### G7 Appends and documents (backend)

- [ ] Task T7.01: File notes (E37) and the append path.
  - **Design:** E37; CP without CP-5 (appends: key, no `If-Match`, no version bump, never 412); `AppendResponse<T>`; `AddFileNote`; `FileNoteRequest`; status-code rules (replayed append 201 with `Location`).
  - **Satisfies:** US-25, US-42, US-48; FR-84, FR-85, FR-114; DOM-51, DOM-53; AC-48.x.
  - **Files:** `backend/src/ProtectYou.Application/Claims/AddFileNote.cs`; `Api/Claims/AppendEndpoints.cs`, `Dtos.cs`; tests `IntegrationTests/Appends/FileNoteTests.cs`.
  - **Depends on:** T6.08.
  - **Acceptance:** 201 with item and current flags; any adjuster, assignee or not, open or closed; claim version unchanged; replay; text length 422; Manager 403; 401.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Appends.FileNote"`

- [ ] Task T7.02: Local document store and orphan sweep.
  - **Design:** LLD-7 (root from `Documents:RootPath` after `%LOCALAPPDATA%` expansion and `DocumentRootValidator`, T3.01; `IDocumentStore` `OpenWrite/OpenRead/Delete/ListOlderThan`, key `{yyyy}/{MM}/{documentId:N}`, pattern `^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z` `CultureInvariant`, under-root check with trailing separator and OS comparison, SEC-19); `OrphanFileSweeper` (start-up and `reseed`, older than one hour, skips reparse points, exact pattern, never deletes folders); HLD-6.10; ADR-0005.
  - **Satisfies:** US-43, US-45; FR-76, FR-77; DOM-26, DOM-28; NFR-07; SEC-06, SEC-19.
  - **Files:** `backend/src/ProtectYou.Application/Documents/IDocumentStore.cs`; `Infrastructure/Documents/LocalDiskDocumentStore.cs`, `OrphanFileSweeper.cs`; `Program.cs`, `Seeding/ReseedCommand.cs` (sweep calls); tests `IntegrationTests/Documents/DocumentStoreTests.cs`, `OrphanSweepTests.cs`.
  - **Depends on:** T3.01.
  - **Acceptance:** traversal keys and sibling-prefix roots throw; sweep test with decoy name, wrong depth, trailing-newline name (Linux only) and a `Directory.CreateSymbolicLink` link to an outside folder holding a key-shaped file: all survive.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Documents.DocumentStore|FullyQualifiedName~Documents.OrphanSweep"`

- [ ] Task T7.03: Attach document (E40), streaming.
  - **Design:** E40 (catalogue row: multipart field order `documentType`, `confirmedClaimNumber`, `file`); SQ-09 and multipart fingerprint note; LLD-7 "Streaming upload" (`MultipartReader`, no form binding, no antiforgery; **field order `documentType`, `confirmedClaimNumber`, then `file`**; **`confirmedClaimNumber` absent with a file → 400, present but empty or different → 422 `CLAIM_NUMBER_CONFIRMATION_REQUIRED` before any write**, SEC-20, SAR-3-05c; 16 KB field cap; unknown section / repeated scalar → 400; exactly one file; cut-off at `MaxDocumentBytes + 1` → 413 and delete); file-name normalisation (SEC-08); Kestrel limit for E40; `AttachDocument`, `DocumentFiling`.
  - **Satisfies:** US-43, US-44; FR-73…FR-77; DOM-25…DOM-28; AC-43.x, AC-44.x; NFR-07; SEC-05, SEC-08, SEC-20.
  - **Files:** `backend/src/ProtectYou.Application/Documents/AttachDocument.cs`, `DocumentFiling.cs`; `Api/Documents/DocumentEndpoints.cs`, `MultipartRequestReader.cs`; tests `IntegrationTests/Documents/AttachDocumentTests.cs`, `IntegrationTests/Unit/MultipartFingerprintTests.cs`.
  - **Depends on:** T7.02, T7.01.
  - **Acceptance:** PDF/JPEG/PNG accepted by content; HEIC or renamed file → 415, nothing written; > 10 MB → 413 `DOCUMENT_TOO_LARGE`; missing type → 400 `documentType`; field after file → 400; replay streams to hash only and writes nothing; reused key with different file → 422 and this request's file deleted; parallel twin → replay, never 500; no `DocumentAttached` replay event; the same key sent twice in parallel → the loser deletes its written file and, after the unit of work has cleared the tracker, re-looks up the key and replays (SQ-09, SAR-4-01), never 500, one document row; Manager 403; 401 without token; multipart fingerprint unit test in `IntegrationTests/Unit/MultipartFingerprintTests.cs` (design note after CP-9).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Documents.AttachDocument|FullyQualifiedName~Unit.MultipartFingerprint"`

- [ ] Task T7.04: Document download (E16) and document timing.
  - **Design:** E16 (`DOCUMENT_NOT_FOUND`); LLD-7 downloads (`TypedResults.Stream(…, fileDownloadName:)`, `attachment`, RFC 5987, `nosniff`, `no-store`); `GetDocumentContent`; NFR-12j/k integration test (10 MB upload ≤ 3 s, oversize refused ≤ 300 ms after headers, first byte ≤ 300 ms, whole ≤ 2 s).
  - **Satisfies:** US-45; FR-78; NFR-12j, NFR-12k; SEC-08, SEC-09.
  - **Files:** `backend/src/ProtectYou.Application/Documents/GetDocumentContent.cs`; `Api/Documents/DocumentEndpoints.cs`; tests `IntegrationTests/Documents/DownloadTests.cs`, `DocumentTimingTests.cs` (`[Trait("Category","Performance")]` for the timing assertions).
  - **Depends on:** T7.03.
  - **Acceptance:** download headers exact; document of claim B via claim A → 404; both roles 200; 401.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Documents.Download"; dotnet test backend/tests/ProtectYou.Api.IntegrationTests -c Release --filter "FullyQualifiedName~Documents.DocumentTiming&Category=Performance"`

- [ ] Task T7.05: Repairer message and logged reply with attachments (E38, E39).
  - **Design:** E38, E39 (catalogue rows: field order `repairerId`, `text`, `confirmedClaimNumber` (always when files, may be empty), `documentTypes[]`, `files[]`); SQ-09 note (all-or-nothing, `CheckAttachmentCount` first, one `RepairerMessageSent`/`RepairerReplyLogged`, no separate `DocumentAttached`); LLD-7 field order **`repairerId`, `text`, `confirmedClaimNumber`, one `documentTypes[]` per file, then `files[]`**; `documentTypes[]` count ≠ file count → 400; (Max+1)th file → 422 before writing, earlier files deleted; request limit derived at start-up (`MaxDocumentsPerMessage × MaxDocumentBytes + MessageText.Max × 4` + overhead, SA-04); `SendRepairerMessage`, `LogRepairerReply`.
  - **Satisfies:** US-46, US-47; FR-79…FR-83, FR-109; DOM-27, DOM-30, DOM-31, H49; AC-46.x, AC-47.x.
  - **Files:** `backend/src/ProtectYou.Application/Communications/SendRepairerMessage.cs`, `LogRepairerReply.cs`; `Api/Communications/MessageEndpoints.cs`; `Program.cs` (derived limit); tests `IntegrationTests/Communications/RepairerMessageTests.cs`.
  - **Depends on:** T7.03.
  - **Acceptance:** text-only and with up to 3 files; 4 files → 422 `MESSAGE_DOCUMENT_LIMIT_EXCEEDED`; vendor id → 422 with the vendor sentence; repairer of another market → 422; inbound reply turns flag (b) on, outbound turns it off; commit failure deletes every written file; the same key sent twice in parallel → the loser deletes its files and, after the tracker clear, replays the committed message (SQ-09, SAR-4-01), never 500; endpoint tests per E38 and E39: happy path, 400 (field after a file, `documentTypes[]` count mismatch, absent `confirmedClaimNumber` with files), 401, Manager 403.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Communications.RepairerMessage"`

- [ ] Task T7.06: UPLOAD-NO-RESIDUE.
  - **Design:** LLD-7 integration test **UPLOAD-NO-RESIDUE** (SAR-3-05b): the test host sets `ASPNETCORE_TEMP` to a **dedicated per-test folder** and snapshots that folder (not `Path.GetTempPath()`) plus the document root.
  - **Satisfies:** US-44; NFR-07; SEC-05.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Documents/UploadNoResidueTests.cs`.
  - **Depends on:** T7.05.
  - **Acceptance:** an oversize file (E40), a 4-file message (E38) and a fields-after-file request each leave no new file in the document root and none in the dedicated temp folder.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Documents.UploadNoResidue"`

### G8 Cross-cutting integration test suites

- [ ] Task T8.01: AUTH-401 (×3) and AUTH-COVERAGE.
  - **Design:** "Required authorization tests" rows AUTH-401 (39 endpoints × no token, expired via `FakeTimeProvider`, tampered one byte) and AUTH-COVERAGE (reflection over `EndpointDataSource`; anonymous allow-list: E01, static assets, SPA fallback, `/api` fallback, OpenAPI in `Development`); one endpoint table drives all AUTH sets.
  - **Satisfies:** US-01, US-04; NFR-11; SEC-03, SEC-10; ADR-0002.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Auth/EndpointTable.cs`, `Auth401Tests.cs`, `AuthCoverageTests.cs`.
  - **Depends on:** T5.04, T5.05, T5.06, T5.07, T6.08, T7.04, T7.05 (every MVP endpoint exists, TA-10).
  - **Acceptance:** 117 cases green; coverage fails on any unlisted endpoint or extra `AllowAnonymous` (checked once with a temporary endpoint).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Auth.Auth401|FullyQualifiedName~Auth.AuthCoverage"`

- [ ] Task T8.02: AUTH-403-ROLE, AUTH-403-ASSIGNEE, AUTH-ALLOW, AUTH-ACTOR.
  - **Design:** rows AUTH-403-ROLE (22 MVP), AUTH-403-ASSIGNEE (13 + 4, incl. previews, SEC-09/SEC-21), AUTH-ALLOW (2 × 17), AUTH-ACTOR; Role × endpoint matrix.
  - **Satisfies:** US-03, US-04, US-28; FR-03, FR-06, FR-41, FR-44; DOM-40, DOM-52, DOM-63; AC-03.2, AC-04.2, AC-28.x; NFR-11.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Auth/Auth403Tests.cs`, `AuthAllowTests.cs`, `AuthActorTests.cs`.
  - **Depends on:** T8.01.
  - **Acceptance:** codes and texts exact (`NOT_ASSIGNEE` names A); B may append and take over; forged `actorId`/`assigneeId` body fields ignored and the audit event names the token user.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Auth.Auth403|FullyQualifiedName~Auth.AuthAllow|FullyQualifiedName~Auth.AuthActor"`

- [ ] Task T8.03: AUTH-SCOPE, AUTH-HOST, AUTH-NONAPI.
  - **Design:** rows AUTH-SCOPE (9 cases), AUTH-HOST (`Host: evil.example` → 400), AUTH-NONAPI (2 `/api` cases only; the deep-link and static-bundle cases run in Playwright T10.02, SAR-3-02).
  - **Satisfies:** US-12; SEC-01, SEC-03, SEC-09, SEC-11.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Auth/AuthScopeTests.cs`, `AuthHostTests.cs`, `AuthNonApiTests.cs`.
  - **Depends on:** T8.01.
  - **Acceptance:** all 12 cases green; another actor's idempotency key is treated as new.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Auth.AuthScope|FullyQualifiedName~Auth.AuthHost|FullyQualifiedName~Auth.AuthNonApi"`

- [ ] Task T8.04: EXCESS-WARNING (H51, AC-30.3, SAR-3-06).
  - **Design:** "Required authorization tests" row EXCESS-WARNING (revised SAR-3-06); LD-22; HLD-6.8 H51 note.
  - **Satisfies:** US-30; AC-30.3; DOM-91; H51.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Claims/ExcessWarningTests.cs` (fresh `Approved` claim, policy excess GBP 500.00, Indemnity reserve large enough, built with the seeder's helpers).
  - **Depends on:** T7.01, T6.07.
  - **Acceptance:** sequence through the API: (1) E33 payment A, gross 1,500.00 → excess 500.00, `Requested`; (2) E33 payment B, gross 800.00 → excess 0.00, `Requested`; (3) E35 A → `Failed`; (4) E11: remaining excess 500.00, B unchanged, `excessNotYetDeducted` 500.00, `flags` unchanged; (5) E34 send B → `Confirmed`; (6) E11 still shows `excessNotYetDeducted` 500.00; (7) E28 close as `Settled` → 200 (no `Requested` payment, Confirmed Indemnity present). The warning never blocks closing; the normal close rules still apply.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Claims.ExcessWarning"`

- [ ] Task T8.05: Seed integrity, demo reset and list-vs-domain figures.
  - **Design:** HLD-6.12 seed integrity test; Seed outline (DOM-59 item by item; **"excess fully used" (UK-MOT-000123 after AC-34.2, remaining 0.00 of 500.00) and "excess untouched" (e.g. UK-MOT-000150, full excess remaining) asserted as two separate items**, SME-08); DOM-20/21/54, claim-number format and uniqueness, each seeded flag active; VN-04, VN-05; HLD-5.5 (list figures equal Domain figures for every seeded claim).
  - **Satisfies:** US-64; FR-129…FR-132; DOM-59; NFR-19; VN-04, VN-05.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Seeding/SeedIntegrityTests.cs`, `ReseedTests.cs`, `Caseload/ListFiguresAgreementTests.cs`.
  - **Depends on:** T5.04, T5.05, T6.05.
  - **Acceptance:** one test per DOM-59 bullet (named in the test name); seeded with the fake clock on two different dates, every flag scenario still holds; after commands, `reseed` restores the start state.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Seeding|FullyQualifiedName~Caseload.ListFiguresAgreement"`

- [ ] Task T8.06: AUTH-PRIVACY and log capture.
  - **Design:** AUTH-PRIVACY row and Migration plan privacy test (SA-Q1): no seeded personal or free-text value in `platform.idempotency_records` after commands, appends and replays; Security "Logging" log-capture test (EF command logging raised to `Information`; no personal value, token, `demo`, `Bearer `, file name, note/reason/message text); HLD-6.11.
  - **Satisfies:** US-56; FR-112, FR-128; DOM-45; NFR-10; SEC-12; AC-56.6, AC-56.7.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Privacy/IdempotencyPrivacyTests.cs`, `LogCaptureTests.cs`.
  - **Depends on:** T8.03.
  - **Acceptance:** walkthrough command set (incl. upload and messages) runs under capture; every assertion listed passes.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Privacy"`

- [ ] Task T8.07: All-or-nothing and one-event-per-command.
  - **Design:** HLD-7 NFR-07 (fault injection: failing store, failing letter composer), NFR-09 ("one event per command"); HLD-9.6; ADR-0004.
  - **Satisfies:** US-51, US-56; FR-109, FR-116; NFR-07, NFR-09; AC-21.10, AC-38.5, AC-43.4, AC-51.1, AC-56.5.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Reliability/AllOrNothingTests.cs`, `OneEventPerCommandTests.cs`.
  - **Depends on:** T8.03.
  - **Acceptance:** a forced `SaveChanges` failure leaves no claim change, no audit event, no letter, no idempotency record and no visible document; every versioned command writes exactly one primary audit event (plus only allowed linked extras).
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Reliability"`

- [ ] Task T8.08: OpenAPI export.
  - **Design:** .NET API Contracts header (`MapOpenApi()` in `Development` only; `OpenApiExportTest` writes `artifacts/openapi/v1.json`; no build-time generation, SEC-07); HLD-6.13; LD-18 (no Stretch members).
  - **Satisfies:** HLD-6.13; SEC-07; NFR-03.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Contract/OpenApiExportTest.cs`.
  - **Depends on:** T5.04, T5.05, T5.06, T5.07, T6.08, T7.04, T7.05 (every MVP endpoint exists, TA-10).
  - **Acceptance:** document lists the 40 MVP endpoints with `TypedResults` metadata; file written; no Stretch field present.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Contract.OpenApiExport"; Test-Path artifacts/openapi/v1.json`

- [ ] Task T8.09: Performance category (NFR-12, on demand).
  - **Design:** HLD-8.3 Performance row; [SDN] §6.2–6.3 (Release, D1 seed, 20 warm-up then 200 timed calls per endpoint, p95/p99 asserted); HLD-7 NFR-12a–d.
  - **Satisfies:** NFR-12, NFR-12a, NFR-12b, NFR-12c, NFR-12d.
  - **Files:** `backend/tests/ProtectYou.Api.IntegrationTests/Performance/ReadPerformanceTests.cs`, `CommandPerformanceTests.cs` (all `[Trait("Category","Performance")]`).
  - **Depends on:** T8.05.
  - **Acceptance:** lists, summary, history ≤ 200/400 ms; search ≤ 300; open summary ≤ 300; commands (fresh key per call, refusals included) ≤ 300/500; excluded from default and CI runs; the D2 tests (`Dataset=D2`, T8.10) are excluded from this run; results noted for the README.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests -c Release --filter "Category=Performance&Dataset!=D2"`

- [ ] Task T8.10 (optional): D2 stress dataset and report-only run.
  - **Design:** Seed "Stress dataset D2" (Q-03): `reseed --dataset d2` (same verb, same `ReseedGuard`) runs `DemoSeeder` then `StressSeeder` up to 5,000 claims with about 50 audit events each, through the aggregate methods and `AuditEventFactory`, fixed `Random` seed, fictional names from `SeedScenarioCatalogue` pools, six markets and both lines, about 60 % open / 40 % closed, relative dates, batches of 100; never on start-up; LLD-1 tree (`StressSeeder`); HLD-6.12; NFR-12e; [SDN] §6.1.
  - **Satisfies:** NFR-12e.
  - **Files:** `backend/src/ProtectYou.Infrastructure/Seeding/StressSeeder.cs`, `ReseedCommand.cs` (`--dataset d2` option); `backend/src/ProtectYou.Api/Program.cs` (verb argument); tests `IntegrationTests/Seeding/StressDatasetTests.cs` (claim count and domain checks only, not part of the seed integrity test; traits `Category=Performance`, `Dataset=D2`); `IntegrationTests/Infrastructure/StressDatabaseFixture.cs` (a D2 collection fixture that runs `reseed --dataset d2` once against `protectyou_test` and does not reseed D1 between its test classes, so the default fixture never wipes D2; TB-03); `Performance/StressPerformanceTests.cs` (the NFR-12e measurements on D2: reads and commands (target p95 ≤ 500 ms) and the dashboard (target p95 ≤ 1 s) once TS1 exists, 20 warm-up then 200 timed calls as in T8.09; report-only: no assertion, p95/p99 written to the test output; traits `Category=Performance`, `Dataset=D2`).
  - **Depends on:** T8.09.
  - **Acceptance:** the D2 sanity test and the NFR-12e measurements share the D2 fixture; 5,000 claims after `reseed --dataset d2`, every claim passes the domain checks; re-running gives the same data; figures recorded for the README, not pass/fail; default and CI runs never touch D2: the D2 sanity test carries `Category=Performance` and `Dataset=D2`, so CI's and `/verify-sdd-slice`'s `Category!=Performance` filter excludes it.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests -c Release --filter "Category=Performance&Dataset=D2"`

### G9 Angular UI

- [ ] Task T9.01: TypeScript API models and the contract check.
  - **Design:** Angular "TypeScript interfaces" (all MVP DTOs one-to-one, unions trimmed to MVP, LD-18) and contract check (`frontend/scripts/check-api-models.mjs` via the existing `typescript` dev dependency, compares with `artifacts/openapi/v1.json`); `core/models/problem.ts` (`Refusal`, codes); `core/api/api-paths.ts`; CI step 11; `angular-frontend.md`.
  - **Satisfies:** HLD-6.13, HLD-9.16; SEC-07.
  - **Files:** `frontend/src/app/core/models/api.models.ts`, `problem.ts`; `frontend/src/app/core/api/api-paths.ts`; `frontend/scripts/check-api-models.mjs`; `.github/workflows/ci.yml` (step 11).
  - **Depends on:** T8.08, T0.11.
  - **Acceptance:** pairing per the design's contract-check rule (TA-14): interface `X` ↔ schema `XDto` (or `X` when the schema has no suffix); an explicit alias map for the exceptions (`Session` ↔ `SignInResponse`, `Page<T>` ↔ the `PageDto…` instances); an inline object type on a property (for example `financials`, `sectionCounts`) is compared with the schema that property references (`FinancialsDto`, `SectionCountsDto`); fails on any unpaired schema, except those on a named exclusion list in the script (Stretch schemas until their task adds the interface; SAR-4-03); fails on a missing or extra property (both verified once with a planted fault), passes on the tree; CI step 11 now runs both `check-no-raw-html.mjs` and `check-api-models.mjs`.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Contract.OpenApiExport"; node frontend/scripts/check-api-models.mjs; npm run build --prefix frontend`

- [ ] Task T9.02: Theme, fonts, motion tokens and the reduced-motion rule.
  - **Design:** ui-spec §8.3, §8.6 (palette B "Indigo Ledger" M3 tokens, light only), §8.6.3, §8.7, §8.8 (easing tokens, M-01…M-08 durations; **`prefers-reduced-motion: reduce` sets every duration to 0 and stops loops; money never animates; only `opacity`/`transform`/`grid-template-rows` animated**); Angular "Fonts and icons" (`@font-face` once in `src/styles.scss`, `swap` for text, `block` for icons, `provideMatIconDefaults`); HLD-6.14; no animation package.
  - **Satisfies:** NFR-01, NFR-12f; US-60 (tabular numerals).
  - **Files:** `frontend/src/styles.scss`, `frontend/src/theme/_palette-b.scss`, `_motion.scss`; `frontend/src/app/app.config.ts`.
  - **Depends on:** T0.09, T9.01.
  - **Acceptance:** fonts load only from `/fonts/`; density −2 tables / 0 forms; CSS custom properties `--py-ease-*` and duration tokens; one global reduced-motion block.
  - **Proof:** `npm run build --prefix frontend; Select-String -Path frontend/src/styles.scss,frontend/src/theme/*.scss -Pattern 'prefers-reduced-motion','@font-face','https?://' | Select-Object Pattern -Unique` (shows the first two, never a URL).

- [ ] Task T9.03: Money and date formatting.
  - **Design:** Angular "Formatting" (`MoneyPipe`/`MoneyComponent`: `en-IN` for INR, `en-GB` otherwise, minor units from `ReferenceStore`, decimal string passed to `Intl.NumberFormat`, never `number`; dates split from ISO; instants with `timeZone: 'UTC'` and label "UTC"); HLD-6.5, HLD-6.7; ui-spec §8.4, §8.5.
  - **Satisfies:** US-59, US-60, US-62; FR-119, FR-122, FR-123; DOM-100; AC-59.x, AC-60.x, AC-62.x.
  - **Files:** `frontend/src/app/core/format/money.pipe.ts`, `date.pipes.ts`, `number-format.ts` (+ `.spec.ts`).
  - **Depends on:** T9.01.
  - **Acceptance:** `INR 12,50,000.00`, `GBP 1,250,000.00`, 0- and 3-decimal currencies, large values exact; `14 Dec 2026`; `10:15 UTC`; no `Date` for calendar dates.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/core/format/**/*.spec.ts"`

- [ ] Task T9.04: Session, interceptors and guards.
  - **Design:** Signal state tree `SessionStore` (`sessionStorage['py.session']`, per tab); `authInterceptor` (same-origin `/api` only); `problemInterceptor` (typed `Refusal`; global 401 except E01 → clear session, `/sign-in?returnUrl=…` with "Your session has ended. Sign in again."; `returnUrl` single leading `/`, no `//`, `\` or scheme, `navigateByUrl`, SEC-15; 500 snackbar with `traceId`); guards `authGuard`, `roleGuard`, `startRedirectGuard`, `anonymousOnlyGuard` (functional); Routes table.
  - **Satisfies:** US-01, US-02, US-04; FR-01, FR-05, FR-107; DOM-64, DOM-65; AC-01.5, AC-04.2; SEC-15.
  - **Files:** `frontend/src/app/core/session/*`, `core/guards/*` (+ specs); `app.routes.ts`, `app.config.ts`.
  - **Depends on:** T9.01.
  - **Acceptance:** unit tests for open-redirect cases, 401 from E01 not handled globally, token never sent cross-origin, role redirects with the two texts.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/core/{session,guards}/**/*.spec.ts"`

- [ ] Task T9.05: Reference store and command submission.
  - **Design:** `ReferenceStore` (E03, computed limits; no limit hard-coded, HLD-9.12); `CommandSubmission` (states idle/inFlight/succeeded/refused/unknownOutcome; `crypto.randomUUID()` key at the confirm step, reused for repeats; `If-Match` from `baseVersion`; network failure → `unknownOutcome`, "check again"), `idempotency.ts`; SQ-11; HLD-6.14; ui-spec §10.4.
  - **Satisfies:** US-37, US-57; FR-62; DOM-58; NFR-05.
  - **Files:** `frontend/src/app/core/reference/reference.store.ts`, `core/command/command-submission.ts`, `idempotency.ts` (+ specs).
  - **Depends on:** T9.04.
  - **Acceptance:** unit tests: same key on retry after unknown outcome; new key for a new instruction; appends send no `If-Match`.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/core/{reference,command}/**/*.spec.ts"`

- [ ] Task T9.06: Shell, sign-in, search and system pages.
  - **Design:** Components `ShellComponent` (S-02, "Today (UTC): …", DEMO label), `ClaimSearchComponent` (S-07, visible "Find claim" label, navigates to `/claims/{normalized}`), `LoginPageComponent` (S-01, demo banner, account names, never the password), `ForbiddenPageComponent`, `NotFoundPageComponent` (S-12; AC-12.3 text built from the typed number, never from `detail`, SAR-3-05a); lazy routes; ui-spec §3.1, S-01, S-02, S-07, S-12; wireframes `s-01-sign-in`, `s-02-s-03-my-open-claims`, `s-06-s-07-…`, `s-12-system-pages`.
  - **Satisfies:** US-01, US-02, US-04, US-12, US-62, US-63; FR-04, FR-11; AC-01.x, AC-12.x.
  - **Files:** `frontend/src/app/core/shell/*`, `features/auth/login-page.component.ts`, `features/system/*` (+ specs).
  - **Depends on:** T9.05, T9.02.
  - **Acceptance:** standalone, signals, `@if`/`@for` with `track`; sign-in failure shown in place; sign-out clears only this tab.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/{core/shell,features/auth,features/system}/**/*.spec.ts"; npm run build --prefix frontend`

- [ ] Task T9.07: Shared display components.
  - **Design:** Components table: `StatusChipComponent`, `FlagChipsComponent`, `PaymentStatusChipComponent` (text + icon, never colour alone; one neutral tone for flags, OQ-UI-08), `MoneyComponent`, `MoneyTableComponent`, `AsOfComponent`, `CurrencyTotalsComponent`, `ClaimTableComponent`, `ListFiltersComponent`, `SkeletonComponent` (M-05, only after 300 ms); ui-spec §8.1, §8.2, §9.3.
  - **Satisfies:** US-08, US-09, US-10, US-33, US-52, US-59; NFR-01.
  - **Files:** `frontend/src/app/shared/**` (+ specs).
  - **Depends on:** T9.03.
  - **Acceptance:** semantic tables with headers; tabular numerals right-aligned; chips announce text.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/shared/**/*.spec.ts"`

- [ ] Task T9.08: Form controls, refusal alert and stale panel.
  - **Design:** `ReasonFieldComponent`, `AmountFieldComponent` (pattern and decimals ≤ minor units from `ReferenceStore`), `AttachmentFieldComponent` (count, size, type from `ReferenceStore`), `RefusalAlertComponent` (server `detail` verbatim, live region, M-08; `NOT_ASSIGNEE` → "Take over…" next step; `INVALID_TRANSITION` → re-render from `extensions.allowedActions`), `StaleChangePanelComponent` (D-22, "Reload claim" keeps input); ui-spec §9.5, §9.7, D-22.
  - **Satisfies:** US-27, US-36, US-44, US-57, US-61; NFR-01, NFR-02, NFR-03.
  - **Files:** `frontend/src/app/shared/{reason-field,amount-field,attachment-field,refusal-alert,stale-change-panel}/*` (+ specs).
  - **Depends on:** T9.05, T9.07.
  - **Acceptance:** no literal limits in the SPA; refusal text unchanged; announced via `LiveAnnouncer`/live region.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/shared/**/*.spec.ts"`

- [ ] Task T9.09: Caseload pages (S-03, S-04, S-06).
  - **Design:** `CaseloadStore` (view, filters, page; `httpResource` E06/E07/E10; `refresh()`), `CaseloadPageComponent` (`data.view`); ui-spec S-03, S-04 (no row-level Pick up), S-06; wireframes `s-02-s-03`, `s-04`, `s-06`.
  - **Satisfies:** US-06, US-07, US-08, US-09, US-10, US-11; FR-08…FR-17; AC-06.x…AC-11.x.
  - **Files:** `frontend/src/app/features/caseload/caseload.store.ts`, `caseload-page.component.ts` (+ specs).
  - **Depends on:** T9.07, T9.06.
  - **Acceptance:** server paging and filters; "as of" and Refresh; per-currency footer; manual check against the running API (`npm start`).
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/caseload/**/*.spec.ts"; npm run build --prefix frontend`

- [ ] Task T9.10: All open claims and exposure summary (S-05a, S-05b).
  - **Design:** `OpenClaimsPageComponent` (tabs `claims`/`summary`), `OpenSummaryStore` (E09), `ExposureSummaryComponent`, `CountStripComponent`; ui-spec S-05a, S-05b; wireframes `s-05a`, `s-05b`.
  - **Satisfies:** US-53, US-54, US-55; FR-103…FR-107; AC-53.x…AC-55.x.
  - **Files:** `frontend/src/app/features/caseload/open-claims-page.component.ts`, `exposure-summary.component.ts`, `count-strip.component.ts` (+ specs).
  - **Depends on:** T9.09.
  - **Acceptance:** assignee column and filter; no cross-currency total; Manager start page.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/caseload/**/*.spec.ts"; npm run build --prefix frontend`

- [ ] Task T9.11: Claim page frame, `ClaimStore`, header and Summary section.
  - **Design:** `ClaimStore` (`claimNumber` signal from routed input, `summaryResource` E11, `baseVersion`, `openedSections`; computed `flags`, `allowedActions`, `canDo`, `financials`, `payments`, `waitingPayments`, `isClosed`, `isViewOnly`, **`sectionCounts`**, **`excessNotYetDeducted`**; **`applyCommandResult(summary)` sets summary, `baseVersion`, `sectionCounts`; `applyAppend(flags, created)` replaces flags and adds created counts — E37 fileNotes + 1, E38/E39 messages + 1 and documents + attachment count, E40 documents + 1 — never touching `baseVersion`**, LD-21; `reload()` keeps dialog input); `ClaimPageComponent` (child routes), `ClaimHeaderComponent` (action bar from `allowedActions` only, non-assignee line, closed banner, coverage alert, **H51 warning text from LLD-2.7 with icon, never colour alone**), `SummarySectionComponent`; ui-spec S-08 frame, S-08a; wireframes `s-08a`, `s-08b-excess-not-yet-deducted`.
  - **Satisfies:** US-05, US-13, US-14, US-25, US-28, US-30, US-31, US-52, US-58; FR-07, FR-18…FR-22, FR-45; AC-05.x, AC-13.x, AC-30.3.
  - **Files:** `frontend/src/app/features/claim/claim.store.ts`, `claim-page.component.ts`, `claim-header.component.ts`, `sections/summary-section.component.ts` (+ specs).
  - **Depends on:** T9.08.
  - **Acceptance:** unit tests for `applyCommandResult` and every `applyAppend` case; tab labels show counts; Manager sees no action buttons; no arithmetic beyond count increments.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/{claim.store,claim-page,claim-header,sections/summary}*.spec.ts"`

- [ ] Task T9.12: Financials, Payments and History sections.
  - **Design:** `FinancialsSectionComponent` (S-08b, E13), `PaymentsSectionComponent` (S-08c, E14, payment row actions incl. disabled Retry with `retryUnavailableReason`, `RecordAsMadeInError`), `HistorySectionComponent` (S-08h, E12 keyset paging with `cursor`; the load-more button reads "Show older" when the order is `newest` and "Show newer" when it is `oldest`; the newest/oldest toggle (OQ-UI-06) sends `order=newest|oldest` to E12 and reloads from the first page with no cursor, never sorting client-side; SAR-4-02, TA-14; "System" actor); section resources enabled on open; wireframes `s-08b`, `s-08c`.
  - **Satisfies:** US-15, US-32, US-33, US-41, US-42, US-51, US-56; FR-21, FR-49, FR-53, FR-68, FR-108.
  - **Files:** `frontend/src/app/features/claim/sections/{financials,payments,history}-section.component.ts` (+ specs).
  - **Depends on:** T9.11.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/sections/**/*.spec.ts"`
  - **Acceptance:** figures only from the API; M-03 expand rows honour reduced motion.

- [ ] Task T9.13: Documents, Messages, Notes, Letters sections and the letter dialog.
  - **Design:** `DocumentsSectionComponent` (E15; download via `HttpClient` blob, type from `ReferenceStore.allowedContentTypes`, temporary `download` anchor, URL revoked, never rendered, SEC-08), `MessagesSectionComponent` (E17, awaiting-reply marker), `NotesSectionComponent` (E18), `LettersSectionComponent` (E19), `LetterDialogComponent` (D-19, E20, text interpolation only); ui-spec S-08d…S-08g, D-19.
  - **Satisfies:** US-45, US-46, US-47, US-48, US-49, US-50; FR-78, FR-82, FR-84, FR-87.
  - **Files:** `frontend/src/app/features/claim/sections/{documents,messages,notes,letters}-section.component.ts`, `dialogs/letter-dialog.component.ts` (+ specs).
  - **Depends on:** T9.11.
  - **Acceptance:** no `innerHTML`; `check-no-raw-html.mjs` passes.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/{sections,dialogs}/**/*.spec.ts"; node frontend/scripts/check-no-raw-html.mjs`

- [ ] Task T9.14: Status dialogs D-01…D-04, D-06, D-18.
  - **Design:** one-click Pick up (D-01) and Information received (D-03) through `CommandSubmission`; `AskForInformationDialogComponent` (D-02, OQ-UI-20 snackbar and prefill), `ApproveDialogComponent` (D-04, override reason only with alert), `BackToAssessmentDialogComponent` (D-06), `FollowUpDateDialogComponent` (D-18, date ≥ business today); M-01, M-06, M-07; wireframe `d-02`.
  - **Satisfies:** US-16, US-17, US-18, US-19, US-26, US-31; FR-24…FR-28, FR-38; NFR-02.
  - **Files:** `frontend/src/app/features/claim/dialogs/{ask-for-information,approve,back-to-assessment,follow-up-date}-dialog.component.ts`, `claim-header.component.ts` (one-click actions) (+ specs).
  - **Depends on:** T9.12.
  - **Acceptance:** each success calls `applyCommandResult`; refusals in place; stale → D-22 panel.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/dialogs/**/*.spec.ts"`

- [ ] Task T9.15: Close, reopen and take over dialogs (D-05, D-07, D-08).
  - **Design:** `CloseClaimDialogComponent` (two steps; preselected outcome, only its fields; step 2 shows `summary.releaseOnClose` and, **when non-null, the `excessNotYetDeducted` warning (H51), never blocking**); `ReopenDialogComponent`; `TakeOverDialogComponent`; ui-spec D-05, D-07, D-08; wireframes `d-05-step-1-decline`, `d-05-step-2-close-confirmation`, `d-05-step-2-settled-excess-warning`, `d-07`, `d-08`.
  - **Satisfies:** US-20, US-21, US-22, US-23, US-24, US-29, US-30; FR-29…FR-36, FR-42; AC-20.x…AC-24.x, AC-29.x, AC-30.3; NFR-02.
  - **Files:** `frontend/src/app/features/claim/dialogs/{close-claim,reopen,take-over}-dialog.component.ts` (+ specs).
  - **Depends on:** T9.14.
  - **Acceptance:** decline reasons and IN exclusion from `ReferenceStore`; Confirm enabled with the warning shown.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/dialogs/**/*.spec.ts"`

- [ ] Task T9.16: Reserve and payment dialogs with server previews (D-09, D-10).
  - **Design:** `SetReserveDialogComponent` (E21 preview, E32), `RequestPaymentDialogComponent` (request and retry modes; payees from E04/E05 and claimant; E22 preview; E33); preview state `debouncedInput = toSignal(toObservable(input).pipe(debounceTime(300), distinctUntilChanged(sameJson)))` feeding `httpResource` (new value aborts in-flight); LD-06; BF-05 (figures only from preview); wireframes `d-09`, `d-10`.
  - **Satisfies:** US-32, US-34, US-35, US-36, US-37, US-39, US-61; FR-50, FR-57, FR-58, FR-65; NFR-02.
  - **Files:** `frontend/src/app/features/claim/dialogs/{set-reserve,request-payment}-dialog.component.ts` (+ specs).
  - **Depends on:** T9.15.
  - **Acceptance:** no client arithmetic; debounce and cancel unit-tested with fake timers; Retry pre-fills and links `retryOfPaymentNumber`.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/dialogs/**/*.spec.ts"`

- [ ] Task T9.17: Simulated transfer page and payment-step dialogs (S-09, D-11…D-13).
  - **Design:** `TransferPageComponent` (own `ClaimStore` instance, loads E11 on entry and after each step, `waitingPayments`), `TransferCardComponent` (masked payee label, SIMULATED banner, DEMO CONTROL strip), `SendPaymentDialogComponent` (D-11), `CancelPaymentDialogComponent` (D-12), `SimulateRejectionDialogComponent` (D-13); M-07 busy state; wireframe `s-09`.
  - **Satisfies:** US-37, US-38, US-39, US-40, US-63; FR-63…FR-67; AC-38.x…AC-40.x.
  - **Files:** `frontend/src/app/features/claim/transfer/*`, `dialogs/{send-payment,cancel-payment,simulate-rejection}-dialog.component.ts` (+ specs).
  - **Depends on:** T9.16.
  - **Acceptance:** route guarded `roleGuard('Adjuster')`; own-Send 412 text shown via the stale panel.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/{transfer,dialogs}/**/*.spec.ts"`

- [ ] Task T9.18: Append dialogs (D-14…D-17).
  - **Design:** E38 and E40 catalogue rows (multipart field order); `AttachDocumentDialogComponent` (D-14; **`FormData` order `documentType`, `confirmedClaimNumber`, `file`; `confirmedClaimNumber` always sent with a file, empty if nothing typed**, SEC-20, SAR-3-05c; client refuses size/type before sending), `RepairerMessageDialogComponent` (D-15; **order `repairerId`, `text`, `confirmedClaimNumber`, one `documentTypes[]` per file, then `files[]`**; ≤ `maxDocumentsPerMessage`), `LogReplyDialogComponent` (D-16, same order), `FileNoteDialogComponent` (D-17, pre-filled variant for `RecordAsMadeInError`); each success → `applyAppend(flags, created)`.
  - **Satisfies:** US-42, US-43, US-44, US-46, US-47, US-48; FR-73…FR-85; AC-43.x, AC-44.x, AC-46.x…AC-48.x.
  - **Files:** `frontend/src/app/features/claim/dialogs/{attach-document,repairer-message,log-reply,file-note}-dialog.component.ts` (+ specs).
  - **Depends on:** T9.17.
  - **Acceptance:** unit tests assert the exact `FormData` key order and the empty `confirmedClaimNumber`; no `If-Match` on appends; counts update without changing `baseVersion`.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/dialogs/**/*.spec.ts"`

- [ ] Task T9.19: Accessibility and motion pass.
  - **Design:** ui-spec §9.1–§9.7 (landmarks, headings, keyboard paths, focus into dialogs immediately, ARIA for tables/tabs/live regions, 400% reflow) and §8.8 M-01…M-08 applied with Angular `animate.enter`/`animate.leave` or CSS only; money never animates; HLD-6.14; NFR-01.
  - **Satisfies:** NFR-01, NFR-12f, NFR-18.
  - **Files:** components touched in T9.06–T9.18 (styles and templates only); `frontend/src/theme/_motion.scss`.
  - **Depends on:** T9.18.
  - **Acceptance:** no animation package; no animated money value; every icon-only control has `aria-label`; production build within budgets.
  - **Proof:** `npm run build --prefix frontend; npm test --prefix frontend -- --watch=false; node frontend/scripts/check-no-raw-html.mjs`

- [ ] Task T9.20: Demo-mode build served by the API.
  - **Design:** Security "Demo build and Playwright host" (Q-02: `angular.json` `outputPath` `{ "base": "../backend/src/ProtectYou.Api/wwwroot", "browser": "" }`, no copy step; order: SPA build, then `dotnet build -c Release` (static-assets manifest), then `reseed`, then run, all `--no-launch-profile` as `Demo`); HLD-4 "Built SPA" and step 5; ADR-0013; Non-API endpoints (static assets and SPA fallback in `Demo` with the LD-20 CSP); `.gitignore` wwwroot (SEC-17).
  - **Satisfies:** NFR-12i, NFR-16; BF-02.
  - **Files:** `frontend/angular.json` (`outputPath`).
  - **Depends on:** T9.19, T3.03.
  - **Acceptance:** `http://localhost:5080` serves the app as `Demo`; deep link `/claims/UK-MOT-000123` returns `index.html` with the LD-20 CSP header; app fully styled with no CSP console error on a manual check; the host is stopped at the end of the proof.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; $env:ASPNETCORE_ENVIRONMENT='Demo'; dotnet run --project backend/src/ProtectYou.Api -c Release --no-build --no-launch-profile -- reseed; $p = Start-Process dotnet -ArgumentList 'run','--project','backend/src/ProtectYou.Api','-c','Release','--no-build','--no-launch-profile' -PassThru -NoNewWindow; try { $ok = $false; foreach ($i in 1..60) { try { if ((Invoke-WebRequest http://localhost:5080/ -UseBasicParsing).StatusCode -eq 200) { $ok = $true; break } } catch { Start-Sleep 1 } }; if (-not $ok) { throw 'host did not start within 60 s' }; $csp = (Invoke-WebRequest http://localhost:5080/claims/UK-MOT-000123 -UseBasicParsing).Headers['Content-Security-Policy']; $csp; if ($csp -notmatch "script-src 'self';") { throw 'CSP missing' } } finally { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; Get-CimInstance Win32_Process -Filter "Name='ProtectYou.Api.exe'" | ForEach-Object { Stop-Process -Id $_.ProcessId -Force } }`

### G10 Playwright E2E (local, Phase 4 and on demand; not in CI)

- [ ] Task T10.01: Playwright harness.
  - **Design:** HLD-8.3 End-to-end row (Chromium + Edge `msedge`, 1280×720, `Demo` host after `reseed`); NFR-18; ADR-0014 point 4.
  - **Satisfies:** NFR-18; G6 (two contexts).
  - **Files:** `frontend/playwright.config.ts` exactly per Security "Demo build and Playwright host" (Q-02): projects `chromium` and `msedge`, viewport 1280×720, `baseURL` `http://localhost:5080`, `webServer` = `{ command: 'dotnet run --project ../backend/src/ProtectYou.Api -c Release --no-build --no-launch-profile', env: { ASPNETCORE_ENVIRONMENT: 'Demo' }, url: 'http://localhost:5080/', reuseExistingServer: false, timeout: 120_000 }`; `frontend/e2e/global-setup.ts` (runs `dotnet run --project ../backend/src/ProtectYou.Api -c Release --no-build --no-launch-profile -- reseed` with `ASPNETCORE_ENVIRONMENT=Demo`); `frontend/e2e/fixtures/*.ts` (sign-in per browser context as `adjuster.a`, `adjuster.b`, `manager`; CSP violation collector; axe helper); `frontend/e2e/smoke.spec.ts` (TA-13).
  - **Depends on:** T9.20.
  - **Acceptance:** a smoke spec signs in and shows "My open claims" in both projects.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright install chromium; npx playwright test e2e/smoke.spec.ts; Pop-Location`

- [ ] Task T10.02: CSP-violation check and AUTH-NONAPI browser cases.
  - **Design:** LD-20 Playwright check (visit every screen and open each dialog; fail on any `securitypolicyviolation` event or CSP console error); AUTH-NONAPI deep-link (`/claims/UK-MOT-000123` without token → `index.html` with the LD-20 CSP header) and static-bundle (a bundle without token → 200) cases (SAR-3-02 option b); SEC-OQ-2.
  - **Satisfies:** BF-02; SEC-03, SEC-04; NFR-11.
  - **Files:** `frontend/e2e/csp.spec.ts`, `frontend/e2e/non-api.spec.ts`.
  - **Depends on:** T10.01.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/csp.spec.ts e2e/non-api.spec.ts; Pop-Location`
  - **Acceptance:** zero violations across S-01…S-09, S-12 and D-02…D-19.

- [ ] Task T10.03: Sign-in, lists, search and Manager view-only.
  - **Design:** ui-spec F-01 (triage), F-08 (Manager reviews); S-01…S-07, S-12.
  - **Satisfies:** US-01, US-02, US-04, US-06…US-12, US-52…US-55, US-62; G2, G7.
  - **Files:** `frontend/e2e/lists.spec.ts`, `manager.spec.ts`, `search.spec.ts`.
  - **Depends on:** T10.01.
  - **Acceptance:** flagged claims first; per-currency totals; "No claim has the number XX-MOT-999999." strip; Manager sees no action buttons and `/caseload/mine` → forbidden text.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/lists.spec.ts e2e/manager.spec.ts e2e/search.spec.ts; Pop-Location`

- [ ] Task T10.04: Happy-path walkthrough.
  - **Design:** ui-spec F-01…F-05; SQ-01…SQ-06; G1 goal (triage → pick up → reserve → approve → pay → close on one claim).
  - **Satisfies:** US-05, US-16…US-20, US-24, US-32, US-34, US-38, US-49, US-50; G1, G5.
  - **Files:** `frontend/e2e/walkthrough.spec.ts`.
  - **Depends on:** T10.03.
  - **Acceptance:** each step shows the updated claim from the command response; letters visible; history lists every step with person and time; reopen IE-MOT-000170 then settle path per role-play.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/walkthrough.spec.ts; Pop-Location`

- [ ] Task T10.05: Refusal paths, failure and retry, cancel, H51 warning.
  - **Design:** LLD-2.7 texts; F-04; D-05 step 2 warning; NFR-02 "E2E per refusal path".
  - **Satisfies:** US-28, US-29, US-30, US-36, US-39, US-40, US-42; NFR-02; AC-30.3.
  - **Files:** `frontend/e2e/refusals.spec.ts`, `payments.spec.ts`, `excess-warning.spec.ts`.
  - **Depends on:** T10.04.
  - **Acceptance:** exact texts for zero, within excess, above available, `PAYMENT_PENDING`, `NOT_ASSIGNEE` with "Take over…"; failed then retry; cancel with reason; the H51 warning on the claim and in D-05 step 2 with Confirm still enabled.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/refusals.spec.ts e2e/payments.spec.ts e2e/excess-warning.spec.ts; Pop-Location`

- [ ] Task T10.06: Two windows and unknown outcome.
  - **Design:** F-06, F-07; SQ-07, SQ-08, SQ-11; D-22; two browser contexts.
  - **Satisfies:** US-02, US-29, US-37, US-57; G6; NFR-05, NFR-06.
  - **Files:** `frontend/e2e/two-windows.spec.ts`, `unknown-outcome.spec.ts`.
  - **Depends on:** T10.04.
  - **Acceptance:** stale change refused naming the colleague and time, input kept after "Reload claim"; an append during a change never conflicts; an aborted response then "check again" yields one payment.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/two-windows.spec.ts e2e/unknown-outcome.spec.ts; Pop-Location`

- [ ] Task T10.07: Documents and messages.
  - **Design:** D-14…D-16; LLD-7; NFR-12j (browser refuses oversize before sending).
  - **Satisfies:** US-43…US-48; NFR-12j.
  - **Files:** `frontend/e2e/documents.spec.ts`, `messages.spec.ts`.
  - **Depends on:** T10.04.
  - **Acceptance:** upload PDF, refuse 11 MB and HEIC client-side with the EC-27 text, refuse a fourth file, download triggers a file save (not rendered), tab counts update.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/documents.spec.ts e2e/messages.spec.ts; Pop-Location`

- [ ] Task T10.08: Accessibility scan, keyboard and reduced motion.
  - **Design:** HLD-7 NFR-01 (`@axe-core/playwright` per screen); ui-spec §8.8 reduced-motion rule, §9.
  - **Satisfies:** NFR-01; US-52 (non-colour cues).
  - **Files:** `frontend/e2e/a11y.spec.ts`, `motion.spec.ts`.
  - **Depends on:** T10.02.
  - **Acceptance:** zero serious/critical axe violations on every screen and dialog; keyboard-only completion of pick up and a payment; with `reducedMotion: 'reduce'` computed animation/transition durations are 0 and spinners static; money values never animated. Manual 400% zoom check noted for the README.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/a11y.spec.ts e2e/motion.spec.ts; Pop-Location`

- [ ] Task T10.09: Front-end timing checks.
  - **Design:** HLD-7 NFR-12f (INP via `PerformanceObserver`), NFR-12g (navigation), NFR-12h (action → updated view); [SDN] §6.2; NFR-12i and NFR-12l manual (Lighthouse run, cold start) recorded for the README.
  - **Satisfies:** NFR-12f, NFR-12g, NFR-12h, NFR-12i, NFR-12l.
  - **Files:** `frontend/e2e/timing.spec.ts`.
  - **Depends on:** T10.04.
  - **Acceptance:** INP ≤ 200 ms p75, navigation ≤ 500 ms, action-to-view ≤ 500 ms on D1 warm; Lighthouse LCP and cold start figures written down.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/timing.spec.ts --project=chromium; Pop-Location`

### G11 Documentation and walkthrough

- [ ] Task T11.01: README.
  - **Design:** HLD-4 start-up steps and Security "Demo build and Playwright host" (prerequisites; `dotnet tool restore`; user-secrets; `pgpass.conf` for non-interactive `psql`; every `dotnet run` with `--no-launch-profile` and an explicit `ASPNETCORE_ENVIRONMENT`; the `Demo` build order SPA → Release API build → `reseed` → run; **`migrate` verb**; seed-if-empty; **`reseed`** before a walkthrough; dev vs demo; **DB role and `pg_hba.conf` set-up**, SEC-16; never reuse CI throwaway passwords, SEC-18); demo accounts (names, public demo password note, "not real security"); design decisions (ADR index); **known gaps: security production gaps list (`security-review.md`, SEC-OQ-3) each with one line on production, CSP `'unsafe-inline'` styles trade-off (SEC-OQ-2), [DR] §6 gaps S2–S24, regulatory notes**; measured NFR-12 figures; **time spent vs the brief's 2–3 h target and 5 h cap** (actual build time, total elapsed, why, H31, C6); what's next ([DR] §6 priority list, dark mode, undelivered stretches).
  - **Satisfies:** NFR-16, NFR-12e/i/l (report); US-63; B13, B15; H31; SEC-OQ-3.
  - **Files:** `README.md`.
  - **Depends on:** T10.09 (and T8.09).
  - **Acceptance:** a fresh reader can run the demo from the README alone on Windows; every command in it was run once.
  - **Proof:** `foreach ($s in 'migrate','reseed','--no-launch-profile','pgpass.conf','pg_hba.conf','adjuster.a','manager','Known gaps','Time spent','What','unsafe-inline') { if (-not (Select-String -Path README.md -Pattern $s -SimpleMatch -Quiet)) { throw "README missing $s" } }; 'ok'`

- [ ] Task T11.02: Docs sync.
  - **Design:** CLAUDE.md Phase 4 (`technical-document-writer`); HLD-6.13 (API contract from `artifacts/openapi/v1.json`); ADR statuses; [SDN] H19 journal rule.
  - **Satisfies:** NFR-16; HLD-6.13.
  - **Files:** `README.md` (API section), `docs/adr/*` (status Accepted after the gate), `CHANGELOG.md`, `AI_JOURNAL.md` (factual entries), `specs/features/claims-workbench/tasks.md` (all checked).
  - **Depends on:** T11.01.
  - **Acceptance:** no doc contradicts the code; endpoint list matches the OpenAPI export.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Contract.OpenApiExport"; node frontend/scripts/check-api-models.mjs; (Select-String -Path specs/features/claims-workbench/tasks.md -Pattern '^- \[ \] Task T\d+\.\d+:').Count` (prints `0` once every required MVP task is checked; the optional T8.10 and the `TS*` stretch tasks carry "(optional)" before the colon and are not counted, TA-11).

- [ ] Task T11.03: Walkthrough script with stakeholder role-play.
  - **Design:** [DR] §4.19 (DOM-59 scenarios), §8 role-play table; ui-spec F-01…F-08; requirements "Success measures for the demo".
  - **Satisfies:** US-64; G1–G7; DOM-59.
  - **Files:** `docs/walkthrough.md` (timed script: reseed, two windows, each scenario with claim number and expected screen; every §8 question with the screen that answers it or the stated gap; Manager "All open claims" segment).
  - **Depends on:** T11.01.
  - **Acceptance:** every DOM-59 bullet and every §8 question appears once; rehearsed end to end on the `Demo` host.
  - **Proof:** `$w = Get-Content docs/walkthrough.md -Raw; foreach ($q in 'UK-MOT-000123','IE-MOT-000170','UK-MOT-000180','Who approved this and why','The repairer collects the excess','My colleague is on leave','Give me one exposure figure') { if (-not $w.Contains($q)) { throw "missing $q" } }; 'ok'`

---

## Stretch (optional; only after every MVP task is checked, in order S1 → S4)

Each stretch task adds its members only now (LD-18), re-runs `OpenApiExportTest` and `check-api-models.mjs`, extends the AUTH endpoint table, and updates the README "what's next".

### S1 Manager dashboard (optional)

- [ ] Task TS1.01 (optional): Dashboard query and endpoint (E41).
  - **Design:** E41; `DashboardQuery`; `DashboardDto` and its records as defined in the API DTO "Stretch" block (Q-08 answered: shapes from FR-133…FR-138, `UsesPeriod` markers, per-currency tiles, reopen list); this task mirrors them, adds no design (TA-14); `IDashboardQueries`, `EfDashboardQueries` (one statement per tile group); LLD-4 `AgeingBuckets` (S1 key) and `InSettlementDays`; H46…H48; `MANAGER_ONLY`.
  - **Satisfies:** US-65; FR-133…FR-138; DOM-93…DOM-98, DOM-103.
  - **Files:** `backend/src/ProtectYou.Application/Caseload/IDashboardQueries.cs`; `Infrastructure/Caseload/EfDashboardQueries.cs`; `Infrastructure/Configuration/*` (AgeingBuckets); `Api/Dashboard/*`; tests `IntegrationTests/Dashboard/DashboardTests.cs`, AUTH table rows E41.
  - **Depends on:** all MVP tasks.
  - **Acceptance:** period filters on reported date; book figures ignore it; reopen list with reasons and total; one tile per currency; Adjuster 403 `MANAGER_ONLY`.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Dashboard|FullyQualifiedName~Auth"`

- [ ] Task TS1.02 (optional): Dashboard performance and migration 0003 only if needed.
  - **Design:** Migration plan `0003_S1_DashboardIndexes` (only if the S1 performance test needs it); NFR-12e dashboard target.
  - **Satisfies:** US-65; NFR-12e.
  - **Files:** `IntegrationTests/Performance/DashboardPerformanceTests.cs`; migration if needed.
  - **Depends on:** TS1.01.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests -c Release --filter "FullyQualifiedName~DashboardPerformance&Category=Performance"`
  - **Acceptance:** the migration is added only with a recorded measurement.

- [ ] Task TS1.03 (optional): Dashboard UI (S-10, layout B).
  - **Design:** `DashboardStore`, `DashboardPageComponent`, `WorkloadTileComponent`, `AgeingTileComponent`, `ServiceLevelsTileComponent`, `QualityTileComponent` (reopen claim-number links, OQ-UI-16), `MoneyTileComponent` (currency-code order); route `/dashboard` `roleGuard('Manager')`; ui-spec §7.1, §7.3; wireframe `s-10`.
  - **Satisfies:** US-65; AC-65.x.
  - **Files:** `frontend/src/app/features/dashboard/*`; `api.models.ts` (`Dashboard`).
  - **Depends on:** TS1.01.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/dashboard/**/*.spec.ts"; node frontend/scripts/check-api-models.mjs`
  - **Acceptance:** period tiles marked ⓟ "claims reported in {period}".

- [ ] Task TS1.04 (optional): Dashboard E2E.
  - **Satisfies:** US-65. **Files:** `frontend/e2e/dashboard.spec.ts`. **Depends on:** TS1.03. **Design:** ui-spec §7.3; NFR-01.
  - **Acceptance:** Manager sees tiles; Adjuster gets the "This page is for the Claims Manager." page; axe clean.
  - **Proof:** `npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/dashboard.spec.ts; Pop-Location`

### S2 Manager approval of large payments (optional)

- [ ] Task TS2.01 (optional): Migration `0004_S2_PaymentApproval`.
  - **Design:** Migration plan row 0004 (columns, `ck_pay_status`, `payments_guard` successors, `ck_audit_type`, `ix_payments_awaiting_approval`); LLD-2.2 «S2» members.
  - **Satisfies:** US-66, US-67; FR-139…FR-141.
  - **Files:** Domain shapes «S2»; Infrastructure configurations; migration.
  - **Depends on:** all MVP tasks.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Migrations"`
  - **Acceptance:** up/down and trigger tests updated for `Authorised`/`Rejected`.

- [ ] Task TS2.02 (optional): Approval domain rules.
  - **Design:** `PaymentApprovalPolicy` (INV-43), `Payment.Authorise/Reject`, `Claim.ApprovePayment/RejectPayment` (INV-44, P5, P6), `SendPayment` `APPROVAL_REQUIRED` (INV-45, P7–P9), `Authorised` counted as waiting, `ExcessNotYetDeducted` waiting states incl. awaiting approval and `Authorised` (HLD-6.8), `ApprovalThresholds` config; LLD-2.6 S2 rows.
  - **Satisfies:** US-66, US-67; FR-139…FR-141; DOM-69.
  - **Files:** `backend/src/ProtectYou.Domain/Claims/*`; tests `Claims/PaymentApprovalTests.cs`.
  - **Depends on:** TS2.01.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~Claims.PaymentApproval|FullyQualifiedName~Claims.ExcessNotYetDeducted"`
  - **Acceptance:** threshold at and above, cumulative check, requester cannot approve, reject reason required.

- [ ] Task TS2.03 (optional): Approval endpoints and seed (E42–E44).
  - **Design:** E42, E43, E44; SQ-10; `ApprovalRowDto`; S2 DTO additions (`AwaitingApproval`, `RequiresApproval`, `ApprovalThreshold`); `IApprovalQueueQueries`; flag (i) DQ-2; seed "S2: payments at and above the GBP threshold".
  - **Satisfies:** US-66, US-67; FR-139…FR-141.
  - **Files:** Application/Infrastructure/Api approvals; `SeedScenarioCatalogue.cs`; tests `IntegrationTests/Approvals/*`, AUTH rows.
  - **Depends on:** TS2.02.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~Approvals|FullyQualifiedName~Auth"`
  - **Acceptance:** Adjuster on E43/E44 → 403 `NOT_PERMITTED_TO_APPROVE`; E42 → `MANAGER_ONLY`.

- [ ] Task TS2.04 (optional): Approval UI and E2E.
  - **Design:** `ApprovalQueueStore`, `ApprovalQueuePageComponent`, D-20, D-21; payments section states; D-10 approval notice; ui-spec S-11, F-09; wireframe `s-11`.
  - **Satisfies:** US-66, US-67.
  - **Files:** `frontend/src/app/features/approvals/*`; `api.models.ts`; `frontend/e2e/approvals.spec.ts`.
  - **Depends on:** TS2.03.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/approvals/**/*.spec.ts"; node frontend/scripts/check-api-models.mjs; npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/approvals.spec.ts; Pop-Location`
  - **Acceptance:** F-09 flow end to end.

### S3 Manual claimant email (optional)

- [ ] Task TS3.01 (optional): Migration 0005 and claimant email endpoint (E45).
  - **Design:** Migration plan row 0005; `Message` claimant variant (`RecipientType`, nullable `RepairerId`, `Subject`); `SendClaimantEmail`; `ClaimantEmailRequest`; `ClaimantEmailSent` event; reply-owed filter `recipient_type = 'Repairer'` (FR-143); `ClaimAction.EmailClaimant`.
  - **Satisfies:** US-68; FR-142, FR-143; DOM-79.
  - **Files:** Domain, Infrastructure, Api communications; migration; tests `IntegrationTests/Communications/ClaimantEmailTests.cs`, AUTH rows, flag agreement re-run.
  - **Depends on:** all MVP tasks.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~ClaimantEmail|FullyQualifiedName~FlagAgreement|FullyQualifiedName~Auth|FullyQualifiedName~Migrations"`
  - **Acceptance:** works on closed claims; never creates "reply owed".

- [ ] Task TS3.02 (optional): Claimant email UI and E2E.
  - **Design:** `RepairerMessageDialogComponent` claimant mode (E45); D-15.
  - **Satisfies:** US-68. **Files:** dialog, `api.models.ts`, `frontend/e2e/claimant-email.spec.ts`. **Depends on:** TS3.01.
  - **Proof:** `npm test --prefix frontend -- --watch=false --include "src/app/features/claim/dialogs/**/*.spec.ts"; npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/claimant-email.spec.ts; Pop-Location`
  - **Acceptance:** history shows the email; no flag change.

### S4 India motor surveyor advisory (optional)

- [ ] Task TS4.01 (optional): Advisory rule and summary field.
  - **Design:** LLD-2.8 S4 row (`SurveyorAdvisoryRule`, facts `IndemnityReserve`, `PolicyExcess`, `Line`); `InMotorSurveyorThreshold` (S4 key); `ClaimSummaryDto.SurveyorAdvisory`; excluded from `IsFlagged`, ordering, counts.
  - **Satisfies:** US-69; FR-144, FR-145; DOM-102; AC-69.x.
  - **Files:** Domain flags; Infrastructure config and read model; Api DTO; tests `Claims/Flags/SurveyorAdvisoryTests.cs`, `IntegrationTests/Claims/SurveyorAdvisoryTests.cs`.
  - **Depends on:** all MVP tasks.
  - **Proof:** `dotnet test backend/tests/ProtectYou.Domain.Tests --filter "FullyQualifiedName~SurveyorAdvisory"; dotnet test backend/tests/ProtectYou.Api.IntegrationTests --filter "FullyQualifiedName~SurveyorAdvisory"`
  - **Acceptance:** IN-MOT-000201 on, IN-MOT-000202 off, closed off, never blocks.

- [ ] Task TS4.02 (optional): Advisory chip and E2E.
  - **Design:** `ClaimHeaderComponent` advisory chip. **Satisfies:** US-69. **Files:** header, `api.models.ts`, `frontend/e2e/surveyor-advisory.spec.ts`. **Depends on:** TS4.01.
  - **Proof:** `node frontend/scripts/check-api-models.mjs; npm run build --prefix frontend; dotnet build backend/src/ProtectYou.Api -c Release; Push-Location frontend; npx playwright test e2e/surveyor-advisory.spec.ts; Pop-Location`
  - **Acceptance:** "Surveyor required (IN motor)" chip with text and icon; list order unchanged.

---

## Questions for lead-engineer

> **Status (2026-12-15):** all answered in "Audit (lead-engineer)" below and applied (see "Audit response"). Q-05 is handled by the orchestrator (TA-16, done); Q-06 is moot; Q-12 stays with the product owner. The table is kept as the record.

| ID | Question | Blocks |
|---|---|---|
| Q-01 | How does the integration-test fixture get the `protectyou_test` connection string locally? User-secrets point at `protectyou`; CI sets `ConnectionStrings__Workbench` to `protectyou_test`. Options: the fixture rewrites the database name with `NpgsqlConnectionStringBuilder`, or a second user-secret / environment variable. Not in `design.md`. | T1.08 and every integration task |
| Q-02 | How does the `ng build` output reach `backend/src/ProtectYou.Api/wwwroot/` (documented `Copy-Item` command, or `angular.json` `outputPath`)? How should `playwright.config.ts` `webServer` start the `Demo` host (`dotnet run -c Release` with `ASPNETCORE_ENVIRONMENT=Demo`)? HLD-4 says "copied", with no mechanism. | T9.20, T10.01 |
| Q-03 | HLD-6.12 says an optional D2 stress seed (5,000 claims) exists, but the LLD has no verb, option or class for it. Define it (for example a `reseed --d2` option in `ReseedCommand`), or drop NFR-12e to "not run" in the README. | T8.10 (optional) |
| Q-04 | Confirmed: EXCESS-WARNING follows the SAR-3-06 sequence now in `design.md` (A fails, B sent and Confirmed, warning still 500.00, close as Settled succeeds). The LLD-2.2 unit-test sentence for `ExcessNotYetDeducted` still lists only the first part of AC-30.3; T2.06 adds "B Confirmed → warning still shows". Please align that sentence. | T2.06, T8.04 (not blocking) |
| Q-05 | `.claude/skills/verify-sdd-slice/SKILL.md` does not yet run `dotnet restore --locked-mode`, the two audits, the deny-list, the raw-SQL grep, `check-no-raw-html.mjs` or `check-api-models.mjs`, which the design says it runs (Supply chain and CI, SEC-13, SEC-14). Who updates the skill, and when? Not a `tasks.md` item. | the per-task gate |
| Q-06 | The existing `.gitignore` ends with `adr/`, which matches `docs/adr/`. Is that intended? T0.01 does not touch it without your answer. | T0.01 |
| Q-07 | There is no Application test project (HLD-5.2). `CommandPipeline`, `LetterWriter` and `AuditEventFactory` are therefore proven only through integration tests (T6.01, T6.03, T8.07). Please confirm this is intended. | T3.08–T3.10 |
| Q-08 | The S1 `DashboardDto` record shapes are to be "written in the S1 task" (API Contracts). Writing them is design work. Should the lead-engineer add them to `design.md` (with `software-architect` review) before TS1.01? | TS1.01 |
| Q-09 | The raw-SQL guard is described as "a grep check". T0.10 keeps it as an inline command (PowerShell `Select-String` locally, `grep` in CI), with no new script file. Please confirm. | T0.10, T0.11 |
| Q-10 | The SEC-17 list names `appsettings.*.local.json`, but the existing `.gitignore` already has `appsettings.Development.local.json`. Keep both lines? | T0.01 (not blocking) |
| Q-11 | T0.01 puts `global.json` at the repository root, because `dotnet` resolves it from the working directory and every proof runs from the root. `setup-dotnet` then uses `global-json-file: global.json`. Please confirm. | T0.01, T0.11 |
| Q-12 | OQ-HLD-1 (move the working copy out of OneDrive) is still open for the product owner. RK-1 affects `bin/`, `obj/`, `node_modules/` and build reliability. It is best decided before T0.01. | T0.01 (product owner) |

---

## Traceability: user story → tasks

| US | Tasks |
|---|---|
| US-01 | T3.05, T3.06, T8.01, T9.04, T9.06, T10.03 |
| US-02 | T3.05, T9.04, T9.06, T10.03, T10.06 |
| US-03 | T3.05, T3.08, T8.02, T9.12 |
| US-04 | T2.03, T3.06, T8.01, T8.02, T9.04, T9.06, T9.11, T10.03 |
| US-05 | T2.03, T5.02, T9.11, T10.04 |
| US-06 | T2.12, T5.03, T9.09, T10.03 |
| US-07 | T5.03, T9.09, T10.03 |
| US-08 | T5.03, T5.04, T9.07, T9.09, T10.03 |
| US-09 | T5.03, T5.04, T9.07, T9.09 |
| US-10 | T5.03, T9.07, T9.09 |
| US-11 | T5.05, T9.09, T10.03 |
| US-12 | T2.02, T3.02, T5.02, T8.03, T9.06, T10.03 |
| US-13 | T2.06, T2.11, T5.02, T9.11 |
| US-14 | T5.02, T5.03, T9.11 |
| US-15 | T2.14, T5.06, T9.12 |
| US-16 | T2.04, T6.01, T9.14, T10.04 |
| US-17 | T2.04, T6.02, T9.14, T10.04 |
| US-18 | T2.05, T6.03, T9.14, T10.04 |
| US-19 | T2.05, T6.03, T9.14 |
| US-20 | T2.10, T6.07, T9.15, T10.04 |
| US-21 | T2.10, T2.13, T6.07, T9.15 |
| US-22 | T2.10, T6.07, T9.15 |
| US-23 | T2.10, T6.07, T9.15 |
| US-24 | T2.11, T6.08, T9.15, T10.04 |
| US-25 | T2.04, T7.01, T9.11 |
| US-26 | T2.04, T6.02, T9.14 |
| US-27 | T2.02, T9.08 |
| US-28 | T2.04, T8.02, T9.11, T10.05 |
| US-29 | T2.11, T6.08, T9.15, T10.05, T10.06 |
| US-30 | T2.06, T5.02, T8.04, T9.11, T9.15, T10.05 |
| US-31 | T2.05, T2.12, T5.02, T9.14 |
| US-32 | T2.07, T5.06, T6.04, T9.12, T9.16, T10.04 |
| US-33 | T2.06, T5.02, T9.07, T9.12 |
| US-34 | T2.08, T6.05, T9.16, T10.04 |
| US-35 | T2.08, T6.05, T9.16 |
| US-36 | T2.08, T6.05, T9.08, T9.16, T10.05 |
| US-37 | T3.09, T3.10, T6.01, T6.05, T9.05, T9.16, T9.17, T10.06 |
| US-38 | T2.09, T6.06, T9.17, T10.04 |
| US-39 | T2.08, T2.09, T6.05, T6.06, T9.16, T9.17, T10.05 |
| US-40 | T2.09, T6.06, T9.17, T10.05 |
| US-41 | T1.07, T2.09, T5.06, T9.12 |
| US-42 | T2.03, T7.01, T9.12, T9.18, T10.05 |
| US-43 | T2.16, T7.02, T7.03, T9.18, T10.07 |
| US-44 | T2.16, T7.03, T7.06, T9.08, T9.18, T10.07 |
| US-45 | T1.07, T5.07, T7.02, T7.04, T9.13, T10.07 |
| US-46 | T2.15, T3.07, T5.07, T7.05, T9.13, T9.18, T10.07 |
| US-47 | T2.15, T5.07, T7.05, T9.13, T9.18, T10.07 |
| US-48 | T2.15, T5.07, T7.01, T9.13, T9.18, T10.07 |
| US-49 | T2.13, T5.07, T6.03, T6.06, T6.07, T9.13, T10.04 |
| US-50 | T2.13, T5.07, T6.06, T9.13, T10.04 |
| US-51 | T3.08, T5.06, T6.03, T8.07, T9.12 |
| US-52 | T2.12, T5.01, T9.07, T9.11, T10.03 |
| US-53 | T5.04, T9.10, T10.03 |
| US-54 | T5.04, T9.10, T10.03 |
| US-55 | T5.04, T9.10, T10.03 |
| US-56 | T1.07, T2.14, T3.08, T5.06, T8.06, T8.07, T9.12 |
| US-57 | T3.09, T3.10, T6.01, T9.05, T9.08, T10.06 |
| US-58 | T3.10, T5.02, T6.01, T9.11 |
| US-59 | T2.01, T9.03, T9.07 |
| US-60 | T3.07, T9.02, T9.03 |
| US-61 | T2.01, T6.04, T9.08, T9.16 |
| US-62 | T2.02, T3.07, T9.03, T9.06, T10.03 |
| US-63 | T3.04, T5.02, T9.06, T9.17, T11.01 |
| US-64 | T2.11, T3.04, T4.01, T4.02, T8.05, T11.03 |
| US-65 (S1) | TS1.01, TS1.02, TS1.03, TS1.04 |
| US-66 (S2) | TS2.01, TS2.02, TS2.03, TS2.04 |
| US-67 (S2) | TS2.01, TS2.02, TS2.03, TS2.04 |
| US-68 (S3) | TS3.01, TS3.02 |
| US-69 (S4) | TS4.01, TS4.02 |

## Traceability: task → story or design item

Each task's **Satisfies** line is the full list. Tasks with no user story trace to these design items:

| Task | Design item |
|---|---|
| T0.01 | SEC-17, SEC-14, NFR-16 |
| T0.02 | HLD-8.2, SEC-13, SEC-14, SAR-3-04 |
| T0.03 | HLD-5.2, HLD-5.3, ADR-0014 point 6 |
| T0.04 | HLD-8.3 architecture row, HLD-9.1 |
| T0.05 | SEC-02, SEC-22, HLD-4 |
| T0.06 | SEC-01, ADR-0013 |
| T0.07 | SEC-16, SA-Q3 |
| T0.08 | HLD-6.14, HLD-8.2, LD-20 |
| T0.09 | SA-01, OQ-UI-07, HLD-8.2 |
| T0.10 | SEC-13, SEC-14, SEC-15, NFR-17 |
| T0.11 | ADR-0014, SEC-OQ-1, SEC-18 |
| T1.01–T1.06 | Database Schema and Migrations, LD-15, HLD-9.1 |
| T1.08 | Migration plan, HLD-8.3, RK-5 |
| T3.01 | LLD-4, ADR-0012, NFR-15, VN-01, VN-03 |
| T3.02 | LLD-2.7, ADR-0009, SEC-03, SEC-11, API conventions (JSON), Input limits (1 MB) |
| T3.03 | LD-20, SEC-04, SEC-12, HLD-6.11 |
| T3.06 | Security "Authorization policies", NFR-11 |
| T7.06 | LLD-7 UPLOAD-NO-RESIDUE, SEC-05 |
| T8.01–T8.03 | Security "Required authorization tests" |
| T8.08 | SEC-07, HLD-6.13 |
| T8.09, T8.10 | NFR-12a–e, Seed "Stress dataset D2" |
| T9.01 | HLD-9.16, SEC-07 |
| T9.02, T9.19 | ui-spec §8.8 motion, §9, NFR-01 |
| T9.20 | HLD-4, ADR-0013, Security "Demo build and Playwright host" |
| T10.01–T10.02 | HLD-8.3 E2E row, LD-20, SAR-3-02 |
| T10.08–T10.09 | NFR-01, NFR-12f–i |
| T11.01–T11.02 | NFR-16, SEC-OQ-3, H31 |

### LLD-10 "tasks must carry" items: where each lives

| Item | Task |
|---|---|
| Lock files (`packages.lock.json`, `--locked-mode`; `package-lock.json`, `npm ci`) and CI hardening (SEC-18) | T0.02, T0.03, T0.08, T0.11 |
| Multipart field order and the empty `confirmedClaimNumber` (SAR-3-05c, SEC-20) | T7.03, T7.05 (server), T9.18 (SPA) |
| Section-count delta via `applyAppend` (LD-21, SAR-3-01) | T5.02 (server counts), T9.11 (`applyAppend`), T9.18, T10.07 |
| H51 excess warning: Domain, DTO, close dialog, EXCESS-WARNING test (SAR-3-06) | T2.06, T5.02, T9.11, T9.15, T8.04, T10.05 |
| AUTH-NONAPI deep-link and static cases in Playwright (SAR-3-02) | T10.02 (API cases in T3.02, T8.03) |
| Seed integrity incl. DOM-59 items, excess fully used and untouched as two items (SME-08) | T8.05 |
| CSP-violation Playwright check (LD-20) | T10.02 |
| UPLOAD-NO-RESIDUE with a dedicated `ASPNETCORE_TEMP` (SAR-3-05b) | T7.06 |
| OpenAPI export test and model contract check (SEC-07) | T8.08, T9.01 |
| Performance category (NFR-12, on demand) | T7.04, T8.09, T8.10 (D2), T10.09 |
| `SaveOutcome` port (CP-8, TA-02) | T3.08, T3.10 |
| Test DB connection (Q-01) | T1.08 |
| Demo build and Playwright host, `--no-launch-profile` (Q-02) | T0.05, T9.20, T10.01, every `dotnet run` proof |
| `Unit/` tests in the integration project (Q-07) | T3.02, T3.09, T7.03 |
| E12 `order` and `cursor` | T5.06, T9.12 |
| JSON options and the 1 MB request limit | T3.02 |
| Accessibility with `@axe-core/playwright` | T10.08 (+ T9.19) |
| Motion and reduced-motion rule (ui-spec §8.8) | T9.02, T9.19, T10.08 |

---

## Dependency overview

```mermaid
flowchart LR
    G0["G0 Skeleton<br/>T0.01-T0.11"] --> G1["G1 Schema and migrations<br/>T1.01-T1.08"]
    G1 --> G2["G2 Domain<br/>T2.01-T2.16"]
    G2 --> G3["G3 Platform<br/>T3.01-T3.10"]
    G3 --> G4["G4 Seed claims<br/>T4.01-T4.02"]
    G4 --> G5["G5 Read side<br/>T5.01-T5.07"]
    G5 --> G6["G6 Commands<br/>T6.01-T6.08"]
    G6 --> G7["G7 Appends and documents<br/>T7.01-T7.06"]
    G7 --> G8["G8 Cross-cutting tests<br/>T8.01-T8.10"]
    G8 -->|"T8.08 OpenAPI export"| G9["G9 Angular<br/>T9.01-T9.20"]
    G9 --> G10["G10 Playwright<br/>T10.01-T10.09"]
    G10 --> G11["G11 Docs<br/>T11.01-T11.03"]
    G11 --> S["Stretch S1 to S4<br/>optional"]
```

**Critical path:** T0.01 → T0.02 → T0.03 → T0.04 → T1.01 → T1.02 → T1.03 → T1.04 → T1.05 → T1.06 → T1.07 → T1.08 → T2.01 → T2.02 → T2.03 → T2.04 → T2.06 → T2.05 → T2.10 → T2.11 → T3.08 → T3.09 → T3.10 → (T3.04 → T4.01 → T4.02 → T5.01) → T5.02 → T6.01 → T6.04 → T6.05 → T6.06 → T6.07 → T6.08 → T7.01 → T7.03 → T7.05 → T8.08 → T9.01 → T9.04 → T9.05 → T9.08 → T9.11 → T9.12 → T9.14 → T9.15 → T9.16 → T9.17 → T9.18 → T9.19 → T9.20 → T10.01 → T10.03 → T10.04 → T10.09 → T11.01 → T11.03.

Off the critical path, work can be done in any order once its dependencies are met. Examples: T2.12–T2.16, T3.01–T3.07, T5.03–T5.07, T7.02, T7.04, T7.06, T8.01–T8.07, T9.03, T9.06, T9.07, T9.09, T9.10, T9.13, and T10.02, T10.05–T10.08.

---

## Audit (lead-engineer)

**Date:** 2026-12-15. **Audited:** `tasks.md` (first draft) against `design.md` LLD revision 6 (including the Q-answers added on 2026-12-15, LLD-10 "Final revision response"), `requirements.md` Rev 2.1, `.claude/rules/sdd-workflow.md`, `dotnet-backend.md`, `angular-frontend.md`. Method: `/code-review-audit` Manual Implementer Test (could an implementer build and prove each task from the task text plus the named design sections alone?).

### Verdict: CHANGES_REQUESTED

The plan is close: coverage, traceability and contract parity hold. Nine findings would stop an implementer or break a proof (TA-01…TA-09); the rest are minor. One finding (TA-01) needs the `solution-architect`; the design gaps the audit found in the LLD (TA-02, and the answers to Q-01, Q-02, Q-03, Q-07, Q-08) are already fixed in `design.md`. The `project-manager` applies the task changes below; I re-audit afterwards.

### What passed

- **Contracts:** every MVP C# record matches its TypeScript interface, field for field, including nullability (summary, lists, payments, preview, append, session).
- **Counts agree with the design:** 40 MVP endpoints; AUTH-401 39 × 3; AUTH-403-ROLE 22; AUTH-403-ASSIGNEE 13 + 4; AUTH-ALLOW 17; AUTH-SCOPE 9, AUTH-HOST 1, AUTH-NONAPI 2 (plus the two Playwright cases in T10.02); 17 tables in 8 schemas.
- **Required tests:** every test set the design names has a task, including fault injection, log capture, UPLOAD-NO-RESIDUE, the CSP check and EXCESS-WARNING with the SAR-3-06 sequence.
- **Traceability:** US-01…US-64 (MVP) and US-65…US-69 (stretch) are all traced; the requirement IDs spot-checked exist; the LLD-10 "tasks must carry" list is mapped.
- **Scope:** no package outside HLD-8.2, no stretch member in an MVP task, and every named class sits in the layer LLD-1 gives it.

### Findings

| ID | Severity | Owner | Where | Finding | Required change |
|---|---|---|---|---|---|
| TA-01 | blocker | `solution-architect` (HLD-8.2), then `project-manager` | T0.02, T0.03, T1.06, T1.07 | HLD-8.2 puts `Microsoft.EntityFrameworkCore.Design` only in Infrastructure (`PrivateAssets="all"`). With no design-time factory (SAR-3-03), `dotnet ef … --startup-project src/ProtectYou.Api` fails: the startup project must reference the Design package. | HLD-8.2 amendment: Api also references `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"` (same pinned version). Then T0.02/T0.03 name it. |
| TA-02 | blocker (design fixed) | `project-manager` | T3.08, T3.10 | CP-8 had `CommandPipeline` (Application) catching EF/Npgsql exceptions, which the architecture test forbids. Fixed in the LLD: `IUnitOfWork.SaveAsync`/`CommitAsync` return `SaveOutcome` (`Saved`, `ConcurrencyConflict`, `DuplicateIdempotencyKey`), translated by `EfUnitOfWork`. | T3.08 Files add `SaveOutcome.cs` (Application/Common) and the translation in `EfUnitOfWork`; Acceptance: translation tested for both cases, other exceptions propagate. T3.10 uses `SaveOutcome`, never EF types. |
| TA-03 | blocker (design fixed) | `project-manager` | T1.08 | Q-01 answered in the LLD (Security "Environments" step 4): the fixture rewrites `Database` to `protectyou_test` with `NpgsqlConnectionStringBuilder` and passes it with `UseSetting`. | T1.08 Files/Acceptance per that text; remove "per Q-01". |
| TA-04 | blocker | `project-manager` | T0.05, T3.05 (:363), T4.01 (:413), T4.02 (:421), T9.20 (:839), all `dotnet run` proofs | `dotnet run` without `ASPNETCORE_ENVIRONMENT` runs as `Production` (refused by the guard), and a launch profile would override the shell's environment. LLD now decides: no `Properties/launchSettings.json`, `--no-launch-profile` on every `dotnet run`, environment set explicitly. | T0.05 states "no `launchSettings.json`"; every proof uses `$env:ASPNETCORE_ENVIRONMENT='Development'` (or `'Demo'`) and `dotnet run … --no-launch-profile`. |
| TA-05 | blocker | `project-manager` | T0.10 Proof (:117) | `Select-String` has no `-Recurse`; the raw-SQL check cannot run. | `Get-ChildItem backend -Recurse -Filter *.cs \| Select-String -Pattern '(FromSqlRaw\|ExecuteSqlRaw\|SqlQueryRaw)\(\s*\$"'` (Q-09: the inline command is confirmed). |
| TA-06 | blocker | `project-manager` | T5.03, T5.04, T5.05, T5.06, T6.03…T6.08, T7.03, T7.05 | `dotnet-backend.md` requires happy path, validation failure and 401 per endpoint; these tasks omit 401 and/or 400 in Acceptance (T5.03, T5.06, T7.03: 401; T5.04, T6.03…T6.08, T7.05: 401 and 400; T5.05: 400). | One blanket Acceptance line for G5–G7 ("each endpoint: happy path, 400 where it takes input, 401"), or add per task. |
| TA-07 | blocker | `project-manager` | T3.02, T3.04, T3.05, T3.06 | Order cannot be built or proven: T3.04 has no authenticated endpoint and no seeded user to probe; T3.05 creates `PlatformPasswordVerifier` before its port `IPasswordVerifier` (T3.06); T3.02's `FaultInjectionTests` has no throwing endpoint. | T3.04 depends on T3.05 (or proves through E02 in T3.06); move `IPasswordVerifier` to T3.05; T3.02 names the technique (a test-only `IStartupFilter` adding a throwing middleware innermost, `Development` only) or moves the test after T3.06. |
| TA-08 | blocker (design fixed) | `project-manager` | T9.20, T10.01 | Q-02 answered in the LLD (Security "Demo build and Playwright host"): `angular.json` `outputPath` into `wwwroot`; SPA built before the Release API build; Playwright `webServer`/`globalSetup` commands. T9.20's `Start-Job … Start-Sleep 8` also never stops the host. | T9.20 Files: `angular.json`; Proof: build SPA, `dotnet build -c Release`, `reseed`, `Start-Process -PassThru` the host, poll `http://localhost:5080/` until 200 (time-boxed), check the CSP header on `/claims/UK-MOT-000123`, `Stop-Process`. T10.01 Files add `e2e/smoke.spec.ts` and the config per the LLD. |
| TA-09 | blocker | `project-manager` | T3.09 Proof (:395) | The proof is build-only, so "fingerprint stable under key reordering" is never checked. LLD (Q-07): pure Application classes are unit-tested in the integration-test project under `Unit/`, without the database fixture. | Add `IntegrationTests/Unit/RequestFingerprintTests.cs`; Proof `dotnet test … --filter "FullyQualifiedName~Unit.RequestFingerprint"`. |
| TA-10 | minor | `project-manager` | T3.08, T8.01, T8.08 | Missing dependencies: `LetterWriter` needs `IBusinessDefaults` (T3.01); T8.01 and T8.08 need every endpoint (today only the "lowest-numbered first" rule saves them). | T3.08 depends on T3.01; T8.01 and T8.08 depend on T5.04…T5.07 and T7.04 explicitly. |
| TA-11 | minor | `project-manager` | T0.07, T1.06, T1.07, T4.01, T4.02, T11.02 | Proofs to tighten: psql calls prompt for a password (non-interactive run needs `PGPASSWORD` from the shell or a `pgpass.conf`, never committed); T1.07 should print and compare the expected trigger count from the migration plan; T11.02's unchecked-task count includes the optional T8.10. | State the expected values and the non-interactive password source; exclude optional tasks from the T11.02 count. |
| TA-12 | minor | `project-manager` | T0.10, T0.11 | `dotnet list package --vulnerable --include-transitive` exits 0 even when it finds vulnerabilities, so as written it never gates. `check-no-raw-html.mjs` exists from T0.10 but joins CI only later. | Gate on output (fail if it contains "has the following vulnerable packages"), locally and in CI; add `check-no-raw-html.mjs` to CI step 11 in T0.11. |
| TA-13 | minor | `project-manager` | T1.01, T1.05, T5.07, T10.01 | `MessageDirection` and `DocumentType` are needed by the T1.01 entity shapes but created in T2.15/T2.16; T1.05 lacks "every column, check and index exactly" (T1.04 has it); T5.07 mentions "(or detail query class…)", which the design does not have; T10.01 Files omit `e2e/smoke.spec.ts`. | Move the two enums earlier (or make T1.01 depend on them); align T1.05; remove the T5.07 aside; add the spec file. |
| TA-14 | minor | `project-manager` | several | New LLD items from 2026-12-15 need a home: E12 `order=newest\|oldest` + `cursor` (history task and its Angular store); S1 dashboard records (TS1.01, now no design work); D2 `reseed --dataset d2` / `StressSeeder` (T8.10, now unblocked); `From(...)` mapping of read records to wire DTOs (G5 tasks); contract-check alias map (T9.01); `%LOCALAPPDATA%` expansion of `Documents:RootPath` (the LLD-7 storage task); E38/E40 field order (T7.03…T7.05, Angular upload). | Add to the named tasks' Design/Acceptance. |
| TA-15 | minor | `project-manager` | G3 | No task names where the global 1 MB JSON request limit (`REQUEST_TOO_LARGE`) and the JSON options (camelCase, enums as strings) are set. | Put both in T3.02 or T3.03 with a test each. |
| TA-16 | minor | orchestrator (Q-05) | `.claude/skills/verify-sdd-slice/SKILL.md` | The skill runs the two `.mjs` checks from `scripts/` instead of `frontend/scripts/`, so the per-task gate skips or fails them. | Fix the paths when Q-05 is handled (not a `tasks.md` item). |

### Answers to "Questions for lead-engineer"

| ID | Answer | Design change |
|---|---|---|
| Q-01 | The fixture reads `ConnectionStrings:Workbench` from the app's sources, sets `Database = "protectyou_test"` with `NpgsqlConnectionStringBuilder` (idempotent in CI), asserts loopback host and the name, and passes it with `UseSetting`. No new key. | Security "Environments" step 4 |
| Q-02 | `angular.json` `outputPath` `{ base: "../backend/src/ProtectYou.Api/wwwroot", browser: "" }` (no copy); build the SPA, then `dotnet build -c Release` (static-assets manifest), then `reseed`, then run, all `--no-launch-profile` as `Demo`. Playwright `webServer` runs the API with `--no-build --no-launch-profile` and `ASPNETCORE_ENVIRONMENT=Demo`; `globalSetup` runs `reseed` the same way. | Security "Demo build and Playwright host" |
| Q-03 | Defined, not deferred (HLD-6.12 says D2 exists; NFR-12e is report-only): `reseed --dataset d2` → `DemoSeeder` then `StressSeeder` to 5,000 claims with about 50 events each, deterministic, through the aggregate methods, batches of 100; used only by the report-only performance run. T8.10 stays optional and is now unblocked. | Seed "Stress dataset D2"; LLD-1 tree |
| Q-04 | Already aligned: LLD-2.2 reads "… B Confirmed → still 500.00". Close it. | none |
| Q-07 | Confirmed: no Application test project (HLD-5.2). Pipeline, letter writer and audit factory are proven by integration tests; pure Application classes (`RequestFingerprint`) are unit-tested in the integration-test project under `Unit/` (TA-09). | Note after CP-9 |
| Q-08 | Yes; done. The S1 record shapes are now in the API DTO "Stretch" block (from FR-133…FR-138, `UsesPeriod` markers, per-currency tiles, reopen list). TS1.01 mirrors them; no design work is left in the task. | API DTOs |
| Q-09 | Confirmed: an inline grep, no script file (fix the command, TA-05). | none |
| Q-10 | Keep both lines; harmless. | none |
| Q-11 | Confirmed: `global.json` at the repository root; `setup-dotnet` uses `global-json-file: global.json`. | none |
| Q-05, Q-06, Q-12 | Orchestrator / product owner (Q-06 is moot: no `adr/` line, all ADRs tracked). See TA-16 for Q-05. | none |

## Audit response (project-manager)

Date: 2026-12-15. All findings below are applied in the task text above; the audit section is unchanged. Task IDs are stable except inside G3, where T3.04–T3.06 were reordered (TA-07).

| Finding | Change |
|---|---|
| TA-01 (pending `solution-architect`) | T0.02 and T0.03 assume the Api references `Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"`, and carry an explicit flag. T1.06 and T1.07 note that they rely on it. If the amendment is refused, those four tasks wait for the alternative. |
| TA-02 | T3.08 adds `SaveOutcome.cs` and the `EfUnitOfWork` translation, with `Persistence/EfUnitOfWorkTests.cs` and a real test proof. T3.10 says that CP-8 branches on `SaveOutcome` only and that the architecture test enforces this. |
| TA-03 | T1.08 describes the Q-01 fixture: it derives the connection from `ConnectionStrings:Workbench`, uses `NpgsqlConnectionStringBuilder`, guards on loopback and `protectyou_test`, and passes it with `UseSetting`. The Proof conventions say no extra key is needed. |
| TA-04 | The Proof conventions require `--no-launch-profile` and an explicit `ASPNETCORE_ENVIRONMENT` on every `dotnet run`. T0.05 forbids `Properties/launchSettings.json` and its proof checks for it. T1.08, T3.04, T4.01, T4.02, T9.20 and T10.01 now follow the rule. |
| TA-05 | The T0.10 raw-SQL check now uses `Get-ChildItem backend -Recurse -Filter *.cs \| Select-String …`. The T0.11 CI step uses a recursive `grep -rnE --include='*.cs'`. |
| TA-06 | A new how-to-use rule says every endpoint task tests the happy path, 400 where there is input, 401, and 403 where a role applies. These cases are listed in the acceptance of T3.05, T3.07, T5.03–T5.07, T6.01–T6.08, T7.03 and T7.05. |
| TA-07 | G3 is reordered so that each task builds and proves on its own. **T3.04** covers the users and reference seed, `reseed`, and `IPasswordVerifier`/`PlatformPasswordVerifier` (the port now comes before its adapter). **T3.05** covers bearer auth, `OnChallenge`, the fallback policy, the token issuer, the current actor, and E01/E02; every 401 variant is proven through E02. **T3.06** covers the role policies and the 403 handler, proven through probe endpoints. Fault injection uses a test-only `ProbeWorkbenchFactory` (an `IStartupFilter`, `Development` only), defined in T3.02. The dependencies, the US traceability rows (US-01…US-04, US-63, US-64) and the critical path (`T3.04 → T4.01`) are updated. |
| TA-08 | T9.20 is rewritten to follow Q-02. It sets `angular.json` `outputPath` and builds in order: SPA build, Release API build, `reseed`, then `Start-Process -PassThru`. It polls `/` for up to 60 s, checks the CSP on `/claims/UK-MOT-000123`, and calls `Stop-Process` in `finally`. T10.01 has the exact `webServer` and `globalSetup` and adds `e2e/smoke.spec.ts`. Every Playwright proof now runs the two builds first. |
| TA-09 | T3.09 adds `IntegrationTests/Unit/RequestFingerprintTests.cs` (no database). Its proof is `--filter "FullyQualifiedName~Unit.RequestFingerprint"`. |
| TA-10 | T3.08 now depends on T3.01. T8.01 and T8.08 now depend on T5.04–T5.07, T6.08, T7.04 and T7.05. |
| TA-11 | Every `psql` proof uses `-w`. The password comes from `%APPDATA%\postgresql\pgpass.conf` (created in T0.07, outside the repository) or from a session `$env:PGPASSWORD`, never from a committed file. T1.06 asserts 17 tables. T1.07 asserts exactly 11 row triggers in the four schemas. T11.02 counts `'^- \[ \] Task T\d+\.\d+:'`, so optional T8.10 and the `TS*` tasks are excluded. |
| TA-12 | The vulnerable-package gate now parses the output and fails on "has the following vulnerable packages". This applies to the Proof conventions, the T0.10 proof and T0.11 CI step 12. CI step 11 runs `check-no-raw-html.mjs` from T0.11, and T9.01 adds `check-api-models.mjs`. |
| TA-13 | T1.01 creates every enum before its first use: `DocumentType`, `DetectedFileKind`, `MessageDirection`, `RecipientType`, `LetterTemplateKey`, `RiskObjectKind`, `RepairerType`, `VendorType` and `AuditEventType`. T2.15 and T2.16 no longer create them. T1.05 requires "every column, check and index exactly". The T5.07 aside is removed. T10.01 lists `e2e/smoke.spec.ts`. |
| TA-14 | New LLD items now have homes. **E12 order/cursor:** T5.06 (backend) and T9.12 (UI). **D2 `StressSeeder`:** T8.10, which is unblocked and adds `reseed --dataset d2` and `Seeding/StressDatasetTests.cs`. **S1 `DashboardDto`:** TS1.01 mirrors the design block, and its Q-08 dependency is removed. **`Unit/` tests:** T3.02, T3.09, T7.03. **`From(...)` mapping:** a how-to-use rule, plus T3.07 and G5. **Contract-check alias map:** T9.01. **`%LOCALAPPDATA%` expansion:** T3.01 and T7.02. **E38/E40 field order:** T7.03, T7.05, T9.18. New rows are added to the LLD-10 carry table. |
| TA-15 | T3.02 sets the JSON options (camelCase, `JsonStringEnumConverter`) and Kestrel's 1 MB `MaxRequestBodySize` → 413 `REQUEST_TOO_LARGE`. Each is tested in `Errors/JsonOptionsTests.cs` and `Errors/RequestSizeTests.cs`. |
| TA-16 | No change needed (the orchestrator fixed `/verify-sdd-slice`). The Proof conventions line no longer cites Q-05. |
| Questions Q-01…Q-12 | A status note under "Questions for lead-engineer" marks them as answered in the audit. The table is kept as the record. |
| SAR-4-01 (`EfUnitOfWork`) | T3.08: on every non-`Saved` outcome the unit of work rolls back and calls `ChangeTracker.Clear()`. A 23505 on `ux_audit_claim_version` or `ux_payments_number` maps to `ConcurrencyConflict`. The acceptance tests each mapping and asserts an empty tracker plus committed-only state afterwards. |
| SAR-4-01 (RACE-PARALLEL) | T3.10: the non-`Saved` path runs after the tracker clear, and the task points to RACE-PARALLEL. T6.05 (`ParallelPaymentTests.cs`) uses a `Barrier` with two cases: (a) two different payment requests, and (b) the same key twice, each run 20 times. The loser gets 412 naming the winner or a committed-state replay, never 500. Afterwards there is one new version, one audit event per version, and no orphan payment. T6.05 now depends on T3.08. The appends T7.03 (E40) and T7.05 (E38/E39) add a same-key parallel case: the loser deletes its files and replays after the tracker clear. T7.04 is a read (E16), so nothing changes there. |
| SAR-4-02 (History) | T5.06: the cursor is `{order}\|{occurredAt}\|{sequence}`, and a cursor from the other order returns 400 `VALIDATION_FAILED`. T9.12: the button reads "Show older" in newest order and "Show newer" in oldest order, and switching the order reloads from the first page with no cursor. |
| SAR-4-03 (contract check) | T9.01: the check fails on any unpaired schema, except a named exclusion list kept in the script. |
| D2 traits | T8.10: the D2 sanity test carries `Category=Performance` and `Dataset=D2`, so the `Category!=Performance` filter in CI and `/verify-sdd-slice` excludes it. |
| TB-01 | T5.03 now depends on T3.07 as well, so bearer auth and the role policies (T3.05, T3.06) come before the list endpoints. T5.04 and T5.05 inherit this through T5.03. |
| TB-02 | The T8.09 proof filters `"Category=Performance&Dataset!=D2"`, and its acceptance says the D2 tests are excluded. |
| TB-03 | T8.10 adds `Infrastructure/StressDatabaseFixture.cs`, which runs `reseed --dataset d2` once and never reseeds D1 between its classes. It also adds `Performance/StressPerformanceTests.cs` with the NFR-12e measurements: reads and commands, plus the dashboard once TS1 exists. These are report-only (p95/p99 to the test output, no assertion) and tagged `Category=Performance` and `Dataset=D2`. The proof filter `Category=Performance&Dataset=D2` now runs both the sanity test and the measurements. |
| TB-04 | TA-01 is decided (HLD-8.2 / HLD-5.3). The T0.02 flag is now a plain design reference with no contingency. T0.02, T0.03, T1.06 and T1.07 cite HLD-8.2 / HLD-5.3. The Inputs line now reads "LLD revision 6 with SAR-3-06, the Q-answers and SAR-4-01…04". The "TA-01 (pending …)" row above is kept as the record of the first response. |
| TB-05 | T3.02 acceptance: the throwing probe's 500 comes from the app's `GlobalExceptionHandler` through the real pipeline, with the same shape as any 500, so the probes sit behind the app's exception handler, authentication and authorization. T3.06 acceptance: both 403 bodies come from `ProblemAuthorizationResultHandler` through the app's real pipeline. |

---

## Re-audit (lead-engineer)

**Date:** 2026-12-15. **Audited:** `tasks.md` after "Audit response (project-manager)", against `design.md` (LLD revision 6 with the Q-answers and SAR-4 fixes; SAR-4 APPROVED by the `software-architect`) and HLD-8.2 / HLD-5.3 as amended for TA-01. Each TA fix was checked in the task text itself, not only in the response table; then the changed areas were checked for regressions (G3 order and dependencies, proofs on Windows / PowerShell 7).

### Closure

| Finding | Closed? | Checked in the task text |
|---|---|---|
| TA-01 | **Closed** | T0.02, T0.03, T1.06, T1.07 rely on the Api's `Microsoft.EntityFrameworkCore.Design` (`PrivateAssets="all"`), now decided in HLD-8.2 / HLD-5.3. Only the "pending" wording is stale (TB-04). |
| TA-02 | **Closed** | T3.08 adds `SaveOutcome.cs`, the `EfUnitOfWork` translation and `Persistence/EfUnitOfWorkTests.cs` with a real test proof; T3.10 branches on `SaveOutcome` only, enforced by the architecture test. |
| TA-03 | **Closed** | T1.08 and the Proof conventions describe the Q-01 fixture exactly as the LLD (builder, loopback and name guard, `UseSetting`, no extra key). |
| TA-04 | **Closed** | Proof conventions require `--no-launch-profile` plus an explicit environment; T0.05 forbids `launchSettings.json` and its proof checks it; T3.04, T4.01, T4.02, T9.20, T10.01 comply. |
| TA-05 | **Closed** | T0.10 uses `Get-ChildItem backend -Recurse -Filter *.cs \| Select-String …` (valid PowerShell); T0.11 uses a recursive `grep -rnE --include='*.cs'`. |
| TA-06 | **Closed** | New "Endpoint tests" rule (happy path, 400 where input, 401, 403 where a role applies), listed in T3.05, T3.07, T5.03…T5.07, T6.01…T6.08, T7.03, T7.05. |
| TA-07 | **Closed** | G3 order builds and proves on its own: T3.04 seeds users and owns `IPasswordVerifier` before `PlatformPasswordVerifier`; T3.05 proves every 401 variant through E02; T3.06 proves 403 through probes; T3.07 depends on T3.06; T4.01 depends on T3.04. See TB-05 for one precision on the probes. |
| TA-08 | **Closed** | T9.20 follows Q-02 (`outputPath`, SPA build, Release API build, `reseed`, `Start-Process -PassThru`, 60 s poll, CSP check on the deep link, `Stop-Process` in `finally`, including the `ProtectYou.Api.exe` child that `dotnet run` starts). T10.01 has the exact `webServer` (Playwright merges `env` with the parent environment, so user-secrets still resolve) and `globalSetup`, and lists `e2e/smoke.spec.ts`; every Playwright proof runs both builds first. |
| TA-09 | **Closed** | T3.09 proof runs `Unit.RequestFingerprint` (no database). |
| TA-10 | **Closed** | T3.08 → T3.01; T8.01 and T8.08 depend on every endpoint task. A similar gap remains in G5 (TB-01). |
| TA-11 | **Closed** | Every `psql` uses `-w` with `%APPDATA%\postgresql\pgpass.conf` (T0.07) or a session `$env:PGPASSWORD`; T1.06 asserts 17 tables; T11.02 counts only MVP tasks. **T1.07's count of 11 is correct** against the LLD "Append-only enforcement": `reject_change` on 8 tables (`reserve_movements`, `payment_state_changes`, `file_notes`, `documents`, `messages`, `message_attachments`, `letters`, `audit_events`) + `payments_guard` + `claims_no_delete` + `claimants` = 11, all in the four schemas `claims`, `documents`, `communications`, `audit` the query filters on; `not tgisinternal` excludes FK triggers. |
| TA-12 | **Closed** | The vulnerable-package gate parses the output in the conventions, T0.10 and CI step 12; `check-no-raw-html.mjs` is in CI step 11 from T0.11; `check-api-models.mjs` joins in T9.01. |
| TA-13 | **Closed** | T1.01 creates every enum before first use; T2.15/T2.16 no longer do; T1.05 requires exact columns, checks and indexes; T5.07 aside removed; T10.01 lists the smoke spec. |
| TA-14 | **Closed** | E12 order/cursor in T5.06 (cursor `{order}\|{occurredAt}\|{sequence}`, mismatch 400) and T9.12 ("Show older" / "Show newer", reload from the first page); D2 in T8.10; dashboard records in TS1.01; `Unit/` tests; `From(...)` rule; contract-check alias map and the unpaired-schema rule in T9.01; `%LOCALAPPDATA%` expansion in T3.01 and T7.02; E38/E40 field order in T7.03, T7.05, T9.18. |
| TA-15 | **Closed** | T3.02 sets JSON options and the 1 MB limit, each with a test. |
| TA-16 | **Closed** | Skill paths fixed by the orchestrator. |
| SAR-4-01 | **Closed** | T3.08 tracker clear and the two extra 23505 mappings, tested; T6.05 RACE-PARALLEL exactly as SQ-08 (both cases, 20 runs, never 500, invariants afterwards), depends on T3.08; same-key parallel cases in T7.03 and T7.05. |
| SAR-4-02, SAR-4-03, SAR-4-04 | **Closed** | T5.06 / T9.12; T9.01; T8.10 traits. |

### New findings (minor; none blocks an MVP task)

| ID | Where | Finding | Required change |
|---|---|---|---|
| TB-01 | T5.03 (and through it T5.04, T5.05) | The list endpoints need bearer auth and the role policies (T3.05, T3.06), but T5.03 depends only on T5.01, whose chain does not reach them. Today only the "lowest-numbered first" rule (T5.02 → T3.07) saves the order. | T5.03 depends on T3.07 as well. |
| TB-02 | T8.09 Proof (`--filter "Category=Performance"`) | Since SAR-4-04, the D2 sanity test also carries `Category=Performance`; re-running the T8.09 proof after T8.10 (or in Phase 4) would run it against the D1 seed and fail (it expects 5,000 claims). | T8.09 filters `"Category=Performance&Dataset!=D2"`. |
| TB-03 | T8.10 | The proof runs only the D2 sanity test, so "figures recorded for the README" (NFR-12e) is never produced. The default fixture reseeds D1 between test classes, which would also wipe D2. | T8.10 Files add a D2 fixture that reseeds with `--dataset d2` once, and the NFR-12e read/command/dashboard measurements as `Dataset=D2` report-only tests (no assertion, results written to the test output); the proof filter stays `Category=Performance&Dataset=D2`. |
| TB-04 | T0.02 "Flag (TA-01, pending …)", T1.06, T1.07, the file's Inputs line | The TA-01 flag still says "pending" with a contingency; it is decided (HLD-8.2 / HLD-5.3). The Inputs line still reads "LLD revision 6 with SAR-3-06". | Reword the flag as a plain design reference and drop the contingency; Inputs: "LLD revision 6 with SAR-3-06, the Q-answers and SAR-4-01…04". |
| TB-05 | T3.02 `ProbeWorkbenchFactory`, T3.06 | The probes run in "a small probe pipeline with its own routing, authentication and authorization". If that branch sits in front of the app's pipeline, the throwing probe bypasses `GlobalExceptionHandler` and the role probes bypass the app's 403 handler, so the tests would prove the probe set-up, not the app. | Acceptance: the throwing probe's 500 is produced by the app's `GlobalExceptionHandler` (same `type`, `code` `INTERNAL_ERROR` and `traceId` shape as any 500), and the role probes' 403 bodies come from `ProblemAuthorizationResultHandler`; the implementer places the probes behind the app's exception handler, authentication and authorization to meet it. |

### Windows runnability

Every proof was read as PowerShell 7 from the repository root: valid cmdlets and parameters, no Unix-only commands outside the CI YAML, `psql` non-interactive, `dotnet run` always with `--no-launch-profile` and an explicit environment, the Demo host started and stopped deterministically. No proof writes a secret.

### Verdict: PASS

All of TA-01…TA-16 and the SAR-4 impacts are closed in the task text, and no regression blocks an MVP task. TB-01…TB-05 are minor. The `project-manager` should apply them before the Phase 2 gate, and the `lead-engineer` then checks closure in the text; no further full audit is needed. `tasks.md` is ready for the product owner's Phase 2 approval together with `design.md` once TB-01…TB-05 are applied.

---

## Re-audit closure (lead-engineer)

**Date:** 2026-12-15. Text check of TB-01…TB-05 only, in the task text (not only the response rows).

| TB | Closed? | Note |
|---|---|---|
| TB-01 | Yes | T5.03 depends on T5.01 and T3.07 (auth and role policies through T3.05, T3.06); T5.04 and T5.05 inherit it through T5.03. |
| TB-02 | Yes | T8.09 proof filters `"Category=Performance&Dataset!=D2"`, and its acceptance excludes the D2 tests. |
| TB-03 | Yes | T8.10 adds `StressDatabaseFixture.cs` (reseeds `--dataset d2` once, never D1 between its classes) and `StressPerformanceTests.cs` (NFR-12e reads, commands and, once TS1 exists, the dashboard; report-only p95/p99 to the test output); both carry `Category=Performance` and `Dataset=D2`, so the T8.10 proof runs them and CI, `/verify-sdd-slice` and T8.09 exclude them. |
| TB-04 | Yes | T0.02 now has a plain "Design reference (TA-01, decided)" citing HLD-8.2 / HLD-5.3 with no contingency; the Inputs line names the Q-answers and SAR-4-01…04. The "TA-01 (pending …)" row in the first audit response is kept as history, which is fine. |
| TB-05 | Yes | T3.02 acceptance: the throwing probe's 500 comes from the app's `GlobalExceptionHandler` through the real pipeline, same shape as any 500, probes behind the exception handler, authentication and authorization. T3.06 acceptance: both 403 bodies come from `ProblemAuthorizationResultHandler` through the real pipeline. |

**Final verdict: PASS.** All audit findings (TA-01…TA-16, SAR-4 impacts, TB-01…TB-05) are closed. From the `lead-engineer`'s side, `tasks.md` is ready for the product owner's Phase 2 approval together with `design.md`.
