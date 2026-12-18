# Changelog

All notable changes to ProtectYou Claims Workbench. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- Solution with four layers (Domain, Application, Infrastructure, Api) and two test projects; central package pins and analyzers as build errors; architecture boundary tests.
- Angular 22 workspace with exact pins, vendored fonts, production size budgets, deny-list, raw-HTML, literal-text, message-key and API-model check scripts, and a GitHub Actions workflow with a PostgreSQL service container.
- PostgreSQL schema through migrations `0001_InitialSchema` and `0002_AppendOnlyTriggers`; host verb `migrate`.
- Domain rules: money, claim lifecycle, reserves, payments with excess, close and reopen, take over, needs-attention flags, letters, audit summaries and document rules.
- API host: environment allow-list (`Development`, `Demo`), loopback-only binding and host filtering, fail-fast configuration, business-defaults configuration seam, resource-file text with supported-language check, RFC 9457 `ProblemDetails` error model, request-size limit, security headers and CSP, request log, idempotency store and header binders.
- Sign-in (`POST /api/auth/sign-in`, `GET /api/me`) with opaque bearer tokens, and role policies for `Adjuster` and `Manager`.
- 40 API endpoints: reference data, caseload lists (mine, unassigned, all open, open summary, closed), claim reads (summary, history, reserve movements, payments, letters, messages, notes, documents), claim commands (pick up, ask for and receive information, follow-up date, approve, back to assessment, reserves, payments, close, reopen, take over), file notes, document upload and download, and outbound and inbound messages. Commands take `Idempotency-Key` and `If-Match`.
- Rate limiting (per-person token buckets for sign-in, commands, reads, unknown routes and uploads, plus a global limit) answering 429 `RATE_LIMITED` with `Retry-After`, and request timeouts answering `REQUEST_TIMEOUT` (H54, ADR-0016). Limits are set in `RateLimiting` and `RequestTimeouts` in `appsettings.json`.
- Seeded users `adjuster.a`, `adjuster.b` and `manager`, seed-if-empty, host verb `reseed`, and the full demo claim seed (parts 1 and 2).
- Angular app: theme, money and date formatting, session guards, shell and sign-in, caseload lists, All open claims and exposure summary, claim page sections, the status, close, reopen, take over, reserve, payment, note, document and message dialogs.
- Demo build: the API serves the production SPA from `wwwroot` on `http://localhost:5080` under the `Demo` environment.
- Playwright end-to-end specs (local only) with axe accessibility checks, CSP checks and front-end timing checks.
- `README.md`, `docs/claims-workbench.md` (API usage guide) and `docs/walkthrough.md` (45-minute script with stakeholder role-play).
- S1 Manager dashboard: `GET /api/dashboard` (E41), the Manager Dashboard tab, ageing buckets (`AgeingBuckets`) and per-currency totals (LD-33).
- S2 payment approval: `GET /api/approvals`, `POST /api/approvals/{claimNumber}/{paymentNumber}/approve` and `/reject` (E42 to E44), per-currency `ApprovalThresholds`, `Authorised` and `Rejected` payment states, migration `0004_S2_PaymentApproval`, the Manager approval queue and decision dialogs, seed claims UK-MOT-000193 and UK-MOT-000194.
- S3 claimant email (simulated): `POST /api/claims/{claimNumber}/claimant-emails` (E45), a "Claimant emails" thread and message subject on E17, migration `0005_S3_ClaimantEmail`.
- S4 India motor surveyor advisory: `surveyorAdvisory` on the claim summary, an advisory chip in the claim header, `InMotorSurveyorThreshold` configuration.
- T8.10 stress dataset D2: `reseed --dataset d2` and report-only performance tests (p95 and p99 to test output, no timing assertion).
- Test: a 429 on sign-in writes no sign-in log events (F1).

### Changed

- Repository layout: src/backend, src/frontend, tests/backend, tests/e2e; `Directory.Build.props`, `Directory.Packages.props` and the `dotnet-ef` tool manifest (`.config/dotnet-tools.json`) moved to the repository root. Paths only; no behaviour change.
- ADR-0001 to ADR-0015 are Accepted (design gate passed); ADR-0016 was already Accepted.
- ADR-0016 accepted: rate limiting, request timeouts, global exception handling, logging and cancellation (H54). Rate limiting is built, reversing the earlier "declared, not built" gap in part.
- README, API guide and walkthrough updated for the stretch features; "stretch not built" wording removed.
- All user-displayed text moved to resource files (H52, ADR-0015).

### Fixed

- Review-driven fixes merged before the first release: command proof failures (reserves, payments, close, reopen, take over), deadlock mapping, OpenAPI success metadata, fallback limits and the log scan.
