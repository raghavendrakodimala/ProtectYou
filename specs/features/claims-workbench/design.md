# Claims Workbench: Design

> Status: **APPROVED by the product owner at the Phase 2 gate (2026-12-16).** HLD signed off; LLD revision 6 APPROVED by `software-architect` (rounds 1–3 and final delta); business-fit SIGNED_OFF; security review APPROVED. Process: Phase 2, after `requirements.md` is approved: High-Level Design by `solution-architect`; Low-Level Design by `lead-engineer`, reviewed by `software-architect` until approved; business-fit sign-off by `solution-architect`. Inputs: `requirements.md`, `specs/00-domain-rules.md`, `specs/00-system-design-notes.md`.

## High-Level Design (solution-architect)

> **Owner:** `solution-architect`. **Status:** Proposed, revision 1 (2026-12-15), for the Phase 2 gate. **Binding on** the Low-Level Design below: the `lead-engineer` designs *inside* this section and raises any needed change with the `solution-architect`; the `software-architect` checks conformance.
> **Inputs:** `requirements.md` (approved: E01–E22, FR-01…FR-145, US-01…US-69, NFR-01…NFR-19 with NFR-12a…l), `specs/00-domain-rules.md` (DOM-01…DOM-107, H1–H45), `specs/00-system-design-notes.md` ([SDN]), `.claude/rules/*.md`.
> **Decisions of record:** ADRs in [`docs/adr/`](../../../docs/adr/) (index at the end of this section).
> **Bounded contexts:** taken from the insurance SME's recorded view (DOM-60, [SDN] §1.13) without change.

### HLD-1 Goals, constraints and quality attributes

#### HLD-1.1 What the architecture must achieve

The workbench is one place where an adjuster works a claim from pick-up to close, and where the Claims Manager sees the book read-only (G1–G7). The architecture exists to protect four business promises: **money never leaks** (G4), **every change is attributable and permanent** (G5), **no one silently overwrites a colleague** (G6), and **market rules can change without breaking the rest** (H21). Everything else is kept as small as a local demo allows (H31).

#### HLD-1.2 Constraints (fixed, not chosen)

| # | Constraint | Source |
|---|---|---|
| K1 | Backend .NET 11 (SDK 11.0.101, `net11.0`, nullable on); frontend Angular (CLI 22.x, Node 26.x); database PostgreSQL 18, already running locally as a Windows service. | C1, H15, H16, env |
| K2 | Runs on one Windows machine; no Docker, no cloud services, no deployment pipeline. | C2, B7, NFR-16 |
| K3 | EF Core provider Npgsql 11.0.0. The global `dotnet-ef` is 10.x, so a **local tool manifest** pins `dotnet-ef` 11.x in the repo. | env |
| K4 | No AI SDKs (LangChain, Semantic Kernel, Microsoft.Extensions.AI, OpenAI) anywhere in `backend/` or `frontend/`. | NFR-17, [SDD] |
| K5 | No package, API field or column beyond what `design.md` names (the dependency envelope is in HLD-8.2). | [SDD] |
| K6 | Build budget about 8–9.5 h for MVP, tests, README and journal; stretches after the MVP, in order. | H31, C5, C6 |
| K7 | Demo login only (seeded accounts, shared dummy password); English only. | H24, C3, C7 |
| K8 | Per-endpoint integration tests: happy path, validation failure, unauthorized (401) and forbidden (403). | `.claude/rules/dotnet-backend.md`, H17, DOM-64 |

#### HLD-1.3 Quality attributes, in priority order

| Rank | Quality attribute | NFRs | Why it ranks here |
|---|---|---|---|
| 1 | **Correctness of money and state** (no double payment, no lost update, all-or-nothing) | NFR-05, 06, 07, 08 | A double payment or an overpaid reserve is the most expensive failure (DOM-11, R8, R2). |
| 2 | **Auditability** | NFR-09 | Every walkthrough question "who did what, when, why" is answered from the history (DOM-39). |
| 3 | **Modifiability of business rules per market** | NFR-15, H21 | Thresholds, currencies and per-market exclusions change; the rest must not break. |
| 4 | **Access control and privacy** (demo grade) | NFR-10, 11 | Actor cannot be forged (R13); personal data never leaks into logs or audit text (R14). |
| 5 | **Testability** | NFR-14 | Flags and deadlines depend on "now"; rules must be provable with a fixed clock. |
| 6 | **Performance and freshness** | NFR-04, NFR-12a…l | Targets are modest for one user on a laptop; the risk is N+1 queries and over-fetching, not scale. |
| 7 | **Accessibility and usability** | NFR-01, 02, 03, 18 | WCAG 2.1 AA; consistent refusal messages. |
| 8 | **Build simplicity** | H31 | Every structural element must pay for itself in a 8–9.5 h build. |

#### HLD-1.4 Key architectural drivers

| ID | Driver | Architectural answer (section) |
|---|---|---|
| AD-1 | Money guards must hold under double-clicks, retries and two windows (DOM-11, 49, 50, 72). | Claim row is the single serialization point; optimistic version plus idempotency key checked first; one short transaction per command (HLD-6.3, ADR-0003). |
| AD-2 | One action = one permanent record, written with the change or not at all (DOM-39, 41, 75, 78). | Audit event and letter written in the command's transaction; append-only enforced in code and in the database (HLD-6.4, ADR-0004). |
| AD-3 | Business rules isolated so market rules change safely (H21, H20). | Light DDD: a framework-free Domain project; per-market values through one configuration seam; no rules engine (HLD-5, HLD-6.6, ADR-0001, ADR-0012). |
| AD-4 | Flags always true at the moment of display (DOM-36, NFR-04). | Flags computed on read from one domain definition, evaluated in the database query (HLD-6.8, ADR-0006). |
| AD-5 | Actor only from the sign-in; Manager read-only enforced on the server (DOM-40, 63, 64). | Bearer token, role policies plus domain guards, no actor fields in any request (HLD-6.1, ADR-0002). |
| AD-6 | Evidence filed completely or not at all, never deleted (DOM-26, 28). | Local disk behind a storage port; file invisible until its metadata row commits; orphan sweep (HLD-6.10, ADR-0005). |
| AD-7 | Exact money in five currencies, never added across currencies, Indian grouping for INR (DOM-14, 16, 17, 100). | `Money` value object with ISO currency and table-driven minor units; decimal end to end; amounts as strings on the wire (HLD-6.7, ADR-0011). |
| AD-8 | Runs locally with documented steps, small budget (B7, H31). | Modular monolith, one API process, one database, one origin (HLD-4, ADR-0001, ADR-0013). |

### HLD-2 System context (C4 level 1)

The bank, the mail service and the repairer network do not exist as outside systems in the MVP: they are **simulated inside the workbench** (DOM-32, DOM-70, DOM-75). They are drawn as dashed boxes so the walkthrough can show where a real integration would plug in.

```mermaid
flowchart TB
    adj["<b>Adjuster</b><br/>[Person, at least two]<br/>Triage, reserves, decisions,<br/>payments, closure"]
    mgr["<b>Claims Manager</b><br/>[Person, one]<br/>Read-only oversight.<br/>Stretch 2: approves or rejects large payments"]

    wb["<b>ProtectYou Claims Workbench</b><br/>[Software system, local]<br/>Caseload and flags, claim lifecycle, reserves,<br/>simulated payments with excess, documents,<br/>repairer messages, file notes, letters, audit trail"]

    bank["<b>Bank transfer simulator</b><br/>[Simulated, inside the workbench]<br/>Send gives Confirmed + SIM- reference,<br/>demo control gives Failed"]
    mail["<b>Email and letter simulator</b><br/>[Simulated, inside the workbench]<br/>Letters kept as records,<br/>status Sent (simulated), nothing leaves"]
    rep["<b>Partner repairers and vendors</b><br/>[Reference data, seeded]<br/>Replies logged by adjusters"]
    pol["<b>Policy administration</b><br/>[Not built, seeded reference data]<br/>Policies, policyholders, risk objects"]
    fs[("<b>Local file store</b><br/>[Windows folder]<br/>Document content")]
    party["<b>Claimant, repairer, vendor</b><br/>[Outside parties]<br/>Would receive letters and payments"]

    adj -->|"Signs in, works claims in a browser"| wb
    mgr -->|"Signs in, views book, history, dashboard"| wb
    wb -->|"Send / simulated rejection"| bank
    wb -->|"Approved, Declined, payment advice letters"| mail
    wb -->|"Message threads, payees (read)"| rep
    wb -->|"Policy terms (read only)"| pol
    wb -->|"Stores and streams evidence files"| fs
    mail -.->|"would deliver, not built (S20)"| party
    bank -.->|"would pay, not built (S5)"| party

    classDef person fill:#08427b,color:#fff,stroke:#052e56
    classDef system fill:#1168bd,color:#fff,stroke:#0b4884
    classDef sim fill:#f5f5f5,color:#333,stroke:#666,stroke-dasharray: 5 5
    classDef ext fill:#999,color:#fff,stroke:#666
    class adj,mgr person
    class wb system
    class bank,mail,rep,pol sim
    class fs,party ext
```

| Element | Kind | Scope | Notes |
|---|---|---|---|
| Adjuster | User | MVP | Individually identified; acts only on claims assigned to them, except pick up, take over, reopen and appends (DOM-52). |
| Claims Manager | User | MVP; Stretch 2 exception | Read-only; one action in Stretch 2 (approve or reject) (DOM-63, DOM-69). |
| Bank transfer simulator | Simulated party | MVP | Synchronous; a real bank would be asynchronous with a `Sent` state (README next) (ADR-0008). |
| Email and letter simulator | Simulated party | MVP | Letter = in-transaction record; no outbound adapter (ADR-0008). |
| Repairers and vendors | Reference data | MVP | Read only; inbound replies are logged by an adjuster (DOM-30–32). |
| Policy administration | Reference data | MVP | Policies never change in the workbench (DOM-19). |
| Local file store | Infrastructure | MVP | Behind a storage port (ADR-0005). |

### HLD-3 Containers and components (C4 levels 2–3)

#### HLD-3.1 Containers

```mermaid
flowchart LR
    user["Adjuster / Claims Manager<br/>[Person]"]
    subgraph machine["One Windows machine (localhost)"]
        spa["<b>Angular SPA</b><br/>[Angular 22, standalone, Signals,<br/>Angular Material]<br/>Screens, confirmation steps,<br/>formatting, no business arithmetic"]
        api["<b>Workbench API host</b><br/>[.NET 11, ASP.NET Core Minimal APIs, Kestrel]<br/>Commands and queries, auth,<br/>business rules (Domain), audit"]
        cli["<b>Host CLI verbs</b><br/>[same .NET binary]<br/>migrate, reseed (guarded, HLD-4)"]
        db[("<b>PostgreSQL 18</b><br/>[Windows service]<br/>Claims, reference data, audit,<br/>letters, document metadata")]
        files[("<b>Document store</b><br/>[local folder]<br/>File content by storage key")]
    end
    user -->|"Browser, plain HTTP on loopback (http://localhost)"| spa
    spa -->|"JSON over HTTP, /api/*, Bearer token,<br/>If-Match, Idempotency-Key"| api
    api -->|"EF Core 11 + Npgsql 11, TCP 5432"| db
    api -->|"Stream read/write via IDocumentStore"| files
    cli -->|"Migrations, seed"| db
```

The SPA and the API share **one origin** (dev proxy in development, the API serving the built SPA for the demo), so there is no CORS configuration and the bearer token never crosses origins (ADR-0013). *(Corrected 2026-12-15, SEC-17: the browser edge is plain HTTP on loopback, not HTTPS; HLD-4.)*

#### HLD-3.2 Components inside the API host, and dependency direction

Arrows point from the depending part to the part it depends on. **All source dependencies point inward to the Domain.** Infrastructure implements ports that the Application layer defines (dotted arrows).

```mermaid
flowchart TB
    subgraph API["ProtectYou.Api — presentation and composition root"]
        direction LR
        epId["Identity endpoints<br/>sign in, current user"]
        epClaims["Claims command endpoints<br/>lifecycle, assignment, follow-up,<br/>reserves, payments, file notes"]
        epDocs["Documents endpoints<br/>upload, list, download"]
        epComms["Communications endpoints<br/>repairer messages, letters"]
        epRead["Caseload and reporting endpoints<br/>lists, search, summary, history,<br/>all-open summary, dashboard (S1)"]
        epRef["Reference endpoints<br/>markets, repairers, vendors,<br/>business defaults (read)"]
        xc["Cross-cutting: auth policies, ProblemDetails mapping,<br/>If-Match / Idempotency-Key binding, OpenAPI, static SPA"]
    end

    subgraph APP["ProtectYou.Application — use cases and ports (plain C#)"]
        direction LR
        ucClaims["Claims use cases"]
        ucDocs["Documents use cases"]
        ucComms["Communications use cases"]
        ucId["Identity use cases"]
        qry["Query contracts<br/>(read models per screen)"]
        ports["Ports: claim store, unit of work,<br/>idempotency store, document store,<br/>reference data, current actor,<br/>business defaults, payment reference,<br/>password hasher, token issuer"]
    end

    subgraph DOM["ProtectYou.Domain — business rules (BCL only, no I/O)"]
        direction LR
        sk["Shared kernel<br/>Money, Currency, CostType, Market,<br/>Actor and Role, BusinessDate,<br/>DomainError catalogue"]
        dClaims["Claims core<br/>Claim aggregate: lifecycle, assignment,<br/>follow-up, reserve movements, payments,<br/>excess, coverage, allowed actions,<br/>needs-attention flag rules, file notes"]
        dPolicy["Policy reference<br/>PolicyTerms, policyholder,<br/>risk object (read only)"]
        dRep["Repairer network<br/>Repairer, Vendor (read only)"]
        dDocs["Documents<br/>document record, type list,<br/>file rules"]
        dComms["Communications<br/>repairer message, letter triggers,<br/>letter content rules"]
        dAudit["Audit<br/>AuditEvent (append only)"]
        dId["Identity<br/>User, Role"]
    end

    subgraph INF["ProtectYou.Infrastructure — adapters"]
        direction LR
        ef["EF Core DbContext (one),<br/>per-module schemas, migrations,<br/>append-only triggers"]
        rq["Read-side query services<br/>AsNoTracking projections,<br/>flag rules evaluated in SQL"]
        store["LocalDiskDocumentStore"]
        sec["Password hashing,<br/>bearer token issuing"]
        cfg["Business defaults loader<br/>(validated at start-up)"]
        sim["Bank transfer simulator<br/>(SIM- references)"]
        seed["Demo seeder, reseed verb"]
    end

    PG[("PostgreSQL 18")]
    FS[("Local folder")]

    API --> APP
    API --> DOM
    APP --> DOM
    INF --> APP
    INF --> DOM
    API -.->|"composition root only"| INF
    ef -.->|implements| ports
    rq -.->|implements| qry
    store -.->|implements| ports
    sec -.->|implements| ports
    cfg -.->|implements| ports
    sim -.->|implements| ports
    ef --> PG
    rq --> PG
    seed --> PG
    store --> FS
```

#### HLD-3.3 Modules (bounded contexts)

Each module is a **folder and namespace** in each layer project (for example `Domain/Claims`, `Application/Claims`, `Infrastructure/Claims`, `Api/Claims`), not a project of its own.

| Module | Kind | Responsibility | Owns (data) | May depend on | Epics served |
|---|---|---|---|---|---|
| **Claims** (core) | Core domain | Lifecycle and transitions, assignment and take over, follow-up date, reserve movements, payments with excess and the simulated transfer, coverage alert, allowed actions per person, flag and advisory rules, file notes, duplicate link. | Claim aggregate (claim, claimant, loss event, reserve movements, payments and their state history), file notes | Shared kernel; Policy and Repairer network (read-only terms and payees, by id) | E04, E05, E06 (cover), E07, E08, E10 (file notes), E12 (rules), E20 (S2), E22 (S4) |
| **Policy reference** | Supporting (reference) | Policy terms, policyholder, risk object. No write path. | Policies, policyholders, risk objects | Shared kernel | E06 |
| **Repairer network** | Supporting (reference) | Repairers and vendors per market. No write path. | Repairers, vendors | Shared kernel | E10 (recipients), E08 (payees) |
| **Documents** | Supporting | Evidence metadata, file rules (type, size, content sniffing), storage. | Document records; file content in the document store | Shared kernel; Claims (claim exists, by id) | E09 |
| **Communications** | Supporting | Repairer message threads; letters (simulated notifications) and their content rules; manual claimant email (S3). | Messages, letters | Shared kernel; Claims (domain events, by id); Repairer network | E10 (messages), E11, E21 (S3) |
| **Audit** | Generic (shared) | Append-only audit events; the claim history is built from them. | Audit events | Shared kernel | E14, E03 (history) |
| **Identity** | Generic | Seeded users, roles, sign-in, current actor. | Users | Shared kernel | E01 |
| **Caseload and reporting** (read side) | Query side | Lists, search, claim summary, history page, "All open claims" totals, closed list, dashboard (S1). Reads across module tables; writes nothing. | Nothing | Everything, read only | E02, E03, E13, E19 (S1) |
| **Shared kernel** | Shared | Money, currency table, cost type, market, business date, actor and role, domain error catalogue, business-default contracts. | Nothing | Nothing | E16, E17 (rules) |
| Demo seeding (Infrastructure only) | Tooling | Reference data and scenario claims relative to now; reseed. | — | Everything | E18 |

### HLD-4 Deployment (one Windows machine)

```mermaid
flowchart TB
    subgraph host["Windows 11 developer machine — everything bound to localhost"]
        subgraph browser["Chrome or Edge, current or previous major, one sessionStorage token per tab"]
            tab1["Tab / window 1<br/>Adjuster A"]
            tab2["Tab / window 2<br/>Adjuster B or Manager"]
        end
        subgraph dev["Development mode only"]
            ng["Angular dev server<br/>ng serve, node 26<br/>http://localhost:4200<br/>proxy /api -> :5080"]
        end
        subgraph apiproc["dotnet process: ProtectYou.Api (Kestrel)"]
            kestrel["http://localhost:5080<br/>/api/* JSON endpoints<br/>/ built SPA (demo mode)"]
        end
        subgraph pgsvc["Windows service: postgresql-x64-18"]
            pg[("localhost:5432<br/>db protectyou (demo)<br/>db protectyou_test (tests)")]
        end
        docs[("LOCALAPPDATA\ProtectYou\documents<br/>(configurable, outside OneDrive)")]
        cfgfiles["appsettings.json + BusinessDefaults section<br/>user-secrets: connection string"]
    end
    tab1 -->|"dev"| ng
    tab2 -->|"dev"| ng
    ng -->|"proxy"| kestrel
    tab1 -.->|"demo mode, same origin"| kestrel
    tab2 -.->|"demo mode, same origin"| kestrel
    kestrel -->|"Npgsql"| pg
    kestrel -->|"file streams"| docs
    cfgfiles -.-> kestrel
```

| Process | Port | Started by | Mode |
|---|---|---|---|
| PostgreSQL 18 (Windows service) | 5432 | Already running (service) | Always |
| ProtectYou.Api (Kestrel, Release for measurements) | 5080, loopback only | `dotnet run` on the API project | Always |
| Angular dev server with `/api` proxy | 4200 | `npm start` in `frontend/` | Development only |
| Built SPA | served by the API on 5080 | `ng build` output copied to the API's static web root | Demo walkthrough and performance runs (NFR-12i) |

**How it starts (high level; exact commands belong to the low-level design and README):**
1. Prerequisites: .NET SDK 11.0.101, Node 26, PostgreSQL 18 service running.
2. `dotnet tool restore` (local manifest pins `dotnet-ef` 11.x); store the connection string with `dotnet user-secrets` (never committed).
3. Apply migrations (`dotnet ef database update`, or the host's `migrate` verb). *(Amended 2026-12-15, SEC-22.)* The documented path is the host's **`migrate` verb**, run as `Development` or `Demo`. Plain `dotnet ef database update` runs `Program` as `Production` by default, so the environment guard refuses it. It works only with the environment set explicitly (`ASPNETCORE_ENVIRONMENT=Development`), which is what CI does through the job environment.
4. Seed: on start the host seeds an **empty** database; the dev-only `reseed` verb resets it to the starting state relative to now (run it just before a walkthrough).
5. Development: run the API and `npm start`; demo: `ng build`, then run the API alone and open `http://localhost:5080`.

Transport: plain HTTP on the loopback interface only (no external binding). This is a declared demo limitation; production uses TLS behind SSO (S1). HTTPS with the .NET development certificate stays possible without design change.

*(Reaffirmed 2026-12-15, SAR-1-04.)* The host adds **no HTTPS redirection and no HSTS** in any environment: the demo runs in Release, usually not as `Development`, and would be redirected to an unbound port, and HSTS would stick to `localhost` in the browser. Other response headers (`nosniff`, `no-store`, a content security policy if the LLD defines one) are unaffected; a CSP is an LLD decision, not an HLD-7 mechanism. *(Product owner decision 2026-12-15, SEC-OQ-2, [SDN] §7.)* The CSP's shape is now fixed: `style-src 'self' 'unsafe-inline'`, so that Angular and Material can inject their run-time styles; `script-src 'self'` stays strict; and the Angular build turns off critical-CSS inlining. A Playwright check fails on any CSP violation. This is a demo trade-off, declared in the README. The LLD records the exact header (LD-20).

*(Decided 2026-12-15, SA-Q3.)* **One PostgreSQL login role and one connection string** (user-secrets) serve the host, migrations, seed-if-empty, orphan sweep, idempotency cleanup and `reseed`. No migrator/app role split: the host seeds an empty database on start, and append-only is enforced by code plus triggers (HLD-6.4, HLD-9.7), which is enough for a local demo (HLD-9.18). Least-privilege roles are a production concern.

**Environments, binding and secrets** *(added 2026-12-15, SEC-01, SEC-02, SEC-16; security review Phase 2e)*

| | `Development` | `Demo` |
|---|---|---|
| Used for | `dotnet run` while building; integration tests (`WebApplicationFactory`, database `protectyou_test`) | Release build serving the built SPA: walkthrough, E2E and performance runs (`ASPNETCORE_ENVIRONMENT=Demo`) |
| Configuration sources | `appsettings.json`, `appsettings.Development.json`, user-secrets, environment variables | `appsettings.json`, user-secrets **loaded explicitly** (`AddUserSecrets<Program>(optional: true)`), environment variables (for example `ConnectionStrings__Workbench`) |
| `reseed` verb | Allowed | Allowed (the walkthrough needs it) |
| OpenAPI document (`MapOpenApi`) | Mapped (its authorization is an LLD decision, SEC-03) | Not mapped |
| Unhandled errors | 500 `ProblemDetails` with `traceId` only (HLD-6.2); no developer exception page | Same |

- **Allow-list of environments (SEC-02).** The host starts only as `Development` or `Demo`. Any other name, including `Production`, is refused at start-up with a clear message.
  - *(Clarified 2026-12-15, SEC-22, SAR-3-03.)* The guard reads the **resolved** environment name, `IHostEnvironment.EnvironmentName` (`builder.Environment`), never a raw variable.
  - That name is correct whichever source set it: `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, `--environment` or `WebApplicationFactory`.
- **Fail fast (SEC-02).** A missing connection string or demo password stops the host at start-up with a clear message, in the same validation step as `BusinessDefaults` (HLD-6.6). There is never a built-in default.
- **The demo password is public** (the demo credential rule in [SDN]). It is a documented, non-secret value, but it is supplied through the same sources as the connection string. No credential is ever placed in a committed `appsettings*.json`.
- **`reseed` guard (SEC-02).** Wherever this design says "dev only" for `reseed`, it means both of these must hold:
  1. the environment is `Development` or `Demo`;
  2. the connection string's host is `localhost`, `127.0.0.1` or `::1`.

  Integration-test set-up refuses to reseed any database except `protectyou_test`. `reseed` remains a CLI verb, never an HTTP endpoint (ADR-0013).
- **Loopback binding enforced (SEC-01).** The Kestrel endpoint is set in configuration to `http://localhost:5080`. At start-up the host checks every bound address and **refuses to start** if any address is not loopback. This catches `ASPNETCORE_URLS`, `--urls` and `launchSettings.json` overrides to `*` or `0.0.0.0`.
- **Host-header filtering (SEC-01).** `AllowedHosts` is `localhost;127.0.0.1;[::1]`. Any other `Host` gets 400, which blocks DNS rebinding from a web page open in the demo browser.
- **Angular dev server (SEC-01).** `ng serve` keeps its defaults: bound to localhost with its host check on. It is never run with `--host 0.0.0.0` or `--disable-host-check`.
- **Database login (SEC-16).** The one login role of SA-Q3 is a dedicated **non-superuser** role (for example `protectyou`: `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE`) that **owns** the `protectyou` and `protectyou_test` databases.
  - Ownership is enough for migrations, the append-only triggers, seed and `TRUNCATE`.
  - Because the role is not a superuser, it cannot set `session_replication_role` to bypass the triggers, and it cannot reach the machine's other databases.
  - The connection string never uses `postgres`.
  - The README covers the one-time set-up: an administrator creates the role and the two databases.
  - The README also has the presenter confirm that `pg_hba.conf` accepts only `127.0.0.1/32` and `::1/128` with `scram-sha-256`. The Windows installer often sets `listen_addresses='*'`, so this file is what actually limits network access.

**Continuous integration** *(added 2026-12-15, SEC-OQ-1, product owner decision in [SDN] §7; ADR-0014)*. This is a check, not a deployment. Nothing is published, and the application never runs outside the developer machine.
- **Platform.** One GitHub Actions workflow, `.github/workflows/ci.yml`, runs on push (and on pull requests).
- **Runner.** It runs on `ubuntu-latest`, because service containers need a Linux runner. The local machine stays Windows with no Docker (HLD-4 above).
- **PostgreSQL.** The workflow uses a PostgreSQL 18 service container mapped to `localhost:5432`. A set-up step creates the non-superuser role and `protectyou_test` (SEC-16).
  - Tests run as `Development`. The connection string is a workflow environment variable (`ConnectionStrings__Workbench`) with a throwaway password, not a repository secret.
  - The `reseed` guard holds as written: the host is `localhost` and the database is `protectyou_test`.
  - The document storage root points at the runner's temporary folder.
- **Scope.** The workflow runs: `dotnet build`, the Domain and integration tests (performance category excluded), `ng build`, front-end unit tests, the NuGet and npm vulnerability audits, and the AI-SDK deny-list check (HLD-8.2).
- **Not in CI.** Playwright E2E stays local, in Phase 4 and on demand. It needs the demo-mode host and browsers, which is disproportionate for a take-home.
- **Hardening.** `permissions: contents: read`; no repository secrets; only the actions on the allow-list in HLD-8.2, each pinned to a full commit SHA.
- **Local gate.** `/verify-sdd-slice` stays the per-task gate.

### HLD-5 Architecture style and layering

#### HLD-5.1 Decision

A **modular monolith with light domain-driven design** (H21, ADR-0001): one deployable API, **four layer projects** (Domain, Application, Infrastructure, Api) with the **bounded contexts as module folders** inside each, one PostgreSQL database with **one PostgreSQL schema per module**, one EF Core `DbContext`, one migration history.

**Why this and not the alternatives.**
- *Per-module projects* (Claims.Domain, Claims.Application, … about 28 projects) give the strongest boundaries but cost build time and ceremony a single-team, 8–9.5 h demo cannot afford.
- *A single project with vertical slices* is fastest to start, but nothing stops a slice from putting a money rule in an endpoint or calling EF Core from a rule; H21 asks for an isolated rule model that market changes cannot break.
- *Four layer projects* make the key boundary — **Domain has no framework and no database code** — a compile-time fact (the Domain project references nothing but the BCL), at the cost of four `.csproj` files. Module boundaries inside each layer are kept by namespaces and checked by a reflection-based architecture test (no extra package).

#### HLD-5.2 Repository layout (top level only)

```text
backend/
  ProtectYou.slnx
  src/ProtectYou.Domain/          business rules, per-module folders + SharedKernel
  src/ProtectYou.Application/     use cases, ports, query contracts, per module
  src/ProtectYou.Infrastructure/  EF Core, query services, document store, auth adapters, seeding
  src/ProtectYou.Api/             Minimal API endpoints per module, composition root, host CLI verbs
  tests/ProtectYou.Domain.Tests/          unit tests (no database)
  tests/ProtectYou.Api.IntegrationTests/  WebApplicationFactory + real PostgreSQL; Performance category
  .config/dotnet-tools.json       local tool manifest (dotnet-ef 11.x)
frontend/                         Angular 22 workspace (core / feature areas / shared), e2e/ Playwright
docs/adr/                         architecture decision records
```

#### HLD-5.3 Reference rules (what may reference what)

| From \ To | Domain | Application | Infrastructure | Api | Frameworks and packages |
|---|---|---|---|---|---|
| **Domain** | — | No | No | No | **BCL only.** No EF Core, ASP.NET Core, Npgsql, logging, serialization attributes, configuration, `DateTime.Now`/`UtcNow`, file or network I/O. |
| **Application** | Yes | — | No | No | BCL only (`TimeProvider` is BCL). No EF Core, no ASP.NET Core. |
| **Infrastructure** | Yes | Yes (implements its ports) | — | No | EF Core 11, Npgsql 11, ASP.NET Core shared framework pieces it needs (data protection, password hasher). |
| **Api** | Yes (to map results) | Yes | **Composition root only** (DI registration, host verbs) | — | ASP.NET Core shared framework, OpenAPI. EF Core Design as a design-time tool reference only (no compile assets; *TA-01, 2026-12-15*, HLD-8.2). |

Inside a layer, module A may use module B only through B's public types (ids, value objects, interfaces); **no module changes another module's data**. The read side (Caseload and reporting) may read every module's tables, read only.

#### HLD-5.4 Where things live

| Concern | Lives in | Never in |
|---|---|---|
| Lifecycle transitions and guards, assignee rules, Manager read-only rule, reserve floor, available to pay, excess, outcome checks, coverage alert, flag and advisory rules, allowed actions, letter triggers and letter content rules, reason and length rules | **Domain** | Endpoints, EF configurations, SQL, Angular |
| Orchestration: load, idempotency lookup, version check, call domain, build audit event and letter, save in one unit of work | **Application** | Domain, endpoints |
| Persistence, SQL, query projections, file I/O, password hashing, token issuing, configuration loading, seeding | **Infrastructure** | Domain, Application |
| HTTP: routing, binding, auth policies, `If-Match` and `Idempotency-Key` headers, mapping domain errors to `ProblemDetails`, OpenAPI | **Api** | Domain |
| Display formatting (INR grouping, dates in UTC), confirmation steps, showing allowed actions the server returns | **Angular SPA** | Server (formatting), SPA (rules, money arithmetic) |

#### HLD-5.5 Write path and read path (CQRS-lite, no framework)

- **Write path (commands):** endpoint → application use case → aggregate method in the Domain → one transaction. Commands follow the adjuster's verbs (pick up, ask for information, approve, set reserve, request payment, send, close, reopen, take over…), not generic CRUD (DOM-60, B23).
- **Read path (queries):** endpoint → query contract → Infrastructure query service projecting straight from the same tables into response records with `AsNoTracking`, using a **small fixed number of statements per request, independent of row count** (no N+1). When one response needs several statements (for example page rows, total count and per-currency totals), they run in **one read-only `REPEATABLE READ` transaction**, so they all see the same snapshot and agree with the response's "as of" instant. No separate read database, no projections kept up to date by events. *(Amended 2026-12-15, SA-03: was "one round trip per list page or summary".)*
- **Previews (dry runs):** a preview endpoint runs the **same aggregate method** as its command on the freshly loaded aggregate, returns the figures and **saves nothing**: no transaction is committed, no audit event, no version change, so it takes no `Idempotency-Key` and no `If-Match`. Authentication, role policy and the domain guards apply as for the command. Preview figures are informational only: the command recomputes everything and never accepts figures from the client, and the command's `If-Match` catches any change made between preview and confirmation (412, then the SPA re-previews). *(Added 2026-12-15, SA-06.)*
- **Single-claim summary** money figures and allowed actions come from the **domain** (the aggregate is small), so the summary and the command guards share one implementation. **List** figures are SQL aggregates; an integration test asserts that list figures equal the domain's figures for every seeded claim.

#### HLD-5.6 Domain errors to ProblemDetails

Domain methods return a result: success with one domain event, or a **`DomainError`** (stable `UPPER_SNAKE` code, user-facing message from the refusal table in [DR] §4.18 / EC-01…EC-59, optional structured details). Expected refusals are values, not exceptions. The Api maps each code to an HTTP status through **one table** (HLD-6.2) and writes RFC 9457 `ProblemDetails`. Unexpected exceptions go to the global exception handler: `500`, generic message, trace id, no stack trace.

#### HLD-5.7 What we are deliberately NOT doing

No microservices or second deployable; no message broker, outbox or background workers; no event sourcing (state is stored; the audit log is a record, not the source of state); no rules engine or scripting of rules; no CQRS or mediator framework (MediatR or similar); no generic repository over EF Core; no AutoMapper, FluentValidation, Serilog or Swagger UI packages; no Redis or other cache; no API gateway; no real-time push (SignalR) — staleness is handled by versions and "as of" times; no NgRx — Signals only; no Docker or Testcontainers; no multi-tenancy or market-scoped access (DOM-48, Later).

### HLD-6 Cross-cutting concepts

#### HLD-6.1 Identity and roles (ADR-0002)

- **Sign-in:** seeded users (at least `adjuster.a`, `adjuster.b`, `manager`), shared demo password stored as a **salted, iterated hash** produced by the platform's password hasher (no plaintext, no extra package). One generic failure message. Sign-in page and README say "demo environment, not real security" (DOM-66).
- **Token:** ASP.NET Core's **built-in bearer token** scheme (opaque, data-protection-protected, fixed expiry from configuration, default 8 h). The SPA keeps it in **`sessionStorage`, per tab**, so two people can work side by side (DOM-65). Sign-out discards the token on the client; tokens are not revocable server-side (declared demo limitation).
- **Acting user from the token only:** the Application gets the actor (`UserId`, `Role`, display name) from a current-actor port filled from the authenticated principal. **No request body or header carries an actor**; a test sends one and proves it is ignored (DOM-40, AC-03.2).
- **Authorization in two layers:** (1) endpoint policies — every endpoint except sign-in requires an authenticated user (**401** otherwise); command endpoints require role Adjuster, approve/reject (Stretch 2) require role Manager (**403** `ROLE_NOT_PERMITTED` / `NOT_PERMITTED_TO_APPROVE`, written as `ProblemDetails`); (2) domain guards — assignee rules (`NOT_ASSIGNEE`), take-over rules and the Manager rule are re-checked in the Domain, so hiding a button is never the only control (NFR-11).
- **Allowed actions** are computed by the Domain per acting person and returned with every claim summary (DOM-01, FR-07); the SPA shows only those.
- **CSRF** does not apply: the token travels in the `Authorization` header, not a cookie. XSS exposure of `sessionStorage` is mitigated by Angular's default output encoding; letter and message bodies are rendered as text, never as HTML.

#### HLD-6.2 Error model (ADR-0009)

Every 4xx/5xx response is RFC 9457 `ProblemDetails` with: `type`, `title`, `status`, `detail` (the user-facing message, identical wherever the refusal occurs, NFR-03), `code` (stable domain error code), `traceId`, and code-specific extension members where the UI needs them (for example `gross`, `excessApplied`, `net`, `availableToPay` for `PAYMENT_EXCEEDS_OUTSTANDING`; `currentVersion`, `changedBy`, `changedAt` for `STALE_VERSION`; `allowedActions` for `INVALID_TRANSITION`). The SPA shows `detail` verbatim and announces it to assistive technology.

| HTTP status | Category | Codes (named in [SDN] §1.10; the LLD names the rest in the same style) |
|---|---|---|
| 400 | Malformed or incomplete request (shape: missing field, wrong type, unknown enum, missing `Idempotency-Key`) | `VALIDATION_FAILED` (with field errors), `IDEMPOTENCY_KEY_REQUIRED` |
| 401 | Not signed in, token missing, invalid or expired | (no code needed; `ProblemDetails` body) |
| 403 | Signed in but not allowed to do this | `ROLE_NOT_PERMITTED`, `NOT_ASSIGNEE`, `NOT_PERMITTED_TO_APPROVE` |
| 404 | Claim, payment, document or claim number not found | e.g. `CLAIM_NOT_FOUND` |
| 409 | Conflicts with the claim's **current state** | `INVALID_TRANSITION`, `CLAIM_CLOSED`, `PAYMENT_PENDING`, `APPROVAL_REQUIRED` |
| 412 | `If-Match` version is stale | `STALE_VERSION` (with who and when) |
| 413 / 415 | File over 10 MB / file type not allowed | LLD names the codes; the message is EC-27's |
| 422 | Well-formed, but the submitted values break a business rule | `COVERAGE_OVERRIDE_REQUIRED`, `PAYMENT_EXCEEDS_OUTSTANDING`, `PAYMENT_WITHIN_EXCESS`, `REJECT_REASON_REQUIRED`, reserve below floor, reason length, wrong payee, decimals, outcome mismatch, invalid duplicate, follow-up in the past, `IDEMPOTENCY_KEY_REUSED` … |
| 428 | Versioned command sent without `If-Match` | LLD names the code |
| 500 | Unexpected failure | Generic message and trace id only |

Business-default-based checks (reason 10–1000, message 1–4000, decimals per currency, file limits) are **domain/application rules reading the configuration seam**, never hard-coded attribute constants, so they return their domain codes, not generic shape errors.

#### HLD-6.3 Concurrency and duplicate-instruction protection (ADR-0003)

- **Claim version:** the Claim aggregate carries an integer version, exposed as the claim's `ETag`. **Every versioned command** (status, reserve, follow-up date, assignment, every payment step including approve/reject) sends `If-Match` and **bumps the version** in the same `UPDATE … WHERE version = expected`. **Appends** (note, message, document, manual email) take no version and do not bump it (DOM-51); the Duplicate entry on the original claim does not bump the original (DOM-02).
- **The claim row is the serialization point for all money:** because every payment step bumps the version, two simultaneous requests on one claim cannot both commit (DOM-50, EC-34).
- **Idempotency key:** every state-changing request (commands and appends) carries an `Idempotency-Key` header generated by the SPA **once per user submission and reused on retry** (never a new key for an unknown outcome, DOM-58). The key, scoped per actor, is stored with the request fingerprint and the response **in the same transaction** as the change.
- *(Amended 2026-12-15, SA-Q1.)* **What "the response" means in storage:** the idempotency record holds only the **outcome reference**: HTTP status, claim id/number, the created or changed resource reference (for example payment number, note/message/document id), the version committed, and the request fingerprint (a one-way hash). It holds **no response body and no personal or free-text field** (HLD-9.1, DOM-45, FR-128). On replay the pipeline returns the **stored status** with the body **re-assembled from the current claim** through the normal read side (the current summary for a versioned command, the referenced item plus current flags for an append), and the **current** `ETag`, so body and version always agree. The replay causes no new effect, no audit event and no letter; it is the same outcome, shown as of now (NFR-04).
- **Order is fixed: idempotency key first, then version, then the domain rules.** A repeat of a committed instruction returns the original outcome (SA-Q1), even though its `If-Match` is now stale, so a retry is never reported as a colleague's change (DOM-11, R19). If a save fails on the version (a race between two identical submissions), the key is **checked again** before `STALE_VERSION` is returned. Same key with a different payload → `IDEMPOTENCY_KEY_REUSED`. Refusals are not stored (they changed nothing).
- Send and cancel are also **naturally idempotent** in the Domain: sending a `Confirmed` payment returns its original result and records nothing new (DOM-72).

**Runtime view: the one command pipeline every versioned command follows.**

```mermaid
sequenceDiagram
    autonumber
    actor U as Adjuster (browser tab)
    participant SPA as Angular SPA
    participant API as Api endpoint
    participant APP as Application use case
    participant DOM as Domain (Claim aggregate)
    participant DB as PostgreSQL

    U->>SPA: Confirm the action
    SPA->>API: POST command (Bearer, If-Match "v", Idempotency-Key k)
    API->>API: Authenticate (401), role policy (403)
    API->>APP: command + actor from token + expected version + k
    APP->>DB: Find k for this actor
    alt k already committed with the same request
        DB-->>APP: stored outcome (status + result reference, no body)
        APP->>DB: re-read result for the claim (read side)
        APP-->>API: original status + current result and ETag (no new effect, no new letter)
    else new key
        APP->>DB: Load claim aggregate + policy terms
        alt version differs from If-Match
            APP-->>API: STALE_VERSION (changed by, changed at)
        else version current
            APP->>DOM: execute(actor, now, business defaults)
            alt a rule refuses
                DOM-->>APP: DomainError(code, message)
                APP-->>API: refusal, nothing written
            else allowed
                DOM-->>APP: new state + one domain event
                APP->>APP: build audit event, letter or NotificationFailed
                APP->>DB: one transaction: UPDATE claim WHERE version = v,<br/>INSERT movements/payment step, audit, letter, key
                alt concurrent save won the race
                    DB-->>APP: concurrency failure
                    APP->>DB: re-check k (replay if found) else STALE_VERSION
                else committed
                    DB-->>APP: ok
                end
            end
        end
    end
    API-->>SPA: 200 + updated claim summary + new ETag, or ProblemDetails
    SPA-->>U: updated claim shown (NFR-04, NFR-12h)
```

#### HLD-6.4 All-or-nothing writes with the audit record (ADR-0004)

- **One command = one database transaction = one audit event** covering everything it did (status + reserve releases, payment step, assignment…). The only linked extras are `NotificationFailed` and the Duplicate entry on the original claim (DOM-39, FR-109).
- The audit event holds: claim, event type, actor, UTC time, before-and-after summary, reason, and a link (entity type + id) to the movement, payment step, message, document or letter. **Before-and-after summaries are built only from non-personal fields** (DOM-45).
- **Append-only, twice enforced:** no update or delete paths in code, and PostgreSQL triggers that reject `UPDATE`/`DELETE` on audit events, reserve movements, payment state history, messages, file notes, letters and document records. The `reseed` verb clears data with `TRUNCATE` (dev only).
- The **claim history is read from the audit events** in time order, paged (DOM-42); there is no second history store.

#### HLD-6.5 Time (ADR-0010)

- **Instants** are UTC (`DateTimeOffset`, PostgreSQL `timestamptz`), serialized ISO 8601 with `Z`. **Calendar dates** (loss, inception, expiry, cancellation, follow-up, reported date) are **date-only** end to end (`DateOnly`, PostgreSQL `date`, `YYYY-MM-DD`), never converted.
- **"Today" = the UTC calendar date** of the reference instant, through one business-calendar function whose rule is a per-market configuration value with UTC as the only implemented option (DOM-101). Hour thresholds are elapsed UTC hours, weekends included.
- **Clock abstraction:** the BCL `TimeProvider`. Application reads "now" once per request and passes it into domain methods; the Domain never reads a clock. Tests use a fake time provider (NFR-14).
- The SPA formats every time **in UTC with the label "UTC"** and every date as `14 Dec 2026`, never in the browser's zone (AC-62.x).

#### HLD-6.6 Per-market configuration seam (ADR-0012)

One configuration section, `BusinessDefaults`, bound to typed options and **validated at start-up** (the host refuses to start on an invalid value), exposed to the Domain as a plain read-only snapshot through an Application port. It holds every business default of [DR] §5 and [SDN] §1.12: currency table (code → minor units), markets (code → currency, complaints-body line), reference-date rule, pick-up hours, payment-needs-action hours, decline reasons with per-market exclusions (`InformationNotProvided` excluded for IN), reason/message/note lengths, document types and limits (including the maximum number of documents attached to one repairer message, SA-04), notification triggers, token expiry, India settlement days and surveyor threshold (value only), ageing buckets (S1), payment-approval thresholds (S2). Values are labelled "SME default, to confirm". Changing a value is configuration; adding a rule or flag is a domain change (H20). Tests override values through configuration (VN-02). **No rules engine, no per-market code branches outside the Domain.** *(Decided 2026-12-15, SA-Q4.)* Markets are **purely table-driven**: no database `CHECK` and no validator rule names a fixed market list. Start-up validation checks **consistency** only (every market's currency is in the currency table; every market named in an exclusion, such as the `InformationNotProvided` exclusion for IN, exists; codes are unique), and seed-time data is validated against the configured list. The six demo markets are guaranteed by the seed data and the seed integrity test (HLD-6.12), not by schema or code.

#### HLD-6.7 Money (ADR-0011)

- `Money(decimal amount, Currency currency)` value object in the shared kernel; arithmetic and comparison only between the same currency (a mismatch is a programming error); minor units validated from the currency table (DOM-16). No `double`/`float` in any money path; PostgreSQL `numeric`.
- **On the wire**, amounts are objects with the amount as a **decimal string** and the ISO code (for example `{"amount":"1250000.00","currency":"INR"}`); input amounts are accepted as strings so "digits and one decimal point only" and the decimals rule are checked exactly (DOM-100, AC-61.x).
- Totals are always grouped by currency; there is no API field for a cross-currency total (DOM-17).
- **The SPA does no business arithmetic.** Gross/excess/net previews, release amounts and balances come from the server (the Domain); the SPA only formats: one formatting function keyed by currency, `Intl.NumberFormat` with locale `en-IN` for INR and `en-GB`-style grouping for the others, always with the ISO code (DOM-100).

#### HLD-6.8 Flags computed on read (ADR-0006)

- Each of the seven flags (and the Stretch 4 advisory) is **defined once, in the Domain**, as a pure predicate over a small "flag facts" shape (status, follow-up date, reported instant, latest message direction per repairer thread, last pick-up/reopen instant, last Indemnity reserve movement instant, unretried failed payment, oldest requested payment instant, cover dates) plus the reference instant and thresholds.
- Predicates are written as **LINQ expression trees (BCL only)**, so the read side applies them **inside the SQL query** — filtering, flagged-first ordering and paging happen in the database — and unit tests compile and run the same predicates in memory with a fixed clock.
- **Nothing is stored or cached**: no flag columns, no materialized views. Every list response carries its server "as of" instant (DOM-37, NFR-04).
- *(Added 2026-12-15, H51.)* **The "excess not yet deducted" warning** is a claim-level warning, **not** one of the seven flags. It is defined once in the Domain as a pure predicate computed on read, like the coverage alert: the remaining excess is above zero while Indemnity payments are waiting or Confirmed.
  - It is shown on the claim and on the close confirmation.
  - It is not stored. It does not count towards `IsFlagged`, ordering or the dashboard flag counts.
  - It never blocks a command or moves an amount (DOM-91).
  - "Waiting" means every state that holds excess under DOM-88: Requested, and under Stretch 2 also awaiting approval and Authorised.

#### HLD-6.9 Letters (ADR-0008)

Letters are **records written in the same transaction** as the business action that caused them (Approved, Declined, payment Confirmed to claimant or repairer), linked to its audit event; one letter per (triggering event, recipient) (DOM-75, 76). Letter content rules live in the Domain (Communications) as plain templates in code — no templating package. If composing a letter throws, the action still commits and a separate linked `NotificationFailed` audit event is written in the same transaction instead (DOM-78). Nothing is sent; a real channel would add an outbox and an asynchronous sender later.

#### HLD-6.10 Document storage (ADR-0005)

A storage port (`IDocumentStore`: write stream → storage key, open read stream) with one adapter, **local disk**, root folder from configuration (default under `%LOCALAPPDATA%`, outside the OneDrive-synced repo). Uploads are **streamed**; request size limit just above 10,485,760 bytes on the single-document upload, and on the repairer-message endpoints just above *(maximum documents per message × 10,485,760 bytes + the longest message text)*, derived at start-up from `BusinessDefaults` and never hard-coded; a message over the document count is refused with its own domain code and nothing is recorded (the browser also refuses it before sending), and a message with its documents is all-or-nothing (every file written first, all deleted if the transaction fails) *(amended 2026-12-15, SA-04)*; type checked by **content sniffing** (PDF, JPEG, PNG signatures) plus size; the browser refuses oversize files before sending (NFR-12j). The file is written under a generated storage key **before** the metadata and audit rows are committed; it is **invisible until its row exists**; on failure the file is deleted, and a start-up sweep removes any file with no row (DOM-28). Files are never deleted or overwritten otherwise (DOM-26). Downloads are streamed with the stored content type, `X-Content-Type-Options: nosniff` and authorization required.

#### HLD-6.11 Logging and personal data (NFR-10, DOM-45)

Built-in `Microsoft.Extensions.Logging` to the console. **Never logged:** request or response bodies, letter text, message or note text, claimant or policyholder fields, passwords, tokens. EF Core sensitive-data logging stays off. Logs may contain claim numbers, user names of staff (synthetic), event types, error codes and trace ids. API responses carry `Cache-Control: no-store`. An integration test captures logs over a walkthrough and asserts no seeded personal data appears.

#### HLD-6.12 Seed data and reseed (NFR-19, DOM-59)

The seeder lives in Infrastructure and generates every date **relative to the clock at seed time** (`now − n`). It runs automatically only when the database is empty; the dev-only `reseed` host verb truncates and re-seeds (also used by integration and E2E test set-up). A **seed integrity test** checks every DOM-59 scenario, DOM-20/21/54, claim-number format and uniqueness, and that each seeded flag is active. An optional `D2` stress seed (5,000 claims) exists for the report-only performance run (NFR-12e).

#### HLD-6.13 API contract principles (B5, B17, B23)

The API is the contract a separate team could consume: routes under `/api`, command endpoints named after adjuster actions, `TypedResults` with OpenAPI metadata, the OpenAPI document generated by the built-in generator and kept in step with the TypeScript models in `frontend/src/app/core/models/`. *(Decided 2026-12-15, SEC-07.)* The document is not generated at build time, so `Microsoft.Extensions.ApiDescription.Server` is **not** added. An integration test (`WebApplicationFactory`, `Development`) fetches the runtime document and writes it to a file for the model check, and `MapOpenApi()` is mapped only in `Development` (HLD-4). **Every versioned command response returns the updated claim summary and its new version** (DOM-58); **an append** (note, message, document, Stretch 3 manual email) **returns the created item plus the claim's current flags**, with no summary and no version, because appends never advance the stale-check version (DOM-51) *(clarified 2026-12-15, SA-Q2)*. Lists are server-paged (25–50 rows). The LLD defines every route and DTO.

#### HLD-6.14 Front-end principles

Standalone components, Signals and `httpResource`/`rxResource` for reads, native control flow, strict TypeScript, zoneless change detection, lazy-loaded feature routes, Angular CLI size budgets (initial bundle ≤ 1 MB raw). Two HTTP interceptors: bearer token and `ProblemDetails`-to-message mapping. Command services generate the idempotency key per submission and keep it for retries; after an unknown outcome the UI offers "check again", not "pay again" (DOM-58). Confirmation steps for money-moving and closing actions (NFR-02). Accessibility through Angular Material and CDK (focus management, `LiveAnnouncer`), flags and statuses shown with text and icon, never colour alone. **Fonts and icons are served locally, never from a CDN** (OQ-UI-07): the text typeface the `ui-spec.md` names (Roboto by default) and Material Symbols are **vendored `woff2` files** under `frontend/public/fonts/` with their licence files and a short provenance note (source, version, date) beside them; only openly licensed fonts (SIL OFL or Apache 2.0) are vendored, Latin subset for text, and the icon font limited to the one style and fixed axes the theme uses to keep it small. `@font-face` is declared once in the global styles (`font-display: swap` for text, `block` for icons) and fed to the Angular Material M3 theme's typography tokens. **Motion** uses Angular Material's own transitions, CSS and Angular's built-in enter/leave animation support, and honours `prefers-reduced-motion` (NFR-01). *(Added 2026-12-15, SA-01.)* The component and Signal tree is the LLD's; screens are the `ux-ui-designer`'s (`ui-spec.md`).

### HLD-7 Non-functional requirements mapped to mechanisms

| NFR | Group | Mechanism | Verified by |
|---|---|---|---|
| NFR-01 | Accessibility | Angular Material + CDK a11y, `LiveAnnouncer` for refusals/confirmations, text + icon for flags/status, contrast-checked theme, semantic tables | `@axe-core/playwright` scan per screen; manual keyboard and 400% zoom check |
| NFR-02 | Usability | Server `detail` = refusal wording from [DR] §4.18; confirmation steps with server-computed figures | E2E per refusal path |
| NFR-03 | Error consistency | One domain error catalogue; one code→status table; `ProblemDetails` everywhere | Each guard test asserts its code; mapping unit test |
| NFR-04 | Freshness | Flags on read; "as of" on lists; versioned command responses return the updated summary, appends the item plus current flags (*BF-01, 2026-12-15*); `no-store`; no client cache of claim data | Integration + E2E |
| NFR-05 | No double payment | Idempotency key first (per actor, stored in-transaction); natural idempotency of send/cancel; version bump on every payment step | Replay test; parallel request test |
| NFR-06 | No lost update | `If-Match` + version in `UPDATE … WHERE`; 412 `STALE_VERSION` with who/when; appends unversioned | Two-writer test; append-during-change test; two-window E2E |
| NFR-07 | All-or-nothing | One transaction per command (aggregate + audit + letter + key); document file invisible until row commits; orphan sweep | Fault-injection tests (failing store, failing letter composer) |
| NFR-08 | Money integrity | `Money` value object, `decimal`/`numeric`, currency table, string amounts on the wire, per-currency grouping | Domain unit tests; AC-59.2 |
| NFR-09 | Auditability | Same-transaction append-only audit events; DB triggers block update/delete; history read from audit with links | "One event per command" test; trigger test |
| NFR-10 | Privacy | Log policy, sensitive logging off, audit summaries from non-personal fields, list projections without contact data, no bank data model | Log-capture test; audit-summary test |
| NFR-11 | Access (demo) | Bearer token; fallback "authenticated" policy; role policies + domain guards; actor from token only; hashed password | 401/403 test per endpoint; forged-actor test |
| NFR-12 | Perf conditions | Release build, production SPA, D1 seed, warm-up then timed calls | Performance test category (on demand) |
| NFR-12a | Reads ≤ 200/400 ms | Fixed small number of statements per page, independent of row count, in one snapshot (HLD-5.5, amended 2026-12-15); projections; flags in SQL; indexes on list/flag columns; history paged separately | Perf category |
| NFR-12b | Search ≤ 300 ms | Exact match on normalized claim number via unique index | Perf category |
| NFR-12c | Summary ≤ 300 ms | SQL aggregates grouped by currency, market, line, cost type | Perf category |
| NFR-12d | Commands ≤ 300/500 ms | Short single transaction; key lookup by unique index; no external calls | Perf category |
| NFR-12e | Stress (report) | Same design; revisit only if D2 misses | D2 run, README |
| NFR-12f | INP ≤ 200 ms | Signals, zoneless, no heavy work on click, immediate local feedback | Playwright `PerformanceObserver` (event timing); DevTools trace |
| NFR-12g | Navigation ≤ 500 ms | Lazy routes preloaded after first load; one request per screen | Playwright timing |
| NFR-12h | Action → view ≤ 500 ms | Versioned command response carries the updated summary; append response carries the item plus flags (no second fetch for either; *BF-01, 2026-12-15*) | Playwright timing |
| NFR-12i | LCP ≤ 1.5/2.5 s | Production build served by the API; size budgets; lazy routes | Lighthouse run in README |
| NFR-12j | Upload ≤ 3 s; refuse oversize ≤ 300 ms | Streamed upload; size limit from headers; client-side size check; storage outside OneDrive | Integration test with 10 MB file; Playwright |
| NFR-12k | Download first byte ≤ 300 ms | Streamed file response | Integration test |
| NFR-12l | Cold start ≤ 5 s | No startup work beyond options validation, migrations check, seed-if-empty, orphan sweep | Manual, README |
| NFR-13 | Time | `DateOnly` + UTC instants; business calendar; UTC display with label | Domain tests at midnight boundaries |
| NFR-14 | Testability | `TimeProvider`; clock-free Domain; flag predicates runnable in memory | Fixed-clock unit and integration tests |
| NFR-15 | Configurability | One validated `BusinessDefaults` section; table-driven currencies and markets | VN-01…03 tests |
| NFR-16 | Local run | One API process, local PostgreSQL service, local tool manifest, documented steps | README walkthrough |
| NFR-17 | Technology | Dependency envelope (HLD-8.2); no AI SDKs; exact pins and lock files (SEC-14) | Package check in `/verify-sdd-slice`: AI-SDK deny-list, vulnerability audit (HLD-8.2, *SEC-14, 2026-12-15*) |
| NFR-18 | Browsers, screen | Evergreen Angular build; Playwright projects Chromium and Edge (`msedge`) at 1280×720; Firefox smoke if time | E2E matrix |
| NFR-19 | Demo integrity | Relative-date seeder; reseed verb; seed integrity test | VN-04, VN-05 |

### HLD-8 Technology choices and testing strategy

#### HLD-8.1 Choices within the fixed stack

| Area | Choice | Why | Rejected |
|---|---|---|---|
| API style | ASP.NET Core **Minimal APIs**, route groups per module, `TypedResults`, built-in OpenAPI generator | Repo rule; least ceremony; typed results give an accurate OpenAPI contract | MVC controllers (more ceremony, no gain) |
| Validation | Built-in Minimal API validation for **shape only**; business rules in the Domain | No extra package; business limits come from configuration | FluentValidation (package, splits rules out of the Domain) |
| Errors | Built-in `ProblemDetails` service + `IExceptionHandler` | RFC 9457 with no package | Custom error envelopes |
| Auth | Built-in **bearer token** authentication; platform password hasher | No package, no signing-key management; enough for demo login | JWT bearer package (extra package and key handling); cookies (CSRF handling, no per-tab identity) |
| Persistence | **EF Core 11 + Npgsql 11.0.0**, one `DbContext`, code-first migrations, `dotnet-ef` 11.x via local manifest | Fixed provider; migrations give a reviewable schema history; concurrency tokens built in | Dapper (hand-written SQL for writes, no migrations); raw ADO |
| Database | **PostgreSQL 18** (H15) | Transactions, `numeric`, `date`/`timestamptz`, triggers, partial and expression indexes; already installed | See ADR-0007 |
| Clock | BCL `TimeProvider` | Standard, testable | Custom `IClock` |
| Logging | `Microsoft.Extensions.Logging` console | Built in | Serilog (package) |
| Front end | **Angular 22**, standalone, Signals, `httpResource`, zoneless, Angular Material + CDK | Repo rule (H16); accessible components; signal state without a store library | NgRx (boilerplate for a few screens) |
| Formatting | `Intl.NumberFormat` / `Intl.DateTimeFormat` with explicit locale and `timeZone: 'UTC'` | Built into browsers; `en-IN` gives lakh/crore grouping | Locale-data registration per viewer (format must follow currency, not viewer) |
| Hosting | One origin: dev proxy; API serves the built SPA for the demo | No CORS; NFR-12i measured on a production build | Separate static server |

#### HLD-8.2 Dependency envelope (the only packages the LLD may name)

| Where | Packages / tools |
|---|---|
| `ProtectYou.Domain`, `ProtectYou.Application` | **None** (BCL only) |
| `ProtectYou.Infrastructure` | `Npgsql.EntityFrameworkCore.PostgreSQL` 11.0.0; `Microsoft.EntityFrameworkCore.Design` 11.x (design-time, private assets); ASP.NET Core shared framework reference |
| `ProtectYou.Api` | ASP.NET Core shared framework; `Microsoft.AspNetCore.OpenApi` 11.x; `Microsoft.EntityFrameworkCore.Design` 11.x, **design-time only** (*added 2026-12-15, TA-01*, see the note below) |
| Backend tests | `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `Microsoft.AspNetCore.Mvc.Testing` 11.x, `Microsoft.Extensions.TimeProvider.Testing` |
| Local tools | `dotnet-ef` 11.x (`.config/dotnet-tools.json`) |
| Front end (runtime) | `@angular/*` 22.x, `@angular/material` and `@angular/cdk` 22.x, `rxjs`, `tslib` (Angular CLI defaults) |
| Front end (dev) | Angular CLI 22 defaults (including its default unit-test runner, Vitest), `@playwright/test`, `@axe-core/playwright` |
| Front end (vendored static assets, not packages) | Roboto (or the text typeface `ui-spec.md` names, SIL OFL or Apache 2.0) and Material Symbols as `woff2` files under `frontend/public/fonts/`, with licence files and provenance note (HLD-6.14). *(Added 2026-12-15, SA-01.)* |

Anything else needs a change to this section by the `solution-architect`. AI SDKs are never allowed (K4).

*(Added 2026-12-15, TA-01.)* **`Microsoft.EntityFrameworkCore.Design` in the Api project.**
- **Why it is needed.** No design-time `DbContext` factory exists (SAR-3-03 option c). So `dotnet ef migrations add … --project src/ProtectYou.Infrastructure --startup-project src/ProtectYou.Api` builds and runs the Api host, and `dotnet ef` requires the **startup project** to reference this package. The Api therefore also references it.
- **How it is referenced.** The version comes from the same central pin as Infrastructure (`Directory.Packages.props`, SEC-14). The reference uses `PrivateAssets="all"` and the package's standard `IncludeAssets` (`runtime; build; native; contentfiles; analyzers; buildtransitive`, so no `compile`). This means:
  - no Api source file can use its types;
  - it does not flow to projects that reference the Api, such as `ProtectYou.Api.IntegrationTests`;
  - its `packages.lock.json` entry is committed like any other.
- **Layering is unchanged (HLD-5.3).** The Api is already the composition root and already references Infrastructure and EF Core through it. This adds a design-time tool dependency, not a new reference direction.
- **Architecture test is unaffected (HLD-8.3).** Domain and Application still reference no framework assembly, and the boundary test checks only those two projects.
- **Rejected.**
  - *Make Infrastructure the startup project with an `IDesignTimeDbContextFactory`.* This was already declined as SAR-3-03 option c. It would duplicate configuration loading outside the host, along with the environment guard (SEC-22).
  - *Install the package only in a separate tools project.* That adds a project for one CLI need (HLD-9.18).
- **Runtime is unchanged.** Migrations are still applied by the host's `migrate` verb (HLD-4 step 3, SEC-22). `dotnet ef` is the developer's tool for **creating** migrations, run with `ASPNETCORE_ENVIRONMENT=Development`.

*(Added 2026-12-15, SEC-14; supply-chain controls.)*
- **Exact pins.** Wherever this HLD says "11.x" or "22.x", it means **one exact version, pinned**: the current 11.0.x or 22.x patch when the first task runs.
  - NuGet: central package management in `Directory.Packages.props`, with no floating or wildcard versions. `Microsoft.EntityFrameworkCore.Design` keeps `PrivateAssets="all"`.
  - Local tools: `dotnet-ef` is pinned exactly in `.config/dotnet-tools.json`.
  - npm: exact versions in `package.json`; `package-lock.json` is committed, and installs use `npm ci`.
  - Upgrades are deliberate edits, not drift.
- **Vulnerability audit.**
  - NuGet audit stays on (`NuGetAudit`, `NuGetAuditMode=all`), and `NU1903` and `NU1904` (high and critical) are build errors.
  - `/verify-sdd-slice` and the Phase 4 merge check run `dotnet list package --vulnerable --include-transitive` and `npm audit --omit=dev --audit-level=high`. Both gate.
  - A full `npm audit` report is also produced and reviewed, but does not gate.
- **AI-SDK deny-list (K4, NFR-17).** The same checks fail if any `.csproj` or `package.json` names `Microsoft.Extensions.AI*`, `Microsoft.SemanticKernel*`, `OpenAI`, `Azure.AI.OpenAI`, `LangChain*`, `openai`, `@langchain/*` or `@anthropic-ai/*`.
- **Vendored fonts.** The provenance note (HLD-6.14) also records the SHA-256 of each `woff2` file.
- **Explicitly not allowed:** `Microsoft.Extensions.ApiDescription.Server`. OpenAPI export goes through a test instead (SEC-07, HLD-6.13).
- **CI actions allow-list** *(SEC-OQ-1, 2026-12-15)*: `actions/checkout`, `actions/setup-dotnet` (SDK from `global.json`) and `actions/setup-node` (Node 26, npm cache). Each is pinned to a full commit SHA, with the version in a comment. The PostgreSQL service uses the official `postgres:18` image, pinned by digest. No other marketplace action is used; the audits and the deny-list are plain `run:` steps.

#### HLD-8.3 Testing strategy (high level; the task list and QA own the detail)

| Level | What | Where and how | When |
|---|---|---|---|
| Domain unit | Every transition pair (allowed and refused), every guard with its code, money derivations and excess (worked example), reserve floor, allowed actions per actor, flag predicates with a fixed clock (in memory), letter content rules, business-calendar boundaries | `ProtectYou.Domain.Tests`, no database, no host | Every build |
| Architecture | Domain and Application reference no framework assemblies; modules use each other only through public types | Reflection-based test in `Domain.Tests` (no package) | Every build |
| API integration | Per endpoint: happy path, validation failure, **401**, **403** (role and non-assignee); stale version; idempotent replay; parallel payments; all-or-nothing with fault injection; flag predicates translated to SQL with a fake clock; seed integrity; log privacy; list figures = domain figures | `ProtectYou.Api.IntegrationTests` with `WebApplicationFactory` against the **real local PostgreSQL** test database `protectyou_test`, migrated once per run, reset by the reseed routine between test classes; run serially | Every build |
| Performance | NFR-12a–d (asserted on D1), 12e (D2, report only), 12j–k | Same project, test category `Performance`, excluded by default | On demand |
| End-to-end | Walkthrough scenarios, two-window concurrency (two browser contexts), refusal messages, accessibility scan, INP/navigation/action timings | Playwright (Chromium + Edge, 1280×720) against the demo-mode host after `reseed` | Phase 4 and on demand |
| Front-end unit | Money and date formatting (INR grouping, UTC labels), idempotency-key retry behaviour of command services | Angular CLI default runner | Every build |
| CI *(SEC-OQ-1, 2026-12-15)* | Build; Domain, architecture, API integration and front-end unit tests; NuGet and npm vulnerability audits; AI-SDK deny-list (HLD-8.2) | GitHub Actions on `ubuntu-latest` with a PostgreSQL 18 service container (HLD-4 "Continuous integration", ADR-0014); no E2E, no performance category | Every push and pull request |

### HLD-9 Guidance and constraints for the low-level design

The `lead-engineer` must conform to the following; a deviation is raised with the `solution-architect` before it is designed.

1. **Layers and modules:** four projects as in HLD-5.2; reference rules of HLD-5.3; modules as folders/namespaces; one `DbContext`; one PostgreSQL schema per module; no module writes another module's tables. *Exception (2026-12-15, SA-02):* one technical schema **`platform`** for cross-cutting infrastructure that belongs to no business module: the idempotency records written by the command pipeline (HLD-6.3) and shared database functions such as the append-only trigger function. It holds **no business data** (an idempotency record stores an outcome reference, never a response body or personal data; *amended 2026-12-15, SA-Q1*, see HLD-6.3), no Domain type maps to it, and only the Application pipeline (through an Infrastructure adapter) uses it. Any removal of old idempotency records runs only at start-up or in `reseed` (no background worker, HLD-5.7) and keeps records at least as long as the token lifetime, so a retry within a session always finds its key.
2. **Rules only in the Domain:** every DOM rule and EC refusal is placed in a named Domain type (aggregate method, value object, policy, or domain service). Endpoints and EF configurations contain no business conditions. The traceability table maps each in-scope DOM rule and story to its Domain element.
3. **Aggregate boundary:** `Claim` is the aggregate root for status, assignee, follow-up date, reopen count, claimant, loss event, reserve movements and payments (with their state history). File notes, messages, documents, letters and audit events are separate append-only records referencing the claim id. Policy terms and payees are read-only inputs.
4. **Commands are adjuster verbs** with one use case each; every versioned command uses `If-Match` (412/428) and bumps the version; every state-changing request uses `Idempotency-Key`; the pipeline order of HLD-6.3 is mandatory, including the re-check of the key after a concurrency failure.
5. **Every versioned command response** returns the updated claim summary and new version; every append returns the created item plus current flags, no version (HLD-6.13, *clarified 2026-12-15, SA-Q2*); every list returns its "as of" instant and is server-paged.
6. **One transaction per command** containing the aggregate change, exactly one audit event (plus only the allowed linked extras), any letter or `NotificationFailed`, and the idempotency record. No business write outside it.
7. **Append-only tables** get database triggers rejecting update and delete; no update or delete endpoints for payments, movements, audit, messages, notes, letters or documents.
8. **Derived values are never stored:** outstanding, available to pay, incurred, paid, remaining excess, flags, advisory, coverage alert, claim age, pick-up and close instants (read from audit). The LLD may add indexes, not derived columns.
9. **Flags:** one Domain definition per flag as an expression tree over a flag-facts projection, applied in SQL for lists and used in memory for unit tests. If a predicate cannot be translated, raise it before choosing a fallback.
10. **Errors:** define the full domain error catalogue (codes from [SDN] §1.10 plus names for every "design" row in EC-01…EC-59) and the code→status table following HLD-6.2; `ProblemDetails.detail` carries the exact refusal wording.
11. **Money and time types:** `Money` with ISO currency and table-driven minor units; amounts as decimal strings on the wire; `numeric` columns; `DateOnly`/`date` for calendar dates; UTC `timestamptz` for instants; `TimeProvider` only in Application/Infrastructure; enums stored as text so Stretch 2 states (`Authorised`, `Rejected`) add values without data migration.
12. **Configuration:** all [DR] §5 values in the validated `BusinessDefaults` section; no business number or per-market list hard-coded anywhere else (Angular included: the SPA reads decline reasons, lengths and limits from a reference endpoint).
13. **Security:** fallback policy "authenticated" on all endpoints except sign-in; role policies on commands; no actor field in any DTO; tokens in `sessionStorage`; `ProblemDetails` for 401 and 403; document download requires auth.
14. **Documents:** follow HLD-6.10 exactly (port, streaming, sniffing, write-then-commit, orphan sweep, storage root outside the repo).
15. **Read side:** projections with `AsNoTracking`, no N+1, history paged separately from the summary, indexes for assignee + status, follow-up date, payment status + requested instant, normalized claim number (unique), and the flag lookups.
16. **Front end:** standalone + Signals + `httpResource`; TypeScript models in `core/models` mirror the DTOs exactly; no money arithmetic or rule logic in the SPA; UTC display with label; INR grouping by currency; lazy routes and size budgets.
17. **Stretch items fit without restructuring:** S1 dashboard = read-side queries; S2 approval = payment states and two commands in Claims; S3 manual email = Communications append; S4 advisory = Domain predicate. Do not pre-build them in the MVP.
18. **Proportion:** no package outside HLD-8.2, no extra deployable, no background worker, no generic repository, no mediator; prefer the simplest design that meets the drivers.

### HLD-10 Risks and open questions

#### HLD-10.1 Risks

| # | Risk | Impact | Recommendation |
|---|---|---|---|
| RK-1 | The repository sits in a **OneDrive-synced folder**. Sync can lock `bin/`, `obj/` and `node_modules/`, slow builds, and would sync uploaded documents. | Flaky builds, slower uploads (NFR-12j), wasted budget | Keep document storage and test artefacts outside the repo (decided: `%LOCALAPPDATA%`). See OQ-HLD-1 for the repo itself. |
| RK-2 | Expressing flags as EF-translatable expression trees (ADR-0006) may hit translation limits for "latest message per thread" or "failed with no retry". | Re-work in a costly area | Prototype the flag query in the first read-side task; fall back to a single SQL query with lateral subqueries in the query service plus a test that it agrees with the Domain predicates, recorded as an LLD decision reviewed by `software-architect`. *Refined 2026-12-15 (SA-05):* fall back in two steps. **Step 1 (preferred):** hand-write only the **fact** that will not translate (for example latest message direction per thread, failed payment with no retry) as one parameterized SQL statement in `EfFlagFactsQuery`, composed into the LINQ query (EF Core `FromSql`, never string concatenation), so the Domain predicate stays the only definition of the rule and filtering, flagged-first ordering and paging still run in the database; the SQL derives facts only and contains no thresholds or clock reads (reference instant and thresholds are parameters). **Step 2 (only if step 1 cannot compose):** the whole-query fallback above. Both: Infrastructure only, an agreement test against the in-memory predicate for every seeded claim plus boundary cases with a fake clock, and `software-architect` review before use. |
| RK-3 | Build budget (H31) with four projects, idempotency on every write and DB triggers. | Overrun | Each of these is small and shared; the task plan should build the command pipeline once (first slice) and reuse it. Stretches stay strictly after the MVP. |
| RK-4 | New major versions (.NET 11, EF Core 11, Angular 22) may have gaps in samples or tool support (global `dotnet-ef` is 10.x). | Tooling friction | Local tool manifest pins `dotnet-ef` 11.x; use only built-in features named here. |
| RK-5 | Integration tests share one local PostgreSQL instance. | Cross-test interference, slower runs | Dedicated `protectyou_test` database; serial execution; reset by the reseed routine. |
| RK-6 | Plain HTTP on loopback with bearer tokens. | Acceptable locally; would be wrong anywhere else | Declared demo limitation; bind to loopback only; flagged for `devops-security-engineer` review (Phase 2e). *Reviewed 2026-12-15:* accepted with enforced loopback binding and Host-header filtering (SEC-01, HLD-4). |
| RK-7 *(SEC-OQ-3, 2026-12-15)* | Security controls a production system needs but the demo does not build: TLS, SSO, least-privilege database roles, key and secret management, rate limiting and the rest of the production-gap list in `security-review.md`. | Mistaken for production-ready | Declared as known limitations in the README, each with one line on what production would do (product owner, [SDN] §7). Not built. |

#### HLD-10.2 Open questions for human sign-off

| ID | Question | Recommendation |
|---|---|---|
| OQ-HLD-1 | May the repository be moved out of the OneDrive-synced Desktop folder (for example to `C:\dev\ProtectYou`), or should `bin/`, `obj/` and `node_modules/` be excluded from sync? | Move the working copy out of OneDrive before Phase 3. It costs minutes and removes RK-1 entirely; no design change either way. |

No other open questions: every other choice above is technical and inside the approved scope (H20).

### HLD ADR index

| ADR | Title |
|---|---|
| [0001](../../../docs/adr/0001-modular-monolith-light-ddd.md) | Modular monolith with light domain-driven design |
| [0002](../../../docs/adr/0002-demo-authentication-bearer-tokens.md) | Demo authentication with bearer tokens; auth-test waiver withdrawn |
| [0003](../../../docs/adr/0003-optimistic-concurrency-and-idempotency-ordering.md) | Optimistic concurrency and idempotency ordering |
| [0004](../../../docs/adr/0004-same-transaction-append-only-audit.md) | Audit trail as same-transaction append-only events; history from audit |
| [0005](../../../docs/adr/0005-local-disk-document-storage.md) | Local disk document storage behind an interface |
| [0006](../../../docs/adr/0006-flags-computed-on-read.md) | Needs-attention flags computed on read |
| [0007](../../../docs/adr/0007-postgresql-database.md) | PostgreSQL as the database |
| [0008](../../../docs/adr/0008-simulated-payments-and-letters.md) | Simulated payments and letters; no external integrations |
| [0009](../../../docs/adr/0009-problem-details-error-model.md) | ProblemDetails error model with stable domain codes |
| [0010](../../../docs/adr/0010-utc-time-and-clock-abstraction.md) | UTC time, date-only calendar dates and a clock abstraction |
| [0011](../../../docs/adr/0011-money-value-object-and-wire-format.md) | Money as a value object; decimal strings on the wire |
| [0012](../../../docs/adr/0012-business-defaults-configuration-seam.md) | One configuration seam for per-market business defaults |
| [0013](../../../docs/adr/0013-single-origin-local-hosting.md) | Single-origin local hosting of the SPA and API |
| [0014](../../../docs/adr/0014-ci-on-github-actions.md) | Continuous integration on GitHub Actions with a PostgreSQL service container *(added 2026-12-15, SEC-OQ-1)* |

## Low-Level Design (lead-engineer)

> **Owner:** `lead-engineer`. **Status:** Revision 6 (2026-12-15), the final design revision before `tasks.md`: closes the `software-architect`'s round 3 minors SAR-3-01…SAR-3-05 and the security re-check minors SEC-18…SEC-22 (LLD parts, aligned with the amended HLD-4 and ADR-0014), records SME-08 as closed, and applies product owner decision H51 (excess not yet deducted; DOM-91, AC-30.3); see LLD-10 "Final revision response". Revision 5 (round 3 delta APPROVED; security re-check APPROVED) closed BF-02, BF-03 and SEC-01…SEC-17; revision 4 was APPROVED in round 2. Revision 2 applied the LLD-10 answers (SME, `solution-architect`, H47–H49). **Designs inside** the High-Level Design above (HLD-1…HLD-10, ADR-0001…0013) and conforms to the 18 constraints of HLD-9; any point where the HLD seemed insufficient is listed in LLD-10 as a question for the `solution-architect`, not changed here.
> **Inputs:** `requirements.md` Rev 2.1 (FR-01…FR-145, US-01…US-69, AC, EC-01…EC-59, NFR), `specs/00-domain-rules.md` (DOM-01…DOM-107, H1–H51), `specs/00-system-design-notes.md` ([SDN] §1.10 error codes, §6 NFR targets), `ui-spec.md` (screens S-01…S-12, dialogs D-01…D-22, layout B for the dashboard, §13 resolutions).
> **Sections owned by the LLD:** this section (LLD-0…LLD-10), "Architecture & Data Flow", "Database Schema & EF Core Migrations", ".NET 11 API Contracts", "Angular Component & Signal State Tree", "Security & Authorization".
> **Scope labels:** every element is MVP unless marked **S1**…**S4** (Stretch 1–4). Stretch elements are designed so they fit without restructuring (HLD-9.17) and are **not built in the MVP**.

### LLD-0 Low-level decisions of record

Technical choices made inside the HLD. None changes scope, a business rule or the HLD.

| ID | Decision | Why | HLD / rule |
|---|---|---|---|
| LD-01 | The **claim number** is the public identifier in every route (`/api/claims/{claimNumber}`); it is normalized (trim, upper case) by `ClaimNumber.Normalize` and matched on a unique index. Search by number is the claim summary read itself (one endpoint, 404 `CLAIM_NOT_FOUND` when absent). | Exact, case-insensitive search without a second endpoint; readable URLs that match the SPA routes. | FR-11, DOM-107, NFR-12b, HLD-9.15 |
| LD-02 | **Per-claim payment number** (`#1`, `#2`…), resolving **OQ-UI-14**: column `payment_number int`, assigned inside the aggregate as `Payments.Count + 1` when a payment is requested. A payment request bumps the claim version, so two requests can never take the same number; a unique index `(claim_id, payment_number)` is the backstop. Payment routes use it: `/api/claims/{claimNumber}/payments/{paymentNumber}/send`. | Users refer to a payment before it has a `SIM-` reference ("Retry of #2"); the number is stable, never reused (payments are never deleted). | FR-65, FR-68, ui-spec S-08c, OQ-UI-14 |
| LD-03 | **Who changed the claim last** (for `STALE_VERSION`) is read from the audit event whose `claim_version` equals the claim's current version; no "last changed by/at" column is stored. A unique partial index `(claim_id, claim_version)` guarantees one event per version. | HLD-9.8 forbids stored derived values; the audit log already holds who and when. | DOM-49, FR-113, HLD-9.8 |
| LD-04 | **Identifiers** are `Guid` version 7 created from the request's "now" (`Guid.CreateVersion7(now)`), so the claim change, audit event, letter and idempotency record are written by **one** `SaveChanges` in one transaction with all links resolved. Ids are never used for ordering (their low bits are random); history order uses the audit `sequence` (LD-16). | One transaction per command; no read-back of generated keys. | HLD-6.4, HLD-9.6 |
| LD-05 | The **idempotency store** lives in the technical schema `platform` (it serves commands and appends of every module, so it belongs to no business module). `platform` holds **no business data**: only `idempotency_records` and the shared trigger function `platform.reject_change()`; no Domain type maps to it and only the Application command pipeline uses it, through `EfIdempotencyStore`. A record holds only the **outcome reference**: HTTP status, claim id and number, the created or changed resource reference (payment number, note, message or document id), the committed version, and the request fingerprint (SHA-256 hash). It holds **no response body and no personal or free-text field** (SA-Q1, DQ-4). On replay the pipeline returns the stored status with the body **re-assembled from the current state** through the normal read side (current summary for a versioned command; the referenced item plus current flags for an append) and the **current** `ETag`, with no new effect, event or letter. Old records are removed **only at start-up or by `reseed`** (no background worker) and are kept at least as long as the token lifetime. | HLD-9.1 exception (SA-02); stored shape decided by the `solution-architect` (SA-Q1, HLD-6.3, ADR-0003); DOM-45, FR-128. | HLD-6.3, HLD-9.1 |
| LD-06 | **Server previews** for the two figure-dependent confirmation steps: `POST …/payments/preview` (gross, excess applied, net, available to pay after, Stretch 2 approval notice) and `POST …/reserves/preview` (movement kind and change, floor). Both run the **same aggregate method** as the command on the freshly loaded aggregate, with the same authentication, role policy and domain guards, and save nothing (no transaction committed, no audit event, no version change), so they take no `Idempotency-Key` and no `If-Match`. Preview figures are informational only: the command recomputes everything, never accepts figures from the client, and its `If-Match` catches any change between preview and confirmation (412, after which the SPA re-previews). The SPA **debounces** preview calls (300 ms after the last keystroke) and **cancels** an in-flight preview when the input changes (`httpResource` keyed on the input signal aborts the previous request). | The SPA does no business arithmetic (HLD-6.7, ADR-0011) yet D-09 and D-10 show the figures before saving; semantics decided by the `solution-architect` (SA-06, HLD-5.5). | FR-50, FR-58, DOM-67, ui-spec D-09/D-10 |
| LD-07 | **Token issuing** uses the platform's built-in bearer-token protector (`BearerTokenOptions.BearerTokenProtector`) behind the Application port `ITokenIssuer`; the sign-in response is our own DTO (token, expiry, user), not the framework's `AccessTokenResponse`, which carries an unused refresh token. | No field without an FR; still the built-in scheme of ADR-0002. | FR-01, ADR-0002 |
| LD-08 | **Payment state**: the payment row carries its current status; every transition appends one row to `payment_state_changes`. A trigger lets an `UPDATE` on `payments` change only the status and confirmation columns, and never from a final status. | Ledger rows are never edited (DOM-10) while the current state stays a simple indexed column for flags and lists. | DOM-10, DOM-74, HLD-9.7 |
| LD-09 | **Natural idempotency** of Send and Cancel (DOM-72): repeating Send on a `Confirmed` payment (or Cancel on a `Cancelled` one) with a new key and the current version returns `200` with the current summary, writes **no** audit event and does **not** bump the version. A repeat with the same key is a stored replay (HLD-6.3). | "Records nothing new" (DOM-72); keeps one event per real change. | DOM-11, DOM-72, FR-64, FR-66 |
| LD-10 | **Flags in SQL**: flag facts are an EF-translatable projection with correlated subqueries (no raw SQL); per-market hour thresholds become a `CASE` over the market code built by the Domain from the configuration snapshot. | ADR-0006 option 3; RK-2 mitigated by a prototype task and a fallback rule (LLD-2.8). | DOM-36, HLD-9.9 |
| LD-11 | **Lists** run a fixed set of three statements per request (page rows, total count, per-currency totals over the whole filtered set), independent of row count, inside **one read-only `REPEATABLE READ` transaction**, so all three see the same snapshot and agree with the response's `asOf`. | Per-currency footer totals cover all pages (FR-16, ui-spec S-03); decided by the `solution-architect` (SA-03, HLD-5.5, ADR-0006). | NFR-12a, HLD-5.5 |
| LD-12 | **Audit summaries** are typed (`AuditSummary` built only from enums, money, dates, codes, payment numbers, references and staff ids) and stored as `jsonb`. Free text (reasons, customer explanation) goes only in the separate `reason` column. | DOM-45 enforced by construction, not by review. | DOM-45, FR-112 |
| LD-13 | Messages carry a database `sequence` (identity) to order two messages with the same instant; "latest message in a thread" uses `(occurred_at, sequence)`. | Deterministic reply-owed flag. | DOM-36(b) |
| LD-14 | `NotificationFailed` events have **no actor** (shown as "System"), and link to the triggering event through `related_event_id`. | The failure is not an act of the user (ui-spec S-08h). | DOM-78, FR-93 |
| LD-15 | Domain entities are persisted directly by EF Core through Fluent configuration in Infrastructure (private setters and a private parameterless constructor are the only EF accommodation); no persistence models and no mapping library. Table and column names are snake_case through a small naming loop in `OnModelCreating` (no naming package). | HLD-5.7 (no AutoMapper), HLD-8.2 (no extra packages). | HLD-9.1, HLD-9.18 |
| LD-16 | **Audit order:** `audit_events.sequence` (identity) breaks ties between events with the same instant; history orders by `(occurred_at desc, sequence desc)` and its cursor is `{occurredAt}|{sequence}`. Linked events of one command (`NotificationFailed`, `DuplicateRecorded`) carry `related_event_id` = the primary event, so EF Core's dependency ordering inserts the primary event first and it always gets the lower sequence; an integration test asserts the order. | Deterministic "time order" inside one command (SAR-1-12). | DOM-42, DOM-78 |
| LD-17 | **Masked payee label** (transfer page, FR-63): `Account ****{d4}, synthetic`, where `d4` = the payee id's SHA-256 first 4 bytes as an unsigned integer modulo 10,000, zero-padded. Computed by the read model on every read; never stored; stable across reloads and screens. | Fictional, deterministic, no bank data (FR-127). | FR-63, FR-127, DOM-70 |
| LD-18 | **Stretch members** (S1…S4) shown in this LLD (class members, DTO fields, enum values, configuration keys, migrations 0003–0005) are **added only by their stretch task**: they are not in the MVP code, MVP OpenAPI document or MVP `api.models.ts`. Every such member is labelled `«S1»`…`«S4»` in diagrams and `S1`…`S4` in tables and DTO comments. | HLD-9.17 (no pre-building). | HLD-9.17 |
| LD-19 | **Preview and command share one evaluation:** `PreviewReserve`/`SetReserve` both call the private `Claim.EvaluateReserve`, and `PreviewPayment`/`RequestPayment` both call `Claim.EvaluatePayment`; the preview returns the evaluation, the command applies it unchanged. A unit test asserts that preview figures equal the recorded movement or payment. | One rule, no drift between D-09/D-10 and the command (SAR-1-10). | HLD-5.5, LD-06, DOM-67 |
| LD-20 | **Content security policy** (BF-02, SEC-04 option A, product owner SEC-OQ-2). On **every** `index.html` response, including the SPA fallback: `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`. `script-src` stays strict (no `'unsafe-inline'`, no `'unsafe-eval'`), which is the control that protects the token in `sessionStorage`; `'unsafe-inline'` for styles lets Angular and Angular Material inject component `<style>` elements (declared demo trade-off in the README). `angular.json` sets `optimization.styles.inlineCritical: false` so no `onload` handler is emitted. API JSON responses carry `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'`; all responses carry `Cross-Origin-Opener-Policy: same-origin`. No `blob:` source: documents are only **downloaded** (attachment), never rendered in the app (SEC-08). A Playwright check on the `Demo` host visits every screen and fails on any `securitypolicyviolation` event or CSP console error. | The HLD defines no CSP; this is an LLD decision (HLD-4 SAR-1-04 note). | HLD-7, SA-01, BF-02, SEC-04 |
| LD-21 | **Section counts on the claim page (OQ-UI-19, SAR-3-01):** `ClaimSummaryDto.SectionCounts` gives `Payments` (payments of the claim), `Documents` (every document row, message attachments included), `Messages` (every message in every repairer thread, both directions; not threads), `FileNotes` and `Letters`. The tabs always show `ClaimStore.sectionCounts`, one source: it is set from every full load and every versioned command response (payments and letters change only through commands), and `applyAppend` adds the items an append created, without touching `baseVersion` (SA-Q2, ui-spec §10.2): E37 → `fileNotes` + 1; E38/E39 → `messages` + 1 and `documents` + the number of attachments in the returned `MessageDto`; E40 → `documents` + 1. An open section resource also adds the returned item to its list. Counting is display only, not business arithmetic. | ui-spec S-08 tabs "Payments (5) · Documents (3) · Messages (3) · File notes (2) · Letters (1)"; OQ-UI-19 "as written". | ui-spec §13 OQ-UI-19, SAR-3-01 |
| LD-22 | **Excess not yet deducted (H51, DOM-91, AC-30.3)** is a Domain **warning computed on read**: `ClaimFinancials.ExcessNotYetDeducted` (LLD-2.2) is the remaining excess when it is above zero while at least one Indemnity payment is waiting or Confirmed, else none. It is exposed as `ClaimSummaryDto.ExcessNotYetDeducted` (`MoneyDto?`) and shown on the claim and in D-05 step 2 with the text in LLD-2.7 "Domain warnings". It is **not** an eighth flag (no effect on `Flags`, `IsFlagged`, flagged-first ordering or dashboard counts), nothing is stored, no amount moves, and no command (close included) is blocked: the warning never blocks closing; the normal close rules still apply. | Product owner H51; HLD-6.8 H51 note. | H51, DOM-91, AC-30.3 |

### LLD-1 Code structure

Four projects (HLD-5.2); each module is a folder and namespace in each layer (HLD-3.3). Key types only; every type named here appears in the diagrams or tables below.

```text
backend/src/
  ProtectYou.Domain/                         (BCL only)
    SharedKernel/   Money, Currency, CurrencyTable, MarketCode, LineOfBusiness, CostType, Actor, Role,
                    BusinessCalendar, BusinessDefaultsSnapshot (+ MarketDefaults, LengthRule, ...),
                    ReasonText, BoundedText, DomainError, DomainErrors, Result<T>
    Claims/         Claim (root), ClaimNumber, Claimant, LossEvent, ClosureDetails, ReserveMovement, Payment,
                    PaymentStateChange, FileNote, ClaimFinancials, CostTypeBalance, PaymentInstruction,
                    PayeeInfo, ExcessCalculator, ClaimLifecycle, AllowedActionsPolicy, CoveragePolicy,
                    PayeeRules, PaymentApprovalPolicy (S2), DuplicateCandidate, ClaimDomainEvent (+ subtypes),
                    Flags/ (ClaimFlagFacts, FlagEvaluationContext, FlagRules, SurveyorAdvisoryRule (S4)), ClaimAge
    Policy/         Policy, Policyholder, RiskObject, PolicyTerms
    RepairerNetwork/ Repairer, Vendor
    Documents/      DocumentRecord, DocumentType, FileSignature, DocumentFileRules
    Communications/ Message, MessageDirection, Letter, LetterContent, ILetterComposer, LetterComposer,
                    LetterTemplateKey, LetterFacts (+ subtypes)
    Audit/          AuditEvent, AuditEventType, AuditSummary, AuditSummaryBuilder
    Identity/       User
  ProtectYou.Application/                    (BCL only)
    Common/         CommandPipeline, CommandEnvelope, CommandOutcome, RequestFingerprint, ports
                    (IClaimStore, IUnitOfWork, IIdempotencyStore, ICurrentActor, IBusinessDefaults,
                     IReferenceData, IPaymentReferenceGenerator, IClock = TimeProvider)
    Claims/         one use case per verb (PickUpClaim, AskForInformation, RecordInformationReceived, ApproveClaim,
                    MoveBackToAssessment, CloseClaim, ReopenClaim, TakeOverClaim, SetFollowUpDate, SetReserve,
                    PreviewReserve, RequestPayment, PreviewPayment, SendPayment, SimulateBankRejection,
                    CancelPayment, AddFileNote; S2 ApprovePayment, RejectPayment), GetClaimSummary,
                    ClaimSummaryAssembler, AuditEventFactory, LetterWriter
    Documents/      AttachDocument, DocumentFiling, GetDocumentContent, port IDocumentStore
    Communications/ SendRepairerMessage, LogRepairerReply, (S3) SendClaimantEmail
    Identity/       SignIn, GetCurrentUser, ports IPasswordVerifier, ITokenIssuer, IUserDirectory
    Reference/      GetReferenceData
    Caseload/       query contracts: ICaseloadQueries, IClaimReadModel, IHistoryQueries, IFlagFactsQuery,
                    (S1) IDashboardQueries, (S2) IApprovalQueueQueries; read DTO records
  ProtectYou.Infrastructure/
    Persistence/    WorkbenchDbContext, Configurations/<Module>/*, Migrations/, EfClaimStore, EfUnitOfWork,
                    EfIdempotencyStore, EfReferenceData, NamingConvention
    Caseload/       EfCaseloadQueries, EfClaimReadModel, EfHistoryQueries, EfFlagFactsQuery, (S1) EfDashboardQueries,
                    (S2) EfApprovalQueueQueries
    Documents/      LocalDiskDocumentStore, OrphanFileSweeper
    Identity/       PlatformPasswordVerifier (PasswordHasher<User>), BearerTokenIssuer, EfUserDirectory
    Configuration/  BusinessDefaultsOptions, BusinessDefaultsValidator, BusinessDefaultsProvider
    Payments/       BankTransferSimulator (IPaymentReferenceGenerator)
    Seeding/        DemoSeeder, SeedScenarioCatalogue, ReseedCommand, StressSeeder (D2, optional)
  ProtectYou.Api/
    Program.cs (composition root, host verbs migrate | reseed)
    Common/         ProblemDetailsMapper (code → status table), IdempotencyKeyBinder, IfMatchBinder,
                    CurrentActorFromPrincipal, NoStoreHeaderMiddleware, MoneyDto mapping, AuthorizationPolicies
    Identity/ Reference/ Caseload/ Claims/ Documents/ Communications/ (S1) Dashboard/ (S2) Approvals/
                    endpoint groups (static MapXxxEndpoints extension methods)
```

### LLD-2 Domain model

#### LLD-2.1 Shared kernel

```mermaid
classDiagram
    direction LR
    class Money {
        <<value object>>
        +decimal Amount
        +Currency Currency
        +Zero(Currency currency)$ Money
        +Parse(string raw, Currency currency, int minorUnits)$ Result~Money~
        +Add(Money other) Money
        +Subtract(Money other) Money
        +Min(Money other) Money
        +IsPositive() bool
        +IsNegative() bool
        +CompareTo(Money other) int
    }
    class Currency {
        <<value object>>
        +string Code
    }
    class CurrencyTable {
        +MinorUnits(Currency currency) int
        +Contains(string code) bool
    }
    class MarketCode {
        <<value object>>
        +string Value
    }
    class LineOfBusiness {
        <<enumeration>>
        Motor
        Property
    }
    class CostType {
        <<enumeration>>
        Indemnity
        Expense
    }
    class Role {
        <<enumeration>>
        Adjuster
        Manager
    }
    class Actor {
        <<value object>>
        +Guid UserId
        +string DisplayName
        +Role Role
        +IsAdjuster() bool
    }
    class BusinessDefaultsSnapshot {
        <<value object>>
        +CurrencyTable Currencies
        +IReadOnlyDictionary~MarketCode, MarketDefaults~ Markets
        +LengthRule Reason
        +LengthRule MessageText
        +LengthRule NoteText
        +IReadOnlyList~DeclineReasonDefinition~ DeclineReasons
        +IReadOnlyList~string~ DocumentTypes
        +IReadOnlyList~string~ AllowedFileKinds
        +long MaxDocumentBytes
        +int MaxDocumentsPerMessage
        +IReadOnlySet~string~ NotificationTriggers
        +int InSettlementDays
        +Money InMotorSurveyorThreshold «S4»
        +IReadOnlyList~AgeingBucket~ AgeingBuckets «S1»
        +IReadOnlyDictionary~Currency, Money~ ApprovalThresholds «S2»
    }
    class MarketDefaults {
        <<value object>>
        +MarketCode Code
        +Currency Currency
        +string ComplaintsBody
        +string ReferenceDateRule
        +int PickUpOverdueHours
        +int PaymentNeedsActionHours
    }
    class LengthRule {
        <<value object>>
        +int Min
        +int Max
    }
    class DeclineReasonDefinition {
        <<value object>>
        +string Code
        +string Label
        +IReadOnlySet~MarketCode~ ExcludedMarkets
        +bool RequiresCoverageAlert
    }
    class BusinessCalendar {
        <<domain service>>
        +Today(DateTimeOffset now, MarketDefaults market)$ DateOnly
    }
    class ReasonText {
        <<value object>>
        +string Value
        +Create(string? raw, LengthRule rule)$ Result~ReasonText~
    }
    class BoundedText {
        <<value object>>
        +string Value
        +Create(string? raw, LengthRule rule, string field)$ Result~BoundedText~
    }
    class DomainError {
        <<value object>>
        +string Code
        +string Message
        +IReadOnlyDictionary~string, object~ Details
    }
    class DomainErrors {
        <<catalogue>>
        +InvalidTransition(ClaimStatus status, IReadOnlySet~ClaimAction~ allowed)$ DomainError
        +NotAssignee(Actor assignee)$ DomainError
        +StaleVersion(int current, Actor changedBy, DateTimeOffset changedAt)$ DomainError
        +PaymentExceedsOutstanding(Money gross, Money excess, Money net, Money available)$ DomainError
    }
    class Result~T~ {
        +bool IsSuccess
        +T Value
        +DomainError Error
    }
    Money --> Currency
    CurrencyTable ..> Currency
    BusinessDefaultsSnapshot --> CurrencyTable
    BusinessDefaultsSnapshot --> MarketDefaults
    BusinessDefaultsSnapshot --> LengthRule
    BusinessDefaultsSnapshot --> DeclineReasonDefinition
    MarketDefaults --> MarketCode
    Actor --> Role
    ReasonText ..> LengthRule
    BoundedText ..> LengthRule
    Result~T~ --> DomainError
    DomainErrors ..> DomainError
```

Notes. `Currency` holds the ISO code only; minor units always come from `CurrencyTable` (configuration, DOM-16), so a 0- or 3-decimal currency needs no code change. `Money` arithmetic between different currencies throws `InvalidOperationException` (a programming error, never a refusal; DOM-17). `Money.Parse` accepts only `^[0-9]+(\.[0-9]+)?$` with at most **14 integer digits** (the `numeric(18,4)` column bound), then checks the scale against the minor units; anything else is `AMOUNT_INVALID` (DOM-16, DOM-100, FR-120); unit tests cover 14 and 15 integer digits (SAR-1-19). For **payment gross amounts only**, `Claim.EvaluatePayment` first recognises a well-formed signed decimal (`^-[0-9]+(\.[0-9]+)?$`) and refuses it with `PAYMENT_AMOUNT_NOT_POSITIVE` ("The amount must be more than zero.", AC-36.3, EC-48) before `Money.Parse`; every other malformed payment amount stays `AMOUNT_INVALID` (AC-61.2). Reserve inputs keep `AMOUNT_INVALID` for negatives (AC-32.9). `CostTypeRelease(CostType, Money)` is the record returned by `ReleasesOnClose`. `LodgeFacts` (input of the internal `Claim.Lodge`, used only by the seeder) holds `ClaimNumber Number`, `Guid PolicyId` (with the `PolicyTerms` passed alongside), `Claimant Claimant` (name, phone, email, address), `LossEvent Loss` (description, date of loss, location) and `DateTimeOffset ReportedAt`. `DomainErrors` holds one factory per code of LLD-2.7 (four shown).

#### LLD-2.2 Claims module (core domain)

```mermaid
classDiagram
    direction TB
    class Claim {
        <<aggregate root>>
        +Guid Id
        +ClaimNumber Number
        +Guid PolicyId
        +MarketCode Market
        +LineOfBusiness Line
        +Currency Currency
        +ClaimStatus Status
        +ClosureDetails? Closure
        +Guid? AssigneeId
        +DateOnly? FollowUpDate
        +int ReopenCount
        +DateTimeOffset ReportedAt
        +LossEvent Loss
        +Claimant Claimant
        +int Version
        ~Lodge(LodgeFacts facts, PolicyTerms terms, CommandContext ctx)$ Result~Claim~
        +IReadOnlyList~ReserveMovement~ ReserveMovements
        +IReadOnlyList~Payment~ Payments
        +PickUp(Actor actor, DateTimeOffset now) Result~ClaimDomainEvent~
        +AskForInformation(Actor actor, string? reason, DateOnly followUp, CommandContext ctx) Result~ClaimDomainEvent~
        +RecordInformationReceived(Actor actor, CommandContext ctx) Result~ClaimDomainEvent~
        +Approve(Actor actor, PolicyTerms terms, string? overrideReason, CommandContext ctx) Result~ClaimDomainEvent~
        +BackToAssessment(Actor actor, string? reason, CommandContext ctx) Result~ClaimDomainEvent~
        +Close(Actor actor, CloseRequest request, PolicyTerms terms, DuplicateCandidate? original, CommandContext ctx) Result~ClaimDomainEvent~
        +Reopen(Actor actor, string? reason, CommandContext ctx) Result~ClaimDomainEvent~
        +TakeOver(Actor actor, string? reason, CommandContext ctx) Result~ClaimDomainEvent~
        +SetFollowUpDate(Actor actor, DateOnly date, CommandContext ctx) Result~ClaimDomainEvent~
        +PreviewReserve(Actor actor, CostType type, string newTotal, CommandContext ctx) Result~ReservePreview~
        +SetReserve(Actor actor, CostType type, string newTotal, string? reason, CommandContext ctx) Result~ClaimDomainEvent~
        +PreviewPayment(Actor actor, PaymentInstruction instruction, PayeeInfo payee, PolicyTerms terms, CommandContext ctx) Result~PaymentPreview~
        +RequestPayment(Actor actor, PaymentInstruction instruction, PayeeInfo payee, PolicyTerms terms, CommandContext ctx) Result~ClaimDomainEvent~
        +SendPayment(Actor actor, int paymentNumber, string simReference, PolicyTerms terms, CommandContext ctx) Result~ClaimDomainEvent?~
        +SimulateBankRejection(Actor actor, int paymentNumber, CommandContext ctx) Result~ClaimDomainEvent~
        +CancelPayment(Actor actor, int paymentNumber, string? reason, CommandContext ctx) Result~ClaimDomainEvent?~
        +ApprovePayment(Actor manager, int paymentNumber, CommandContext ctx) Result~ClaimDomainEvent~ «S2»
        +RejectPayment(Actor manager, int paymentNumber, string? reason, CommandContext ctx) Result~ClaimDomainEvent~ «S2»
        +Financials(PolicyTerms terms) ClaimFinancials
        +ReleasesOnClose() IReadOnlyList~CostTypeRelease~
        -EvaluateReserve(Actor actor, CostType type, string newTotal, CommandContext ctx) Result~ReservePreview~
        -EvaluatePayment(Actor actor, PaymentInstruction instruction, PayeeInfo payee, PolicyTerms terms, CommandContext ctx) Result~PaymentPreview~
        +AllowedActions(Actor actor) IReadOnlySet~ClaimAction~
        -EnsureAdjuster(Actor actor) DomainError?
        -EnsureOpen() DomainError?
        -EnsureAssignee(Actor actor) DomainError?
        -Touch() void
    }
    class CommandContext {
        <<value object>>
        +DateTimeOffset Now
        +DateOnly Today
        +BusinessDefaultsSnapshot Defaults
    }
    class ClaimNumber {
        <<value object>>
        +string Value
        +Normalize(string raw)$ ClaimNumber
    }
    class Claimant {
        <<entity>>
        +Guid Id
        +string Name
        +string Phone
        +string Email
        +string Address
    }
    class LossEvent {
        <<value object>>
        +string Description
        +DateOnly DateOfLoss
        +string Location
    }
    class ClosureDetails {
        <<value object>>
        +ClosureOutcome Outcome
        +string? DeclineReason
        +string? CustomerExplanation
        +string? ReasonText
        +Guid? DuplicateOfClaimId
        +CreateSettled()$ ClosureDetails
        +CreateDeclined(string? reason, string? explanation, bool alertActive, MarketCode market, BusinessDefaultsSnapshot d)$ Result~ClosureDetails~
        +CreateWithdrawn(string? text, LengthRule rule)$ Result~ClosureDetails~
        +CreateDuplicate(DuplicateCandidate? original, Guid self, Guid policyId, string? text, LengthRule rule)$ Result~ClosureDetails~
    }
    class CloseRequest {
        <<value object>>
        +ClosureOutcome Outcome
        +string? DeclineReason
        +string? CustomerExplanation
        +string? ReasonText
        +string? OriginalClaimNumber
    }
    class DuplicateCandidate {
        <<value object>>
        +Guid ClaimId
        +Guid PolicyId
        +ClosureOutcome? CurrentOutcome
        +ClaimNumber Number
    }
    class ReserveMovement {
        <<entity, append-only>>
        +Guid Id
        +CostType CostType
        +ReserveMovementKind Kind
        +Money Delta
        +Money ResultingTotal
        +string? Reason
        +Guid ActorId
        +DateTimeOffset OccurredAt
        +Guid AuditEventId
    }
    class Payment {
        <<entity>>
        +Guid Id
        +int Number
        +CostType CostType
        +PayeeType PayeeType
        +Guid PayeeId
        +ExpenseLabel? ExpenseLabel
        +Money Gross
        +Money ExcessApplied
        +Money Net
        +PaymentStatus Status
        +DateTimeOffset RequestedAt
        +Guid RequestedBy
        +DateTimeOffset? ConfirmedAt
        +string? Reference
        +string? FailureReason
        +string? CancelReason
        +Guid? RetryOfPaymentId
        +bool RequiresApproval «S2»
        +IReadOnlyList~PaymentStateChange~ History
        +IsWaiting() bool
        +IsFinal() bool
        +Confirm(Actor actor, string reference, DateTimeOffset now) Result~bool~
        +Fail(Actor actor, DateTimeOffset now) Result~bool~
        +Cancel(Actor actor, ReasonText reason, DateTimeOffset now) Result~bool~
        +Authorise(Actor manager, Money threshold, DateTimeOffset now) Result~bool~ «S2»
        +Reject(Actor manager, ReasonText reason, Money threshold, DateTimeOffset now) Result~bool~ «S2»
    }
    class PaymentStateChange {
        <<entity, append-only>>
        +Guid Id
        +PaymentStatus? From
        +PaymentStatus To
        +Guid ActorId
        +DateTimeOffset OccurredAt
        +string? Reason
        +string? Reference
        +Money? ThresholdInForce «S2»
        +Money? AmountAtDecision «S2»
        +Guid AuditEventId
    }
    class FileNote {
        <<record, append-only>>
        +Guid Id
        +Guid ClaimId
        +string Text
        +Guid AuthorId
        +DateTimeOffset CreatedAt
        +Create(Guid claimId, Actor actor, string? text, CommandContext ctx)$ Result~FileNote~
    }
    class ClaimFinancials {
        <<value object, derived>>
        +CostTypeBalance Indemnity
        +CostTypeBalance Expense
        +CostTypeBalance Total
        +Money PolicyExcess
        +Money RemainingExcess
        +Money? ExcessNotYetDeducted
    }
    class CostTypeBalance {
        <<value object, derived>>
        +Money Reserve
        +Money Paid
        +Money Waiting
        +Money Outstanding
        +Money AvailableToPay
        +Money Incurred
        +Money Floor
    }
    class PaymentInstruction {
        <<value object>>
        +CostType CostType
        +PayeeType PayeeType
        +Guid PayeeId
        +ExpenseLabel? ExpenseLabel
        +string GrossAmount
        +int? RetryOfPaymentNumber
    }
    class PayeeInfo {
        <<value object>>
        +PayeeType Type
        +Guid Id
        +MarketCode Market
        +string? VendorType
    }
    class PaymentPreview {
        <<value object>>
        +Money Gross
        +Money ExcessApplied
        +Money Net
        +Money RemainingExcessAfter
        +Money AvailableToPayAfter
        +bool RequiresApproval «S2»
        +Money? ApprovalThreshold «S2»
    }
    class ReservePreview {
        <<value object>>
        +ReserveMovementKind? Kind
        +Money? Delta
        +Money NewTotal
        +Money Floor
    }
    class ExcessCalculator {
        <<domain service>>
        +Split(CostType type, Money gross, Money remainingExcess)$ ExcessSplit
    }
    class ClaimLifecycle {
        <<domain service>>
        +IsAllowed(ClaimStatus from, ClaimAction action)$ bool
        +ActionsFrom(ClaimStatus status)$ IReadOnlySet~ClaimAction~
    }
    class AllowedActionsPolicy {
        <<domain service>>
        +For(Claim claim, Actor actor)$ IReadOnlySet~ClaimAction~
        +ForPayment(Claim claim, Payment payment, Actor actor)$ IReadOnlySet~PaymentAction~
    }
    class CoveragePolicy {
        <<domain service>>
        +IsAlertActive(PolicyTerms terms, DateOnly dateOfLoss)$ bool
    }
    class PayeeRules {
        <<domain service>>
        +Check(CostType type, PayeeInfo payee, MarketCode claimMarket, Guid claimantId)$ DomainError?
    }
    class PaymentApprovalPolicy {
        <<domain service, S2>>
        +Evaluate(Claim claim, Money net, BusinessDefaultsSnapshot d)$ ApprovalNeed «S2»
    }
    class ClaimDomainEvent {
        <<abstract domain event>>
        +AuditEventType Type
        +ClaimStatus? StatusBefore
        +ClaimStatus? StatusAfter
        +string? Reason
        +AuditSummary Summary
        +LinkedEntity? Link
        +LetterFacts? Letter
        +DuplicateCandidate? DuplicateOriginal
    }
    Claim *-- Claimant
    Claim *-- LossEvent
    Claim *-- "0..1" ClosureDetails
    Claim *-- "0..*" ReserveMovement
    Claim *-- "0..*" Payment
    Payment *-- "1..*" PaymentStateChange
    Payment --> "0..1" Payment : retryOf
    Claim ..> ClaimFinancials : derives
    ClaimFinancials *-- CostTypeBalance
    Claim ..> ClaimLifecycle
    Claim ..> AllowedActionsPolicy
    Claim ..> CoveragePolicy
    Claim ..> ExcessCalculator
    Claim ..> PayeeRules
    Claim ..> PaymentApprovalPolicy
    Claim ..> ClaimDomainEvent : returns
    Claim ..> CommandContext
    Claim ..> CloseRequest
    ClosureDetails ..> DuplicateCandidate
    Claim ..> PaymentInstruction
    Claim ..> PayeeInfo
    Claim ..> PaymentPreview
    Claim ..> ReservePreview
    FileNote ..> Claim : claimId
```

Enumerations (stored as text, HLD-9.11):

| Enum | Values |
|---|---|
| `ClaimStatus` | `Lodged`, `InAssessment`, `AwaitingInformation`, `Approved`, `Closed` |
| `ClosureOutcome` | `Settled`, `Declined`, `Withdrawn`, `Duplicate` |
| `DeclineReason` (codes from configuration) | `NotCovered`, `OutsidePolicyPeriod`, `Excluded`, `BelowExcess`, `InformationNotProvided`, `Other` |
| `ReserveMovementKind` | `Initial`, `Adjustment`, `Release` |
| `PaymentStatus` | `Requested`, `Confirmed`, `Failed`, `Cancelled`; **S2** adds `Authorised`, `Rejected` |
| `PayeeType` | `Claimant`, `Repairer`, `Vendor` |
| `ExpenseLabel` | `Surveyor`, `Legal`, `Other` |
| `ClaimAction` | `PickUp`, `AskForInformation`, `RecordInformationReceived`, `Approve`, `BackToAssessment`, `CloseSettled`, `CloseDeclined`, `CloseWithdrawn`, `CloseDuplicate`, `Reopen`, `TakeOver`, `SetReserve`, `SetFollowUpDate`, `RequestIndemnityPayment`, `RequestExpensePayment`, `OpenTransferPage`, `AddFileNote`, `SendRepairerMessage`, `LogRepairerReply`, `AttachDocument`; **S3** `EmailClaimant` |
| `PaymentAction` | `Send`, `SimulateBankRejection`, `Cancel`, `Retry`, `RecordAsMadeInError`; **S2** `Approve`, `Reject` |
| `NeedsAttentionFlag` | `FollowUpOverdue` (a), `ReplyOwed` (b), `PickUpOverdue` (c), `CoverageAlert` (e), `NoReserveSet` (g), `NoFollowUpDate` (h), `PaymentNeedsAction` (i) |
| `ClaimDomainEvent` subtypes | `ClaimPickedUp`, `InformationRequested`, `InformationReceived`, `ClaimApproved`, `MovedBackToAssessment`, `ClaimClosed`, `ClaimReopened`, `ClaimTakenOver`, `FollowUpDateSet`, `ReserveSet`, `PaymentRequested`, `PaymentSent`, `PaymentFailed`, `PaymentCancelled`; S2 `PaymentAuthorised`, `PaymentRejected` |

**Derivations (never stored, HLD-9.8).** For each cost type *t*, with net amounts:
- `Reserve(t)` = Σ `Delta` of movements of *t* (equals the latest `ResultingTotal`).
- `Paid(t)` = Σ `Net` of payments of *t* in `Confirmed` (DOM-06, DOM-71).
- `Waiting(t)` = Σ `Net` of payments of *t* in `Requested` (S2: or `Authorised`) (DOM-68).
- `Outstanding(t)` = `Reserve − Paid`; `AvailableToPay(t)` = `Outstanding − Waiting`; `Incurred(t)` = `Paid + Outstanding`; `Floor(t)` = `Paid + Waiting` (DOM-08).
- `Total` = component-wise sum of Indemnity and Expense (one currency per claim, DOM-80).
- `RemainingExcess` = policy excess − Σ `ExcessApplied` of Indemnity payments in `Requested`, `Confirmed` (S2: or `Authorised`) (DOM-88, DOM-91). Payments awaiting approval (S2) are `Requested` and therefore counted; remaining excess is always either the full policy excess or 0.00 (SME-08 closed).
- `ExcessNotYetDeducted` (H51, LD-22) = `RemainingExcess` when `RemainingExcess > 0` **and** at least one Indemnity payment is in `Requested` (S2: including awaiting approval) or `Authorised` (S2) or `Confirmed`; otherwise none. Pure predicate over the loaded payments; never stored, never blocks, moves nothing (DOM-91). Domain unit tests: AC-30.3 sequence (A Requested with 500.00 excess, B Requested with 0.00, A fails → 500.00 shown, B unchanged; B Confirmed → still 500.00); no Indemnity payment → none; excess applied on a waiting or Confirmed payment → none; Expense payments only → none.
- `ReleasesOnClose()` = for each cost type with `Outstanding > 0`, a release of `−Outstanding` (no zero-value release, DOM-02, EC-49).
- `ExcessCalculator.Split`: Expense → excess 0, net = gross; Indemnity → excess = min(remaining, gross), net = gross − excess (DOM-87, DOM-88).

#### LLD-2.3 Supporting modules (reference data, documents, communications, audit, identity)

```mermaid
classDiagram
    direction LR
    class Policy {
        <<entity, read-only>>
        +Guid Id
        +string PolicyNumber
        +LineOfBusiness Line
        +MarketCode Market
        +Currency Currency
        +DateOnly InceptionDate
        +DateOnly ExpiryDate
        +DateOnly? CancellationDate
        +Money Excess
        +Money? SumInsured
        +Guid PolicyholderId
        +RiskObject RiskObject
        +ToTerms() PolicyTerms
    }
    class Policyholder {
        <<entity, read-only>>
        +Guid Id
        +string Name
    }
    class RiskObject {
        <<value object>>
        +RiskObjectKind Kind
        +string? Registration
        +string? Make
        +string? Model
        +string? Address
    }
    class PolicyTerms {
        <<value object>>
        +Guid PolicyId
        +LineOfBusiness Line
        +MarketCode Market
        +Currency Currency
        +DateOnly InceptionDate
        +DateOnly ExpiryDate
        +DateOnly? CancellationDate
        +Money Excess
    }
    class Repairer {
        <<entity, read-only>>
        +Guid Id
        +string Name
        +RepairerType Type
        +MarketCode Market
    }
    class Vendor {
        <<entity, read-only>>
        +Guid Id
        +string Name
        +VendorType Type
        +MarketCode Market
    }
    class DocumentRecord {
        <<record, append-only>>
        +Guid Id
        +Guid ClaimId
        +DocumentType Type
        +string OriginalFileName
        +long SizeBytes
        +string ContentType
        +string StorageKey
        +Guid UploadedBy
        +DateTimeOffset UploadedAt
        +Create(Guid claimId, ClaimNumber claimNumber, string? confirmedNumber, DocumentType type, FileFacts file, Actor actor, CommandContext ctx)$ Result~DocumentRecord~
    }
    class FileSignature {
        <<domain service>>
        +Detect(ReadOnlySpan~byte~ header)$ DetectedFileKind
    }
    class DocumentFileRules {
        <<domain service>>
        +Check(DetectedFileKind kind, long sizeBytes, BusinessDefaultsSnapshot d)$ DomainError?
    }
    class Message {
        <<record, append-only>>
        +Guid Id
        +long Sequence
        +Guid ClaimId
        +Guid RepairerId
        +MessageDirection Direction
        +string Text
        +Guid RecordedBy
        +DateTimeOffset OccurredAt
        +IReadOnlyList~Guid~ AttachmentDocumentIds
        +CreateOutbound(Guid claimId, MarketCode claimMarket, Repairer to, string? text, Actor actor, CommandContext ctx)$ Result~Message~
        +LogInbound(Guid claimId, MarketCode claimMarket, Repairer from, string? text, Actor actor, CommandContext ctx)$ Result~Message~
        +CheckAttachmentCount(Actor actor, int count, BusinessDefaultsSnapshot d)$ DomainError?
    }
    class Letter {
        <<record, append-only>>
        +Guid Id
        +Guid ClaimId
        +Guid TriggerAuditEventId
        +RecipientType RecipientType
        +Guid RecipientId
        +string RecipientName
        +string Channel
        +LetterTemplateKey TemplateKey
        +string Subject
        +string Body
        +DateTimeOffset CreatedAt
        +string Status
    }
    class ILetterComposer {
        <<interface>>
        +Compose(LetterFacts facts) IReadOnlyList~LetterContent~
    }
    class LetterComposer {
        <<domain service>>
        +Compose(LetterFacts facts) IReadOnlyList~LetterContent~
    }
    class LetterFacts {
        <<abstract value object>>
        +string Trigger
        +ClaimNumber ClaimNumber
        +MarketCode Market
    }
    class LetterContent {
        <<value object>>
        +RecipientType RecipientType
        +Guid RecipientId
        +string RecipientName
        +LetterTemplateKey TemplateKey
        +string Subject
        +string Body
    }
    class AuditEvent {
        <<record, append-only>>
        +Guid Id
        +Guid ClaimId
        +AuditEventType Type
        +Guid? ActorId
        +DateTimeOffset OccurredAt
        +int? ClaimVersion
        +AuditSummary Summary
        +string? Reason
        +LinkedEntity? Link
        +Guid? RelatedEventId
    }
    class AuditSummary {
        <<value object>>
        +IReadOnlyList~AuditChange~ Changes
        +IReadOnlyDictionary~string, string~ Facts
    }
    class AuditSummaryBuilder {
        +Status(ClaimStatus before, ClaimStatus after) AuditSummaryBuilder
        +Assignee(Guid? before, Guid after) AuditSummaryBuilder
        +Money(string field, Money? before, Money after) AuditSummaryBuilder
        +Date(string field, DateOnly? before, DateOnly? after) AuditSummaryBuilder
        +Code(string field, string code) AuditSummaryBuilder
        +Build() AuditSummary
    }
    class User {
        <<entity>>
        +Guid Id
        +string Username
        +string DisplayName
        +Role Role
        +string PasswordHash
    }
    Policy *-- RiskObject
    Policy --> Policyholder
    Policy ..> PolicyTerms : projects
    DocumentRecord ..> DocumentFileRules
    DocumentFileRules ..> FileSignature
    Message --> Repairer
    Message ..> DocumentRecord : attachments
    LetterComposer ..|> ILetterComposer
    LetterComposer ..> LetterFacts
    LetterComposer ..> LetterContent
    Letter ..> AuditEvent : triggerEvent
    AuditEvent *-- AuditSummary
    AuditSummaryBuilder ..> AuditSummary
```

Other supporting enumerations: `RiskObjectKind` (`Vehicle`, `Property`); `RepairerType` (`MotorRepairer`, `PropertyContractor`); `VendorType` (`Surveyor`, `Assessor`, `Legal`); `DocumentType` (`Photo`, `RepairEstimate`, `Invoice`, `PoliceIncidentReport`, `ProofOfOwnership`, `Correspondence`, `Other`, labels from configuration); `DetectedFileKind` (`Pdf`, `Jpeg`, `Png`, `Unknown`); `MessageDirection` (`Outbound`, `Inbound`); `RecipientType` (`Claimant`, `Repairer`); `LetterTemplateKey` (`Approved`, `Declined`, `PaymentAdviceClaimant`, `PaymentAdviceRepairer`); `LetterFacts` subtypes `ApprovedLetterFacts` (claimant, policy excess), `DeclinedLetterFacts` (claimant, decline reason label, customer explanation, complaints body), `PaymentConfirmedLetterFacts` (payee, gross, excess applied, net, reference). **S3:** `Message` gains `RecipientType` (`Repairer` | `Claimant`), nullable `RepairerId` and `Subject`.

#### LLD-2.4 Invariants and their owners

Each invariant has exactly one owning method; the guard returns the code in LLD-2.7. "Context" means `CommandContext` (now, business today, configuration snapshot).

| ID | Invariant | Owner (method) | Code on breach | DOM / FR |
|---|---|---|---|---|
| INV-01 | Status changes only along the lifecycle table (LLD-3.1). | `ClaimLifecycle.IsAllowed`, called first by every status method | `INVALID_TRANSITION` | DOM-01, FR-23 |
| INV-02 | `Lodged` may be unassigned; every other status has exactly one assignee; nothing clears the assignee. | `Claim.PickUp`, `Claim.Close` (unassigned Lodged), `Claim.Reopen`, `Claim.TakeOver` set it; DB check `ck_claims_assignee` | — | DOM-35, FR-40 |
| INV-03 | On an assigned claim only the assignee changes status, reserve, follow-up date or payments. | `Claim.EnsureAssignee` | `NOT_ASSIGNEE` | DOM-52, FR-41 |
| INV-04 | The Manager takes no action on a claim (Stretch 2: only approve or reject a payment awaiting approval) and adds no note, message or document. | `Claim.EnsureAdjuster`; the append factories `FileNote.Create`, `Message.CreateOutbound`, `Message.LogInbound`, `Message.CheckAttachmentCount`, `DocumentRecord.Create` (S3: claimant email) each refuse a non-Adjuster first; plus endpoint policy (two layers, HLD-6.1); one unit test per factory | `ROLE_NOT_PERMITTED` | DOM-63, FR-06 |
| INV-05 | A closed claim accepts only reopen and appends. | `Claim.EnsureOpen` | `CLAIM_CLOSED` | DOM-03, FR-37 |
| INV-06 | Pick up only an unassigned `Lodged` claim; it becomes `InAssessment` with the actor as assignee. | `Claim.PickUp` | `INVALID_TRANSITION` | DOM-35, FR-24 |
| INV-07 | Ask for information needs a reason and a follow-up date of today or later. | `Claim.AskForInformation` | `REASON_LENGTH_INVALID`, `FOLLOW_UP_DATE_IN_PAST` | §4.2, FR-25 |
| INV-08 | Information received has no condition and keeps the follow-up date. | `Claim.RecordInformationReceived` | — | FR-26 |
| INV-09 | Approve needs Indemnity outstanding above zero, **except (H50)** on a reopened claim (`ReopenCount` > 0) whose net Confirmed Indemnity paid is above zero: then approval needs nothing outstanding and no reserve change (floors still apply to any reserve change). | `Claim.Approve` (uses `Financials`) | `INDEMNITY_OUTSTANDING_REQUIRED` | DOM-81, DOM-85, H50, FR-27, AC-18.5, EC-06 |
| INV-10 | While a coverage alert is active, every approval needs an override reason (10–1000); without an alert no reason is taken. | `Claim.Approve` + `CoveragePolicy.IsAlertActive` | `COVERAGE_OVERRIDE_REQUIRED`, `REASON_LENGTH_INVALID` | DOM-22, FR-27 |
| INV-11 | Back to assessment needs a reason and is refused while any Indemnity payment is waiting. | `Claim.BackToAssessment` | `PAYMENT_PENDING` | DOM-73, FR-28 |
| INV-12 | No close while any payment (either cost type) is waiting. | `Claim.Close` | `PAYMENT_PENDING` | DOM-73, FR-33 |
| INV-13 | Settled needs net Confirmed Indemnity paid above zero and only from `Approved`; Declined, Withdrawn, Duplicate need it to be zero (Expense ignored). After a late-invoice reopen the path is: reopen → (Expense reserve, Expense payment) → approve under the H50 exception of INV-09 → close as Settled, with no Indemnity reserve movement (AC-18.5). | `Claim.Close` | `INVALID_TRANSITION`, `OUTCOME_MISMATCH` | DOM-02, DOM-83, FR-29, FR-36 |
| INV-14 | Close releases each cost type's remaining reserve (one `Release` per cost type with an amount), in the same command; outstanding is zero after. | `Claim.Close` → `ReleasesOnClose` | — | DOM-02, FR-33, EC-49 |
| INV-15 | Declined needs a listed reason and a customer explanation; `OutsidePolicyPeriod` only with an active alert; reasons excluded for the claim's market (`InformationNotProvided` on IN) are refused. | `ClosureDetails.CreateDeclined` | `DECLINE_DETAILS_REQUIRED`, `OUTSIDE_POLICY_PERIOD_NOT_ALLOWED`, `DECLINE_REASON_NOT_ALLOWED_IN_MARKET`, `REASON_LENGTH_INVALID` | DOM-02, DOM-22, DOM-105, FR-30 |
| INV-16 | Withdrawn needs text; Duplicate needs text and an original that exists, is on the same policy, is another claim and is not currently closed as Duplicate. The original's row is **locked** inside the close transaction (`IClaimStore.LockDuplicateCandidate`: `SELECT … FOR UPDATE`, no version bump) and its outcome re-checked before commit, so two claims cannot be closed as duplicates of each other at once (concurrency integration test). | `ClosureDetails.CreateWithdrawn`, `ClosureDetails.CreateDuplicate` | `REASON_LENGTH_INVALID`, `DUPLICATE_ORIGINAL_INVALID` | §4.2, FR-31, FR-32 |
| INV-17 | Close clears the follow-up date, keeps the assignee, and makes the closing adjuster assignee of an unassigned `Lodged` claim. | `Claim.Close` | — | FR-33, FR-38 |
| INV-18 | Reopen: any adjuster, reason required, becomes assignee, reopen count + 1, closure cleared, no reserve movement, excess not reset. | `Claim.Reopen` | `INVALID_TRANSITION`, `REASON_LENGTH_INVALID` | DOM-85, DOM-91, H33, FR-35 |
| INV-19 | Take over: open, assigned, assignee ≠ actor, actor is an adjuster, reason required; follow-up, reserves and payments untouched. | `Claim.TakeOver` | `TAKE_OVER_NOT_ALLOWED`, `ROLE_NOT_PERMITTED`, `REASON_LENGTH_INVALID` | DOM-106, FR-42, FR-43 |
| INV-20 | Follow-up date only in `InAssessment`, `AwaitingInformation`, `Approved`; today or later; no reason. | `Claim.SetFollowUpDate` | `INVALID_TRANSITION`, `FOLLOW_UP_DATE_IN_PAST` | §4.13, FR-38 |
| INV-21 | Reserve is a history of movements; the new total gives the movement; the same total records nothing (success, no movement, no event, no version change), checked only **after** the role, closed, assignee and status guards, so `CLAIM_CLOSED` and `NOT_ASSIGNEE` still apply first (SME-06); first movement of a cost type is `Initial`. | `Claim.SetReserve` | — | DOM-05, FR-49, FR-50 |
| INV-22 | Reserve changes only in `InAssessment`, `AwaitingInformation`, `Approved`; release only by closing. | `Claim.SetReserve` | `INVALID_TRANSITION` | DOM-61, FR-51 |
| INV-23 | A new reserve total is never below its cost type's floor (paid + waiting) and never negative. | `Claim.SetReserve` via `CostTypeBalance.Floor`; `Money.Parse` | `RESERVE_BELOW_FLOOR`, `AMOUNT_INVALID` | DOM-08, DOM-84, FR-52 |
| INV-24 | Outstanding, available to pay, incurred, paid, remaining excess are derived only. | `Claim.Financials` | — | DOM-06, DOM-68, FR-53 |
| INV-25 | Every amount is in the claim's currency with at most its minor units, digits and one decimal point. | `Money.Parse` | `AMOUNT_INVALID` | DOM-15, DOM-16, FR-120 |
| INV-26 | Indemnity is requested only on `Approved`; Expense in `InAssessment`, `AwaitingInformation`, `Approved`. | `Claim.RequestPayment` | `INDEMNITY_BEFORE_APPROVAL`, `INVALID_TRANSITION` | DOM-09, DOM-82, FR-56 |
| INV-27 | Indemnity to the claim's claimant or a repairer of the claim's market; Expense to a vendor of the claim's market. | `PayeeRules.Check` | `PAYEE_NOT_ALLOWED` | DOM-82, FR-56 |
| INV-28 | Gross above zero; an Indemnity gross no more than remaining excess is refused; nothing recorded on refusal. Order inside `EvaluatePayment`: signed-negative gross → `PAYMENT_AMOUNT_NOT_POSITIVE`; other malformed → `AMOUNT_INVALID`; zero → `PAYMENT_AMOUNT_NOT_POSITIVE`; within excess → `PAYMENT_WITHIN_EXCESS` (AC-36.3; unit test). | `Claim.RequestPayment` + `ExcessCalculator.Split` | `PAYMENT_AMOUNT_NOT_POSITIVE`, `PAYMENT_WITHIN_EXCESS` | DOM-89, FR-59 |
| INV-29 | Net never exceeds available to pay for its cost type, checked under the claim version (so two parallel requests cannot both pass). | `Claim.EvaluatePayment` (request); **re-checked by `Claim.SendPayment`** on every Send (MVP from `Requested`, S2 also from `Authorised`) excluding the payment's own commitment ([DR] §4.7 "Re-checks available to pay"; unreachable today because of the floor, INV-23, kept as a guard) | `PAYMENT_EXCEEDS_OUTSTANDING` (+ gross, excess, net, available) | DOM-07, DOM-50, DOM-67, FR-60, FR-61 |
| INV-30 | A retry links only to a `Failed` payment of the same claim that has no retry yet. Otherwise a retry is a normal new request: it may change cost type, payee and amount, and every request check applies (gross > 0, excess recalculated, net ≤ available to pay, payee kind and market); D-10 is only pre-filled (SME-02). | `Claim.RequestPayment` | `RETRY_TARGET_INVALID` | DOM-71, FR-65 |
| INV-31 | Payment transitions only per LLD-3.2; final states never change. | `Payment.Confirm/Fail/Cancel/Authorise/Reject` | `PAYMENT_INVALID_TRANSITION` | DOM-71, FR-65, FR-66 |
| INV-32 | Send on `Confirmed` and cancel on `Cancelled` return the original result and record nothing. | `Payment.Confirm`, `Payment.Cancel` return `false` (no change) | — | DOM-72, FR-64, FR-66 |
| INV-33 | Payment fields (amounts, payee, cost type, requested instant, number, retry link) never change; no delete. | `Payment` (no setters) + trigger `trg_payments_guard` | — | DOM-10, FR-68 |
| INV-34 | No payment step on a closed claim. | `Claim.EnsureOpen` | `CLAIM_CLOSED` | DOM-73, FR-69 |
| INV-35 | Every versioned command bumps the version exactly once; appends never do. | `Claim.Touch` (called by each successful versioned method) | — | DOM-49, DOM-51, FR-113 |
| INV-36 | Required reasons are 10–1000 characters (configuration). | `ReasonText.Create` | `REASON_LENGTH_INVALID` | §5, FR-39 |
| INV-37 | File notes and messages are 1–4000 characters (configuration). | `BoundedText.Create` (from `FileNote.Create`, `Message.*`) | `TEXT_LENGTH_INVALID` | DOM-31, DOM-53, FR-80, FR-84 |
| INV-38 | A message names one repairer of the claim's market (never a vendor). | `Message.CreateOutbound`, `Message.LogInbound` | `RECIPIENT_NOT_ALLOWED` | DOM-30, DOM-31, FR-79 |
| INV-46 | A repairer message carries at most the configured number of documents (`MaxDocumentsPerMessage`, 3); too many is refused **before any file is written** and nothing is recorded. | `Message.CheckAttachmentCount`, called by `SendRepairerMessage` / `LogRepairerReply` first (SQ-09 note) | `MESSAGE_DOCUMENT_LIMIT_EXCEEDED` | DOM-27, DOM-31, H49 |
| INV-39 | Documents: type required; claim number confirmed; PDF, JPEG or PNG by content; at most the configured size (10,485,760 bytes). | `DocumentRecord.Create`, `DocumentFileRules.Check` | `VALIDATION_FAILED`, `CLAIM_NUMBER_CONFIRMATION_REQUIRED`, `DOCUMENT_TYPE_NOT_ALLOWED`, `DOCUMENT_TOO_LARGE` | DOM-25…27, FR-73…75 |
| INV-40 | One letter per (triggering event, recipient), only for configured triggers; content limited to the event's facts. | `LetterComposer.Compose`; unique index on letters | — | DOM-75…77, FR-86…92 |
| INV-41 | Audit summaries contain no personal data. | `AuditSummaryBuilder` (typed inputs only) | — | DOM-45, FR-112 |
| INV-42 | A claim's currency is the policy's and never changes; a claim is created only by `Claim.Lodge` (internal, used by the seeder; there is no intake), which checks date of loss ≤ reported date ≤ today, line = policy line, risk object matches the line, market and currency from the policy, status `Lodged`, unassigned, version 1. | `Claim.Lodge` (no setter for currency) | seeder fails (programming error) | DOM-15, DOM-20, DOM-21, FR-48, FR-117 |
| INV-43 | **S2:** a payment needs approval if its net, or the claim's net Confirmed + Requested + Authorised including it, is at or above the currency threshold. Decided at request time and kept on the payment. | `PaymentApprovalPolicy.Evaluate` in `Claim.RequestPayment` | — | DOM-69, FR-139 |
| INV-44 | **S2:** only the Manager approves or rejects, only a payment awaiting approval; reject needs a reason. | `Claim.ApprovePayment`, `Claim.RejectPayment` | `NOT_PERMITTED_TO_APPROVE`, `PAYMENT_NOT_AWAITING_APPROVAL`, `REJECT_REASON_REQUIRED` | DOM-69, FR-140 |
| INV-45 | **S2:** Send on a payment awaiting approval is refused; `Authorised` counts as waiting everywhere. | `Claim.SendPayment`; `Payment.IsWaiting` | `APPROVAL_REQUIRED` | DOM-69, FR-141 |

#### LLD-2.5 Guard evaluation order

Every command method checks in this order and stops at the first refusal, so each AC gets its stated message:

1. **Role** — `EnsureAdjuster` (`ROLE_NOT_PERMITTED`); S2 approve/reject: Manager only (`NOT_PERMITTED_TO_APPROVE`).
2. **Closed** — `EnsureOpen` (`CLAIM_CLOSED`), except Reopen (needs `Closed`) and Take over (own code `TAKE_OVER_NOT_ALLOWED`, AC-29.5).
3. **Assignment** — for assignee-only actions on an assigned claim, `EnsureAssignee` (`NOT_ASSIGNEE`, AC-28.1, AC-29.3). Pick up, close of an unassigned `Lodged` claim and Reopen are open to any adjuster.
4. **Status** — `ClaimLifecycle.IsAllowed` (`INVALID_TRANSITION` with the actor's allowed actions, AC-16.4, AC-18.6); Indemnity outside `Approved` gives `INDEMNITY_BEFORE_APPROVAL` (AC-35.2).
5. **Input values** — reason and text lengths, amount format and decimals, follow-up date, close details, payee, duplicate original, retry target.
6. **Figures** — waiting payments (`PAYMENT_PENDING`), outcome vs payments (`OUTCOME_MISMATCH`), outstanding, floor, excess, available to pay.

`PAYMENT_PENDING` is checked before the close details, so a close with a waiting payment always says "A payment is waiting…" (AC-20.4).

#### LLD-2.6 Allowed actions (DOM-01, DOM-52, FR-07)

`AllowedActionsPolicy.For(claim, actor)` returns status-, role- and assignment-based actions; figure-dependent guards (outstanding, floor, excess) are not pre-checked and are refused in place (ui-spec P6). The summary returns the set; the SPA renders exactly it.

| Claim state | Assignee | Other adjuster | Manager |
|---|---|---|---|
| `Lodged`, unassigned | — | `PickUp`, `CloseDeclined`, `CloseWithdrawn`, `CloseDuplicate`, appends | none |
| `InAssessment` | `AskForInformation`, `Approve`, `CloseDeclined`, `CloseWithdrawn`, `CloseDuplicate`, `SetReserve`, `SetFollowUpDate`, `RequestExpensePayment`, `OpenTransferPage`*, appends | `TakeOver`, appends | none |
| `AwaitingInformation` | `RecordInformationReceived`, `CloseDeclined`, `CloseWithdrawn`, `CloseDuplicate`, `SetReserve`, `SetFollowUpDate`, `RequestExpensePayment`, `OpenTransferPage`*, appends | `TakeOver`, appends | none |
| `Approved` | `BackToAssessment`, `CloseSettled`, `CloseDeclined`, `CloseWithdrawn`, `CloseDuplicate`, `SetReserve`, `SetFollowUpDate`, `RequestIndemnityPayment`, `RequestExpensePayment`, `OpenTransferPage`*, appends | `TakeOver`, appends | none |
| `Closed` | `Reopen`, appends | `Reopen`, appends | none |

Appends = `AddFileNote`, `SendRepairerMessage`, `LogRepairerReply`, `AttachDocument` (S3: `EmailClaimant`). `*` only when at least one payment is waiting. `CloseSettled` appears only in `Approved` (AC-05.1, AC-23.2).

`AllowedActionsPolicy.ForPayment(claim, payment, actor)` (assignee of an open claim only; Manager only S2 actions):

| Payment state | Assignee | Manager (S2) |
|---|---|---|
| `Requested`, no approval needed | `Send`, `SimulateBankRejection`, `Cancel` | — |
| `Requested`, awaiting approval (S2) | `Cancel` | `Approve`, `Reject` |
| `Authorised` (S2) | `Send`, `SimulateBankRejection`, `Cancel` | — |
| `Failed`, no linked retry | `Retry` unless the failed payment is **Indemnity and the claim status ≠ `Approved`**; in that case Retry is shown **disabled** with `retryUnavailableReason` = text `RETRY_INDEMNITY_NOT_APPROVED` of LLD-2.7 (DQ-3). Expense can be requested in every assignee state, so no other case exists; `retryUnavailableReason` is null in every other case. Flag (i) stays on until re-approved and retried, or closed | — |
| `Confirmed` | `RecordAsMadeInError` (opens a file note, FR-72) | — |
| `Failed` retried, `Cancelled`, `Rejected` | none | — |

#### LLD-2.7 Domain error catalogue and HTTP mapping

One catalogue (`DomainErrors`) and one mapping table (`ProblemDetailsMapper`, Api). `detail` is the exact wording below (placeholders filled by the server). Codes marked † are named here for EC rows marked "design"; wording marked ‡ is not in [DR] §4.18 and was confirmed by the `insurance-domain-expert` (SME-01, 2026-12-15).

| Code | HTTP | `detail` | Extension members | EC / AC | DOM |
|---|---|---|---|---|---|
| `VALIDATION_FAILED` | 400 | "The request is incomplete or malformed." | `errors` { field: [messages] } (e.g. `followUpDate`: "A follow-up date is required.", `documentType`: "Choose a document type.") | AC-17.2, AC-43.2 | — |
| `IDEMPOTENCY_KEY_REQUIRED` | 400 | "This request needs an Idempotency-Key header." | — | — | DOM-11 |
| `UNAUTHENTICATED` † | 401 | "Your session has ended. Sign in again." | — | EC-46, AC-01.5 | DOM-64 |
| `SIGN_IN_FAILED` † | 401 | "Sign-in failed. Check your details and try again." | — | EC-45, AC-01.3 | DOM-66 |
| `ROLE_NOT_PERMITTED` | 403 | "Claims Managers have view-only access." | — | EC-03, AC-04.2 | DOM-63 |
| `MANAGER_ONLY` † (S1, S2) | 403 | "This page is for the Claims Manager." | — | AC-65.3 | DOM-63 |
| `NOT_ASSIGNEE` | 403 | "Only {assignee} can do this. You can take over the claim with a reason, or add notes, messages and documents." | `assignee` {id, displayName} | EC-02 | DOM-52 |
| `NOT_PERMITTED_TO_APPROVE` (S2) | 403 | "Only the Claims Manager can approve or reject a payment." | — | EC-54 | DOM-69 |
| `ROUTE_NOT_FOUND` † | 404 | "There is no such address." | — | — | SEC-03 (unknown `/api/*` path; never `index.html`) |
| `CLAIM_NOT_FOUND` † | 404 | "No claim has the number {claimNumber}." | — | EC-44, AC-12.3 | DOM-107 |
| `CLAIM_NOT_FOUND` † (route-constraint variant) | 404 | "No claim has this number." (fixed; the value is not echoed, SEC-11) | — | EC-44, AC-12.3 | DOM-107; answered by the `/api` fallback for a value failing the `{claimNumber}` constraint |
| `PAYMENT_NOT_FOUND` † | 404 | "This claim has no payment #{paymentNumber}." ‡ | — | — | — |
| `DOCUMENT_NOT_FOUND` †, `LETTER_NOT_FOUND` † | 404 | "This document is not on this claim." ‡ / "This letter is not on this claim." ‡ | — | — | — |
| `INVALID_TRANSITION` | 409 | "That step isn't allowed from {status}." | `status`, `allowedActions` [ClaimAction] | EC-01 | DOM-01 |
| `CLAIM_CLOSED` | 409 | "This claim is closed. Reopen it first." | — | EC-04 | DOM-03 |
| `PAYMENT_PENDING` | 409 | "A payment is waiting. Send or cancel it first." | — | EC-16, EC-17, EC-59 | DOM-73 |
| `INDEMNITY_BEFORE_APPROVAL` † | 409 | "Indemnity can be paid only on an approved claim." | — | EC-11 | DOM-09 |
| `TAKE_OVER_NOT_ALLOWED` † | 409 | "Only an open claim assigned to someone else can be taken over." | — | EC-21 | DOM-106 |
| `PAYMENT_INVALID_TRANSITION` † | 409 | "That step isn't allowed for a payment that is {paymentStatus}. Confirmed, failed and cancelled payments are final." ‡ (second sentence only when the payment is in a final state) | `paymentStatus` | AC-39.3, AC-40.2 | DOM-71 |
| `APPROVAL_REQUIRED` (S2) | 409 | "This payment is awaiting approval by the Claims Manager. It can be sent once approved." | — | EC-56 | DOM-69 |
| `PAYMENT_NOT_AWAITING_APPROVAL` † (S2) | 409 | "This payment is not awaiting approval." | — | EC-57 | DOM-69 |
| `STALE_VERSION` | 412 | "Updated by {displayName} at {HH:mm} UTC. Review the changes and try again." | `currentVersion`, `changedBy` {id, displayName}, `changedAt` | EC-24, EC-25, EC-34 | DOM-49 |
| `STALE_VERSION` (own Send variant, DQ-5) | 412 | "This payment was already sent by you at {HH:mm} UTC. No second payment was made. Refresh to see it." | as above + `paymentNumber` | EC-33 | DOM-49, DOM-72 |
| `DOCUMENT_TOO_LARGE` † | 413 | "Only PDF, JPG or PNG up to 10 MB." | — | EC-27 | DOM-27 |
| `REQUEST_TOO_LARGE` † | 413 | "This request is too large." | — | — | HLD-6.2 413 row (not a business code; SDN §1.10 names no code for it, so it is added here) |
| `DOCUMENT_TYPE_NOT_ALLOWED` † | 415 | "Only PDF, JPG or PNG up to 10 MB." | — | EC-27 | DOM-27 |
| `COVERAGE_OVERRIDE_REQUIRED` | 422 | "Cover alert: give an override reason to approve." | — | EC-05 | DOM-22 |
| `INDEMNITY_OUTSTANDING_REQUIRED` † | 422 | "Set an Indemnity reserve above what is already paid first." | — | EC-06 | DOM-81 |
| `PAYMENT_EXCEEDS_OUTSTANDING` | 422 | "Gross {gross} − excess {excess} = net {net}. Net exceeds available to pay ({available}). Raise the reserve first." | `gross`, `excessApplied`, `net`, `availableToPay` (MoneyDto) | EC-07, EC-34 | DOM-07, DOM-67 |
| `PAYMENT_AMOUNT_NOT_POSITIVE` † | 422 | "The amount must be more than zero." | — | EC-48 | DOM-89 |
| `PAYMENT_WITHIN_EXCESS` | 422 | "This amount is absorbed by the policy excess." | — | EC-08, EC-09 | DOM-89 |
| `PAYEE_NOT_ALLOWED` † | 422 | "Indemnity goes to the claimant or a repairer; Expense to a vendor, in {market}." | — | EC-12 | DOM-82 |
| `AMOUNT_INVALID` † | 422 | "Amounts on this claim are in {currency} with {minorUnits} decimals." | — | EC-13, AC-61.2, AC-61.3, AC-32.9 | DOM-15, DOM-16 |
| `RESERVE_BELOW_FLOOR` † | 422 | "The reserve can't be lower than paid and waiting payments ({floor})." | `floor` (MoneyDto) | EC-14 | DOM-08 |
| `OUTSIDE_POLICY_PERIOD_NOT_ALLOWED` † | 422 | "Outside policy period can be chosen only when a coverage alert is active." | — | EC-18 | DOM-22 |
| `DECLINE_REASON_NOT_ALLOWED_IN_MARKET` † | 422 | "On India claims, decide on the facts available; 'Information not provided' can't be used." | — | EC-19 | DOM-105, H42 |
| `DECLINE_DETAILS_REQUIRED` † | 422 | "Choose a decline reason and write the explanation for the customer." | — | EC-20 | DOM-02 |
| `OUTCOME_MISMATCH` † | 422 | "This outcome doesn't match the payments on the claim." | — | EC-22 | DOM-02 |
| `DUPLICATE_ORIGINAL_INVALID` † | 422 | "The original must be another claim on the same policy, not itself a duplicate." | — | EC-23 | §4.2 |
| `REASON_LENGTH_INVALID` † | 422 | "Give a reason of {min}–{max} characters." (10–1000) | `field` | EC-29, AC-27.1 | §5 |
| `FOLLOW_UP_DATE_IN_PAST` † | 422 | "The follow-up date must be today or later." | — | EC-30 | §4.13 |
| `TEXT_LENGTH_INVALID` † | 422 | "Write {min}–{max} characters." ‡ (1–4000) | `field` (`text`) | EC-31 | DOM-31, DOM-53 |
| `RECIPIENT_NOT_ALLOWED` † | 422 | "Choose a partner repairer in {market}. Vendors can't receive messages." ‡ (second sentence only when a vendor id was sent) | — | AC-46.1 | DOM-31 |
| `MESSAGE_DOCUMENT_LIMIT_EXCEEDED` † | 422 | "Attach up to {maxDocuments} documents per message." (3 by default, H49) | `maxDocuments` | — | DOM-27, DOM-31, H49 |
| `RETRY_TARGET_INVALID` † | 422 | "Retry is only available on a failed payment that has not been retried. Request a new payment instead." ‡ | — | AC-39.4 | DOM-71 |
| `CLAIM_NUMBER_CONFIRMATION_REQUIRED` † | 422 | "Confirm the claim number to attach." | — | AC-43.3, EC-53 | DOM-26 |
| `REJECT_REASON_REQUIRED` (S2) | 422 | "Give a reason of 10–1000 characters to reject this payment." | — | EC-55 | DOM-69 |
| `RETRY_INDEMNITY_NOT_APPROVED` (server-owned text, not a refusal) | — | "Indemnity can be paid only on an approved claim. Approve the claim again to retry." | returned as `PaymentSummaryDto.retryUnavailableReason` | — | DOM-09, DOM-71, DQ-3 |
| `IDEMPOTENCY_KEY_REUSED` | 422 | "This request key was already used for a different request." | — | — | DOM-11 |
| `IF_MATCH_REQUIRED` † | 428 | "This change needs the claim version it was based on. Reload the claim and try again." | — | — | DOM-49 |
| `INTERNAL_ERROR` † | 500 | "Something went wrong. Try again." | `traceId` only | — | — |

Every body also carries `type` (`https://protectyou.local/problems/{code-in-kebab-case}`), `title` (short constant per code), `status`, `code` and `traceId` (HLD-6.2). 409 versus 422 follows ADR-0009: the claim's current state (status, assignment, waiting payments, payment state) → 409; the values sent (amounts, reasons, choices) → 422; HLD-6.2 places "outcome mismatch" and "invalid duplicate" in 422, which this table keeps.

**Domain warnings (computed on read; not errors and not flags).** Sent as data in the claim summary; the SPA renders the text below with the formatted amount (money formatting as everywhere, HLD-6.7).

| Warning | Summary field | Text | Shown | Trace |
|---|---|---|---|---|
| Excess not yet deducted | `excessNotYetDeducted` (non-null) | "Excess {amount} not yet deducted. It comes off the next Indemnity payment or a retry." | claim page (header area) and D-05 step 2; never blocks | H51, DOM-91, AC-30.3, LD-22 |

#### LLD-2.8 Flag rules (computed on read, ADR-0006)

`ClaimFlagFacts` is the projection every flag reads (one row per claim): `Status`, `Market`, `FollowUpDate`, `ReportedAt`, `DateOfLoss`, `InceptionDate`, `ExpiryDate`, `CancellationDate`, `HasThreadAwaitingReply`, `LastHandoverAt` (latest `PickedUp` or `Reopened` audit instant), `LastIndemnityMovementAt` (latest non-`Release` Indemnity movement), `ReopenCount`, `IndemnityPaid` (sum of net `Confirmed` Indemnity, H50), `HasUnretriedFailedPayment`, `OldestRequestedPaymentAt`; S4 adds `IndemnityReserve`, `PolicyExcess`, `Line`. `FlagEvaluationContext` carries `Today`, `Now`, and per-market cut-off instants (`Now − PickUpOverdueHours`, `Now − PaymentNeedsActionHours`). `FlagRules` exposes one `Expression<Func<ClaimFlagFacts, bool>>` per flag, built from the context:

| Flag | Predicate (open = status ≠ `Closed`) | DOM / FR | AC |
|---|---|---|---|
| (a) `FollowUpOverdue` | open ∧ `FollowUpDate` ≠ null ∧ `FollowUpDate` < `Today` | DOM-36(a), FR-96 | AC-52.2…52.4 |
| (b) `ReplyOwed` | `HasThreadAwaitingReply` (any status, closed included) | DOM-36(b), FR-97 | AC-52.5…52.8 |
| (c) `PickUpOverdue` | `Status` = `Lodged` ∧ `ReportedAt` < `PickUpCutoff(Market)` (strictly more than 48 h) | DOM-36(c), FR-98 | AC-52.9…52.12 |
| (e) `CoverageAlert` | `DateOfLoss` < `InceptionDate` ∨ `DateOfLoss` > `ExpiryDate` ∨ (`CancellationDate` ≠ null ∧ `DateOfLoss` ≥ `CancellationDate`) — same rule as `CoveragePolicy.IsAlertActive`; any status, closed included, informational only, never blocks (SME-07) | DOM-22, FR-46, FR-99 | AC-31.1…31.5 |
| (g) `NoReserveSet` | `Status` ∉ {`Lodged`, `Closed`} ∧ ¬(`ReopenCount` > 0 ∧ `IndemnityPaid` > 0) ∧ (`LastIndemnityMovementAt` = null ∨ `LastIndemnityMovementAt` < `LastHandoverAt`) (H50 exception) | DOM-36(g), H50, FR-100 | AC-16.2, AC-24.2, AC-18.5, AC-52.13…52.15 |
| (h) `NoFollowUpDate` | `Status` ∉ {`Lodged`, `Closed`} ∧ `FollowUpDate` = null | DOM-36(h), FR-101 | AC-52.16…52.18 |
| (i) `PaymentNeedsAction` | open ∧ (`HasUnretriedFailedPayment` ∨ (`OldestRequestedPaymentAt` ≠ null ∧ `OldestRequestedPaymentAt` < `PaymentCutoff(Market)`)) | DOM-36(i), FR-102 | AC-52.19…52.23 |
| S4 advisory `SurveyorRequired` | open ∧ `Market` = IN ∧ `Line` = `Motor` ∧ `IndemnityReserve + PolicyExcess` > configured threshold (INR 50,000.00) | DOM-102, FR-144 | AC-69.1…69.6 |

- `PickUpCutoff(Market)` and `PaymentCutoff(Market)` are built by `FlagRules` as a conditional expression over the market codes in the snapshot (`Market == "UK" ? cutUK : Market == "IE" ? cutIE : …`), which EF translates to `CASE`. Values come from configuration (VN-02).
- `IsFlagged` = the OR of the seven predicates; the advisory is excluded from `IsFlagged`, ordering, counts and the dashboard (AC-69.6).
- Facts projection (Infrastructure, `EfFlagFactsQuery`): `HasThreadAwaitingReply` = exists an inbound repairer message of the claim with no later message (by `occurred_at`, `sequence`) in the same (claim, repairer) thread; `HasUnretriedFailedPayment` = exists a `Failed` payment with no payment whose `retry_of_payment_id` points to it; `OldestRequestedPaymentAt` = min `requested_at` over `Requested` payments, **including** S2 payments awaiting approval (measured from the request instant; the SPA's flag text says "awaiting Manager approval" for those) and **excluding** `Authorised` (DQ-2); `IndemnityPaid` = sum of `net_amount` over `Confirmed` Indemnity payments; `LastHandoverAt` = max audit `occurred_at` for event types `PickedUp`, `Reopened`; `LastIndemnityMovementAt` = max movement `occurred_at` (Indemnity, kind ≠ `Release`).
- **Fallback (RK-2, HLD-9.9, ADR-0006; order decided by the `solution-architect`, SA-05):** the first read-side task prototypes the flag query. If a fact does not translate, the task records it and raises it to the `software-architect` before using a fallback, in this order. **Step 1 (preferred):** hand-write only the untranslatable **fact** (for example latest message direction per thread, failed payment with no retry) as one parameterized SQL statement in `EfFlagFactsQuery`, composed into the LINQ query with EF Core `FromSql` (never string concatenation); the Domain predicate stays the only definition of the rule, and filtering, flagged-first ordering and paging still run in PostgreSQL; the SQL derives facts only, with no thresholds and no clock reads (the reference instant and thresholds are parameters). **Step 2 (only if step 1 cannot be composed):** one hand-written query for all flag facts in the query service. Both stay in Infrastructure and both have an integration test asserting agreement with the in-memory predicates for every seeded claim.

#### LLD-2.9 Letters (DOM-75…78)

| Trigger (configured) | Raised by | Recipients | Template | Content (only these facts) | FR |
|---|---|---|---|---|---|
| `Approved` | `ClaimApproved` | Claimant | `Approved` | Claim number, "approved", policy excess | FR-86(a), FR-88 |
| `Declined` | `ClaimClosed` with outcome Declined | Claimant | `Declined` | Claim number, decline reason label, customer explanation, last line = complaints body of the claim's market | FR-86(b), FR-89 |
| `PaymentConfirmed` | `PaymentSent` to Claimant | Claimant | `PaymentAdviceClaimant` | Claim number, payment reference, gross, excess applied, net | FR-86(c), FR-90 |
| `PaymentConfirmed` | `PaymentSent` to Repairer | Repairer | `PaymentAdviceRepairer` | Claim number, reference, invoice amount (gross), amount paid (net), balance to collect from the policyholder (excess applied) | FR-90, US-50 |
| — | `PaymentSent` to Vendor | none | — | — | AC-49.7 |

`LetterWriter` (Application) asks `ILetterComposer` for contents when the event carries `LetterFacts` and the trigger is in the configured list; each content becomes one `Letter` row with `TriggerAuditEventId` = the command's audit event id. If `Compose` throws, `LetterWriter` writes instead one `NotificationFailed` audit event (no actor, `RelatedEventId` = trigger event) in the same transaction; the command still succeeds (FR-93, AC-51.1). Replays create no letter (the stored response is returned before any domain call; FR-92).

#### LLD-2.10 Audit events (DOM-39, ADR-0004)

| `AuditEventType` | Written by | Bumps version | Summary (non-personal) | `reason` | Link |
|---|---|---|---|---|---|
| `PickedUp` | Pick up | yes | status, assignee before/after | — | Claim |
| `InformationRequested` | Ask for information | yes | status, follow-up date | reason | Claim |
| `InformationReceived` | Information received | yes | status | — | Claim |
| `Approved` | Approve | yes | status; `coverageAlert` true/false | coverage override reason (if any) | Claim |
| `BackToAssessment` | Back to assessment | yes | status | reason | Claim |
| `Closed` | Close | yes | status, outcome, decline reason code, original claim number (Duplicate), each release (cost type, amount, movement id), follow-up cleared, assignee (if set by the close) | Declined: customer explanation; Withdrawn/Duplicate: text | Claim |
| `DuplicateRecorded` | Close as Duplicate (written on the **original**) | no | duplicate claim number | — | Claim (the duplicate) |
| `Reopened` | Reopen | yes | status, previous outcome, reopen count, assignee before/after | reason | Claim |
| `TakenOver` | Take over | yes | assignee before/after | reason | Claim |
| `FollowUpDateSet` | Set follow-up date | yes | follow-up before/after | — | Claim |
| `ReserveSet` | Set reserve | yes | cost type, kind, total before/after, delta | reason | ReserveMovement |
| `PaymentRequested` | Request payment | yes | payment number, cost type, payee type, gross, excess, net, retry-of number; S2 `requiresApproval`, trigger | — | Payment |
| `PaymentSent` | Send | yes | payment number, status, reference, net | — | Payment |
| `PaymentFailed` | Simulate bank rejection | yes | payment number, status, reason code `SimulatedRejection` | — | Payment |
| `PaymentCancelled` | Cancel | yes | payment number, status | reason | Payment |
| `PaymentAuthorised` (S2) | Approve payment | yes | payment number, approver, threshold in force, amount at decision | — | Payment |
| `PaymentRejected` (S2) | Reject payment | yes | payment number, approver, threshold in force, amount at decision | reason | Payment |
| `FileNoteAdded` | Add file note | no | — | — | FileNote |
| `RepairerMessageSent` | Outbound message | no | repairer id, attachment document ids | — | Message |
| `RepairerReplyLogged` | Inbound reply | no | repairer id, attachment document ids | — | Message |
| `DocumentAttached` | Attach document | no | document type, size | — | Document |
| `NotificationFailed` | Letter composition failure | no | template key, recipient type | — | (related event) |
| `ClaimantEmailSent` (S3) | Manual claimant email | no | — | — | Message |

`claim_version` holds the version **after** the change for every row that bumps it (LD-03); it is null otherwise.

### LLD-3 State machines

#### LLD-3.1 Claim lifecycle

```mermaid
stateDiagram-v2
    [*] --> Lodged
    Lodged --> InAssessment: T1 PickUp
    InAssessment --> AwaitingInformation: T2 AskForInformation
    AwaitingInformation --> InAssessment: T3 RecordInformationReceived
    InAssessment --> Approved: T4 Approve
    Approved --> InAssessment: T5 BackToAssessment
    Lodged --> Closed: T6 Close Declined, Withdrawn, Duplicate
    InAssessment --> Closed: T7 Close Declined, Withdrawn, Duplicate
    AwaitingInformation --> Closed: T8 Close Declined, Withdrawn, Duplicate
    Approved --> Closed: T9 Close Settled, Declined, Withdrawn, Duplicate
    Closed --> InAssessment: T10 Reopen
    InAssessment --> InAssessment: T11 TakeOver
    AwaitingInformation --> AwaitingInformation: T11 TakeOver
    Approved --> Approved: T11 TakeOver
    state Closed {
        state outcome <<choice>>
        [*] --> outcome
        outcome --> Settled: from Approved only
        outcome --> Declined
        outcome --> Withdrawn
        outcome --> Duplicate
    }
    note right of Closed
        Appends allowed in every state.
        Reopen allowed for every outcome, Duplicate included.
    end note
```

| ID | From → To | Method / command | Who | Guards in order (code) | Effects | DOM / FR |
|---|---|---|---|---|---|---|
| T1 | `Lodged` → `InAssessment` | `PickUp` | any adjuster | role; status `Lodged` ∧ unassigned (`INVALID_TRANSITION`) | assignee = actor; version + 1; `PickedUp` | DOM-35, DOM-52, FR-24, AC-16.1…16.4 |
| T2 | `InAssessment` → `AwaitingInformation` | `AskForInformation` | assignee | role; open; assignee; status; reason 10–1000; follow-up given (400) and ≥ today (`FOLLOW_UP_DATE_IN_PAST`) | follow-up = date; `InformationRequested` | §4.2, FR-25, AC-17.1…17.3 |
| T3 | `AwaitingInformation` → `InAssessment` | `RecordInformationReceived` | assignee | role; open; assignee; status | follow-up kept; `InformationReceived` | FR-26, AC-17.4 |
| T4 | `InAssessment` → `Approved` | `Approve` | assignee | role; open; assignee; status; alert active ⇒ override reason (`COVERAGE_OVERRIDE_REQUIRED`, length); Indemnity outstanding > 0, or reopened with net Confirmed Indemnity paid > 0 (H50) (`INDEMNITY_OUTSTANDING_REQUIRED`) | `Approved` event; Approved letter (or `NotificationFailed`) | DOM-22, DOM-81, FR-27, AC-18.1…18.6 |
| T5 | `Approved` → `InAssessment` | `BackToAssessment` | assignee | role; open; assignee; status; reason; no waiting Indemnity payment (`PAYMENT_PENDING`) | `BackToAssessment` event; no letter (S23) | DOM-73, FR-28, AC-19.1…19.3, EC-47 |
| T6–T8 | `Lodged` / `InAssessment` / `AwaitingInformation` → `Closed` | `Close` (Declined, Withdrawn, Duplicate) | assignee; any adjuster if unassigned `Lodged` | role; open; assignee (unless unassigned); outcome allowed from status (`INVALID_TRANSITION` for Settled); no waiting payment; close details (LLD-2.4 INV-15, INV-16); net Confirmed Indemnity = 0 (`OUTCOME_MISMATCH`) | releases; follow-up cleared; assignee set if unassigned; closure stored; `Closed` event; Declined letter; Duplicate → `DuplicateRecorded` on the original | DOM-02, DOM-35, DOM-73, FR-30…FR-33, AC-21.x, AC-22.x, AC-23.x |
| T9 | `Approved` → `Closed` | `Close` (any outcome) | assignee | as T6–T8; Settled requires net Confirmed Indemnity > 0 (after a late-invoice reopen reached through T4 under H50, with no Indemnity reserve movement) | as T6–T8 | DOM-02, H50, FR-29, AC-18.5, AC-20.x, AC-22.4 |
| T10 | `Closed` → `InAssessment` | `Reopen` | any adjuster | role; status `Closed` (`INVALID_TRANSITION`); reason | assignee = actor; reopen count + 1; closure cleared; no movement; `Reopened` event | DOM-85, DOM-91, H33, FR-35, AC-24.x |
| T11 | open assigned state → same state | `TakeOver` | adjuster ≠ assignee | role (`ROLE_NOT_PERMITTED`); open ∧ assigned ∧ assignee ≠ actor (`TAKE_OVER_NOT_ALLOWED`); reason | assignee = actor; nothing else; `TakenOver` event | DOM-106, FR-42, FR-43, AC-29.x |

In-state commands (no status change; each versioned, assignee only, open claim): `SetFollowUpDate` (INV-20), `SetReserve` (INV-21…23), `RequestPayment` and the payment steps (LLD-3.2). Status side effects in one place:

| Field | Set by | Kept by | Cleared by |
|---|---|---|---|
| Assignee | T1, T6 (unassigned), T10, T11 | every other command | never |
| Follow-up date | T2, `SetFollowUpDate` | T3, T4, T5, T11 | T6–T9 (close) |
| Closure details | T6–T9 | — | T10 |
| Reopen count | T10 (+1) | all | never |

#### LLD-3.2 Payment lifecycle (MVP and Stretch 2)

```mermaid
stateDiagram-v2
    [*] --> Requested: P1 RequestPayment
    Requested --> Confirmed: P2 SendPayment
    Requested --> Failed: P3 SimulateBankRejection
    Requested --> Cancelled: P4 CancelPayment
    Requested --> Authorised: P5 S2 ApprovePayment
    Requested --> Rejected: P6 S2 RejectPayment
    Authorised --> Confirmed: P7 S2 SendPayment
    Authorised --> Failed: P8 S2 SimulateBankRejection
    Authorised --> Cancelled: P9 S2 CancelPayment
    Confirmed --> [*]
    Failed --> [*]
    Cancelled --> [*]
    Rejected --> [*]
    note right of Requested
        S2 only. RequiresApproval is decided at P1.
        Awaiting approval means Requested with RequiresApproval true.
    end note
```

| ID | Transition | Method | Who | Guards in order (code) | Effects | DOM / FR |
|---|---|---|---|---|---|---|
| P1 | new → `Requested` | `Claim.RequestPayment` | assignee | role; open; assignee; status per cost type (`INVALID_TRANSITION`, `INDEMNITY_BEFORE_APPROVAL`); payee (`PAYEE_NOT_ALLOWED`); retry target (`RETRY_TARGET_INVALID`); signed-negative gross (`PAYMENT_AMOUNT_NOT_POSITIVE`); amount format and decimals (`AMOUNT_INVALID`); gross > 0 (`PAYMENT_AMOUNT_NOT_POSITIVE`); excess absorption (`PAYMENT_WITHIN_EXCESS`); net ≤ available (`PAYMENT_EXCEEDS_OUTSTANDING`); S2 approval need computed. All in `EvaluatePayment` (LD-19) | number = count + 1; gross/excess/net; state change row; `PaymentRequested`; version + 1 | DOM-67, DOM-82, DOM-88, DOM-89, DOM-50, FR-56…FR-62, FR-65 |
| P2 | `Requested` → `Confirmed` | `Claim.SendPayment` | assignee | role; open; assignee; S2: not awaiting approval (`APPROVAL_REQUIRED`); state (`PAYMENT_INVALID_TRANSITION`; already `Confirmed` → no change, LD-09); net ≤ available to pay excluding this payment's own commitment (`PAYMENT_EXCEEDS_OUTSTANDING`, [DR] §4.7) | reference `SIM-…` from `IPaymentReferenceGenerator`; confirmed at = now; `PaymentSent`; payment advice letter (claimant or repairer) | DOM-70, DOM-72, DOM-74, FR-64, FR-70 |
| P3 | `Requested` → `Failed` | `Claim.SimulateBankRejection` | assignee | role; open; assignee; S2: not awaiting approval (`APPROVAL_REQUIRED`); state | failure reason `SimulatedRejection`; amount and excess freed (derived); `PaymentFailed`; no letter | DOM-70, DOM-71, DOM-91, FR-65, FR-67 |
| P4 | `Requested` → `Cancelled` | `Claim.CancelPayment` | assignee | role; open; assignee; reason 10–1000; state (already `Cancelled` → no change) | cancel reason; freed; `PaymentCancelled` | DOM-71, DOM-72, FR-66 |
| P5 | `Requested` → `Authorised` (S2) | `Claim.ApprovePayment` | Manager | role Manager (`NOT_PERMITTED_TO_APPROVE`); open; awaiting approval (`PAYMENT_NOT_AWAITING_APPROVAL`) | state change with approver, threshold in force, amount at decision; `PaymentAuthorised` | DOM-69, FR-140, AC-66.6 |
| P6 | `Requested` → `Rejected` (S2) | `Claim.RejectPayment` | Manager | as P5; reason 10–1000 (`REJECT_REASON_REQUIRED`) | as P5 + reason; freed; `PaymentRejected` | DOM-69, DOM-71, FR-140, AC-66.7, AC-66.8 |
| P7 | `Authorised` → `Confirmed` (S2) | `Claim.SendPayment` | assignee | as P2 | as P2 | DOM-69, FR-141, AC-67.2, AC-67.8 |
| P8 | `Authorised` → `Failed` (S2) | `Claim.SimulateBankRejection` | assignee | as P3 | as P3 | FR-141, AC-67.3 |
| P9 | `Authorised` → `Cancelled` (S2) | `Claim.CancelPayment` | assignee | as P4 | as P4 | FR-141, AC-67.4 |
| — | any final → anything | — | — | `PAYMENT_INVALID_TRANSITION` (except LD-09 repeats) | — | DOM-71, AC-39.3, AC-40.2 |

Every transition bumps the claim version (DOM-74) and appends one `payment_state_changes` row in the same transaction. Take over keeps every payment and approval unchanged (DOM-106, AC-67.7); reopen never revives a final payment (AC-67.9).

### LLD-4 Business defaults (configuration seam, FR-125)

`appsettings.json` section `BusinessDefaults` binds to `BusinessDefaultsOptions` (Infrastructure); `BusinessDefaultsValidator` (`IValidateOptions`, `ValidateOnStart`) refuses to start the host if any rule below fails; `BusinessDefaultsProvider` converts the options once into the Domain's immutable `BusinessDefaultsSnapshot`, exposed by the port `IBusinessDefaults.Current`. Values are those of [DR] §5; none is repeated in code.

| Key | Content | Validation at start-up | Used by |
|---|---|---|---|
| `Currencies[]` | ISO code, minor units | codes unique, 3 upper-case letters; minor units 0–4 | `Money.Parse`, formatting hints in `/api/reference` |
| `Markets[]` | code, currency, complaints body, reference date rule label, pick-up overdue hours, payment needs-action hours (the demo configures UK, IE, FR, AU, US, IN) | **consistency only** (SA-Q4): codes unique; each currency listed in `Currencies`; hours > 0; no fixed market list in code or schema; the six demo markets are guaranteed by the seed data and the seed integrity test | flags (c), (i); Declined letter; `/api/reference` |
| `Reason`, `NoteText`, `MessageText` | min, max characters (10–1000, 1–4000, 1–4000) | 1 ≤ min ≤ max | `ReasonText`, `BoundedText` |
| `DeclineReasons[]` | code, label, excluded markets, requires coverage alert | codes unique; every excluded market exists in `Markets`; the values themselves (`OutsidePolicyPeriod` requires alert, `InformationNotProvided` excludes IN, H42) are configuration, not validator rules | `ClosureDetails.CreateDeclined`, D-05 options |
| `DocumentTypes[]`, `AllowedFileKinds[]`, `MaxDocumentBytes` | labels; `Pdf`, `Jpeg`, `Png` (one list: `DocumentFileRules` checks the `FileSignature` kind against it, and `GetReferenceData` maps it to `ReferenceDataDto.AllowedContentTypes` with the fixed kind→MIME table `Pdf`→`application/pdf`, `Jpeg`→`image/jpeg`, `Png`→`image/png` in `DetectedFileKind`, the same table that sets `documents.content_type`); 10,485,760 | non-empty; size > 0 | `DocumentFileRules`, Kestrel and form limits |
| `MaxDocumentsPerMessage` | 3 (H49) | ≥ 1 | INV-46; E38/E39 request limit derived at start-up (Security, Input limits) |
| `NotificationTriggers[]` | `Approved`, `Declined`, `PaymentConfirmed` | known trigger names only | `LetterWriter` |
| `AgeingBuckets[]` (S1) | 0–7, 8–30, 31–90, >90 | contiguous, ascending | dashboard ageing |
| `InSettlementDays` | 30 (value only, H20) | > 0 | S1 India tile |
| `InMotorSurveyorThreshold` (S4) | INR 50,000.00 | currency INR | `SurveyorAdvisoryRule` |
| `ApprovalThresholds[]` (S2) | per currency amount | one per configured currency | `PaymentApprovalPolicy` |
| `ReplayWindowHours` | how long idempotency records are kept (default 24) | ≥ the token lifetime (`Auth:TokenLifetime`, 8 h) | idempotency cleanup, run only at start-up and by `reseed` (SA-02) |

### LLD-5 Sequence diagrams (key flows)

All commands follow the pipeline of "Architecture & Data Flow" (CP-1…CP-9): **idempotency key → version (If-Match) → business rules in the aggregate → one transaction holding the change, its single audit event, letters and the idempotency record**. Participants: `SPA` (Angular), `API` (endpoint + filters), `CP` (`CommandPipeline`), `UC` (use case), `Idem` (`IIdempotencyStore`), `Store` (`IClaimStore`), `Claim` (aggregate), `UoW` (`IUnitOfWork` over `WorkbenchDbContext`), `DB` (PostgreSQL).

#### SQ-01 Pick up (FR-24, AC-16.1…16.4)

```mermaid
sequenceDiagram
    autonumber
    actor A as Adjuster A
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Idem as IdempotencyStore
    participant Store as ClaimStore
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    participant DB as PostgreSQL
    A->>SPA: Pick up on UK-MOT-000150
    SPA->>API: POST /api/claims/UK-MOT-000150/pick-up, If-Match "4", Idempotency-Key k1
    API->>API: authenticate bearer, policy AdjusterOnly, bind headers
    API->>CP: Execute(PickUpClaim, actor, key k1, expected version 4)
    CP->>Idem: Find(actor, k1)
    Idem-->>CP: none
    CP->>Store: Load(UK-MOT-000150)
    Store->>DB: SELECT claim with reserve movements and payments
    DB-->>Store: row version 4
    Store-->>CP: Claim
    CP->>CP: version 4 equals If-Match
    CP->>Claim: PickUp(actor, now)
    alt claim not Lodged or already assigned
        Claim-->>CP: INVALID_TRANSITION with allowed actions
        CP-->>API: refusal, nothing stored
        API-->>SPA: 409 ProblemDetails INVALID_TRANSITION
    else allowed
        Claim->>Claim: status InAssessment, assignee A, version 5
        Claim-->>CP: ClaimPickedUp event
        CP->>UoW: Begin transaction
        CP->>UoW: add AuditEvent PickedUp with claim_version 5
        CP->>UoW: SaveChanges
        UoW->>DB: UPDATE claims SET status, assignee_id, version 5 WHERE id and version 4
        UoW->>DB: INSERT audit_events
        CP->>CP: assemble ClaimSummary from own writes
        CP->>Idem: Add(actor, k1, fingerprint hash, 200, claim UK-MOT-000150, version 5), no body
        CP->>UoW: Commit
        CP-->>API: 200 summary, ETag "5"
        API-->>SPA: 200 ClaimSummaryDto, ETag "5"
        SPA->>SPA: ClaimStore.summary.set(response)
    end
```

#### SQ-02 Approve with coverage override (FR-27, AC-18.1…18.6, AC-31.3)

```mermaid
sequenceDiagram
    autonumber
    actor A as Assignee
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant Cov as CoveragePolicy
    participant LW as LetterWriter
    participant UoW as UnitOfWork
    A->>SPA: Approve, D-04 shows cover alert, enters override reason
    SPA->>API: POST approve, If-Match "7", Idempotency-Key k2, body coverageOverrideReason
    API->>CP: Execute(ApproveClaim)
    CP->>CP: idempotency lookup, load claim, compare version 7
    CP->>Claim: Approve(actor, policy terms, reason, ctx)
    Claim->>Claim: EnsureAdjuster, EnsureOpen, EnsureAssignee, lifecycle InAssessment to Approved
    Claim->>Cov: IsAlertActive(terms, date of loss)
    Cov-->>Claim: true
    alt reason missing
        Claim-->>CP: COVERAGE_OVERRIDE_REQUIRED
        CP-->>SPA: 422, D-04 stays open with message
    else reason outside 10 to 1000
        Claim-->>CP: REASON_LENGTH_INVALID
        CP-->>SPA: 422
    else Indemnity outstanding is zero
        Claim-->>CP: INDEMNITY_OUTSTANDING_REQUIRED
        CP-->>SPA: 422
    else allowed
        Claim-->>CP: ClaimApproved with reason and ApprovedLetterFacts
        CP->>UoW: Begin, add AuditEvent Approved with reason
        CP->>LW: Write(event, auditEventId)
        alt composer succeeds
            LW->>UoW: add Letter Approved to claimant
        else composer throws
            LW->>UoW: add AuditEvent NotificationFailed, no actor, related to Approved event
        end
        CP->>UoW: SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 200 summary, ETag "8"
    end
```

#### SQ-03 Set reserve with floor (FR-49…FR-52, AC-32.x)

```mermaid
sequenceDiagram
    autonumber
    actor A as Assignee
    participant SPA
    participant API
    participant PV as PreviewReserve use case
    participant Store as ClaimStore
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    A->>SPA: Set Indemnity reserve, types new total 1400.00
    SPA->>API: POST reserves/preview, costType Indemnity, newTotal 1400.00, debounced
    API->>PV: Execute(claimNumber, Indemnity, 1400.00), no key, no If-Match
    PV->>Store: Load(claimNumber)
    Store-->>PV: Claim
    PV->>Claim: PreviewReserve(actor, Indemnity, 1400.00, ctx)
    Claim->>Claim: EvaluateReserve, same guards as SetReserve
    Claim-->>PV: ReservePreview kind Adjustment, delta, floor
    PV-->>API: figures, no unit of work, nothing saved
    API-->>SPA: 200 ReservePreviewDto
    A->>SPA: enters reason, confirms in D-09
    SPA->>API: POST reserves, If-Match "9", Idempotency-Key k3
    API->>CP: Execute(SetReserve)
    CP->>CP: idempotency lookup, load claim, compare version
    CP->>Claim: SetReserve(actor, Indemnity, 1400.00, reason, ctx)
    Claim->>Claim: EvaluateReserve, guards role, open, assignee, status in reserve set
    Claim->>Claim: Money.Parse with currency minor units
    Claim->>Claim: Financials, floor equals paid plus waiting
    alt new total below floor
        Claim-->>CP: RESERVE_BELOW_FLOOR with floor
        CP-->>SPA: 422, D-09 shows floor amount
    else same as current total
        Claim-->>CP: no change, no event
        CP-->>SPA: 200 current summary, version unchanged
    else allowed
        Claim->>Claim: append ReserveMovement Adjustment or Initial
        Claim-->>CP: ReserveSet event
        CP->>UoW: Begin, add AuditEvent ReserveSet linked to movement, SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 200 summary, ETag "10"
    end
```

The "same total" case returns the current summary with no movement, no event and no version change (FR-50 "changes nothing", SME-06); it is tested only after the role, closed, assignee and status guards, so a closed claim or a non-assignee still gets `CLAIM_CLOSED` or `NOT_ASSIGNEE`. Like every no-change outcome (LD-09 natural idempotency included), it writes **no idempotency record** (SQ-12, CP-7): a repeat simply re-evaluates to the same no-change result.

#### SQ-04 Request an Indemnity payment with automatic excess, send, fail and retry (FR-56…FR-67, AC-34.x, AC-36.x, AC-38.x, AC-39.x)

```mermaid
sequenceDiagram
    autonumber
    actor A as Assignee
    participant SPA
    participant API
    participant PV as PreviewPayment use case
    participant Store as ClaimStore
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant Ex as ExcessCalculator
    participant Sim as BankTransferSimulator
    participant LW as LetterWriter
    participant UoW as UnitOfWork
    A->>SPA: Request payment, Indemnity, repairer Northside Motors, gross 1500.00
    SPA->>API: POST payments/preview, debounced
    API->>PV: Execute(claimNumber, instruction), no key, no If-Match
    PV->>Store: Load(claimNumber) with policy terms and payee
    Store-->>PV: Claim
    PV->>Claim: PreviewPayment(actor, instruction, payee, terms, ctx)
    Claim->>Claim: EvaluatePayment, same guards as RequestPayment
    Claim->>Ex: Split(Indemnity, gross 1500.00, remaining excess 500.00)
    Ex-->>Claim: excess 500.00, net 1000.00
    Claim-->>PV: PaymentPreview
    PV-->>API: figures, no unit of work, nothing saved
    API-->>SPA: 200 gross, excess applied, net, available after
    A->>SPA: Confirm in D-10
    SPA->>API: POST payments, If-Match "10", Idempotency-Key k4
    API->>CP: Execute(RequestPayment)
    CP->>CP: idempotency lookup, load claim, compare version
    CP->>Claim: RequestPayment(actor, instruction, payee, terms, ctx)
    Claim->>Claim: EvaluatePayment, guards role, open, assignee, Approved for Indemnity, payee, retry target, amount
    alt gross zero or negative
        Claim-->>SPA: 422 PAYMENT_AMOUNT_NOT_POSITIVE
    else gross within remaining excess
        Claim-->>SPA: 422 PAYMENT_WITHIN_EXCESS
    else net above available to pay
        Claim-->>SPA: 422 PAYMENT_EXCEEDS_OUTSTANDING with gross, excess, net, available
    else allowed
        Claim->>Claim: Payment number 3, status Requested, state change row
        Claim-->>CP: PaymentRequested
        CP->>UoW: Begin, audit event, SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 201 summary with payment 3, ETag "11"
    end
    A->>SPA: Transfer page S-09, Send payment 3
    SPA->>API: POST payments/3/send, If-Match "11", Idempotency-Key k5
    API->>CP: Execute(SendPayment)
    CP->>Sim: NextReference()
    Sim-->>CP: SIM reference
    CP->>Claim: SendPayment(actor, 3, reference, terms, ctx)
    Claim->>Claim: re-check net within available to pay excluding payment 3
    Claim-->>CP: PaymentSent with PaymentConfirmedLetterFacts
    CP->>UoW: Begin, audit event, state change row
    CP->>LW: Write payment advice to claimant
    CP->>UoW: SaveChanges, summary, idempotency record, Commit
    CP-->>SPA: 200 summary, payment 3 Confirmed, ETag "12"
    Note over A,SPA: Alternative path on another payment
    A->>SPA: Simulate bank rejection on payment 4
    SPA->>API: POST payments/4/simulate-rejection, If-Match, Idempotency-Key k6
    API->>CP: Execute(SimulateBankRejection)
    CP->>Claim: SimulateBankRejection(actor, 4, ctx)
    Claim-->>CP: PaymentFailed, excess and commitment freed by derivation
    CP->>UoW: Begin, audit event, state change row, SaveChanges, summary, idempotency record, Commit
    CP-->>SPA: 200 summary, payment 4 Failed with Retry allowed
    A->>SPA: Retry on payment 4, D-10 prefilled
    SPA->>API: POST payments with retryOfPaymentNumber 4, new key k7
    API->>CP: Execute(RequestPayment)
    CP->>Claim: RequestPayment checks payment 4 is Failed and not retried
    Claim-->>CP: PaymentRequested payment 5 linked to 4
    CP-->>SPA: 201 summary, flag payment needs action cleared
```

The reference is generated before the domain call so that the aggregate stays free of infrastructure; it is used only if the transition happens (an unused reference is harmless and never stored).

#### SQ-05 Close as Settled with release and letter rules (FR-29, FR-33, AC-20.x)

```mermaid
sequenceDiagram
    autonumber
    actor A as Assignee
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    A->>SPA: Close, D-05 step 2 shows releases from summary.releaseOnClose and the excess warning if any (H51)
    SPA->>API: POST close, outcome Settled, If-Match "12", Idempotency-Key k8
    API->>CP: Execute(CloseClaim)
    CP->>CP: idempotency lookup, load claim, compare version
    CP->>Claim: Close(actor, request, terms, null, ctx)
    Claim->>Claim: EnsureAdjuster, EnsureOpen, EnsureAssignee
    Claim->>Claim: lifecycle allows Settled only from Approved
    alt any payment Requested
        Claim-->>SPA: 409 PAYMENT_PENDING
    else net Confirmed Indemnity is zero
        Claim-->>SPA: 422 OUTCOME_MISMATCH
    else allowed
        Claim->>Claim: ReleasesOnClose, one Release per cost type with outstanding above zero
        Claim->>Claim: status Closed, outcome Settled, follow-up cleared, version 13
        Claim-->>CP: ClaimClosed with releases, no letter facts
        CP->>UoW: Begin, one AuditEvent Closed listing the releases, release movements linked to it
        CP->>UoW: SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 200 summary, Closed, outstanding zero
    end
```

Close as Declined follows the same path; `ClosureDetails.CreateDeclined` checks reason, explanation, market and alert; the event carries `DeclinedLetterFacts` and `LetterWriter` adds the claimant letter (or `NotificationFailed`). Close as Duplicate loads the original by number first (`IClaimStore.FindDuplicateCandidate`), then inside the close transaction **locks the original's row** (`IClaimStore.LockDuplicateCandidate`, `SELECT … FOR UPDATE`, no version bump) and re-checks that it is not closed as Duplicate (else `DUPLICATE_ORIGINAL_INVALID`, nothing saved, SAR-1-11), and adds a `DuplicateRecorded` audit event on the original in the same transaction, with `related_event_id` = the `Closed` event (FR-32, FR-109, LD-16); the original's version is not changed (the entry is not a change to the original's status, reserve, follow-up, payments or assignment, so it does not make a view of it stale; confirmed by the `insurance-domain-expert`, SME-05, DOM-39, DOM-51).

#### SQ-06 Reopen (FR-35, AC-24.x)

```mermaid
sequenceDiagram
    autonumber
    actor B as Adjuster B
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    B->>SPA: Reopen on closed IE-MOT-000170, enters reason in D-07
    SPA->>API: POST reopen, If-Match "6", Idempotency-Key k9, body reason
    API->>CP: Execute(ReopenClaim)
    CP->>CP: idempotency lookup, load claim, compare version
    CP->>Claim: Reopen(actor B, reason, ctx)
    alt status is not Closed
        Claim-->>SPA: 409 INVALID_TRANSITION
    else reason outside 10 to 1000
        Claim-->>SPA: 422 REASON_LENGTH_INVALID
    else allowed
        Claim->>Claim: status InAssessment, assignee B, reopen count plus one, closure cleared
        Claim->>Claim: no reserve movement, remaining excess unchanged
        Claim-->>CP: ClaimReopened with previous outcome
        CP->>UoW: Begin, AuditEvent Reopened, SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 200 summary, flags no reserve set and no follow-up date now on
    end
```

#### SQ-07 Take over (FR-42, FR-43, AC-29.x)

```mermaid
sequenceDiagram
    autonumber
    actor B as Adjuster B
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    B->>SPA: Opens claim assigned to A, sees NOT_ASSIGNEE banner and Take over
    B->>SPA: Take over, reason in D-08
    SPA->>API: POST take-over, If-Match "14", Idempotency-Key k10
    API->>CP: Execute(TakeOverClaim)
    CP->>CP: idempotency lookup, load claim, compare version
    CP->>Claim: TakeOver(actor B, reason, ctx)
    alt Manager
        Claim-->>SPA: 403 ROLE_NOT_PERMITTED
    else closed, unassigned or already B
        Claim-->>SPA: 409 TAKE_OVER_NOT_ALLOWED
    else allowed
        Claim->>Claim: assignee B, follow-up, reserves and payments unchanged
        Claim-->>CP: ClaimTakenOver with former and new assignee
        CP->>UoW: Begin, AuditEvent TakenOver, SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 200 summary, B may now send or cancel Requested payments
    end
    Note over B,SPA: A, still on an older view, then acts and receives 412 STALE_VERSION naming B
```

#### SQ-08 Two users at once: stale version, idempotent replay and the race (FR-61, FR-62, FR-113, AC-37.x, AC-57.x)

```mermaid
sequenceDiagram
    autonumber
    actor A as Adjuster A
    actor B as Adjuster B
    participant API
    participant CP as CommandPipeline
    participant Idem as IdempotencyStore
    participant DB as PostgreSQL
    Note over A,B: Both opened the claim at version 10
    B->>API: POST reserves, If-Match "10", key kB
    API->>CP: Execute
    CP->>DB: transaction, UPDATE claims WHERE version 10, commit version 11
    CP-->>B: 200, ETag "11"
    A->>API: POST payments, If-Match "10", key kA
    API->>CP: Execute
    CP->>Idem: Find(A, kA)
    Idem-->>CP: none
    CP->>CP: loaded version 11 differs from 10
    CP->>DB: SELECT audit event WHERE claim_version 11
    CP-->>A: 412 STALE_VERSION, Updated by B at 10:42 UTC, currentVersion 11
    Note over A,API: Lost response, same request sent again with the same key
    A->>API: POST payments, If-Match "11", key kA2
    API->>CP: Execute
    CP->>DB: commit payment, idempotency record for kA2
    CP--xA: response lost in transit
    A->>API: retry POST payments, If-Match "11", key kA2
    API->>CP: Execute
    CP->>Idem: Find(A, kA2)
    Idem-->>CP: stored 201, claim, payment 4, version 12
    CP->>CP: fingerprint hash equals stored hash
    CP->>CP: re-assemble current summary through the read side
    CP-->>A: 201 replay, current summary and current ETag, no second payment, no letter
    Note over A,B: Race, both pass the version check at version 12 in parallel
    par A requests payment
        A->>API: POST payments, If-Match "12", key kA3
    and B requests payment
        B->>API: POST payments, If-Match "12", key kB3
    end
    API->>DB: A commits first, UPDATE WHERE version 12 affects one row
    API->>DB: B UPDATE WHERE version 12 affects zero rows
    DB-->>CP: concurrency failure for B, rollback
    CP->>Idem: Find(B, kB3) again
    Idem-->>CP: none
    CP-->>B: 412 STALE_VERSION naming A, nothing recorded
```

Same key with a different body → 422 `IDEMPOTENCY_KEY_REUSED`. A unique violation on `(actor_id, idempotency_key)` (the same key sent twice in parallel) is treated like a concurrency failure: rollback, look the key up again and replay (CP-8). After any non-`Saved` outcome the change tracker is cleared before the re-lookup, so a replay or the 412 is built from committed state only (SAR-4-01). **Race test RACE-PARALLEL** (integration, `Barrier` so both requests pass CP-5 at the same version): (a) two different payment requests on one claim, (b) the same request with the same key twice; in every run the loser receives either 412 `STALE_VERSION` naming the winner, or a replay whose body matches the committed state (payment numbers, `version`, `ETag`), **never 500**; afterwards the claim holds exactly one new version, one audit event per version and no orphan payment; repeated 20 times per case.

#### SQ-09 Document upload, write then commit (FR-73…FR-77, AC-43.x, AC-44.x)

```mermaid
sequenceDiagram
    autonumber
    actor A as Any adjuster
    participant SPA
    participant API
    participant UC as AttachDocument
    participant Idem as IdempotencyStore
    participant Rules as DocumentFileRules
    participant Files as LocalDiskDocumentStore
    participant UoW as UnitOfWork
    A->>SPA: Attach, choose type, file, confirm claim number in D-14
    SPA->>SPA: refuse more than MaxDocumentBytes or not PDF, JPG, PNG before sending
    SPA->>API: POST documents multipart, Idempotency-Key k11, no If-Match
    API->>API: Kestrel limit derived at start-up, exceeded gives 413 DOCUMENT_TOO_LARGE ProblemDetails
    API->>UC: Execute(form fields, file stream)
    UC->>UC: DocumentRecord role check, Manager refused with ROLE_NOT_PERMITTED
    UC->>Idem: Find(actor, k11)
    alt record exists
        UC->>UC: stream file to SHA-256 only, nothing written, build fingerprint
        alt same fingerprint
            UC-->>SPA: 201 replay, document re-read plus current flags
        else different fingerprint
            UC-->>SPA: 422 IDEMPOTENCY_KEY_REUSED
        end
    else no record
        UC->>UC: load claim header, no version check
        alt type missing
            UC-->>SPA: 400 VALIDATION_FAILED documentType
        else number not confirmed or different
            UC-->>SPA: 422 CLAIM_NUMBER_CONFIRMATION_REQUIRED
        else fields valid
            UC->>Rules: Check(FileSignature.Detect(first 8 bytes))
            alt not PDF, JPEG or PNG by content
                UC-->>SPA: 415 DOCUMENT_TYPE_NOT_ALLOWED, nothing written
            else kind accepted
                UC->>Files: Write(new storage key) while counting bytes and hashing
                alt byte count reaches MaxDocumentBytes plus one
                    UC->>Files: abort and Delete(storage key)
                    UC-->>SPA: 413 DOCUMENT_TOO_LARGE
                else file complete
                    UC->>UC: fingerprint from form fields and file SHA-256
                    UC->>UoW: Begin, DocumentRecord, AuditEvent DocumentAttached, idempotency record, Commit
                    alt unique violation on actor and key, parallel twin committed
                        UoW-->>UC: rolled back, change tracker cleared
                        UC->>Files: Delete(storage key)
                        UC->>Idem: Find(actor, k11) again
                        UC-->>SPA: 201 replay or 422 IDEMPOTENCY_KEY_REUSED, never 500
                    else other commit failure
                        UoW-->>UC: rolled back
                        UC->>Files: Delete(storage key) best effort
                        UC-->>SPA: 500, no record and no visible document
                    else committed
                        UC-->>SPA: 201 AppendResponse document plus flags, claim version unchanged
                    end
                end
            end
        end
    end
    Note over Files: OrphanFileSweeper at start-up removes files older than one hour with no document row
```

**Multipart fingerprint (CP-3 for E38, E39, E40):** SHA-256 over the method, route values, the form fields in canonical order (name-sorted, UTF-8) and the SHA-256 of each file in submitted order, each file hash computed while streaming. Because the file hashes are known only after streaming, the key lookup happens **before** any write: an existing key streams the files to the hash only (nothing written) and then replays or refuses; a new key writes as above. If the key turns out to be reused with a different request after files were written (parallel twin, CP-8), this request's files are deleted before the 422.

Outbound messages and logged replies with attachments use the same flow, **all-or-nothing** (SA-04, ADR-0005): `SendRepairerMessage` / `LogRepairerReply` first call `Message.CheckAttachmentCount(actor, count, defaults)` (role, then `MESSAGE_DOCUMENT_LIMIT_EXCEEDED`, H49; nothing written), then every file is checked and written, then the message, its documents, the attachment links and one `RepairerMessageSent` (or `RepairerReplyLogged`) event commit together; if any check or the transaction fails, every file already written for the message is deleted; documents attached through a message also get no separate `DocumentAttached` event (one action, one record, FR-109).

#### SQ-10 Stretch 2: approve and reject a payment awaiting approval (FR-139…FR-141, AC-66.x, AC-67.x)

```mermaid
sequenceDiagram
    autonumber
    actor M as Claims Manager
    actor A as Assignee
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    A->>API: POST payments, net at or above threshold
    API->>CP: Execute(RequestPayment)
    CP->>Claim: RequestPayment, PaymentApprovalPolicy says approval needed
    Claim-->>CP: Payment Requested with RequiresApproval true
    CP-->>A: 201, payment shows Awaiting approval
    A->>API: POST payments/6/send
    API->>CP: Execute(SendPayment)
    CP->>Claim: SendPayment
    Claim-->>A: 409 APPROVAL_REQUIRED
    M->>SPA: Approvals queue S-11, opens payment 6
    SPA->>API: POST approvals/UK-MOT-000123/6/approve, If-Match, Idempotency-Key k12
    API->>API: policy ManagerOnly
    API->>CP: Execute(ApprovePayment)
    CP->>Claim: ApprovePayment(manager, 6, ctx)
    alt not awaiting approval
        Claim-->>SPA: 409 PAYMENT_NOT_AWAITING_APPROVAL
    else allowed
        Claim->>Claim: status Authorised, state change with threshold and amount at decision
        Claim-->>CP: PaymentAuthorised
        CP->>UoW: Begin, audit event, SaveChanges, summary, idempotency record, Commit
        CP-->>SPA: 200 approval queue row removed
    end
    M->>SPA: Reject payment 7 with reason
    SPA->>API: POST approvals/UK-MOT-000123/7/reject, reason
    API->>CP: Execute(RejectPayment)
    CP->>Claim: RejectPayment(manager, 7, reason, ctx)
    alt reason missing or short
        Claim-->>SPA: 422 REJECT_REASON_REQUIRED
    else allowed
        Claim-->>CP: PaymentRejected, commitment and excess freed
        CP-->>SPA: 200
    end
    A->>API: POST payments/6/send
    CP->>Claim: SendPayment re-checks net within available to pay excluding payment 6
    Claim-->>A: 200 Confirmed, payment advice letter
```

#### SQ-11 Failed request outcome unknown in the browser (FR-62, ui-spec P8)

```mermaid
sequenceDiagram
    autonumber
    actor A as Assignee
    participant Dlg as RequestPaymentDialog
    participant Cmd as CommandSubmission
    participant API
    A->>Dlg: Confirm request
    Dlg->>Cmd: submit(body), key k13 created at confirm step
    Cmd->>API: POST payments, Idempotency-Key k13
    API--xCmd: network error, no status
    Cmd->>Cmd: state unknownOutcome, keep key k13
    Cmd-->>Dlg: show Check again, never Pay again
    A->>Dlg: Check again
    Dlg->>Cmd: retry()
    Cmd->>API: POST payments, same body, same key k13
    alt first attempt had committed
        API-->>Cmd: 201 replay, stored status, current summary and ETag
    else first attempt never arrived
        API-->>Cmd: 201 new payment
    end
    Cmd-->>Dlg: succeeded, ClaimStore.summary.set(body)
```

#### SQ-12 Simple versioned command (generic, CP-1…CP-9)

Used by every versioned command without its own diagram; `{Method}` is the domain method of the mapping table below.

```mermaid
sequenceDiagram
    autonumber
    actor U as Assignee
    participant SPA
    participant API
    participant CP as CommandPipeline
    participant Idem as IdempotencyStore
    participant Store as ClaimStore
    participant Claim as Claim aggregate
    participant UoW as UnitOfWork
    U->>SPA: confirm dialog
    SPA->>API: POST route, If-Match version, Idempotency-Key, body
    API->>API: CP-1 authenticate and policy, CP-2 headers and binding
    API->>CP: Execute(use case, actor, key, expected version)
    CP->>Idem: CP-3 Find(actor, key)
    alt stored with same fingerprint
        CP->>CP: re-assemble current summary
        CP-->>SPA: stored status, current summary, current ETag
    else stored with different fingerprint
        CP-->>SPA: 422 IDEMPOTENCY_KEY_REUSED
    else not stored
        CP->>Store: CP-4 Load(claimNumber)
        Store-->>CP: Claim
        alt CP-5 version differs
            CP-->>SPA: 412 STALE_VERSION with who and when
        else same version
            CP->>Claim: CP-6 Method(actor, input, ctx)
            alt refused
                Claim-->>CP: DomainError
                CP-->>SPA: 4xx ProblemDetails, nothing stored
            else no change, LD-09 or same reserve total
                Claim-->>CP: no event
                CP-->>SPA: 200 current summary, unchanged ETag, no transaction, no idempotency record
            else changed
                Claim-->>CP: domain event, version plus one
                CP->>UoW: CP-7 Begin, audit event, letters, SaveChanges, outcome reference, Commit
                alt CP-8 concurrency failure or key unique violation
                    UoW-->>CP: rolled back, change tracker cleared, SaveOutcome
                    CP->>Idem: Find(actor, key) again, committed state only
                    CP-->>SPA: replay, or 412 STALE_VERSION
                else committed
                    CP-->>SPA: CP-9 200 or 201, summary, new ETag
                end
            end
        end
    end
```

| Transition / command | Domain method | Use case (Application) | Endpoint | Sequence |
|---|---|---|---|---|
| T1 pick up | `Claim.PickUp` | `PickUpClaim` | E23 | SQ-01 |
| T2 ask for information | `Claim.AskForInformation` | `AskForInformation` | E24 | SQ-12 |
| T3 information received | `Claim.RecordInformationReceived` | `RecordInformationReceived` | E25 | SQ-12 |
| T4 approve | `Claim.Approve` | `ApproveClaim` | E26 | SQ-02 |
| T5 back to assessment | `Claim.BackToAssessment` | `MoveBackToAssessment` | E27 | SQ-12 |
| T6–T8 close Declined, Withdrawn, Duplicate | `Claim.Close` | `CloseClaim` | E28 | SQ-05 (+ note), SQ-12 |
| T9 close (Settled and others) | `Claim.Close` | `CloseClaim` | E28 | SQ-05 |
| T10 reopen | `Claim.Reopen` | `ReopenClaim` | E29 | SQ-06 |
| T11 take over | `Claim.TakeOver` | `TakeOverClaim` | E30 | SQ-07 |
| set follow-up date | `Claim.SetFollowUpDate` | `SetFollowUpDate` | E31 | SQ-12 |
| set reserve (+ preview) | `Claim.SetReserve` (`PreviewReserve`) | `SetReserve` (`PreviewReserve`) | E32 (E21) | SQ-03 |
| P1 request payment (+ preview, retry) | `Claim.RequestPayment` (`PreviewPayment`) | `RequestPayment` (`PreviewPayment`) | E33 (E22) | SQ-04 |
| P2 send | `Claim.SendPayment` | `SendPayment` | E34 | SQ-04 |
| P3 simulate bank rejection | `Claim.SimulateBankRejection` | `SimulateBankRejection` | E35 | SQ-04 |
| P4 cancel | `Claim.CancelPayment` | `CancelPayment` | E36 | SQ-12 |
| P5, P6 approve, reject payment «S2» | `Claim.ApprovePayment`, `Claim.RejectPayment` | `ApprovePayment`, `RejectPayment` | E43, E44 | SQ-10 |
| P7–P9 from `Authorised` «S2» | `SendPayment`, `SimulateBankRejection`, `CancelPayment` | as P2–P4 | E34–E36 | SQ-10, SQ-12 |
| appends (note, message, reply, document) | `FileNote.Create`, `Message.*`, `DocumentRecord.Create` | `AddFileNote`, `SendRepairerMessage`, `LogRepairerReply`, `AttachDocument` | E37–E40 | SQ-09 (CP without CP-5) |

### LLD-6 Read side

Queries live behind Application contracts (`ICaseloadQueries`, `IClaimReadModel`, `IHistoryQueries`, S1 `IDashboardQueries`, S2 `IApprovalQueueQueries`) implemented in Infrastructure with `AsNoTracking` LINQ projections; no aggregate is loaded for a list (CQRS-lite, HLD-3.3). Every list and dashboard response carries `asOf` (the instant the query ran, FR-17).

| Query | Rows | Filters | Order (FR) | Paging | Statements |
|---|---|---|---|---|---|
| My open claims (E06) | open claims with assignee = me, plus closed claims with assignee = me and `ReplyOwed` (FR-08) | status, market | flagged first; follow-up date ascending with nulls last inside each group; reported ascending (FR-13) | `page` (1-based), `pageSize` 1–50 (default 50; outside → 400 `VALIDATION_FAILED`, HLD-6.13) | rows, count, per-currency outstanding totals |
| Unassigned (E07) | `Lodged`, no assignee | market | reported ascending (FR-09) | as above | rows, count, totals |
| All open claims (E08) | every open claim | status, market, `assigneeId` (FR-103) | as FR-13 | as above | rows, count, totals (Indemnity, Expense, total per currency) |
| Open summary (E09) | aggregate only | — | — | — | per currency → market → line: Indemnity and Expense outstanding and incurred, total per currency (FR-104); counts by status and by flag (FR-105); unassigned `Lodged` count (FR-106) |
| Closed claims (E10) | `Closed` | market (FR-12; status is always Closed) | closed instant descending (latest `Closed` audit event, FR-10) | as above | rows, count |
| Claim summary (E11) | one claim, all summary facts, financials, flags, allowed actions, payments with allowed actions, release on close, section counts (LD-21), excess-not-yet-deducted warning (LD-22, derived in memory from the loaded payments) | — | — | — | aggregate load + read model (policy, claimant, last-change event); the five section counts are correlated `COUNT(*)` subqueries inside the same read-model projection, so the statement count stays fixed (NFR-12h) |
| History (E12) | audit events of one claim | — | `order=newest` (default): `occurred_at` desc, `sequence` desc (LD-16); `order=oldest`: both asc (ui-spec S-08h order toggle, OQ-UI-06) | keyset: `cursor` (`{order}|{occurredAt}|{sequence}` base64url of the last row, continuing in the chosen order), `limit` 1–50, default 50; unknown `order`, bad `cursor`, or a cursor whose order differs from `order` → 400 `VALIDATION_FAILED` (SAR-4-02); the SPA resets the cursor when the order is toggled | one |
| S1 dashboard (E41) | aggregates | market, line, `adjusterId`, `periodFrom`, `periodTo` (always the **claim's reported date**, H48) | — | — | one statement per tile group (fixed count) |
| S2 approval queue (E42) | payments `Requested` with `requires_approval` | market | requested ascending | as above | rows, count |

The three list statements (rows, count, per-currency totals) run in one read-only `REPEATABLE READ` transaction (LD-11, SA-03). Claim age = whole UTC days between the business today and the reported date (`ClaimAge.Days`, computed in C# on the page rows, FR-15). Flags: each row projects `ClaimFlagFacts` and the seven predicates (LLD-2.8) into booleans in SQL; `isFlagged` is used in `ORDER BY`. The per-currency totals use the same filtered set without paging (FR-16).

### LLD-7 Document storage

- `IDocumentStore` (Application port): `OpenWrite(storageKey)`, `OpenRead(storageKey)`, `Delete(storageKey)`, `ListOlderThan(instant)`. `LocalDiskDocumentStore` roots at the configured `Documents:RootPath` (outside the web root) and stores each file as `{yyyy}/{MM}/{documentId:N}` with no extension; the original name is stored only in the row (DOM-26). **Every** method first checks the key against `^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z` (`RegexOptions.CultureInvariant`, ASCII digits only, `\z` so a trailing newline fails, SEC-19) and only then combines; the result of `Path.GetFullPath(Path.Combine(root, key))` must start with the full root **plus a trailing directory separator** (so `C:\docs2` is not under `C:\docs`), compared `OrdinalIgnoreCase` on Windows and `Ordinal` elsewhere; otherwise it throws (defence in depth; keys are server-generated, SEC-06, SEC-19).
- **Root validation at start-up (SEC-06):** `appsettings.json` sets `Documents:RootPath` to `%LOCALAPPDATA%\ProtectYou\documents` (HLD-6.10); the options binder passes the value through `Environment.ExpandEnvironmentVariables` before validation (CI sets an absolute path, so nothing expands there). `DocumentRootValidator` (part of options validation, host refuses to start on failure) requires the root to be absolute, not a drive root, not the user-profile folder itself, and not inside the repository (any ancestor containing `.git`) or the web root; it creates the folder if missing. In CI the root is the runner's temporary folder (ADR-0014).
- **Streaming upload (SEC-05):** E38–E40 take no form-binding parameters: they read `Request.Body` with `MultipartReader` (boundary from `MediaTypeHeaderValue`), so nothing is buffered to `%TEMP%` and no antiforgery metadata is attached (bearer auth, CSRF not applicable; if form binding is ever used, `.DisableAntiforgery()` is explicit with that reason). Rules while reading:
  - The SPA appends every text field to `FormData` **before** the files, in this order (SAR-3-05c): E40 `documentType`, `confirmedClaimNumber`, then `file`; E38/E39 `repairerId`, `text`, `confirmedClaimNumber`, then one `documentTypes[]` field per file in file order, then the `files[]` sections. The SPA **always** sends `confirmedClaimNumber` when the request carries a file, empty if the user typed nothing (SEC-20). A file section before any of these fields, a field after a file, `documentTypes[]` count different from the file count, or an absent `confirmedClaimNumber` with files → 400 `VALIDATION_FAILED`, nothing written (malformed request). A `confirmedClaimNumber` that is present but empty or different → 422 `CLAIM_NUMBER_CONFIRMATION_REQUIRED` before any file is written (rule failure, AC-43.3, EC-53, SQ-09).
  - Each non-file field is capped at 16 KB (covers 4,000 characters in UTF-8); an unknown section name → 400; a repeated scalar field → 400.
  - File sections are counted as they arrive: the (`MaxDocumentsPerMessage` + 1)th file → 422 `MESSAGE_DOCUMENT_LIMIT_EXCEEDED` before it is written, and files already written by this request are deleted; E40 accepts exactly one file.
  - Each file is written while counting bytes and cut off at `MaxDocumentBytes + 1` → 413 `DOCUMENT_TOO_LARGE`, partial file deleted.
  - `MultipartBoundaryLengthLimit` and `HeadersLengthLimit` keep their defaults.
  - Integration test **UPLOAD-NO-RESIDUE**: an oversize file, a too-many-files message and a fields-after-file request each leave no file in the document root and none in the host's temp folder: the test host sets `ASPNETCORE_TEMP` to a dedicated per-test folder and the test snapshots that folder, not the shared `Path.GetTempPath()` (SAR-3-05b).
- `FileSignature.Detect` reads the first 8 bytes: PDF `25 50 44 46 2D`; JPEG `FF D8 FF`; PNG `89 50 4E 47 0D 0A 1A 0A`; anything else (HEIC included) is `Unknown` (FR-75, AC-44.x). The client's `Content-Type` and extension are ignored for the decision; the stored `content_type` is derived from the detected kind.
- Downloads (E16) stream with `TypedResults.Stream(stream, contentType: row.ContentType, fileDownloadName: row.OriginalFileName)`, so the framework writes `Content-Disposition: attachment` with RFC 5987 encoding (never string concatenation, SEC-08), plus `X-Content-Type-Options: nosniff` and `Cache-Control: no-store` (HLD-7).
- **File name normalisation on upload (SEC-08):** keep the last path segment only (split on `/` and `\`), remove control characters (`char.IsControl`), trim, cap at 255 characters, and use `document.{ext}` (ext from the detected kind) if empty. Column check `ck_doc_name_len` `char_length(original_file_name) between 1 and 255`. The name is personal-data-bearing: never logged and never in audit summaries (LD-12, SEC-12).
- Performance target: NFR-12j's 3 s from submit to stored and listed applies **per 10 MB file** (a message with 3 files about 9 s); an oversize file is refused by the browser before sending and by the server within 300 ms of its headers (Kestrel limit).
- Sweep: `OrphanFileSweeper` runs once at start-up (and from the `reseed` verb) and deletes files older than one hour that have no `documents` row (write-then-commit failures, HLD-6.10). Safety (SEC-06): it enumerates with `EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }`, so junctions and symbolic links are neither followed nor deleted; it deletes only files whose root-relative path (with `/` separators) matches the storage-key pattern exactly; it never deletes folders. Unit test: a decoy file with another name, a key-shaped file at the wrong depth, a key-shaped name with a trailing newline (Linux only), and a link to an outside folder holding a key-shaped file all survive the sweep. The link is made with `Directory.CreateSymbolicLink`, which works on Windows and on the Linux CI runner, so the test is meaningful in CI (SEC-19).

### LLD-8 Traceability: user story → design elements

| US | Domain (methods, invariants) | Endpoints | Angular | Sequence / table |
|---|---|---|---|---|
| US-01 | `User`, `IPasswordVerifier`, `ITokenIssuer` | E01, E02 | `LoginPageComponent`, `SessionStore`, `startRedirectGuard` | Security |
| US-02 | — (per-tab token) | E01 | `SessionStore` (sessionStorage), `ShellComponent` | Security |
| US-03 | `Actor` from token; `AuditEvent.ActorId`; `FileNote.AuthorId`; `Message.RecordedBy` | all commands | `HistorySectionComponent` | AUTH-ACTOR |
| US-04 | INV-04 `EnsureAdjuster` | E06…E45 policies | `roleGuard`, `ClaimStore.isViewOnly` | Security matrix |
| US-05 | `AllowedActionsPolicy` | E11 `allowedActions` | `ClaimHeaderComponent` | LLD-2.6 |
| US-06 | `FlagRules` (b) for closed with reply owed | E06 | `CaseloadPageComponent` | LLD-6 |
| US-07 | — | E07 | `CaseloadPageComponent` | LLD-6 |
| US-08 | `FlagRules.IsFlagged` ordering | E06, E08 | `ListFiltersComponent` | LLD-6 |
| US-09 | `Money` per currency | `PageDto.totals` | `CurrencyTotalsComponent` | LLD-6 |
| US-10 | — | `asOf` on lists | `AsOfComponent` | LLD-6 |
| US-11 | `ClosureDetails` | E10, E11 | `CaseloadPageComponent` (closed), closed banner | LLD-6 |
| US-12 | `ClaimNumber.Normalize` | E11 (404 `CLAIM_NOT_FOUND`) | `ClaimSearchComponent`, `NotFoundPageComponent` | LD-01 |
| US-13 | `Claim.Financials`, `ClaimAge` | E11 | `ClaimHeaderComponent`, `SummarySectionComponent` | — |
| US-14 | `Claimant` (read-only) | E11 only; list rows carry name only | `SummarySectionComponent` | — |
| US-15 | `AuditEvent`, `LinkedEntity` | E12 | `HistorySectionComponent` | LLD-2.10 |
| US-16 | `Claim.PickUp` INV-06 | E23 | action bar (D-01) | SQ-01, T1 |
| US-17 | `AskForInformation`, `RecordInformationReceived` INV-07, INV-08 | E24, E25 | D-02, D-03 | T2, T3 |
| US-18 | `Claim.Approve`, `CoveragePolicy` INV-09, INV-10 | E26 | `ApproveDialogComponent` | SQ-02, T4 |
| US-19 | `Claim.BackToAssessment` INV-11 | E27 | `BackToAssessmentDialogComponent` | T5 |
| US-20 | `Claim.Close` INV-12…INV-14 | E28 | `CloseClaimDialogComponent` | SQ-05, T9 |
| US-21 | `ClosureDetails.CreateDeclined` INV-15; `LetterComposer` | E28 | `CloseClaimDialogComponent` | T6–T9, LLD-2.9 |
| US-22 | `CreateWithdrawn`, `CreateDuplicate` INV-16; `DuplicateRecorded` | E28 | `CloseClaimDialogComponent` | SQ-05 note |
| US-23 | `Claim.Close` on unassigned `Lodged` INV-17 | E28 | `CloseClaimDialogComponent` | T6 |
| US-24 | `Claim.Reopen` INV-18 | E29 | `ReopenDialogComponent` | SQ-06, T10 |
| US-25 | `EnsureOpen` INV-05 | E23–E36 refuse; E37–E40 accept | closed banner | LLD-2.6 |
| US-26 | `Claim.SetFollowUpDate` INV-20 | E31 | `FollowUpDateDialogComponent` | LLD-3.1 side effects |
| US-27 | `ReasonText` INV-36 | all reason fields | `ReasonFieldComponent` | LLD-2.7 |
| US-28 | `EnsureAssignee` INV-03 | 403 `NOT_ASSIGNEE`; appends open to all | non-assignee line | AUTH-403-ASSIGNEE |
| US-29 | `Claim.TakeOver` INV-19 | E30 | `TakeOverDialogComponent` | SQ-07, T11 |
| US-30 | `Policy`, `PolicyTerms` (read-only); `ClaimFinancials.RemainingExcess`, `ExcessNotYetDeducted` (AC-30.2, AC-30.3, H51) | E11 `policy`, `excessNotYetDeducted` | `SummarySectionComponent`, `ClaimHeaderComponent` warning, D-05 step 2 | LD-22 |
| US-31 | `CoveragePolicy.IsAlertActive`, flag (e) | E11, lists | `FlagChipsComponent`, D-04 | LLD-2.8 |
| US-32 | `Claim.SetReserve`, `PreviewReserve` INV-21…INV-23 | E21, E32, E13 | `SetReserveDialogComponent`, `FinancialsSectionComponent` | SQ-03 |
| US-33 | `ClaimFinancials`, `CostTypeBalance` INV-24 | E11 `financials` | `MoneyTableComponent` | LLD-2.2 derivations |
| US-34 | `RequestPayment`, `ExcessCalculator` INV-26…INV-29 | E22, E33 | `RequestPaymentDialogComponent` | SQ-04, P1 |
| US-35 | `RequestPayment` (Expense) INV-26 | E33 | `RequestPaymentDialogComponent` | P1 |
| US-36 | INV-28, INV-29 | E33 422s | `RefusalAlertComponent` | LLD-2.7 |
| US-37 | version check INV-29; idempotency CP-3, CP-8 | E33 | `CommandSubmission` | SQ-08, SQ-11 |
| US-38 | `SendPayment`, `Payment.Confirm` INV-32 | E34 | `TransferPageComponent`, `SendPaymentDialogComponent` | SQ-04, P2 |
| US-39 | `SimulateBankRejection`, retry link INV-30 | E35, E33 | `SimulateRejectionDialogComponent`, D-10 retry | SQ-04, P3 |
| US-40 | `CancelPayment` INV-31, INV-32 | E36 | `CancelPaymentDialogComponent` | P4 |
| US-41 | `Payment` immutable INV-33; `PaymentStateChange` | E14 | `PaymentsSectionComponent` | LD-08, trigger |
| US-42 | `PaymentAction.RecordAsMadeInError` → note | E37 | `FileNoteDialogComponent` (pre-filled) | LLD-2.6 |
| US-43 | `DocumentRecord.Create` INV-39 | E40 | `AttachDocumentDialogComponent` | SQ-09 |
| US-44 | `FileSignature`, `DocumentFileRules` | E40 413/415 | `AttachDocumentDialogComponent` | LLD-7 |
| US-45 | append-only `documents` | E15, E16 | `DocumentsSectionComponent` | Security (blob download) |
| US-46 | `Message.CreateOutbound` INV-37, INV-38 | E04, E38 | `RepairerMessageDialogComponent` | SQ-09 note |
| US-47 | `Message.LogInbound` | E39 | `LogReplyDialogComponent` | — |
| US-48 | `FileNote.Create` INV-37 | E37, E18 | `FileNoteDialogComponent`, `NotesSectionComponent` | — |
| US-49 | `LetterComposer`, `Letter` INV-40 | E19, E20 | `LettersSectionComponent`, `LetterDialogComponent` | LLD-2.9 |
| US-50 | `PaymentAdviceRepairer` template | E19, E20 | `LetterDialogComponent` | LLD-2.9 |
| US-51 | `LetterWriter` → `NotificationFailed` | E12 | `HistorySectionComponent` | SQ-02 |
| US-52 | `FlagRules`, `ClaimFlagFacts` | lists, E11 | `FlagChipsComponent` | LLD-2.8 |
| US-53 | — | E08 | `OpenClaimsPageComponent` | LLD-6 |
| US-54 | `Money` per currency | E09 | `ExposureSummaryComponent` | LLD-6 |
| US-55 | flag and status counts | E09 | `CountStripComponent` | LLD-6 |
| US-56 | `AuditEvent`, `AuditSummaryBuilder` INV-41 | E12 | `HistorySectionComponent` | LLD-2.10, triggers |
| US-57 | `Claim.Version` INV-35; LD-03 | 412 on E23–E36 | `StaleChangePanelComponent` | SQ-08 |
| US-58 | `ClaimSummaryAssembler` | command responses | `ClaimStore.applyCommandResult` | CP-7 |
| US-59 | `Money` (no cross-currency arithmetic) | `MoneyDto` | `MoneyComponent` | LLD-2.1 |
| US-60 | `CurrencyTable` | E03 | `MoneyPipe` (`en-IN`) | Formatting |
| US-61 | `Money.Parse` INV-25 | 422 `AMOUNT_INVALID` | `AmountFieldComponent` | LLD-2.1 |
| US-62 | `BusinessCalendar.Today` | `businessToday` | `ShellComponent`, date pipes | — |
| US-63 | `payeeMaskedLabel` generated | E11 | `TransferCardComponent`, `LoginPageComponent` banner | — |
| US-64 | aggregate methods used by `DemoSeeder` | `reseed` verb | — | Seed outline |
| US-65 (S1) | `FlagRules`, `ClaimAge`, configuration buckets | E41 | `DashboardPageComponent` + tiles | LLD-6 |
| US-66 (S2) | `ApprovePayment`, `RejectPayment` INV-44 | E42…E44 | `ApprovalQueuePageComponent`, D-20, D-21 | SQ-10, P5, P6 |
| US-67 (S2) | `PaymentApprovalPolicy` INV-43, INV-45 | E33, E34 | `PaymentsSectionComponent`, D-10 notice | SQ-10, P7–P9 |
| US-68 (S3) | `Message` claimant variant | E45 | `RepairerMessageDialogComponent` | migration 0005 |
| US-69 (S4) | `SurveyorAdvisoryRule` | E11 `surveyorAdvisory` | `ClaimHeaderComponent` advisory chip | LLD-2.8 |

### LLD-9 Traceability: business rules → owning element

| DOM / rule | Owning design element |
|---|---|
| DOM-01, DOM-03, H9 | `ClaimLifecycle`, `Claim.EnsureOpen`, LLD-3.1 |
| DOM-02 | `Claim.Close`, `ReleasesOnClose`, `ClosureDetails` (INV-12…INV-16) |
| DOM-05, DOM-08, DOM-12, DOM-61, DOM-84 | `Claim.SetReserve`, `ReserveMovement`, `CostTypeBalance.Floor` |
| DOM-06, DOM-07, DOM-68, DOM-80, DOM-90 | `Claim.Financials`, `ClaimFinancials` |
| DOM-09, DOM-67, DOM-82 | `Claim.RequestPayment`, `PayeeRules` |
| DOM-10, DOM-74 | `Payment`, `PaymentStateChange`, `payments_guard` trigger |
| DOM-11, DOM-72 | `CommandPipeline` CP-3/CP-8, `idempotency_records`, LD-09 |
| DOM-14…DOM-17, DOM-100 | `Money`, `Currency`, `CurrencyTable`, `MoneyPipe` |
| DOM-18, DOM-22 | `CoveragePolicy`, flag (e), `ClosureDetails.CreateDeclined` |
| DOM-19, DOM-23, DOM-54, DOM-55 | `Policy`, `RiskObject`, `ck_policies_risk` |
| DOM-20, DOM-21 | `ck_claims_loss_date`, `DemoSeeder` checks |
| DOM-25…DOM-28 | `DocumentRecord`, `DocumentFileRules`, `FileSignature`, SQ-09 |
| DOM-30…DOM-33 | `Repairer`, `Message`, reminder text in D-15 |
| DOM-35, DOM-52, DOM-106 | `Claim.PickUp`, `EnsureAssignee`, `Claim.TakeOver`, `ck_claims_assignee` |
| DOM-36, DOM-101 | `FlagRules`, `ClaimFlagFacts`, `FlagEvaluationContext` |
| DOM-37, DOM-38 | read queries (LLD-6), `ClaimAge` |
| DOM-39…DOM-42, DOM-45 | `AuditEvent`, `AuditSummaryBuilder`, append-only triggers |
| DOM-43, DOM-44, DOM-46 | `DemoSeeder` (fictional), `payeeMaskedLabel`, list rows with claimant name only |
| DOM-49…DOM-51 | `Claim.Version`, CP-5, CP-8, appends without If-Match |
| DOM-53 | `FileNote` |
| DOM-58 | `ClaimSummaryAssembler`, `asOf` |
| DOM-59 | `DemoSeeder`, `reseed` |
| DOM-62…DOM-66 | Security (bearer token, roles, per-tab session, generic sign-in failure) |
| DOM-69 (S2) | `PaymentApprovalPolicy`, `Claim.ApprovePayment`, `Claim.RejectPayment` |
| DOM-70, DOM-71, DOM-73 | `Claim.SendPayment`, `SimulateBankRejection`, `CancelPayment`, `BankTransferSimulator` |
| DOM-75…DOM-78 | `LetterComposer`, `LetterWriter`, `letters` |
| DOM-79 (S3) | `Message` claimant variant, migration 0005 |
| DOM-81, DOM-83, DOM-85 | `Claim.Approve`, `Claim.Close`, `Claim.Reopen` |
| DOM-86 | E09 exposure summary |
| DOM-87…DOM-89, DOM-91, DOM-92 | `ExcessCalculator`, remaining excess derivation, `PaymentPreview`; `ClaimFinancials.ExcessNotYetDeducted` (H51, LD-22) |
| DOM-93…DOM-98 (S1) | `IDashboardQueries`, E41 |
| DOM-99, DOM-107 | `ClaimNumber`, `ck_claims_number`, `ux_claims_number` |
| DOM-102 (S4) | `SurveyorAdvisoryRule` |
| DOM-103, H20 | `BusinessDefaultsSnapshot.InSettlementDays` |
| DOM-105, H42 | `DeclineReasonDefinition.ExcludedMarkets` |
| [DR] §5 defaults | `BusinessDefaultsOptions` (LLD-4) |

### LLD-10 Open Questions

All questions raised in revision 1 are **resolved** (2026-12-15). Each answer is applied in the sections named.

| ID | Question (short) | Resolution | Source | Applied in |
|---|---|---|---|---|
| SA-01 | Fonts and icons served locally (OQ-UI-07) | Vendored `woff2` files under `frontend/public/fonts/` with licence files and a provenance note; Roboto unless `ui-spec.md` names another; no package | `solution-architect`, HLD-6.14, HLD-8.2 | Angular "Fonts and icons", Security CSP |
| SA-02 | Technical schema `platform` for idempotency | Accepted as the one exception to HLD-9.1: no business data, only the pipeline uses it; cleanup only at start-up or `reseed`, records kept at least the token lifetime | `solution-architect`, HLD-9.1 | LD-05, LLD-4 `ReplayWindowHours`, Schema `platform` |
| SA-03 | Three statements per list request | Accepted; they run in one read-only `REPEATABLE READ` transaction | `solution-architect`, HLD-5.5, ADR-0006 | LD-11, LLD-6, Query flow |
| SA-04 | Per-message attachment cap and request size | Cap from configuration (`MaxDocumentsPerMessage`); E38/E39 request limit derived at start-up; message and documents all-or-nothing | `solution-architect`, HLD-6.6, ADR-0005; cap value H49 | LLD-4, INV-46, SQ-09 note, E38, Security input limits |
| SA-05 | Fallback if a flag predicate does not translate | Two steps: (1) hand-written parameterized fact composed into LINQ with `FromSql`; (2) whole hand-written query only if (1) cannot compose; agreement test in both | `solution-architect`, RK-2, ADR-0006 | LLD-2.8 |
| SA-06 | Preview endpoints E21, E22 | Accepted: same aggregate method, nothing saved, no key or `If-Match`, figures informational, command's `If-Match` catches changes; SPA previews debounced and cancellable | `solution-architect`, HLD-5.5 | LD-06, Angular stores |
| SME-01 | Wording for codes not in [DR] §4.18 | Exact wording given by the SME | `insurance-domain-expert` | LLD-2.7 |
| SME-02 | May a Retry change cost type, payee or amount? | Yes; it is a new request with all normal checks, only linked to the failed payment; D-10 pre-filled | `insurance-domain-expert` | INV-30 |
| SME-03 | Meaning of the dashboard period | Always the claim's reported date; tiles labelled "claims reported in {period}" | product owner H48 (SME concurred) | LLD-6, `DashboardDto` |
| SME-04 | Counts per free-text reopen reason | Each reopen listed with its reason text, plus total count and the note that every reopen counts; no categories | product owner H47 | `DashboardDto` |
| SME-05 | Does `DuplicateRecorded` bump the original's version? | No; written in the same transaction as the close | `insurance-domain-expert` | SQ-05 note |
| SME-06 | Same reserve total | Success with no movement, no event, no version change; `CLAIM_CLOSED` and `NOT_ASSIGNEE` (and role, status) still checked first | `insurance-domain-expert` | INV-21, SQ-03 note |
| SME-07 | Coverage alert on closed claims | Shown on any status; informational, never blocks | `insurance-domain-expert` | LLD-2.8 flag (e) |
| PO-01 | Cap of 3 documents per message | Up to 3 (configurable); refusal "Attach up to 3 documents per message." with code `MESSAGE_DOCUMENT_LIMIT_EXCEEDED` (422) | product owner H49 | LLD-2.7, INV-46, E38/E39 |

No question is open in this revision.

**Closed in revision 6 (answered by the `insurance-domain-expert`):**

| ID | Question | Answer (applied) |
|---|---|---|
| SME-08 | DOM-59 asked for "excess partly used", which DOM-88/DOM-89 make unreachable (the first accepted Indemnity payment takes all of the remaining excess). | Clarification: remaining excess is always the full excess or 0.00. DOM-59 now reads "excess fully used on one claim (remaining 0.00) and untouched on another"; requirements AC-30.2 corrected. The seed integrity test asserts "fully used" and "untouched" as two separate items (seed outline). No rule changed. |

#### Round 1 response (`software-architect` review, 2026-12-15)

All 22 findings are fixed; none is disputed. Answers used: `solution-architect` SA-Q1…SA-Q4 and SAR-1-04 note (HLD-4, 6.3, 6.6, 6.13, 9.1; ADR-0003, ADR-0013); `insurance-domain-expert` DQ-2, DQ-3, DQ-4, DQ-5; product owner H50 (DQ-1).

| Finding | Change made | Section |
|---|---|---|
| SAR-1-01 (major) | Idempotency record holds the outcome reference only (status, claim id and number, resource reference, committed version, fingerprint hash); no body, no personal or free-text field; replay re-assembles the body from the current state with the current `ETag`; privacy integration test added (SA-Q1, DQ-4) | LD-05; CP-3, CP-7, CP-8; schema `platform.idempotency_records` and ER; SQ-01, SQ-08, SQ-09, SQ-11, SQ-12; migration tests; AUTH-PRIVACY |
| SAR-1-02 (major) | Signed-negative payment gross refused with `PAYMENT_AMOUNT_NOT_POSITIVE` before `Money.Parse`; other malformed stays `AMOUNT_INVALID`; reserves unchanged; unit test | LLD-2.1 notes; INV-28; P1; SQ-04; E22, E33 |
| SAR-1-03 (major) | Preview sequences redrawn: Api → `PreviewReserve` / `PreviewPayment` use case → `ClaimStore.Load` → aggregate → figures → Api → SPA; no unit of work, no idempotency store | SQ-03, SQ-04; Architecture "Appends … Previews" paragraph |
| SAR-1-04 (major) | HTTPS redirection and HSTS removed; loopback plain HTTP, HTTPS by configuration; CSP stated as LLD decision LD-20 | Security "Transport and headers"; LD-20 |
| SAR-1-05 (major) | Role split dropped: one login role, one connection string (SA-Q3); `TRUNCATE` note corrected | Security "Database access"; Append-only enforcement |
| SAR-1-06 (major) | `ReferenceDataDto` gains `NoteText`, `MessageText`, `MaxDocumentsPerMessage`, `AllowedContentTypes`; `ReferenceStore` exposes them; reason, amount and new attachment field read them | API DTOs; Angular stores and components; Security "Input limits" |
| SAR-1-07 (major) | Models moved to `frontend/src/app/core/models/api.models.ts`; contract check path updated | Angular folder layout; TypeScript interfaces |
| SAR-1-08 | MVP Send re-checks available to pay excluding its own commitment (`PAYMENT_EXCEEDS_OUTSTANDING`), listed on E34 without S2 label | INV-29; P2, P7; SQ-04; E34 |
| SAR-1-09 | (a) `ReleasesOnClose` returns `CostTypeRelease(CostType, Money)`; (b) `Message.CheckAttachmentCount` called before the first file write; (c) `ReserveMovement.Reason` is `string?`; (d) retry target checked before the figures; (e) internal `Claim.Lodge` factory with DOM-20/21 checks used by the seeder | LLD-2.1 notes; LLD-2.2/2.3 class diagrams; INV-42, INV-46; P1; SQ-09 note; seed outline |
| SAR-1-10 | Each preview/command pair calls one private evaluator (`EvaluateReserve`, `EvaluatePayment`); unit test that preview figures equal the record | LD-19; Claims class diagram; SQ-03, SQ-04 |
| SAR-1-11 | Original's row locked (`IClaimStore.LockDuplicateCandidate`, `FOR UPDATE`, no version bump) and outcome re-checked inside the close transaction; concurrency test | INV-16; SQ-05 note; CP-7 |
| SAR-1-12 | `audit_events.sequence` identity; history order and cursor `(occurred_at, sequence)`; linked events reference the primary event so it is inserted first | LD-04, LD-16; schema `audit_events` and ER; LLD-6 history |
| SAR-1-13 | Every stretch member labelled «S1»…«S4»; rule that stretch fields, enum values and keys are added only by their stretch task and are absent from the MVP OpenAPI document and `api.models.ts`; TypeScript unions trimmed to MVP | LD-18; class diagrams; API conventions and DTO comments; TypeScript interfaces |
| SAR-1-14 | Generic sequence SQ-12 and a table mapping T1–T11, P1–P9, follow-up date and appends to sequence, use case and endpoint | LLD-5 SQ-12 |
| SAR-1-15 | Every append factory refuses a non-Adjuster with `ROLE_NOT_PERMITTED`; INV-04 owner list extended; one unit test per factory | INV-04; SQ-09; Security policies note |
| SAR-1-16 | (a) multipart fingerprint and key-check timing defined, files deleted on reuse; (b) byte counting with abort at limit + 1, CP-8 path deletes files and replays, never 500; (c) Kestrel 413 mapped to `DOCUMENT_TOO_LARGE`; (d) 401 `UNAUTHENTICATED` from bearer `OnChallenge`; (e) `problemInterceptor` ignores E01's `SIGN_IN_FAILED` | SQ-09 and multipart note; CP-1, CP-8; status code rules; Security; Angular refusal handling |
| SAR-1-17 | `pageSize` 1–50, default 50, else 400; history `limit` 1–50 | LLD-6; status code rules |
| SAR-1-18 | `ck_policies_market` dropped; validator checks consistency only; H42 exclusion is configuration (SA-Q4) | Schema `policy.policies`; LLD-4 |
| SAR-1-19 | `Money.Parse` refuses more than 14 integer digits with `AMOUNT_INVALID`; boundary unit test | LLD-2.1 notes |
| SAR-1-20 | Masked label derived from the payee id hash (LD-17); seed aligned with AC-24.1, AC-34.x, AC-36.x and AC values declared governing; H50 late-invoice claim added | LD-17; API field trace; Seed outline |
| SAR-1-21 | (a) `claimNumber` is a store `signal` set by the page; (b) transfer page has its own `ClaimStore` instance; (c) debounced preview via `toSignal(toObservable(...).pipe(debounceTime(300)))` feeding `httpResource`; (d) contract check through the TypeScript compiler API of the existing `typescript` dev dependency | Angular signal tree and stores; TypeScript interfaces; folder layout |
| SAR-1-22 | Eight schemas; HLD-6.7 for money; HLD-4 / ADR-0013 for `migrate`; HLD-6.10 for the sweep; E35 and E22 refusal lists corrected; `AdjusterOnly` row corrected; inputs line H1–H50 | Migration plan; API conventions and catalogue; LLD-7; Security policies; LLD header |
| DQ-1 → H50 | Reopened claim with net Confirmed Indemnity paid > 0 may be re-approved with nothing outstanding; floors apply; reserve change optional; flag (g) does not apply | INV-09, INV-13; T4, T9; flag (g) predicate and facts; seed |
| DQ-2 | Flag (i) counts `Requested` payments awaiting approval from their request instant; `Authorised` not counted | LLD-2.8 facts |
| DQ-3 | Retry shown disabled with "Indemnity can be paid only on an approved claim. Approve the claim again to retry." (`retryUnavailableReason`) when the status does not allow the failed payment's cost type | LLD-2.6; `PaymentSummaryDto`; TypeScript |
| DQ-5 | 412 for a separate stale Send kept; when the stale-making change is the caller's own Send of that payment, detail "This payment was already sent by you at {HH:mm} UTC. No second payment was made. Refresh to see it." | LLD-2.7; CP-5; E34; Angular refusal handling |

#### Round 2 response (`software-architect` review, 2026-12-15, verdict APPROVED with six minors)

All six minors are fixed; none is disputed.

| Finding | Change made | Section |
|---|---|---|
| SAR-2-01 | Stretch members removed from the MVP C# records `ClaimSummaryDto`, `PaymentSummaryDto`, `PaymentPreviewDto`; kept as `// S2 adds: …` / `// S4 adds: …` comments matching `api.models.ts` one to one; convention text updated | API DTOs; API conventions |
| SAR-2-02 | Retry-unavailable condition narrowed to "failed payment is Indemnity ∧ status ≠ `Approved`"; `retryUnavailableReason` null otherwise; text moved to the catalogue as `RETRY_INDEMNITY_NOT_APPROVED` | LLD-2.6; LLD-2.7; API field trace |
| SAR-2-03 | Own-Send 412 variant only when the audit event at the current version is that payment's `PaymentSent` by the caller; otherwise the generic text naming the latest change; citation EC-33 | CP-5; LLD-2.7 |
| SAR-2-04 | One behaviour: a no-change outcome writes no idempotency record and opens no transaction; SQ-03 note aligned; replayed 201 of E33 (and appends) carries `Location` from `resource_ref` | CP-7; SQ-12; SQ-03 note; Status code rules |
| SAR-2-05 | Kestrel 413 maps to `DOCUMENT_TOO_LARGE` only on E38–E40 (S3 E45 if it takes files); new catalogue code `REQUEST_TOO_LARGE` (413, "This request is too large.") elsewhere, traced to the HLD-6.2 413 row | LLD-2.7; Status code rules; Architecture previews paragraph; Security input limits |
| SAR-2-06 | (a) `LodgeFacts` members defined; (b) one file-kind list with the kind→MIME table shared by `FileSignature`, `documents.content_type` and `ReferenceDataDto.AllowedContentTypes`; (c) Signal tree edge relabelled "same class, separate instance"; (d) H50 seed claim numbered `UK-MOT-000180` | LLD-2.1 notes; LLD-4; Signal state tree; Seed outline |

#### Security and business-fit response (2026-12-15)

Sources: `solution-architect` business-fit sign-off (BF-02, BF-03); `devops-security-engineer` security review (`security-review.md`, SEC-01…SEC-17); product owner decisions SEC-OQ-1…3 ([SDN] §7); HLD SEC notes (HLD-3, 4, 6.13, 7, 8.2, 8.3, 10.1) and ADR-0013/0014; ui-spec §13 OQ-UI-19. All LLD parts are applied, and no finding is disputed. One open domain question arose (SME-08).

| Finding | Change | Section |
|---|---|---|
| BF-02 / SEC-04 | LD-20 rewritten: `style-src 'self' 'unsafe-inline'`, strict `script-src 'self'`, `inlineCritical: false`, CSP on every `index.html` including the fallback, API `default-src 'none'`, COOP; `blob:` removed because documents are only downloaded; Playwright CSP-violation check | LD-20; Security "Other controls"; Authentication "Document download" |
| BF-03 | Seed rows for Withdrawn, Duplicate with the original's `DuplicateRecorded`, Expense paid on an open and on a Declined claim, excess used; integrity test asserts DOM-59 item by item; "partly used" raised as SME-08 | Seed outline; LLD-10 |
| SEC-01 | Loopback-only Kestrel endpoint, `LoopbackBindingCheck` stops a non-loopback host, `AllowedHosts`, `ng serve` defaults; AUTH-HOST test (`Host: evil.example` → 400) | Security "Environments, binding and start-up checks"; tests |
| SEC-02 | Environment allow-list (`Development`, `Demo`), explicit user-secrets, fail fast on missing connection string or demo password, `ReseedGuard` (loopback host) plus test-fixture guard (`protectyou_test`) | Security "Environments…" steps 1–4; "Secrets" |
| SEC-03 | Non-API endpoint table with deliberate `AllowAnonymous`; `/api` fallback returns 404 ProblemDetails; AUTH-COVERAGE anonymous allow-list; AUTH-NONAPI tests | Security "Non-API endpoints"; tests; LLD-2.7 `ROUTE_NOT_FOUND` |
| SEC-05 | `MultipartReader` streaming without form binding or antiforgery; fields before files; 16 KB field cap; unknown sections 400; file count while reading; cut-off at max + 1; UPLOAD-NO-RESIDUE test over the document root and temp | LLD-7 "Streaming upload" |
| SEC-06 | Root validation at start-up; key pattern and under-root check in every store method; sweep skips reparse points, matches the exact key pattern, never deletes folders; decoy and junction test | LLD-7 |
| SEC-07 | `MapOpenApi()` in `Development` only; `OpenApiExportTest` writes `artifacts/openapi/v1.json`; no build-time generation | API header; TypeScript contract check; Non-API endpoints |
| SEC-08 | File name normalised (last segment, no control characters, ≤ 255, fallback name) with `ck_doc_name_len`; `TypedResults.Stream(fileDownloadName:)`; SPA downloads via a `download` anchor with a typed `Blob`, URL revoked; name kept out of logs | LLD-7; schema `documents`; Authentication; Logging |
| SEC-09 | AUTH-SCOPE (9 cases); previews refuse a non-assignee with `NOT_ASSIGNEE`; AUTH-403-ASSIGNEE now 13 | Required authorization tests |
| SEC-10 | AUTH-401 third variant (tampered token); bearer `TimeProvider` from DI; fixed seeded user GUIDs plus a user-exists check in `CurrentActorFromPrincipal` | Authentication "Token"; tests |
| SEC-11 | Fixed-shape error bodies in every environment, no echo in `VALIDATION_FAILED`, no `Include Error Detail`, `{claimNumber}` route constraint with a non-echoing 404, fault-injection test | Security "Error bodies", "Route constraint", "Database access" |
| SEC-12 | Framework request logs at `Warning`, own route-template request line, no `UseHttpLogging`; log-capture assertions extended (token, `demo`, `Bearer `, file names, note/reason/message text) with EF command logging on | Security "Logging" |
| SEC-13 | EF1001–EF1003 as errors; raw-SQL rule; constant `TRUNCATE` list; expression-built `CASE`; grep check in `/verify-sdd-slice` and CI | Security "SQL guard rails" |
| SEC-14 | Exact pins (`Directory.Packages.props`, `.config/dotnet-tools.json`, `global.json`, exact npm versions), committed `package-lock.json` with `npm ci`, NuGet audit with NU1903/NU1904 as errors, gating `dotnet list package --vulnerable` and `npm audit --omit=dev --audit-level=high`, AI-SDK deny-list, SHA-256 per vendored font in `PROVENANCE.md` | Security "Supply chain and CI" |
| SEC-15 | Grep check banning raw-HTML APIs in `frontend/src`; `returnUrl` validation with `navigateByUrl` | Security "SPA hygiene"; Angular refusal handling |
| SEC-16 | Owned by the `solution-architect` (HLD-4); the LLD references the non-superuser role | Security "Database access" |
| SEC-17 | `.gitignore` additions named for the first infrastructure task; data-flow edge relabelled "HTTP on loopback" | Security "Repository hygiene"; Architecture & Data Flow |
| CI (ADR-0014) | Workflow described at LLD level: triggers, permissions, PostgreSQL service and set-up, steps, exclusions | Security "Supply chain and CI" |
| OQ-UI-19 | Counts count messages (not threads) and files (message attachments included); `SectionCountsDto` on the summary; a loaded section shows its list length | LD-21; API DTOs; TypeScript |

#### Final revision response (revision 6, 2026-12-15)

Sources: `software-architect` round 3 (delta) minors SAR-3-01…SAR-3-05 (`design-review.md`); `devops-security-engineer` re-check minors SEC-18…SEC-22 (`security-review.md`, LLD parts; HLD-4 and ADR-0014 already amended by the `solution-architect`); `insurance-domain-expert` answer to SME-08; product owner decision H51 (DOM-91, AC-30.3, HLD-6.8 note). All are applied; none is disputed.

| Finding | Change | Section |
|---|---|---|
| SAR-3-01 | One source for the tab counts: `ClaimStore.sectionCounts` set from full loads and command responses, adjusted by `applyAppend(flags, created)` per append endpoint without touching `baseVersion`; `sectionCounts` added to the field trace; E11 reads the five counts as correlated subqueries in the same projection (fixed statement count) | LD-21; API "Fields traced"; LLD-6 E11 row; Angular `ClaimStore` |
| SAR-3-02 | Option b: deep-link and static-bundle cases moved to the local Playwright `Demo` check; AUTH-NONAPI keeps the two `/api` cases (count 2) | Required authorization tests |
| SAR-3-03 | Option c: `dotnet ef` always run with `ASPNETCORE_ENVIRONMENT=Development`; `migrate` verb is the documented path; guard reads the resolved environment | Migration plan; Security "Environments" step 1 |
| SAR-3-04 | `RestorePackagesWithLockFile=true`, committed `packages.lock.json`, `--locked-mode` in CI and the local gate | Security "Supply chain and CI" |
| SAR-3-05 | (a) `CLAIM_NOT_FOUND` route-constraint variant row with its fixed detail; the SPA's S-12 text for AC-12.3 is built from the number the user typed (search input or route), never from `detail`, so it still names the number; (b) UPLOAD-NO-RESIDUE snapshots a dedicated `ASPNETCORE_TEMP` folder; (c) field order fixed, `documentTypes[]` before the files; (d) the 401 convention names tampered tokens and unknown users | LLD-2.7; LLD-7; API conventions |
| SEC-18 | Lock files (as SAR-3-04); checkout `persist-credentials: false`; triggers never `pull_request_target`; `timeout-minutes: 30`; throwaway passwords never reused | Security "Supply chain and CI" |
| SEC-19 | Key pattern `^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z` with `CultureInvariant`; under-root check with trailing separator and OS-appropriate comparison; link test via `Directory.CreateSymbolicLink` so it runs on the Linux CI runner | LLD-7 |
| SEC-20 | `confirmedClaimNumber` always sent with files (possibly empty): absent or after a file → 400; present but empty or different → 422 `CLAIM_NUMBER_CONFIRMATION_REQUIRED` | LLD-7 streaming rules |
| SEC-21 | E21 and E22 refusal columns name `ROLE_NOT_PERMITTED` and `NOT_ASSIGNEE`; matrix cell "200, or 403 `NOT_ASSIGNEE` …" | API catalogue E21, E22; Role × endpoint matrix |
| SEC-22 | `EnvironmentGuard` checks `builder.Environment.EnvironmentName`; `dotnet ef` path as HLD-4 step 3 | Security "Environments" step 1; Migration plan |
| SME-08 | Closed as a clarification: seed row "excess fully used / untouched", asserted as two items | LLD-10 (SME-08); Seed outline |
| H51 | `ClaimFinancials.ExcessNotYetDeducted` (Domain, computed on read, not a flag, not stored, never blocks); `ClaimSummaryDto.ExcessNotYetDeducted` / `excessNotYetDeducted`; warning text in LLD-2.7 "Domain warnings"; shown on the claim and in D-05 step 2; Domain unit tests and integration test EXCESS-WARNING replaying AC-30.3 (no extra seed claim) |
| SAR-3-06 | EXCESS-WARNING sequence corrected: after A fails, B is sent and Confirmed, the warning still shows 500.00, then close as `Settled` succeeds (no pending payment, Confirmed Indemnity present); LD-22 adds "the warning never blocks closing; the normal close rules still apply." | Required authorization tests (EXCESS-WARNING); LD-22; LLD-2.2 unit tests | LD-22; LLD-2.1 class diagram; LLD-2.2 derivations; LLD-2.7; DTOs; TypeScript; Angular; SQ close note; tests; traceability |
| Q-01 (tasks.md) | Test fixture builds the `protectyou_test` connection with `NpgsqlConnectionStringBuilder` from the app's own sources and passes it with `UseSetting`; no new key | Security "Environments" step 4 |
| Q-02 (tasks.md) | No `launchSettings.json`, `--no-launch-profile` everywhere; `angular.json` `outputPath` into `wwwroot`; SPA built before the Release API build; Playwright `webServer` and `globalSetup` commands | Security "Demo build and Playwright host" |
| Q-03 (tasks.md) | D2 defined: `reseed --dataset d2`, `StressSeeder` (5,000 claims, about 50 events each, deterministic, batches of 100), report-only | Seed "Stress dataset D2"; LLD-1 tree |
| Q-07 (tasks.md) | No Application test project; pure Application classes unit-tested in the integration-test project under `Unit/` | Architecture & Data Flow (after CP-9) |
| Q-08 (tasks.md) | S1 dashboard record shapes defined from FR-133…FR-138 (`UsesPeriod` markers, per-currency tiles, reopen list) | API DTOs "Stretch" block |
| Audit TA-02 (tasks.md) | `IUnitOfWork` returns `SaveOutcome`; `EfUnitOfWork` translates EF/Npgsql exceptions; `CommandPipeline` free of EF types | CP-7, CP-8 |
| Audit minors (tasks.md) | DTO placement and `From(...)` mapping; contract-check pairing rule; E12 `order=newest\|oldest` with `cursor` (ui-spec OQ-UI-06 toggle); `%LOCALAPPDATA%` expansion; E38/E40 catalogue field order | API DTOs; TypeScript contract check; LLD-6 History; E12; LLD-7; E38, E40 |
| SAR-4-01 (major, 2026-12-15) | `EfUnitOfWork` clears the change tracker after rollback on every non-`Saved` outcome; 23505 on `ux_audit_claim_version` / `ux_payments_number` → `ConcurrencyConflict`; race test RACE-PARALLEL: loser gets 412 or a committed-state replay, never 500 | CP-8; SQ-08; SQ-09; SQ-12 |
| SAR-4-02 (2026-12-15) | E12 cursor encodes the order (`{order}|{occurredAt}|{sequence}`), mismatch → 400; SPA resets the cursor on toggle; load-more label "Show older" / "Show newer" by order, as in ui-spec S-08h | LLD-6 History; `HistorySectionComponent` |
| SAR-4-03 (2026-12-15) | Contract check fails on any unpaired schema except a named exclusion list | TypeScript contract check |
| SAR-4-04 (2026-12-15) | D2 sanity test carries `Category=Performance`, `Dataset=D2` | Seed "Stress dataset D2" |

## Architecture & Data Flow

> Owner: `lead-engineer`. How a request moves through the four projects of HLD-5.2; the layering and components themselves are fixed by the HLD.

```mermaid
flowchart LR
    subgraph Browser["Browser tab (Angular SPA)"]
        CMP["Feature component"] --> CMD["CommandSubmission"]
        CMP --> STORE["ClaimStore / list store"]
        STORE --> HR["httpResource GET"]
        CMD --> HTTP["HttpClient POST"]
        INT["authInterceptor, problemInterceptor"]
        HR --> INT
        HTTP --> INT
    end
    subgraph Api["ProtectYou.Api"]
        EP["Minimal API endpoint group"] --> F1["Auth + policy"]
        F1 --> F2["IdempotencyKeyBinder, IfMatchBinder"]
        F2 --> MAP["ProblemDetailsMapper"]
    end
    subgraph App["ProtectYou.Application"]
        CP["CommandPipeline"] --> UC["Use case"]
        QRY["Query contracts"]
        ASM["ClaimSummaryAssembler"]
        LW["LetterWriter, AuditEventFactory"]
    end
    subgraph Dom["ProtectYou.Domain"]
        AGG["Claim aggregate + policies"]
        SUP["Documents, Communications, Audit rules"]
    end
    subgraph Inf["ProtectYou.Infrastructure"]
        EF["WorkbenchDbContext, EfClaimStore, EfUnitOfWork"]
        IDEM["EfIdempotencyStore"]
        RQ["Ef read queries + flag facts"]
        DISK["LocalDiskDocumentStore"]
        CFG["BusinessDefaultsProvider"]
        SIM["BankTransferSimulator"]
    end
    DB[("PostgreSQL 18")]
    FS[("Document folder")]
    INT -->|"HTTP on loopback, JSON, bearer token"| EP
    F2 -->|"command"| CP
    EP -->|"query"| QRY
    UC --> AGG
    UC --> SUP
    UC --> LW
    CP --> ASM
    CP --> IDEM
    UC --> EF
    UC --> DISK
    UC --> SIM
    QRY --> RQ
    ASM --> RQ
    UC --> CFG
    EF --> DB
    IDEM --> DB
    RQ --> DB
    DISK --> FS
    MAP -->|"RFC 9457 ProblemDetails"| INT
```

### Command pipeline (CP-1…CP-9)

`CommandPipeline.Execute<TCommand>(CommandEnvelope envelope)` in Application runs every versioned command and every append; each use case supplies only "load", "act" and "describe" steps. Order is fixed (HLD-6.3, HLD-6.4):

| Step | What happens | Outcome on failure |
|---|---|---|
| CP-1 | Api: bearer authentication; endpoint authorization policy (role). The 401 challenge and the 403 result both write ProblemDetails through `ProblemAuthorizationResultHandler` (`IAuthorizationMiddlewareResultHandler`) and the bearer scheme's `OnChallenge` event, so a missing or expired token returns 401 `UNAUTHENTICATED` with a body, never an empty response. | 401 `UNAUTHENTICATED`; 403 `ROLE_NOT_PERMITTED` / `MANAGER_ONLY` / `NOT_PERMITTED_TO_APPROVE` |
| CP-2 | Api: `Idempotency-Key` header present (1–100 chars, printable ASCII); for versioned commands `If-Match` present and a quoted integer; body binds. | 400 `IDEMPOTENCY_KEY_REQUIRED`; 428 `IF_MATCH_REQUIRED`; 400 `VALIDATION_FAILED` |
| CP-3 | Idempotency lookup by `(actorId, key)`. The fingerprint is a SHA-256 hash of method, route values and canonical body (JSON re-serialized with sorted keys; multipart per the SQ-09 note). Found with the same fingerprint → return the **stored status** with the body **re-assembled from the current state** (current claim summary, or the referenced item plus current flags for an append) and the **current** `ETag`; no domain call, no event, no letter (SA-Q1). Found with another fingerprint → refuse. | replay; 422 `IDEMPOTENCY_KEY_REUSED` |
| CP-4 | Load the aggregate (`IClaimStore.Load(claimNumber)`: claim, claimant, reserve movements, payments with state changes; split query). | 404 `CLAIM_NOT_FOUND` / `PAYMENT_NOT_FOUND` |
| CP-5 | Versioned commands: compare `claim.Version` with `If-Match`. Different → read the audit event with `claim_version = claim.Version` (LD-03) for who and when. **Own-Send variant (DQ-5, EC-33):** for `SendPayment`, only when the audit event at the claim's **current** version (the one LD-03 reads) is the `PaymentSent` of **that** payment by the caller, the 412 detail is "This payment was already sent by you at {HH:mm} UTC. No second payment was made. Refresh to see it."; in every other case, including a colleague's change after the caller's Send (for example a take over), the generic DOM-49 text names the latest change (EC-24, AC-29.x). | 412 `STALE_VERSION` with who and when |
| CP-6 | Act: build `CommandContext` (now from `TimeProvider`, business today, configuration snapshot), call the aggregate method. Refusal → map to ProblemDetails; **nothing is stored, refusals are not idempotency records** (a corrected retry with the same key is allowed). | 4xx from LLD-2.7 |
| CP-7 | One transaction (`IUnitOfWork.BeginAsync`, Read Committed; port `IUnitOfWork` with `BeginAsync`, `SaveAsync`, `CommitAsync`, see CP-8): add the audit event built by `AuditEventFactory` from the domain event (`claim_version` = new version); letters or `NotificationFailed` via `LetterWriter`; `DuplicateRecorded` when present (with the original's row locked, SAR-1-11); `SaveChanges` (the claim `UPDATE` carries `WHERE version = expected`, EF concurrency token). Then assemble the response from the same `DbContext` (reads own writes), add the idempotency record holding the **outcome reference only** (status, claim id and number, resource reference, committed version, fingerprint hash; no body, no personal or free-text field, LD-05) and commit. A **no-change outcome** (LD-09, same reserve total) opens no transaction and writes **no** idempotency record; it returns 200 with the current summary (SAR-2-04). | — |
| CP-8 | `IUnitOfWork.SaveAsync` and `CommitAsync` return an Application-defined `SaveOutcome` (`Saved`, `ConcurrencyConflict`, `DuplicateIdempotencyKey`); `EfUnitOfWork` (Infrastructure) translates `DbUpdateConcurrencyException`, and a `DbUpdateException` whose inner `PostgresException` has `SqlState` 23505 on the version-derived uniques `ux_audit_claim_version` or `ux_payments_number`, to `ConcurrencyConflict`; 23505 on `ux_idempotency_actor_key` to `DuplicateIdempotencyKey`; on either non-`Saved` outcome it rolls back **and calls `ChangeTracker.Clear()`**, so the losing request's modified claim and added payment, audit event, letters and document row are no longer tracked and every later read (key re-lookup, aggregate load, summary re-assembly) sees only **committed** state (SAR-4-01); every other exception propagates (CP-9 → 500). The same applies to appends (SQ-09). `CommandPipeline` never references EF Core or Npgsql types (HLD-5.3; architecture test). On either non-`Saved` outcome: delete any files this request wrote (SQ-09), repeat CP-3 (replay if the parallel twin committed, re-assembled as in CP-3), else return `STALE_VERSION` from the now-current version. | replay; 412 |
| CP-9 | Api: map `CommandOutcome` to `TypedResults` (200/201 with `ETag: "{version}"` and `Cache-Control: no-store`), or to ProblemDetails via `ProblemDetailsMapper` (unknown exceptions → 500 `INTERNAL_ERROR` with `traceId`, logged without personal data, FR-128). | — |

**Application-layer tests (Q-07).** There is no Application test project (HLD-5.2). `CommandPipeline`, `LetterWriter` and `AuditEventFactory` are proven through the API integration tests. Pure Application classes that need no database (`RequestFingerprint`; the multipart fingerprint variant) are unit-tested inside `ProtectYou.Api.IntegrationTests` under `Unit/`, without the database fixture, so their task proof can filter on them.

Appends (notes, messages, documents; S3 claimant emails) skip CP-5: they take an `Idempotency-Key` but no `If-Match`, never bump the version and never return 412 (DOM-51, FR-113, FR-114). Appends return `AppendResponse { item, flags }` (SA-Q2 confirmed: "every command response returns the summary" means versioned commands). Previews (E21, E22) run through their own use cases (`PreviewReserve`, `PreviewPayment`): CP-1, CP-4 and CP-6 only, no unit of work, no idempotency store; they return 200 with figures, store nothing and take no key (SQ-03, SQ-04). Kestrel's request-size `BadHttpRequestException` (413) is mapped by the exception handler to ProblemDetails `DOCUMENT_TOO_LARGE` on E38–E40 and `REQUEST_TOO_LARGE` on every other endpoint.

### Query flow

Endpoint → query contract → EF projection (`AsNoTracking`) → DTO; when a response needs several statements they run in one read-only `REPEATABLE READ` transaction (SA-03). Flag predicates are composed into the projection (LLD-2.8). Responses carry `asOf`; claim summary carries `ETag`. `GET` responses are `Cache-Control: no-store` (personal data, HLD-7).

## Database Schema & EF Core Migrations

> Owner: `lead-engineer`. PostgreSQL 18, one schema per module (HLD-9.1). Market codes are table-driven: no `CHECK` lists a market (SA-Q4); seed data is validated against the configured markets. Types: money `numeric(18,4)` + `char(3)` currency (the column scale is the storage maximum; the currency's minor units are enforced by `Money.Parse`, DOM-16); calendar dates `date`; instants `timestamptz` (UTC); enums `text` with `CHECK` lists; ids `uuid` (v7, LD-04). Names snake_case. MVP tables: **17**.

### ER model

```mermaid
erDiagram
    USERS {
        uuid id PK
        text username UK
        text display_name
        text role
        text password_hash
    }
    POLICYHOLDERS {
        uuid id PK
        text name
    }
    POLICIES {
        uuid id PK
        text policy_number UK
        text line
        text market
        char currency
        date inception_date
        date expiry_date
        date cancellation_date
        numeric excess_amount
        numeric sum_insured_amount
        uuid policyholder_id FK
        text risk_kind
    }
    REPAIRERS {
        uuid id PK
        text name
        text repairer_type
        text market
    }
    VENDORS {
        uuid id PK
        text name
        text vendor_type
        text market
    }
    CLAIMS {
        uuid id PK
        text claim_number UK
        uuid policy_id FK
        text market
        text line
        char currency
        text status
        uuid assignee_id FK
        date follow_up_date
        int reopen_count
        timestamptz reported_at
        date date_of_loss
        text closure_outcome
        int version
    }
    CLAIMANTS {
        uuid id PK
        uuid claim_id FK
        text name
        text email
    }
    RESERVE_MOVEMENTS {
        uuid id PK
        uuid claim_id FK
        text cost_type
        text kind
        numeric delta_amount
        numeric resulting_total
        uuid audit_event_id FK
    }
    PAYMENTS {
        uuid id PK
        uuid claim_id FK
        int payment_number
        text cost_type
        text payee_type
        uuid payee_id
        numeric gross_amount
        numeric excess_applied
        numeric net_amount
        text status
        uuid retry_of_payment_id FK
        text reference UK
    }
    PAYMENT_STATE_CHANGES {
        uuid id PK
        uuid payment_id FK
        text from_status
        text to_status
        uuid audit_event_id FK
    }
    FILE_NOTES {
        uuid id PK
        uuid claim_id FK
        text text
        uuid author_id FK
    }
    DOCUMENTS {
        uuid id PK
        uuid claim_id FK
        text document_type
        text original_file_name
        bigint size_bytes
        text storage_key UK
    }
    MESSAGES {
        uuid id PK
        bigint sequence UK
        uuid claim_id FK
        uuid repairer_id FK
        text direction
        text text
    }
    MESSAGE_ATTACHMENTS {
        uuid message_id PK
        uuid document_id PK
    }
    LETTERS {
        uuid id PK
        uuid claim_id FK
        uuid trigger_audit_event_id FK
        text recipient_type
        uuid recipient_id
        text template_key
    }
    AUDIT_EVENTS {
        uuid id PK
        uuid claim_id FK
        text event_type
        uuid actor_id FK
        bigint sequence UK
        timestamptz occurred_at
        int claim_version
        jsonb summary
        text reason
        uuid related_event_id FK
    }
    IDEMPOTENCY_RECORDS {
        uuid id PK
        uuid actor_id FK
        text idempotency_key
        text fingerprint_hash
        int response_status
        text claim_number
        text resource_ref
        int committed_version
    }
    POLICYHOLDERS ||--o{ POLICIES : holds
    POLICIES ||--o{ CLAIMS : covers
    USERS |o--o{ CLAIMS : "assignee of"
    CLAIMS ||--|| CLAIMANTS : has
    CLAIMS ||--o{ RESERVE_MOVEMENTS : "reserve history"
    CLAIMS ||--o{ PAYMENTS : pays
    PAYMENTS ||--|{ PAYMENT_STATE_CHANGES : "state history"
    PAYMENTS |o--o| PAYMENTS : "retry of"
    CLAIMS ||--o{ FILE_NOTES : notes
    CLAIMS ||--o{ DOCUMENTS : documents
    CLAIMS ||--o{ MESSAGES : messages
    REPAIRERS ||--o{ MESSAGES : thread
    MESSAGES ||--o{ MESSAGE_ATTACHMENTS : attaches
    DOCUMENTS ||--o{ MESSAGE_ATTACHMENTS : "attached to"
    CLAIMS ||--o{ LETTERS : letters
    AUDIT_EVENTS ||--o{ LETTERS : triggers
    CLAIMS ||--o{ AUDIT_EVENTS : history
    AUDIT_EVENTS ||--o{ RESERVE_MOVEMENTS : records
    AUDIT_EVENTS ||--o{ PAYMENT_STATE_CHANGES : records
    AUDIT_EVENTS |o--o{ AUDIT_EVENTS : "related to"
    USERS ||--o{ AUDIT_EVENTS : acts
    USERS ||--o{ IDEMPOTENCY_RECORDS : sends
```

The diagram shows keys and the columns that carry relationships or rules; the full column lists follow. Payment payees reference `claims.claimants`, `repairer_network.repairers` or `repairer_network.vendors` by `payee_type` + `payee_id` (no foreign key across the three; checked by `PayeeRules` and the aggregate, DOM-82).

### Tables

Column notation: `name type [null]` (not null unless `null`). Every FK is `ON DELETE RESTRICT`.

**Schema `identity`**

| Table | Columns | Keys and constraints | Indexes (why) |
|---|---|---|---|
| `users` | `id uuid`, `username text`, `display_name text`, `role text`, `password_hash text` | PK `id`; `ck_users_role` in (`Adjuster`,`Manager`) | `ux_users_username` on `lower(username)` (sign-in lookup) |

**Schema `policy`** (reference, read-only to the application)

| Table | Columns | Keys and constraints | Indexes |
|---|---|---|---|
| `policyholders` | `id uuid`, `name text` | PK | — |
| `policies` | `id`, `policy_number text`, `line text`, `market text`, `currency char(3)`, `inception_date date`, `expiry_date date`, `cancellation_date date null`, `excess_amount numeric(18,4)`, `sum_insured_amount numeric(18,4) null`, `policyholder_id uuid`, `risk_kind text`, `vehicle_registration text null`, `vehicle_make text null`, `vehicle_model text null`, `property_address text null` | PK; FK `policyholder_id`; `ck_policies_line` (`Motor`,`Property`); `ck_policies_dates` `inception_date <= expiry_date`; `ck_policies_excess` `excess_amount >= 0`; `ck_policies_risk` (`Motor` ⇒ `risk_kind='Vehicle'` with registration, make, model; `Property` ⇒ `risk_kind='Property'` with address) (DOM-54) | `ux_policies_number` |

**Schema `repairer_network`** (reference)

| Table | Columns | Keys and constraints | Indexes |
|---|---|---|---|
| `repairers` | `id`, `name`, `repairer_type text`, `market text` | PK; `ck_repairers_type` (`MotorRepairer`,`PropertyContractor`) | `ix_repairers_market` (recipient picker by market) |
| `vendors` | `id`, `name`, `vendor_type text`, `market text` | PK; `ck_vendors_type` (`Surveyor`,`Assessor`,`Legal`) | `ix_vendors_market` |

**Schema `claims`**

| Table | Columns | Keys and constraints | Indexes (why) |
|---|---|---|---|
| `claims` | `id`, `claim_number text`, `policy_id uuid`, `market text`, `line text`, `currency char(3)`, `status text`, `assignee_id uuid null`, `follow_up_date date null`, `reopen_count int default 0`, `reported_at timestamptz`, `loss_description text`, `date_of_loss date`, `loss_location text`, `closure_outcome text null`, `decline_reason text null`, `customer_explanation text null`, `closure_text text null`, `duplicate_of_claim_id uuid null`, `version int` (concurrency token) | PK; FK `policy_id`, `assignee_id` → users, `duplicate_of_claim_id` → claims; `ck_claims_number` `claim_number ~ '^[A-Z]{2}-(MOT|PRP)-[0-9]{6}$'` (FR-124); `ck_claims_status` (five values); `ck_claims_assignee` `status = 'Lodged' OR assignee_id IS NOT NULL` (DOM-35); `ck_claims_closure` `(status = 'Closed') = (closure_outcome IS NOT NULL)`; `ck_claims_outcome` (four values); `ck_claims_follow_up` `status NOT IN ('Lodged','Closed') OR follow_up_date IS NULL`; `ck_claims_loss_date` `date_of_loss <= (reported_at AT TIME ZONE 'UTC')::date` (FR-48); `ck_claims_reopen` `reopen_count >= 0`; `ck_claims_declined` `closure_outcome <> 'Declined' OR (decline_reason IS NOT NULL AND customer_explanation IS NOT NULL)`; `ck_claims_duplicate` `closure_outcome <> 'Duplicate' OR duplicate_of_claim_id IS NOT NULL` | `ux_claims_number` (exact search, NFR-12b); `ix_claims_assignee_status` (`assignee_id`, `status`) (My open claims, HLD-9.15); `ix_claims_status_reported` (`status`, `reported_at`) (Unassigned, pick-up overdue, closed list); `ix_claims_follow_up` (`follow_up_date`) where `status <> 'Closed'` (overdue flag, sort); `ix_claims_policy` (duplicate check) |
| `claimants` | `id`, `claim_id`, `name`, `phone`, `email`, `address` | PK; FK `claim_id`; `ux_claimants_claim` unique `claim_id` | — |
| `reserve_movements` | `id`, `claim_id`, `cost_type text`, `kind text`, `delta_amount numeric(18,4)`, `resulting_total numeric(18,4)`, `reason text null`, `actor_id uuid`, `occurred_at timestamptz`, `audit_event_id uuid` | PK; FKs; `ck_rm_cost_type`; `ck_rm_kind` (`Initial`,`Adjustment`,`Release`); `ck_rm_total` `resulting_total >= 0`; `ck_rm_release` `kind <> 'Release' OR delta_amount < 0` (the "release down to paid" rule needs other rows and is owned by `Claim.Close`, INV-14); `ck_rm_nonzero` `delta_amount <> 0 OR kind = 'Initial'` | `ix_rm_claim_cost_time` (`claim_id`, `cost_type`, `occurred_at`) (balances, flag g) |
| `payments` | `id`, `claim_id`, `payment_number int`, `cost_type`, `payee_type`, `payee_id uuid`, `expense_label text null`, `currency char(3)`, `gross_amount`, `excess_applied`, `net_amount` (numeric(18,4)), `status text`, `requested_at timestamptz`, `requested_by uuid`, `confirmed_at timestamptz null`, `reference text null`, `failure_reason text null`, `cancel_reason text null`, `retry_of_payment_id uuid null` | PK; FKs `claim_id`, `requested_by`, `retry_of_payment_id` → payments; `ux_payments_number` (`claim_id`, `payment_number`) (LD-02); `ux_payments_reference` unique `reference` where not null; `ux_payments_retry_of` unique `retry_of_payment_id` where not null (one retry per failure, DOM-71); `ck_pay_split` `gross_amount = excess_applied + net_amount`; `ck_pay_net` `net_amount > 0`; `ck_pay_excess` `excess_applied >= 0`; `ck_pay_expense` `cost_type <> 'Expense' OR excess_applied = 0` (DOM-87); `ck_pay_payee` (Indemnity ⇒ `Claimant`/`Repairer`; Expense ⇒ `Vendor`); `ck_pay_label` `expense_label IS NULL OR cost_type = 'Expense'`; `ck_pay_status` (`Requested`,`Confirmed`,`Failed`,`Cancelled`); `ck_pay_confirmed` `(status = 'Confirmed') = (reference IS NOT NULL AND confirmed_at IS NOT NULL)` | `ix_payments_status_requested` (`status`, `requested_at`) (flag i, transfer page, HLD-9.15); `ix_payments_claim` (`claim_id`) |
| `payment_state_changes` | `id`, `payment_id`, `from_status text null`, `to_status text`, `actor_id uuid`, `occurred_at`, `reason text null`, `reference text null`, `audit_event_id uuid` | PK; FKs | `ix_psc_payment_time` (`payment_id`, `occurred_at`) |
| `file_notes` | `id`, `claim_id`, `text text`, `author_id`, `created_at` | PK; FKs; `ck_notes_len` `char_length(text) between 1 and 4000` | `ix_notes_claim_time` |

**Schema `documents`**

| Table | Columns | Keys and constraints | Indexes |
|---|---|---|---|
| `documents` | `id`, `claim_id`, `document_type text`, `original_file_name text`, `size_bytes bigint`, `content_type text`, `storage_key text`, `uploaded_by uuid`, `uploaded_at timestamptz` | PK; FKs; `ux_documents_storage_key`; `ck_doc_size` `size_bytes between 1 and 10485760`; `ck_doc_name_len` `char_length(original_file_name) between 1 and 255` (SEC-08); `ck_doc_content_type` in (`application/pdf`,`image/jpeg`,`image/png`) | `ix_documents_claim_time` |

**Schema `communications`**

| Table | Columns | Keys and constraints | Indexes |
|---|---|---|---|
| `messages` | `id`, `sequence bigint generated always as identity`, `claim_id`, `repairer_id uuid`, `direction text`, `text text`, `recorded_by uuid`, `occurred_at` | PK; FKs; `ux_messages_sequence`; `ck_msg_direction`; `ck_msg_len` 1–4000 | `ix_messages_thread` (`claim_id`, `repairer_id`, `occurred_at` desc, `sequence` desc) (reply-owed flag, threads) |
| `message_attachments` | `message_id`, `document_id` | PK (`message_id`, `document_id`); FKs | `ix_ma_document` |
| `letters` | `id`, `claim_id`, `trigger_audit_event_id`, `recipient_type text`, `recipient_id uuid`, `recipient_name text`, `channel text`, `template_key text`, `subject text`, `body text`, `created_at`, `status text` | PK; FKs; `ux_letters_event_recipient` (`trigger_audit_event_id`, `recipient_type`, `recipient_id`) (FR-92); `ck_letters_channel` = `Email (simulated)`; `ck_letters_status` = `Sent (simulated)` | `ix_letters_claim_time` |

**Schema `audit`**

| Table | Columns | Keys and constraints | Indexes (why) |
|---|---|---|---|
| `audit_events` | `id`, `sequence bigint generated always as identity` (LD-16), `claim_id`, `event_type text`, `actor_id uuid null`, `occurred_at timestamptz`, `claim_version int null`, `summary jsonb`, `reason text null`, `linked_entity_type text null`, `linked_entity_id uuid null`, `related_event_id uuid null` | PK; FKs `claim_id`, `actor_id`, `related_event_id`; `ux_audit_sequence`; `ck_audit_type` (LLD-2.10 list); `ck_audit_actor` `actor_id IS NOT NULL OR event_type = 'NotificationFailed'` | `ix_audit_claim_time` (`claim_id`, `occurred_at` desc, `sequence` desc) (history keyset, NFR-12c, LD-16); `ix_audit_claim_type_time` (`claim_id`, `event_type`, `occurred_at`) (flag g handover, closed instant, S1); `ux_audit_claim_version` (`claim_id`, `claim_version`) where `claim_version IS NOT NULL` (LD-03) |

**Schema `platform`** (LD-05)

| Table | Columns | Keys and constraints | Indexes |
|---|---|---|---|
| `idempotency_records` | `id`, `actor_id uuid`, `idempotency_key text`, `fingerprint_hash text`, `response_status int`, `claim_id uuid null`, `claim_number text null`, `resource_type text null` (`Payment`, `FileNote`, `Message`, `Document`), `resource_ref text null` (payment number or item id), `committed_version int null`, `created_at timestamptz` | PK; FK `actor_id`; `ux_idempotency_actor_key` (`actor_id`, `idempotency_key`); **no body, no personal or free-text column** (SA-Q1, LD-05) | `ix_idempotency_created` (cleanup at start-up and `reseed` only) |

### Append-only enforcement (HLD-9.7, DOM-10, DOM-41)

- Function `platform.reject_change()` raises `'append-only table'`; `BEFORE UPDATE OR DELETE` row triggers call it on `reserve_movements`, `payment_state_changes`, `file_notes`, `documents`, `messages`, `message_attachments`, `letters`, `audit_events`.
- `claims.payments_guard()` on `BEFORE UPDATE OR DELETE` of `payments`: delete → error; update → error unless only `status`, `confirmed_at`, `reference`, `failure_reason`, `cancel_reason` change, `OLD.status` is `Requested` (S2: or `Authorised`) and `NEW.status` is a permitted successor (LD-08).
- `claims` rows are updated, never deleted (`claims_no_delete` trigger); `claimants` reject update and delete.
- The `reseed` verb (FR-131) uses `TRUNCATE … RESTART IDENTITY CASCADE` (statement-level, not caught by row triggers). One login role and one connection string serve the host, migrations, seed-if-empty, the orphan sweep, idempotency cleanup and `reseed` (SA-Q3, HLD-4); append-only is enforced by code plus triggers (HLD-9.7).

### Migration plan (dotnet-ef 11.x, `ProtectYou.Infrastructure/Persistence/Migrations`)

| Migration | Content | Scope |
|---|---|---|
| `0001_InitialSchema` | the eight schemas (`identity`, `policy`, `repairer_network`, `claims`, `documents`, `communications`, `audit`, `platform`), 17 tables, keys, checks, indexes above | MVP |
| `0002_AppendOnlyTriggers` | `platform.reject_change`, `claims.payments_guard`, triggers (raw SQL in `migrationBuilder.Sql`, with `Down` dropping them) | MVP |
| `0003_S1_DashboardIndexes` | only if the S1 performance test shows need: `ix_audit_type_time` (`event_type`, `occurred_at`) for period measures | S1 |
| `0004_S2_PaymentApproval` | `payments.requires_approval bool default false`, `payments.approval_trigger text null`; `payment_state_changes.threshold_in_force_amount numeric(18,4) null`, `amount_at_decision numeric(18,4) null`; `ck_pay_status` adds `Authorised`, `Rejected`; `payments_guard` successors updated; `ck_audit_type` adds `PaymentAuthorised`, `PaymentRejected`; index `ix_payments_awaiting_approval` (`requested_at`) where `status = 'Requested' AND requires_approval` | S2 |
| `0005_S3_ClaimantEmail` | `messages.recipient_type text default 'Repairer'`, `repairer_id` nullable with `ck_msg_recipient` (Repairer ⇒ repairer_id not null; Claimant ⇒ null), `messages.subject text null`; `ck_audit_type` adds `ClaimantEmailSent`; reply-owed predicate filters `recipient_type = 'Repairer'` (FR-143) | S3 |
| S4 | none (advisory is computed from existing columns) | S4 |

Applied by the host verb `migrate`, the documented path, run as `Development` or `Demo` (HLD-4 step 3, SEC-22); plain `dotnet ef database update` works only with `ASPNETCORE_ENVIRONMENT=Development` set, as CI does through its job environment. Migrations are created with `dotnet ef migrations add` under the same setting; the README and every task proof command that runs `dotnet ef` set the environment explicitly (SAR-3-03 option c, no design-time factory). The app never migrates on normal start. Each migration has an integration test that migrates an empty database up and down. **Privacy test (SA-Q1):** after running every command and append over the seeded claims (and their replays), an integration test asserts that no seeded personal value (claimant name, phone, email, address, policyholder name, customer explanation, reason texts) appears in any column of `platform.idempotency_records`.

### Seed outline (`DemoSeeder`, FR-129…FR-132)

**Where an AC names a claim or a figure, the AC's values govern the seed** (this table summarises them). The seed and its integrity test (HLD-6.12) cover DOM-59 item by item; the integrity test asserts each DOM-59 bullet against the seeded data. All instants are relative to the run's `now`; dates of loss relative to the business today. Every claim past `Lodged` gets an `Initial` Indemnity reserve except the "no reserve set" claim. Seeding goes through `Claim.Lodge` and the aggregate methods (`PickUp`, `SetReserve`, `RequestPayment`, …) with back-dated `CommandContext` instants, so every seeded record has a matching audit event and passes every invariant.

| Users | `adjuster.a` (Adjuster), `adjuster.b` (Adjuster), `manager` (Manager); fictional display names; demo password from configuration, hashed by `PasswordHasher<User>` |
|---|---|
| Reference | six markets; per market at least two partner repairers (motor and property) and one vendor of each type; policies with fictional policyholders |

| Claim | Scenario (AC / DOM-59) |
|---|---|
| UK-MOT-000123 | `Approved`, GBP, policy excess 500.00, Indemnity reserve 3,000.00, nothing paid; partner repairer "Northside Motors" (AC-34.1, AC-34.2, AC-36.x) |
| UK-MOT-000124 | open claim on the same policy as 000123, candidate for Duplicate (AC-22.x) |
| UK-MOT-000101 | `Closed` `Settled`, last assignee adjuster.a, Indemnity reserve and paid 1,800.00, Expense reserve and paid 250.00 (AC-24.1…24.4) |
| UK-MOT-000150 | `Lodged`, unassigned, reported more than 48 h ago (pick-up overdue) |
| UK-MOT-000131 | `AwaitingInformation`, follow-up yesterday (follow-up overdue) |
| UK-PRP-000144 | `Closed`, assignee adjuster.a, latest repairer message inbound (reply owed on closed) |
| AU-PRP-000140, US-PRP-000160, FR-PRP-000210 | one per currency for totals and formatting |
| IN-PRP-000301, IN-MOT-000201 | INR grouping; IN motor with reserve + excess above INR 50,000.00 (S4 advisory) |
| IN-MOT-000202 | IN motor below the threshold (no advisory) |
| AU-MOT-000123 | same sequence as UK-MOT-000123 in another market (number uniqueness is per whole number) |
| IE-MOT-000170 | `Closed` `Declined` `Excluded` with letter, to reopen |
| IE-MOT-000177 | `InAssessment`, no Indemnity reserve (no reserve set) |
| UK-MOT-000180 (H50) | a Settled claim reopened for a late invoice: `InAssessment`, Indemnity reserve and paid GBP 1,800.00 (Confirmed), new Expense reserve, no Indemnity movement since the reopen, no "no reserve set" flag; can be approved again and closed as Settled (AC-18.5) |
| UK-MOT-000190 | `Closed` `Withdrawn` with its text (DOM-59 "each outcome") |
| UK-MOT-000191, UK-MOT-000192 | 000191 `Closed` `Duplicate` of 000192 (same policy); 000192's history shows the `DuplicateRecorded` entry "claim UK-MOT-000191 closed as duplicate of this claim" |
| UK-PRP-000195 | open (`InAssessment`) claim with a `Confirmed` Expense payment to a surveyor vendor (Expense paid on an open claim, DOM-82) |
| IE-PRP-000196 | `Closed` `Declined` claim with a `Confirmed` Expense payment (Expense paid on a declined claim, DOM-82) |
| excess fully used / untouched (DOM-59, SME-08 closed) | **fully used:** UK-MOT-000123 after AC-34.2 has remaining excess 0.00 of 500.00; **untouched:** a claim on a policy with an excess and no Indemnity payment shows the full excess remaining (for example UK-MOT-000150, `Lodged`, no payments). The integrity test asserts the two as separate items. |
| further claims | a `Requested` payment older than 48 h; a `Failed` payment not retried; a `Cancelled` payment; a taken-over claim; Indemnity available to pay above zero and at most 10% of reserve ("close to using up its reserve", FR-129); a `BelowExcess` decline; an `Approved` claim with a coverage-override reason and active alert; a loss on the expiry date (covered, no alert); one letter of each template; an open claim with no follow-up date; S2: payments at and above the GBP threshold |

### Stress dataset D2 (optional, NFR-12e; Q-03)

- `reseed --dataset d2` (same verb, same `ReseedGuard`) runs `DemoSeeder` (D1) and then `StressSeeder`, which adds synthetic claims until the database holds **5,000 claims** with about **50 audit events each** (NFR-12).
- `StressSeeder` drives the same aggregate methods and `AuditEventFactory` as the commands, so every event, balance and flag is real; it uses a fixed `Random` seed (deterministic), fictional names from `SeedScenarioCatalogue` pools, all six markets and both lines, and a status mix of roughly 60 % open and 40 % closed; dates are relative to seed time. It commits in batches of 100 claims.
- It never runs on start-up, is not part of the seed integrity test (a separate D2 sanity test checks only the claim count and that every claim passes the domain checks; it carries the `Category=Performance` and `Dataset=D2` traits, so CI step 7 and `/verify-sdd-slice` never run it, SAR-4-04), and is used only by the report-only performance run (`Category=Performance`, `Dataset=D2` trait), whose figures go to the README (NFR-12e).

## .NET 11 API Contracts

> Owner: `lead-engineer`. Minimal API endpoint groups under `/api`, `TypedResults` everywhere, JSON camelCase, enums as strings (`JsonStringEnumConverter`), `ProblemDetails` per LLD-2.7, OpenAPI document from `Microsoft.AspNetCore.OpenApi` at run time: `MapOpenApi()` is mapped only in `Development`, and the integration test `OpenApiExportTest` (`WebApplicationFactory`, `Development`) fetches `/openapi/v1.json` and writes it to `artifacts/openapi/v1.json` for the model check; no build-time generation and no `Microsoft.Extensions.ApiDescription.Server` (SEC-07, HLD-6.13). **45 endpoints: 40 MVP, 1 S1, 3 S2, 1 S3.**

### Conventions

- **Money** on the wire: `{ "amount": "1200.00", "currency": "GBP" }`; `amount` is a decimal string with exactly the currency's minor units (output) and the FR-120 format (input; inputs are plain strings `"1200"` or `"1200.5"`, the currency is the claim's and never sent). No JSON numbers for money (HLD-6.7).
- **Dates** `"2026-12-15"` (`DateOnly`); **instants** ISO-8601 UTC with `Z`.
- **Versioned commands** (E23–E36, S2 E43–E44): request header `If-Match: "{version}"` (428 if absent), `Idempotency-Key` (400 if absent); response `ETag: "{version}"`, body `ClaimSummaryDto` (HLD-9.4). **Appends** (E37–E40, S3 E45): `Idempotency-Key`, no `If-Match`, 201 with `AppendResponse { item, flags }` (SA-Q2). **Replays** return the stored status with the body re-assembled from the current state and the current `ETag` (SA-Q1). **Previews** (E21, E22): no headers, 200.
- **Lists** return `PageDto<TRow>` `{ items, page, pageSize, totalCount, asOf, totals? }`.
- Every endpoint can also return 401 `UNAUTHENTICATED` (no, expired, malformed or tampered token, or a token whose user no longer exists with that role, SEC-10), 500, and for routes with `{claimNumber}` 404 `CLAIM_NOT_FOUND`; these are not repeated per row. Every response sets `Cache-Control: no-store`. **Stretch fields** are added by their stretch task only and are absent from the MVP contract (LD-18): inside MVP records they appear only as `// S2 adds: …` comments, exactly as in `api.models.ts`, so the C# and TypeScript definitions match one to one; whole stretch records are in the "Stretch" block.
- Policies: `Authenticated` (any signed-in user), `AdjusterOnly` (role Adjuster), `ManagerOnly` (role Manager); 403 codes per "Security & Authorization".

### Endpoint catalogue

| ID | Method and route | Policy | Request | Success | Refusals (besides common) | FR |
|---|---|---|---|---|---|---|
| E01 | `POST /api/auth/sign-in` | anonymous | `SignInRequest` | 200 `SignInResponse` | 400 `VALIDATION_FAILED`; 401 `SIGN_IN_FAILED` | FR-01, FR-04 |
| E02 | `GET /api/me` | Authenticated | — | 200 `UserDto` | — | FR-01, FR-02 |
| E03 | `GET /api/reference` | Authenticated | — | 200 `ReferenceDataDto` | — | FR-117, FR-125, FR-123 |
| E04 | `GET /api/reference/repairers?market=` | Authenticated | query `market` | 200 `RepairerDto[]` | 400 | FR-79 |
| E05 | `GET /api/reference/vendors?market=` | Authenticated | query `market` | 200 `VendorDto[]` | 400 | FR-56 |
| E06 | `GET /api/caseload/mine` | AdjusterOnly | `CaseloadQuery` | 200 `PageDto<CaseloadRowDto>` | 403 `ROLE_NOT_PERMITTED` | FR-08, FR-12…FR-17 |
| E07 | `GET /api/caseload/unassigned` | AdjusterOnly | `CaseloadQuery` (market) | 200 `PageDto<CaseloadRowDto>` | 403 | FR-09 |
| E08 | `GET /api/caseload/open` | Authenticated | `OpenClaimsQuery` | 200 `PageDto<OpenClaimRowDto>` | — | FR-103, FR-107 |
| E09 | `GET /api/caseload/open/summary` | Authenticated | — | 200 `OpenSummaryDto` | — | FR-104…FR-106 |
| E10 | `GET /api/caseload/closed` | Authenticated | `ClosedClaimsQuery` | 200 `PageDto<ClosedClaimRowDto>` | — | FR-10 |
| E11 | `GET /api/claims/{claimNumber}` | Authenticated | — | 200 `ClaimSummaryDto`, `ETag` | 404 | FR-11, FR-18…FR-22, FR-45, FR-53, FR-95 |
| E12 | `GET /api/claims/{claimNumber}/history?order=&cursor=&limit=` (`order` = `newest` \| `oldest`, OQ-UI-06) | Authenticated | keyset | 200 `HistoryPageDto` | 400 | FR-21, FR-108 |
| E13 | `GET /api/claims/{claimNumber}/reserve-movements` | Authenticated | — | 200 `ReserveMovementDto[]` | — | FR-49 |
| E14 | `GET /api/claims/{claimNumber}/payments` | Authenticated | — | 200 `PaymentDetailDto[]` (with state history) | — | FR-68 |
| E15 | `GET /api/claims/{claimNumber}/documents` | Authenticated | — | 200 `DocumentDto[]` | — | FR-78 |
| E16 | `GET /api/claims/{claimNumber}/documents/{documentId}/content` | Authenticated | — | 200 file stream | 404 `DOCUMENT_NOT_FOUND` | FR-78 |
| E17 | `GET /api/claims/{claimNumber}/messages` | Authenticated | — | 200 `MessageThreadDto[]` | — | FR-82 |
| E18 | `GET /api/claims/{claimNumber}/notes` | Authenticated | — | 200 `FileNoteDto[]` | — | FR-84 |
| E19 | `GET /api/claims/{claimNumber}/letters` | Authenticated | — | 200 `LetterSummaryDto[]` | — | FR-87 |
| E20 | `GET /api/claims/{claimNumber}/letters/{letterId}` | Authenticated | — | 200 `LetterDto` | 404 `LETTER_NOT_FOUND` | FR-87…FR-91 |
| E21 | `POST /api/claims/{claimNumber}/reserves/preview` | AdjusterOnly | `ReservePreviewRequest` | 200 `ReservePreviewDto` | 400; 403 `ROLE_NOT_PERMITTED`, `NOT_ASSIGNEE`; 409 `INVALID_TRANSITION`, `CLAIM_CLOSED`; 422 `RESERVE_BELOW_FLOOR`, `AMOUNT_INVALID` (no 412, no 428) | FR-50, FR-52 |
| E22 | `POST /api/claims/{claimNumber}/payments/preview` | AdjusterOnly | `PaymentRequest` | 200 `PaymentPreviewDto` | 400; 403 `ROLE_NOT_PERMITTED`, `NOT_ASSIGNEE`; 409 `INVALID_TRANSITION`, `INDEMNITY_BEFORE_APPROVAL`, `CLAIM_CLOSED`; 422 `PAYEE_NOT_ALLOWED`, `AMOUNT_INVALID`, `PAYMENT_AMOUNT_NOT_POSITIVE`, `PAYMENT_WITHIN_EXCESS`, `PAYMENT_EXCEEDS_OUTSTANDING`, `RETRY_TARGET_INVALID` (no 412, no 428: no version) | FR-57, FR-58 |
| E23 | `POST /api/claims/{claimNumber}/pick-up` | AdjusterOnly | — | 200 summary | 403; 409 `INVALID_TRANSITION`; 412; 428 | FR-24 |
| E24 | `POST …/ask-for-information` | AdjusterOnly | `AskForInformationRequest` | 200 | 403 `NOT_ASSIGNEE`; 409 `INVALID_TRANSITION`, `CLAIM_CLOSED`; 412; 422 `REASON_LENGTH_INVALID`, `FOLLOW_UP_DATE_IN_PAST`; 400 | FR-25 |
| E25 | `POST …/information-received` | AdjusterOnly | — | 200 | 403; 409; 412 | FR-26 |
| E26 | `POST …/approve` | AdjusterOnly | `ApproveRequest` | 200 | 403; 409; 412; 422 `COVERAGE_OVERRIDE_REQUIRED`, `REASON_LENGTH_INVALID`, `INDEMNITY_OUTSTANDING_REQUIRED` | FR-27 |
| E27 | `POST …/back-to-assessment` | AdjusterOnly | `ReasonRequest` | 200 | 403; 409 incl. `PAYMENT_PENDING`; 412; 422 | FR-28 |
| E28 | `POST …/close` | AdjusterOnly | `CloseRequestDto` | 200 | 403; 409 `INVALID_TRANSITION`, `CLAIM_CLOSED`, `PAYMENT_PENDING`; 412; 422 `DECLINE_DETAILS_REQUIRED`, `OUTSIDE_POLICY_PERIOD_NOT_ALLOWED`, `DECLINE_REASON_NOT_ALLOWED_IN_MARKET`, `OUTCOME_MISMATCH`, `DUPLICATE_ORIGINAL_INVALID`, `REASON_LENGTH_INVALID` | FR-29…FR-33, FR-36 |
| E29 | `POST …/reopen` | AdjusterOnly | `ReasonRequest` | 200 | 403; 409 `INVALID_TRANSITION`; 412; 422 | FR-35 |
| E30 | `POST …/take-over` | AdjusterOnly | `ReasonRequest` | 200 | 403 `ROLE_NOT_PERMITTED`; 409 `TAKE_OVER_NOT_ALLOWED`; 412; 422 | FR-42, FR-43 |
| E31 | `POST …/follow-up-date` | AdjusterOnly | `FollowUpDateRequest` | 200 | 403; 409; 412; 422 `FOLLOW_UP_DATE_IN_PAST` | FR-38 |
| E32 | `POST …/reserves` | AdjusterOnly | `SetReserveRequest` | 200 | 403; 409; 412; 422 `RESERVE_BELOW_FLOOR`, `AMOUNT_INVALID`, `REASON_LENGTH_INVALID` | FR-49…FR-52 |
| E33 | `POST …/payments` | AdjusterOnly | `PaymentRequest` | **201** summary, `Location: …/payments/{n}` | 403; 409 `INVALID_TRANSITION`, `INDEMNITY_BEFORE_APPROVAL`, `CLAIM_CLOSED`; 412; 422 `PAYEE_NOT_ALLOWED`, `AMOUNT_INVALID`, `PAYMENT_AMOUNT_NOT_POSITIVE`, `PAYMENT_WITHIN_EXCESS`, `PAYMENT_EXCEEDS_OUTSTANDING`, `RETRY_TARGET_INVALID` | FR-56…FR-62, FR-65 |
| E34 | `POST …/payments/{paymentNumber}/send` | AdjusterOnly | — | 200 | 403; 404 `PAYMENT_NOT_FOUND`; 409 `PAYMENT_INVALID_TRANSITION`, `CLAIM_CLOSED`, S2 `APPROVAL_REQUIRED`; 412 (incl. own-Send variant, DQ-5); 422 `PAYMENT_EXCEEDS_OUTSTANDING` (re-check, [DR] §4.7) | FR-64, FR-69, FR-70 |
| E35 | `POST …/payments/{paymentNumber}/simulate-rejection` | AdjusterOnly | — | 200 | 403; 404 `PAYMENT_NOT_FOUND`; 409 `PAYMENT_INVALID_TRANSITION`, `CLAIM_CLOSED`, S2 `APPROVAL_REQUIRED`; 412 | FR-65 |
| E36 | `POST …/payments/{paymentNumber}/cancel` | AdjusterOnly | `ReasonRequest` | 200 | 403; 404 `PAYMENT_NOT_FOUND`; 409 `PAYMENT_INVALID_TRANSITION`, `CLAIM_CLOSED`; 412; 422 `REASON_LENGTH_INVALID` | FR-66 |
| E37 | `POST …/notes` | AdjusterOnly | `FileNoteRequest` | 201 `AppendResponse<FileNoteDto>` | 403; 422 `TEXT_LENGTH_INVALID` | FR-84, FR-85 |
| E38 | `POST …/messages/outbound` | AdjusterOnly | multipart, in this order (LLD-7): `repairerId`, `text`, `confirmedClaimNumber` (always when files, may be empty), `documentTypes[]` (one per file), `files[]` | 201 `AppendResponse<MessageDto>` | 403; 413; 415; 422 `RECIPIENT_NOT_ALLOWED`, `TEXT_LENGTH_INVALID`, `CLAIM_NUMBER_CONFIRMATION_REQUIRED`, `MESSAGE_DOCUMENT_LIMIT_EXCEEDED` (more than 3 files, H49); 400 | FR-79, FR-80 |
| E39 | `POST …/messages/inbound` | AdjusterOnly | multipart: as E38 | 201 `AppendResponse<MessageDto>` | as E38 | FR-81 |
| E40 | `POST …/documents` | AdjusterOnly | multipart, in this order (LLD-7): `documentType`, `confirmedClaimNumber`, `file` | 201 `AppendResponse<DocumentDto>` | 403; 413 `DOCUMENT_TOO_LARGE`; 415 `DOCUMENT_TYPE_NOT_ALLOWED`; 422 `CLAIM_NUMBER_CONFIRMATION_REQUIRED`; 400 | FR-73…FR-77 |
| E41 (S1) | `GET /api/dashboard?market=&line=&adjusterId=&periodFrom=&periodTo=` | ManagerOnly | `DashboardQuery` | 200 `DashboardDto` | 403 `MANAGER_ONLY` | FR-133…FR-138 |
| E42 (S2) | `GET /api/approvals?market=&page=&pageSize=` | ManagerOnly | — | 200 `PageDto<ApprovalRowDto>` | 403 `MANAGER_ONLY` | FR-140 |
| E43 (S2) | `POST /api/approvals/{claimNumber}/{paymentNumber}/approve` | ManagerOnly | — (versioned) | 200 summary | 403 `NOT_PERMITTED_TO_APPROVE`; 409 `PAYMENT_NOT_AWAITING_APPROVAL`, `CLAIM_CLOSED`; 412 | FR-140 |
| E44 (S2) | `POST /api/approvals/{claimNumber}/{paymentNumber}/reject` | ManagerOnly | `ReasonRequest` (versioned) | 200 summary | as E43; 422 `REJECT_REASON_REQUIRED` | FR-140 |
| E45 (S3) | `POST /api/claims/{claimNumber}/claimant-emails` | AdjusterOnly | `ClaimantEmailRequest` | 201 `AppendResponse<MessageDto>` | 403; 422 `TEXT_LENGTH_INVALID` | FR-142, FR-143 |

`…` = `/api/claims/{claimNumber}`. Sign-out (FR-05) needs no endpoint: the SPA discards the tab's token (ADR-0002, bearer tokens are not revocable in the demo; the token lifetime is configured, default 8 hours).

### DTOs (C# records in `ProtectYou.Api`, mirrored in TypeScript)

**Where records live.** The `*Dto` records below are wire records in `ProtectYou.Api` (one file per module, `<Module>/Dtos.cs`). Application query contracts (`Caseload/`, `Reference/`, `Identity/`) return Application read records with the same fields, which are the LINQ projection targets; each Api endpoint maps them to the wire record with a static `From(...)` on the DTO, field for field, with no logic. Command use cases return the domain-derived `ClaimSummary` read record, mapped the same way.

```csharp
// Common
public sealed record MoneyDto(string Amount, string Currency);
public sealed record UserRefDto(Guid Id, string DisplayName);
public sealed record PageDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount,
    DateTimeOffset AsOf, IReadOnlyList<CurrencyTotalDto>? Totals);
public sealed record CurrencyTotalDto(string Currency, MoneyDto Outstanding,
    MoneyDto? IndemnityOutstanding, MoneyDto? ExpenseOutstanding);

// Identity (E01, E02)
public sealed record SignInRequest(string Username, string Password);
public sealed record SignInResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);
public sealed record UserDto(Guid Id, string Username, string DisplayName, string Role);

// Reference (E03-E05)
public sealed record ReferenceDataDto(DateOnly BusinessToday, IReadOnlyList<CurrencyDto> Currencies,
    IReadOnlyList<MarketDto> Markets, IReadOnlyList<DeclineReasonDto> DeclineReasons,
    IReadOnlyList<string> DocumentTypes, IReadOnlyList<UserRefDto> Adjusters,
    LengthRuleDto Reason, LengthRuleDto NoteText, LengthRuleDto MessageText, long MaxDocumentBytes,
    int MaxDocumentsPerMessage, IReadOnlyList<string> AllowedContentTypes); // HLD-9.12: the SPA reads every limit here
public sealed record CurrencyDto(string Code, int MinorUnits);
public sealed record MarketDto(string Code, string Currency, string ComplaintsBody);
public sealed record DeclineReasonDto(string Code, string Label, IReadOnlyList<string> ExcludedMarkets,
    bool RequiresCoverageAlert);
public sealed record LengthRuleDto(int Min, int Max);
public sealed record RepairerDto(Guid Id, string Name, string Type, string Market);
public sealed record VendorDto(Guid Id, string Name, string Type, string Market);

// Lists (E06-E10)
public sealed record CaseloadQuery(string? Status, string? Market, int Page = 1, int PageSize = 50);
public sealed record OpenClaimsQuery(string? Status, string? Market, Guid? AssigneeId, int Page = 1, int PageSize = 50);
public sealed record ClosedClaimsQuery(string? Market, int Page = 1, int PageSize = 50);
public sealed record CaseloadRowDto(string ClaimNumber, string ClaimantName, string Status, string Market,
    string Line, IReadOnlyList<string> Flags, int AgeDays, DateOnly? FollowUpDate, MoneyDto Outstanding);
public sealed record OpenClaimRowDto(string ClaimNumber, string ClaimantName, string Status, string Market,
    string Line, UserRefDto? Assignee, IReadOnlyList<string> Flags, int AgeDays, DateOnly? FollowUpDate,
    MoneyDto IndemnityOutstanding, MoneyDto ExpenseOutstanding);
public sealed record ClosedClaimRowDto(string ClaimNumber, string ClaimantName, string Market, string Line,
    string Outcome, DateTimeOffset ClosedAt, MoneyDto IndemnityPaid, MoneyDto ExpensePaid, IReadOnlyList<string> Flags);
public sealed record OpenSummaryDto(DateTimeOffset AsOf, IReadOnlyList<CurrencyExposureDto> Exposure,
    IReadOnlyDictionary<string, int> CountsByStatus, IReadOnlyDictionary<string, int> CountsByFlag,
    int UnassignedLodged);
public sealed record CurrencyExposureDto(string Currency, IReadOnlyList<ExposureLineDto> Lines,
    MoneyDto TotalOutstanding, MoneyDto TotalIncurred);
public sealed record ExposureLineDto(string Market, string Line, MoneyDto IndemnityOutstanding,
    MoneyDto ExpenseOutstanding, MoneyDto IndemnityIncurred, MoneyDto ExpenseIncurred);

// Claim summary (E11 and every versioned command response)
public sealed record ClaimSummaryDto(string ClaimNumber, int Version, DateOnly BusinessToday,
    string Status, string? Outcome, ClosureDto? Closure, UserRefDto? Assignee, DateOnly? FollowUpDate,
    int ReopenCount, DateTimeOffset ReportedAt, int AgeDays, LossDto Loss, PolicyDto Policy,
    ClaimantDto Claimant, RiskObjectDto RiskObject, FinancialsDto Financials, SectionCountsDto SectionCounts,
    IReadOnlyList<string> Flags, bool CoverageAlert, MoneyDto? ExcessNotYetDeducted, // S4 adds: bool SurveyorAdvisory
    IReadOnlyList<string> AllowedActions, IReadOnlyList<MoneyReleaseDto> ReleaseOnClose,
    IReadOnlyList<PaymentSummaryDto> Payments, LastChangeDto? LastChange);
public sealed record SectionCountsDto(int Payments, int Documents, int Messages, int FileNotes, int Letters); // LD-21
public sealed record ClosureDto(string Outcome, string? DeclineReason, string? CustomerExplanation,
    string? Text, string? DuplicateOfClaimNumber);
public sealed record LossDto(string Description, DateOnly DateOfLoss, string Location);
public sealed record PolicyDto(string PolicyNumber, string Line, string Market, string Currency,
    DateOnly InceptionDate, DateOnly ExpiryDate, DateOnly? CancellationDate, MoneyDto Excess,
    MoneyDto RemainingExcess, MoneyDto? SumInsured, string PolicyholderName);
public sealed record ClaimantDto(string Name, string Phone, string Email, string Address);
public sealed record RiskObjectDto(string Kind, string? Registration, string? Make, string? Model, string? Address);
public sealed record FinancialsDto(CostTypeFiguresDto Indemnity, CostTypeFiguresDto Expense, CostTypeFiguresDto Total);
public sealed record CostTypeFiguresDto(MoneyDto Reserve, MoneyDto Paid, MoneyDto Waiting, MoneyDto Outstanding,
    MoneyDto AvailableToPay, MoneyDto Incurred, MoneyDto Floor);
public sealed record MoneyReleaseDto(string CostType, MoneyDto Amount);
public sealed record PaymentSummaryDto(int PaymentNumber, string CostType, string PayeeType, Guid PayeeId,
    string PayeeName, string? PayeeMaskedLabel, string? ExpenseLabel, MoneyDto Gross, MoneyDto ExcessApplied,
    MoneyDto Net, string Status, /* S2 adds: bool AwaitingApproval */ DateTimeOffset RequestedAt,
    DateTimeOffset? ConfirmedAt, string? Reference, int? RetryOfPaymentNumber, int? RetriedByPaymentNumber,
    IReadOnlyList<string> AllowedActions, string? RetryUnavailableReason /* DQ-3 */);
public sealed record LastChangeDto(UserRefDto? By, DateTimeOffset At, string EventType);

// History and detail lists (E12-E20)
public sealed record HistoryPageDto(IReadOnlyList<AuditEventDto> Items, string? NextCursor);
public sealed record AuditEventDto(Guid Id, string EventType, UserRefDto? Actor, DateTimeOffset OccurredAt,
    IReadOnlyList<AuditChangeDto> Changes, IReadOnlyDictionary<string, string> Facts, string? Reason,
    LinkDto? Link, Guid? RelatedEventId);
public sealed record AuditChangeDto(string Field, string? Before, string? After);
public sealed record LinkDto(string EntityType, string EntityRef);
public sealed record ReserveMovementDto(Guid Id, string CostType, string Kind, MoneyDto Delta,
    MoneyDto ResultingTotal, string? Reason, UserRefDto Actor, DateTimeOffset OccurredAt);
public sealed record PaymentDetailDto(PaymentSummaryDto Payment, string? FailureReason, string? CancelReason,
    IReadOnlyList<PaymentStateChangeDto> History);
public sealed record PaymentStateChangeDto(string? From, string To, UserRefDto Actor, DateTimeOffset OccurredAt,
    string? Reason, string? Reference);
public sealed record DocumentDto(Guid Id, string DocumentType, string OriginalFileName, long SizeBytes,
    string ContentType, UserRefDto UploadedBy, DateTimeOffset UploadedAt);
public sealed record MessageThreadDto(RepairerDto Repairer, bool AwaitingReply, IReadOnlyList<MessageDto> Messages);
public sealed record MessageDto(Guid Id, string Direction, string Text, UserRefDto RecordedBy,
    DateTimeOffset OccurredAt, IReadOnlyList<DocumentDto> Attachments);
public sealed record FileNoteDto(Guid Id, string Text, UserRefDto Author, DateTimeOffset CreatedAt);
public sealed record LetterSummaryDto(Guid Id, string TemplateKey, string RecipientType, string RecipientName,
    string Subject, DateTimeOffset CreatedAt, Guid TriggerAuditEventId);
public sealed record LetterDto(Guid Id, string TemplateKey, string RecipientType, string RecipientName,
    string Channel, string Subject, string Body, string Status, DateTimeOffset CreatedAt, Guid TriggerAuditEventId);

// Commands (E21-E40)
public sealed record ReasonRequest(string? Reason);
public sealed record AskForInformationRequest(string? Reason, DateOnly? FollowUpDate);
public sealed record ApproveRequest(string? CoverageOverrideReason);
public sealed record CloseRequestDto(string Outcome, string? DeclineReason, string? CustomerExplanation,
    string? Text, string? OriginalClaimNumber);
public sealed record FollowUpDateRequest(DateOnly? FollowUpDate);
public sealed record ReservePreviewRequest(string CostType, string NewTotal);
public sealed record SetReserveRequest(string CostType, string NewTotal, string? Reason);
public sealed record ReservePreviewDto(string? Kind, MoneyDto? Delta, MoneyDto NewTotal, MoneyDto Floor, bool NoChange);
public sealed record PaymentRequest(string CostType, string PayeeType, Guid PayeeId, string? ExpenseLabel,
    string GrossAmount, int? RetryOfPaymentNumber);
public sealed record PaymentPreviewDto(MoneyDto Gross, MoneyDto ExcessApplied, MoneyDto Net,
    MoneyDto RemainingExcessAfter, MoneyDto AvailableToPayAfter);
    // S2 adds: bool RequiresApproval, MoneyDto? ApprovalThreshold
public sealed record FileNoteRequest(string? Text);
public sealed record AppendResponse<T>(T Item, IReadOnlyList<string> Flags); // E37-E40, E45: flags refresh the header without advancing the stale-check version (ui-spec 10.2)

// Stretch
public sealed record DashboardQuery(string? Market, string? Line, Guid? AdjusterId, DateOnly? PeriodFrom, DateOnly? PeriodTo); // S1
public sealed record ApprovalRowDto(string ClaimNumber, int PaymentNumber, string Market, string CostType,
    string PayeeName, MoneyDto Net, string Trigger, MoneyDto Threshold, UserRefDto RequestedBy,
    DateTimeOffset RequestedAt, int ClaimVersion);                                                     // S2
public sealed record ClaimantEmailRequest(string? Subject, string? Text);                            // S3

// S1 dashboard (E41; FR-133…FR-138, DOM-93…DOM-98, DOM-103, H40, H46…H48). Filters apply to every figure;
// the period (claim's reported date, H48) applies only where a record carries UsesPeriod = true (H46).
public sealed record DashboardDto(DateTimeOffset AsOf, DashboardFiltersDto Filters, WorkloadDto Workload,
    AgeingDto Ageing, ServiceLevelsDto ServiceLevels, QualityDto Quality, IReadOnlyList<MoneyTileDto> Money);
public sealed record DashboardFiltersDto(string? Market, string? Line, UserRefDto? Adjuster,
    DateOnly PeriodFrom, DateOnly PeriodTo);                       // echoes the applied filters; default current month
public sealed record WorkloadDto(IReadOnlyList<StatusCountDto> OpenByStatus, int UnassignedLodged,
    IReadOnlyList<FlagCountDto> FlagCounts, IReadOnlyList<AdjusterLoadDto> PerAdjuster);        // FR-134, book
public sealed record StatusCountDto(string Status, int Count);   // every open status, zero included, lifecycle order
public sealed record FlagCountDto(string Flag, int Count);       // all seven flags, zero included, LLD-2.8 order
public sealed record AdjusterLoadDto(UserRefDto Adjuster, int Open, int Flagged);              // display-name order
public sealed record AgeingDto(IReadOnlyList<AgeBucketDto> Buckets, OldestClaimDto? Oldest);   // FR-135, book
public sealed record AgeBucketDto(int FromDays, int? ToDays, int Count);  // 0–7, 8–30, 31–90, 91–null
public sealed record OldestClaimDto(string ClaimNumber, int AgeDays);
public sealed record ServiceLevelsDto(RateDto PickUpWithin48h, int PastPickUpDeadline, int FollowUpsOverdue,
    InApproximateDto? InOpenBeyondSettlementDays);                                               // FR-136
public sealed record InApproximateDto(int Count, int SettlementDays); // null unless the market filter is empty or IN
public sealed record RateDto(int Numerator, int Denominator, int? RatePercent, bool UsesPeriod);
    // RatePercent = round(100 × n ÷ d, half away from zero), null when d = 0
public sealed record QualityDto(RateDto ReopenRate, IReadOnlyList<ReopenEntryDto> Reopens, int ReopenTotal,
    OutcomeMixDto OutcomeMix, AverageDaysDto AverageDaysToClose);                                // FR-137, H47
public sealed record ReopenEntryDto(string ClaimNumber, DateTimeOffset ReopenedAt, string Reason); // newest first
public sealed record OutcomeMixDto(int Settled, int Declined, int Withdrawn, int Duplicate, bool UsesPeriod);
public sealed record AverageDaysDto(decimal? Days, int Count, bool UsesPeriod);  // one decimal, null when Count = 0
public sealed record MoneyTileDto(string Currency, IReadOnlyList<MoneyLineDto> Lines, int WaitingCount,
    MoneyDto WaitingAmount, FailedInPeriodDto Failed);           // one tile per currency, currency-code order, no total
public sealed record MoneyLineDto(string Market, string Line, string CostType,
    MoneyDto Outstanding, MoneyDto Paid, MoneyDto Incurred);      // market → line → cost type order
public sealed record FailedInPeriodDto(int Count, bool UsesPeriod);
```

`DashboardDto` (S1) groups `Workload` (counts by status, unassigned `Lodged`, count per flag, per adjuster open and flagged), `Ageing` (bucket counts, oldest claim number and age), `ServiceLevels` (pick-up within 48 h: numerator, denominator, rate; past pick-up deadline; follow-ups overdue; IN 30+ days count), `Quality` (reopened count, closed-or-reopened count, rate; **reopen list**: each reopen with claim number, instant and reason text, the total count and the note that every reopen counts, including late invoice and closed in error, with no reason categories (H47); outcome mix; average days to close with count), `Money` (per currency → market → line → cost type: outstanding, paid, incurred; waiting count and amount; failed payments on claims reported in the period), each period-dependent figure marked `usesPeriod: true` (H46). The period always filters on the **claim's reported date**, also for pick-up within 48 h and failed payments, and those tiles are labelled "claims reported in {period}" (H48). The record shapes are defined above (Q-08, 2026-12-15) from FR-133…FR-138, with no figure beyond them; `UsesPeriod` is always `true` on the period records and exists so the SPA marks those figures ("claims reported in {period}") without its own list; the S1 task mirrors them in TypeScript one to one (camelCase), adds them to the contract check, and implements `IDashboardQueries` returning the same shapes.

**Fields traced:** every response field maps to an FR (summary: FR-18…FR-22, FR-45, FR-53, FR-07, FR-95; `lastChange` FR-113 and S-08 "updated by"; `releaseOnClose` FR-29, FR-33; `sectionCounts` LD-21, ui-spec OQ-UI-19; `excessNotYetDeducted` H51, DOM-91, AC-30.3, LD-22; `businessToday` FR-123; payment fields FR-63, FR-65, FR-68; `payeeMaskedLabel` FR-63, FR-127 (derived deterministically from the payee id, LD-17, never stored); `retryUnavailableReason` FR-65 with DQ-3: non-null only for a failed Indemnity payment on a claim not `Approved`, text from LLD-2.7).

### Status code rules

| Case | Status |
|---|---|
| Versioned command succeeded, payment requested | 201 (E33) with `Location`, else 200 |
| Append succeeded | 201 |
| Replay | the stored status (200 or 201), body re-assembled from the current state, current `ETag` (SA-Q1); a replayed 201 of E33 also carries `Location: /api/claims/{claimNumber}/payments/{resource_ref}`, and a replayed append 201 its item's `Location` from `resource_ref` |
| Natural idempotency (LD-09), same reserve total (SQ-03) | 200 current summary, unchanged `ETag`; no idempotency record is written |
| Domain refusal | per LLD-2.7 |
| Body does not bind, wrong types, unknown enum value, `pageSize` outside 1–50 | 400 `VALIDATION_FAILED` with `errors` |
| Request body over the endpoint's Kestrel limit | on E38–E40 (and S3 E45 if it ever takes files): 413 `DOCUMENT_TOO_LARGE`; on every other endpoint: 413 `REQUEST_TOO_LARGE` (both ProblemDetails, mapped from `BadHttpRequestException` by endpoint) |
| Missing, invalid or expired token | 401 `UNAUTHENTICATED` ProblemDetails (bearer `OnChallenge`) |

## Angular Component & Signal State Tree

> Owner: `lead-engineer`. Angular 22, standalone components, zoneless change detection, Signals, `httpResource` for reads, `HttpClient` for commands, Angular Material/CDK only (HLD-5.3, ADR-0011). Follows `ui-spec.md` (screens S-01…S-12, dialogs D-01…D-22, §10 state guidance, §11 inventory). **No business arithmetic in the SPA:** every figure, flag, allowed action and refusal comes from the API; the SPA only formats and does format checks (empty, length, amount pattern and decimals, file kind and size, date not before business today; ui-spec §10.4).

### Folder layout (`frontend/src/app/`)

```text
core/
  session/      session.store.ts (SessionStore), auth.interceptor.ts, problem.interceptor.ts
  guards/       auth.guard.ts, role.guard.ts, start-redirect.guard.ts
  models/       api.models.ts (TypeScript mirror of every MVP DTO; rule: angular-frontend.md, HLD-6.13), problem.ts (Refusal, codes)
  api/          api-paths.ts
  reference/    reference.store.ts (ReferenceStore)
  command/      command-submission.ts (CommandSubmission), idempotency.ts
  format/       money.pipe.ts, date.pipes.ts (calendar date, UTC time with label), number-format.ts
  shell/        shell.component.ts, claim-search.component.ts
features/
  auth/         login-page.component.ts
  caseload/     caseload-page.component.ts, caseload.store.ts, open-claims-page.component.ts,
                exposure-summary.component.ts, count-strip.component.ts
  claim/        claim-page.component.ts, claim.store.ts, claim-header.component.ts,
                sections/ (8 section components), dialogs/ (D-02…D-18, D-19), transfer/
  dashboard/    (S1) dashboard-page.component.ts, dashboard.store.ts, tiles/
  approvals/    (S2) approval-queue-page.component.ts, approve/reject dialogs
  system/       not-found-page.component.ts, forbidden-page.component.ts
shared/         chips, money, money-table, as-of, currency-totals, claim-table, list-filters, refusal-alert,
                stale-change-panel, reason-field, amount-field, skeleton
frontend/public/fonts/   vendored woff2 files (see "Fonts and icons")
frontend/scripts/        check-api-models.mjs (contract check, see TypeScript interfaces)
```

### Routes and guards

| Path | Component | Guards | Screen |
|---|---|---|---|
| `/sign-in` | `LoginPageComponent` | `anonymousOnlyGuard` (signed-in → start page) | S-01 |
| `''` | — | `startRedirectGuard`: Adjuster → `/caseload/mine`, Manager → `/caseload/open` (FR-107) | — |
| `/caseload/mine` | `CaseloadPageComponent` (`data.view = 'mine'`) | `authGuard`, `roleGuard('Adjuster')` | S-03 |
| `/caseload/unassigned` | `CaseloadPageComponent` (`'unassigned'`) | `authGuard`, `roleGuard('Adjuster')` | S-04 |
| `/caseload/open` | `OpenClaimsPageComponent` (tabs `claims` / `summary`) | `authGuard` | S-05a, S-05b |
| `/caseload/closed` | `CaseloadPageComponent` (`'closed'`) | `authGuard` | S-06 |
| `/claims/:claimNumber` → children `summary` (default), `financials`, `payments`, `documents`, `messages`, `notes`, `letters`, `history` | `ClaimPageComponent` + section component | `authGuard` | S-07 result, S-08, S-08a…h |
| `/claims/:claimNumber/transfer` | `TransferPageComponent` | `authGuard`, `roleGuard('Adjuster')` | S-09 |
| `/dashboard` (S1) | `DashboardPageComponent` | `authGuard`, `roleGuard('Manager')` | S-10 |
| `/approvals` (S2) | `ApprovalQueuePageComponent` | `authGuard`, `roleGuard('Manager')` | S-11 |
| `/forbidden`, `**` | `ForbiddenPageComponent`, `NotFoundPageComponent` | — | S-12 |

Guards are functional (`CanActivateFn`), lazy routes via `loadComponent`. `roleGuard` sends the wrong role to `/forbidden` with "Claims Managers have view-only access." or "This page is for the Claims Manager." (AC-04.2, AC-65.3); the server enforces the same rule (the guard is convenience only). Search (S-07) navigates to `/claims/{normalized}`; a 404 from E11 renders S-12 "No claim has the number {n}." inside the shell (AC-12.3).

### Signal state tree

```mermaid
flowchart TB
    subgraph Root["Root injector (one per browser tab)"]
        SS["SessionStore<br/>session: signal of Session or null<br/>user, role, isAuthenticated: computed"]
        RS["ReferenceStore<br/>reference: httpResource E03<br/>businessToday, currencies, markets: computed"]
    end
    subgraph Lists["CaseloadPageComponent providers"]
        CS["CaseloadStore<br/>view, filters, page: signal<br/>rows: httpResource E06 to E10<br/>items, totalCount, totals, asOf: computed"]
        OS["OpenSummaryStore<br/>summary: httpResource E09"]
    end
    subgraph ClaimPage["ClaimPageComponent providers"]
        CL["ClaimStore<br/>claimNumber: signal set by ClaimPageComponent<br/>summaryResource: httpResource E11<br/>summary: computed from resource value<br/>baseVersion: signal<br/>flags, allowedActions, financials, payments: computed<br/>openedSections: signal of Set"]
        SEC["Section resources<br/>history E12, reserveMovements E13, payments E14,<br/>documents E15, messages E17, notes E18, letters E19<br/>each httpResource enabled when its section is opened"]
        CMD["CommandSubmission per dialog<br/>state: idle, inFlight, succeeded, refused, unknownOutcome<br/>idempotencyKey, refusal: signal"]
        PRV["Preview resources<br/>reservePreview E21, paymentPreview E22"]
    end
    subgraph Transfer["TransferPageComponent providers"]
        TS["Own ClaimStore instance<br/>loads E11 on entry<br/>waitingPayments: computed from summary.payments"]
    end
    subgraph S1S2["Stretch"]
        DS["S1 DashboardStore<br/>filters signal, tiles httpResource E41"]
        AQ["S2 ApprovalQueueStore<br/>page signal, rows httpResource E42"]
    end
    SS --> RS
    SS --> CS
    SS --> CL
    CL --> SEC
    CL --> CMD
    CL --> PRV
    CMD -->|"command 200 or 201: summaryResource.set, baseVersion.set"| CL
    CMD -->|"append 201: flags patched, baseVersion unchanged"| CL
    CMD -->|"after success: reload affected section"| SEC
    CL -.->|"same class, separate instance"| TS
    SS --> DS
    SS --> AQ
```

| Store | Lives | State (signals) | Derived (`computed`) | Effects |
|---|---|---|---|---|
| `SessionStore` | root | `session: Session \| null` read from and written to `sessionStorage['py.session']` (per tab, FR-05) | `user`, `role`, `isAuthenticated`, `isExpired` | `signIn()`, `signOut()` (clear storage, navigate to `/sign-in`) |
| `ReferenceStore` | root | `httpResource(E03)` loaded after sign-in | `businessToday`, `minorUnits(currency)`, `markets`, `declineReasons`, `reasonRule`, `noteTextRule`, `messageTextRule`, `maxDocumentBytes`, `maxDocumentsPerMessage`, `allowedContentTypes` (HLD-9.12: no limit hard-coded in the SPA) | — |
| `CaseloadStore` | page | `view`, `filters { status?, market?, assigneeId? }`, `page`, `pageSize` | `items`, `totalCount`, `totals`, `asOf`, `isLoading` | `refresh()` = `resource.reload()` (FR-17 Refresh) |
| `ClaimStore` | provided by `ClaimPageComponent`; the transfer page (a separate route, S-09) provides **its own instance** that loads E11 on entry and after each payment step | `claimNumber = signal<string>()` set by the page from its routed `input()` (`withComponentInputBinding`); `summaryResource = httpResource(() => '/api/claims/' + claimNumber())`, `baseVersion` (set from each full load and each versioned command response; **not** from appends, ui-spec §10.2), `openedSections` | `summary`, `flags`, `allowedActions: Set<ClaimAction>`, `canDo(action)`, `financials`, `payments`, `waitingPayments`, `isClosed`, `isViewOnly` (Manager), `sectionCounts` (LD-21), `excessNotYetDeducted` | `applyCommandResult(summary)` (sets summary, `baseVersion` and `sectionCounts`), `applyAppend(flags, created)` (replaces flags; adds `created` = {fileNotes, messages, documents} to `sectionCounts`; never touches `baseVersion`, LD-21), `reload()` (keeps open dialog input, D-22) |
| Preview state (D-09, D-10) | dialog instance | `input` (form value signal); `debouncedInput = toSignal(toObservable(input).pipe(debounceTime(300), distinctUntilChanged(sameJson)))` (RxJS is in HLD-8.2) | `preview = httpResource(() => valid(debouncedInput()) ? { url, method: 'POST', body: debouncedInput() } : undefined)`: a new request value aborts the in-flight one (SA-06) | — |
| `CommandSubmission` | dialog instance | `state`, `refusal: Refusal \| null`, `idempotencyKey` (`crypto.randomUUID()` when the confirm step is reached; reused for every repeat of that instruction; a new one only for a new instruction, ui-spec §10.4) | `isBusy`, `canRetry` (only `unknownOutcome`) | `submit(body)` sends `If-Match: "{baseVersion}"` and `Idempotency-Key`; network failure → `unknownOutcome` (SQ-11) |
| `DashboardStore` (S1) | page | `filters { market?, line?, adjusterId?, periodFrom, periodTo }` (default current month, AC-65.1) | tiles | `refresh()` |
| `ApprovalQueueStore` (S2) | page | `page`, `market` | rows | reload after each decision |

Refusal handling: `problemInterceptor` converts an error response with `application/problem+json` to a typed `Refusal { code, status, detail, extensions }` and only acts globally on 401 **from any endpoint except E01** (E01's 401 `SIGN_IN_FAILED` is shown in place on the sign-in form) (clear session, navigate to `/sign-in?returnUrl=…` with "Your session has ended. Sign in again.", AC-01.5; after sign-in `returnUrl` is used only if it starts with a single `/`, contains no `//`, no `\` and no scheme, and is followed with `Router.navigateByUrl`, never `window.location`; otherwise the start page, SEC-15) and 500 (snackbar with `traceId`). Every other refusal is rendered **in place** by `RefusalAlertComponent` inside the open dialog or section with the server's `detail` text unchanged (NFR-03, ui-spec P6); `NOT_ASSIGNEE` offers the "Take over…" next step; `INVALID_TRANSITION` re-renders the action bar from `extensions.allowedActions`; `STALE_VERSION` swaps the dialog body for `StaleChangePanelComponent` showing the server's `detail` (D-22: "Updated by {name} at {HH:mm} UTC…", or the own-Send variant of DQ-5; "Reload claim" keeps the typed input).

### Components (standalone, `input()` / `output()`, `@if` / `@for` with `track`)

| Component | Kind | Screen / dialog | Reads / calls | US |
|---|---|---|---|---|
| `ShellComponent` | smart | S-02 | `SessionStore`, `ReferenceStore` (Today label "Today (UTC): 15 Dec 2026") | US-01, US-02, US-62 |
| `ClaimSearchComponent` | presentational | S-07 | emits `search` | US-12 |
| `LoginPageComponent` | smart | S-01 | E01 | US-01, US-63 |
| `CaseloadPageComponent` | smart | S-03, S-04, S-06 | `CaseloadStore` (E06, E07, E10) | US-06…US-11 |
| `OpenClaimsPageComponent` | smart | S-05a, S-05b | `CaseloadStore` (E08), `OpenSummaryStore` (E09) | US-53…US-55 |
| `ClaimTableComponent`, `ListFiltersComponent`, `CurrencyTotalsComponent`, `AsOfComponent`, `CountStripComponent`, `ExposureSummaryComponent` | presentational | lists | inputs only | US-08…US-10, US-54, US-55 |
| `ClaimPageComponent` | smart | S-08 frame | provides `ClaimStore`; opens dialogs | US-13, US-05, US-58 |
| `ClaimHeaderComponent` | presentational | S-08 header, action bar, non-assignee line, closed banner | `summary`, `allowedActions` | US-05, US-25, US-28, US-31, US-52 |
| `SummarySectionComponent` | presentational | S-08a | summary (policy, claimant, risk object, money) | US-13, US-14, US-30, US-33 |
| `FinancialsSectionComponent` | presentational | S-08b | financials + E13 | US-32, US-33 |
| `PaymentsSectionComponent` | presentational | S-08c | summary payments + E14 | US-41, US-42, US-67 |
| `DocumentsSectionComponent` | presentational | S-08d | E15, E16 | US-45 |
| `MessagesSectionComponent` | presentational | S-08e | E17 | US-46, US-47 |
| `NotesSectionComponent` | presentational | S-08f | E18 | US-48 |
| `LettersSectionComponent` | presentational | S-08g | E19 | US-49, US-50 |
| `HistorySectionComponent` | presentational | S-08h | E12 (keyset; the load-more button reads "Show older" when the order is `newest` and "Show newer" when it is `oldest` (ui-spec S-08h); switching the order reloads from the first page with no cursor, SAR-4-02) | US-15, US-51, US-56 |
| `TransferPageComponent`, `TransferCardComponent` | smart / presentational | S-09 | `ClaimStore.waitingPayments`; E34, E35, E36 | US-38, US-39, US-63 |
| `AskForInformationDialogComponent` | dialog | D-02 | E24 | US-17 |
| `ApproveDialogComponent` | dialog | D-04 | E26 | US-18, US-31 |
| `CloseClaimDialogComponent` (two steps; step 2 shows `summary.releaseOnClose` and, when non-null, the `excessNotYetDeducted` warning, H51; never blocks) | dialog | D-05 | E28 | US-20…US-23 |
| `BackToAssessmentDialogComponent` | dialog | D-06 | E27 | US-19 |
| `ReopenDialogComponent` | dialog | D-07 | E29 | US-24 |
| `TakeOverDialogComponent` | dialog | D-08 | E30 | US-29 |
| `SetReserveDialogComponent` | dialog | D-09 | E21 preview, E32 | US-32, US-61 |
| `RequestPaymentDialogComponent` (request and retry modes) | dialog | D-10 | E04/E05 payees, E22 preview, E33 | US-34…US-37, US-39 |
| `SendPaymentDialogComponent` | dialog | D-11 | E34 | US-38 |
| `CancelPaymentDialogComponent` | dialog | D-12 | E36 | US-40 |
| `SimulateRejectionDialogComponent` | dialog | D-13 | E35 | US-39 |
| `AttachDocumentDialogComponent` | dialog | D-14 | E40 | US-43, US-44 |
| `RepairerMessageDialogComponent` | dialog | D-15 | E04, E38 (S3: E45) | US-46, US-68 |
| `LogReplyDialogComponent` | dialog | D-16 | E39 | US-47 |
| `FileNoteDialogComponent` (pre-filled variant for a mistaken payment) | dialog | D-17 | E37 | US-42, US-48 |
| `FollowUpDateDialogComponent` | dialog | D-18 | E31 | US-26 |
| `LetterDialogComponent` | dialog | D-19 | E20 | US-49, US-50 |
| `StaleChangePanelComponent` | presentational | D-22 | refusal extensions | US-57 |
| `RefusalAlertComponent` | presentational | every dialog and section | refusal | US-36, US-57 |
| `StatusChipComponent`, `FlagChipsComponent`, `PaymentStatusChipComponent` | presentational | everywhere | inputs | US-52, US-41 |
| `MoneyComponent`, `MoneyTableComponent` | presentational | everywhere | `MoneyDto` | US-33, US-59, US-60 |
| `ReasonFieldComponent`, `AmountFieldComponent`, `AttachmentFieldComponent` | presentational form controls | dialogs | reason, note and message lengths, minor units, file count, size and type all read from `ReferenceStore` | US-27, US-44, US-61 |
| `SkeletonComponent` | presentational | loading | — | — |
| `ForbiddenPageComponent`, `NotFoundPageComponent` | presentational | S-12 | — | US-04, US-12 |
| `DashboardPageComponent` + `WorkloadTileComponent`, `AgeingTileComponent`, `ServiceLevelsTileComponent`, `QualityTileComponent`, `MoneyTileComponent` (S1) | smart + presentational | S-10 (layout B) | E41 | US-65 |
| `ApprovalQueuePageComponent`, `ApprovePaymentDialogComponent`, `RejectPaymentDialogComponent` (S2) | smart + dialogs | S-11, D-20, D-21 | E42, E43, E44 | US-66 |

Counts: **53 MVP components** (5 shell and system, 8 caseload, 2 claim frame and header, 8 sections, 2 transfer, 17 dialogs, 11 shared), **6 S1**, **3 S2**. D-01 (pick up) and D-03 (information received) are one-click commands from the action bar with no dialog (ui-spec §5); they still use `CommandSubmission`.

### Formatting (no arithmetic)

- `MoneyPipe` / `MoneyComponent`: `"{currency} {formatted}"` with `Intl.NumberFormat(locale, { minimumFractionDigits: m, maximumFractionDigits: m })` where `m` = minor units from `ReferenceStore`, locale `en-IN` for INR (Indian grouping, FR-119) and `en-GB` for every other currency (by currency, not by viewer, DOM-100). The amount is passed to `format()` **as the decimal string** (ECMAScript `Intl.NumberFormat` accepts strings exactly), never converted to `number`.
- Dates: `DateOnly` strings formatted as `14 Dec 2026` by splitting the ISO string (no `Date` object, so no time-zone shift, FR-122); instants with `Intl.DateTimeFormat('en-GB', { timeZone: 'UTC', … })` and the label "UTC" (FR-123).
- `AmountFieldComponent` checks `^[0-9]+(\.[0-9]+)?$` and the number of decimals ≤ minor units (from `ReferenceStore`) before submit; the server repeats the check (`AMOUNT_INVALID`, or `PAYMENT_AMOUNT_NOT_POSITIVE` for a negative gross).

### TypeScript interfaces (`frontend/src/app/core/models/api.models.ts`, one-to-one with the MVP C# DTOs)

```typescript
export type Role = 'Adjuster' | 'Manager';
export type ClaimStatus = 'Lodged' | 'InAssessment' | 'AwaitingInformation' | 'Approved' | 'Closed';
export type ClosureOutcome = 'Settled' | 'Declined' | 'Withdrawn' | 'Duplicate';
export type CostType = 'Indemnity' | 'Expense';
export type PaymentStatus = 'Requested' | 'Confirmed' | 'Failed' | 'Cancelled'; // S2 adds 'Authorised' | 'Rejected'
export type PayeeType = 'Claimant' | 'Repairer' | 'Vendor';
export type NeedsAttentionFlag = 'FollowUpOverdue' | 'ReplyOwed' | 'PickUpOverdue' | 'CoverageAlert'
  | 'NoReserveSet' | 'NoFollowUpDate' | 'PaymentNeedsAction';
export type ClaimAction = 'PickUp' | 'AskForInformation' | 'RecordInformationReceived' | 'Approve'
  | 'BackToAssessment' | 'CloseSettled' | 'CloseDeclined' | 'CloseWithdrawn' | 'CloseDuplicate' | 'Reopen'
  | 'TakeOver' | 'SetReserve' | 'SetFollowUpDate' | 'RequestIndemnityPayment' | 'RequestExpensePayment'
  | 'OpenTransferPage' | 'AddFileNote' | 'SendRepairerMessage' | 'LogRepairerReply' | 'AttachDocument'; // S3 adds 'EmailClaimant'
export type PaymentAction = 'Send' | 'SimulateBankRejection' | 'Cancel' | 'Retry' | 'RecordAsMadeInError'; // S2 adds 'Approve' | 'Reject'

export interface Money { amount: string; currency: string; }
export interface UserRef { id: string; displayName: string; }
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number; asOf: string;
  totals: CurrencyTotal[] | null; }
export interface CurrencyTotal { currency: string; outstanding: Money; indemnityOutstanding: Money | null;
  expenseOutstanding: Money | null; }

export interface Session { accessToken: string; expiresAt: string; user: User; }
export interface User { id: string; username: string; displayName: string; role: Role; }

export interface CaseloadRow { claimNumber: string; claimantName: string; status: ClaimStatus; market: string;
  line: 'Motor' | 'Property'; flags: NeedsAttentionFlag[]; ageDays: number; followUpDate: string | null;
  outstanding: Money; }
export interface OpenClaimRow extends Omit<CaseloadRow, 'outstanding'> { assignee: UserRef | null;
  indemnityOutstanding: Money; expenseOutstanding: Money; }
export interface ClosedClaimRow { claimNumber: string; claimantName: string; market: string; line: string;
  outcome: ClosureOutcome; closedAt: string; indemnityPaid: Money; expensePaid: Money; flags: NeedsAttentionFlag[]; }

export interface CostTypeFigures { reserve: Money; paid: Money; waiting: Money; outstanding: Money;
  availableToPay: Money; incurred: Money; floor: Money; }
export interface PaymentSummary { paymentNumber: number; costType: CostType; payeeType: PayeeType; payeeId: string;
  payeeName: string; payeeMaskedLabel: string | null; expenseLabel: string | null; gross: Money;
  excessApplied: Money; net: Money; status: PaymentStatus; /* S2: awaitingApproval */ requestedAt: string;
  confirmedAt: string | null; reference: string | null; retryOfPaymentNumber: number | null;
  retriedByPaymentNumber: number | null; allowedActions: PaymentAction[]; retryUnavailableReason: string | null; }
export interface ClaimSummary { claimNumber: string; version: number; businessToday: string; status: ClaimStatus;
  outcome: ClosureOutcome | null; closure: Closure | null; assignee: UserRef | null; followUpDate: string | null;
  reopenCount: number; reportedAt: string; ageDays: number; loss: Loss; policy: Policy; claimant: Claimant;
  riskObject: RiskObject; financials: { indemnity: CostTypeFigures; expense: CostTypeFigures; total: CostTypeFigures };
  sectionCounts: { payments: number; documents: number; messages: number; fileNotes: number; letters: number };
  flags: NeedsAttentionFlag[]; coverageAlert: boolean; excessNotYetDeducted: Money | null; /* S4: surveyorAdvisory */
  allowedActions: ClaimAction[];
  releaseOnClose: { costType: CostType; amount: Money }[]; payments: PaymentSummary[];
  lastChange: { by: UserRef | null; at: string; eventType: string } | null; }
export interface Closure { outcome: ClosureOutcome; declineReason: string | null; customerExplanation: string | null;
  text: string | null; duplicateOfClaimNumber: string | null; }
export interface Loss { description: string; dateOfLoss: string; location: string; }
export interface Policy { policyNumber: string; line: string; market: string; currency: string; inceptionDate: string;
  expiryDate: string; cancellationDate: string | null; excess: Money; remainingExcess: Money;
  sumInsured: Money | null; policyholderName: string; }
export interface Claimant { name: string; phone: string; email: string; address: string; }
export interface RiskObject { kind: 'Vehicle' | 'Property'; registration: string | null; make: string | null;
  model: string | null; address: string | null; }

export interface PaymentRequest { costType: CostType; payeeType: PayeeType; payeeId: string;
  expenseLabel: 'Surveyor' | 'Legal' | 'Other' | null; grossAmount: string; retryOfPaymentNumber: number | null; }
export interface PaymentPreview { gross: Money; excessApplied: Money; net: Money; remainingExcessAfter: Money;
  availableToPayAfter: Money; /* S2: requiresApproval, approvalThreshold */ }
export interface AppendResponse<T> { item: T; flags: NeedsAttentionFlag[]; }

export interface Refusal { code: string; status: number; detail: string; traceId: string;
  extensions: Record<string, unknown>; }
```

The remaining interfaces (`ReferenceData` with `noteText`, `messageText`, `maxDocumentsPerMessage`, `allowedContentTypes`, `AuditEvent`, `HistoryPage`, `ReserveMovement`, `PaymentDetail`, `Document`, `MessageThread`, `Message`, `FileNote`, `LetterSummary`, `Letter`, `CloseRequest`, `SetReserveRequest`, `ReservePreview`; S1 `Dashboard` and S2 `ApprovalRow` only in their stretch tasks) are field-for-field copies of the C# records in ".NET 11 API Contracts". **Contract check:** `frontend/scripts/check-api-models.mjs` uses the TypeScript compiler API from the CLI's existing `typescript` dev dependency (no new package, HLD-8.2) to read the exported interfaces of `api.models.ts`, and compares their property names with the schemas of `artifacts/openapi/v1.json` written by `OpenApiExportTest` (SEC-07); it fails on any missing or extra property and runs in the front-end test step. Pairing: interface `X` pairs with schema `XDto` (or `X` when the schema has no suffix); the script holds a small explicit alias map for the exceptions (`Session` ↔ `SignInResponse`, `Page<T>` ↔ `PageDto…` instances); an inline object type on a property (for example `financials`, `sectionCounts`) is compared with the schema the OpenAPI property references (`FinancialsDto`, `SectionCountsDto`). The script **fails on any schema in the document that has no paired interface**, except an explicit, named exclusion list kept in the script (framework schemas not mirrored, for example `ProblemDetails`/`HttpValidationProblemDetails`, if the generator emits them); Stretch schemas need no special case, because Stretch endpoints are not mapped in the MVP and their schemas are absent from the document (SAR-4-03).

### Fonts and icons (OQ-UI-07)

Decided by the `solution-architect` (SA-01, HLD-6.14, HLD-8.2): **vendored static assets, no package, no CDN.**

```text
frontend/public/fonts/
  roboto/            roboto-latin-400.woff2, roboto-latin-500.woff2, roboto-latin-700.woff2, LICENSE (OFL or Apache 2.0)
  material-symbols/  material-symbols-outlined.woff2 (one style, fixed axes), LICENSE (Apache 2.0)
  PROVENANCE.md      source URL, version, download date and subset of each file
```

- The text typeface is **Roboto** (Latin subset) unless `ui-spec.md` names another; the `ux-ui-designer` is defining the brand theme now, and a different openly licensed typeface (SIL OFL or Apache 2.0) would replace only the `roboto/` folder and the `@font-face` block. The weights listed are those Angular Material's M3 typography uses; the final list follows the theme.
- Material Symbols: one style (Outlined unless the theme says otherwise) with fixed axes, to keep the file small.
- `@font-face` is declared once in `src/styles.scss` (`font-display: swap` for text, `block` for icons) and fed to the Angular Material M3 theme's typography tokens; `MatIcon` uses the ligature font set configured once with `provideMatIconDefaults`.
- CSP `font-src 'self'` (Security). No `@fontsource/*` or `material-symbols` npm package is added.

## Security & Authorization

> Owner: `lead-engineer` (low-level realisation of HLD-7 and ADR-0002; `devops-security-engineer` reviews). Demo environment, labelled as not real security (FR-04).

### Authentication

- **Sign-in (E01):** `SignIn` use case looks the user up by `lower(username)`, verifies with `PasswordHasher<User>` (`IPasswordVerifier`), and on success asks `ITokenIssuer` for a bearer token from the built-in `BearerToken` scheme (claims: `sub` = user id, `name` = display name, `role`). Unknown user and wrong password take the same path and return the same 401 `SIGN_IN_FAILED` (FR-04, DOM-66); the verifier runs against a fixed dummy hash for an unknown user so timing does not reveal which part failed.
- **Token:** lifetime from configuration (`Auth:TokenLifetime`, default 8 h), no refresh token (LD-07); expiry → 401 `UNAUTHENTICATED` → SPA clears the tab's session (AC-01.5). The bearer scheme's `TimeProvider` option is set to the DI `TimeProvider`, so tests control expiry with `FakeTimeProvider` (SEC-10). **Seeded users have fixed, constant GUIDs** (in `SeedScenarioCatalogue`), so tokens issued before a `reseed` still name existing users; in addition `CurrentActorFromPrincipal` checks (once per request) that the `sub` user exists with the same role, else 401 `UNAUTHENTICATED` (SEC-10).
- **Per-tab session (FR-05, DOM-65):** the token is held only in `sessionStorage['py.session']` of that tab and sent by `authInterceptor` as `Authorization: Bearer …` to same-origin `/api` URLs only. Two tabs sign in as two people independently. Sign-out discards the tab's token.
- **Actor:** `CurrentActorFromPrincipal` builds `Actor` from the token claims only; no request field can name an actor (FR-03, DOM-40). The idempotency store is keyed by actor, so one person's key never replays another's response.
- **Document download (E16):** a plain link cannot carry the bearer header, so the SPA fetches the content with `HttpClient` (`responseType: 'blob'`), rebuilds the `Blob` with a type taken from `ReferenceStore.allowedContentTypes` (never from an unchecked header), offers it through a temporary anchor with the `download` attribute (file name from `DocumentDto`), and revokes the object URL immediately after; documents are **never rendered inside the app** (SEC-08). The API never accepts tokens in query strings.

### Authorization policies

| Policy | Requirement | Applied to |
|---|---|---|
| `Authenticated` | authenticated user (fallback policy: every endpoint requires it unless marked `AllowAnonymous`) | read endpoints shared by both roles |
| `AdjusterOnly` | role `Adjuster` | every command, append, preview, adjuster-only list (E06, E07) |
| `ManagerOnly` | role `Manager` | S1 dashboard, S2 approval queue and decisions |

Authentication failures produce 401 `UNAUTHENTICATED` ProblemDetails from the bearer scheme's `OnChallenge` event (E01 instead returns `SIGN_IN_FAILED` from the use case). Role failures produce ProblemDetails (not an empty 403) through a custom `IAuthorizationMiddlewareResultHandler`: Manager on an `AdjusterOnly` endpoint → `ROLE_NOT_PERMITTED` "Claims Managers have view-only access."; Adjuster on a `ManagerOnly` read → `MANAGER_ONLY`; Adjuster on E43/E44 → `NOT_PERMITTED_TO_APPROVE`. Claim-level rules (assignee, status) are **not** policies; they are domain guards (INV-03, INV-04) so their wording and order follow LLD-2.5. The role rule is also enforced in the Domain for every command and every append factory (INV-04, two layers, HLD-6.1).

### Role × endpoint matrix

| Endpoints | Anonymous | Adjuster | Manager |
|---|---|---|---|
| E01 sign-in | 200 / 401 | 200 | 200 |
| E02–E05 me, reference | 401 | 200 | 200 |
| E06, E07 my open claims, unassigned | 401 | 200 | 403 `ROLE_NOT_PERMITTED` |
| E08–E10 open, open summary, closed | 401 | 200 | 200 |
| E11–E20 claim summary and detail reads, document content | 401 | 200 | 200 |
| E21, E22 previews | 401 | 200, or 403 `NOT_ASSIGNEE` for a non-assignee on an assigned claim (domain guards apply, SEC-21) | 403 `ROLE_NOT_PERMITTED` |
| E23–E36 versioned commands | 401 | 200/201 or domain refusal (403 `NOT_ASSIGNEE` for assignee-only actions by a non-assignee) | 403 `ROLE_NOT_PERMITTED` |
| E37–E40 appends | 401 | 201 (any adjuster, assignee or not, open or closed, FR-44, FR-85) | 403 `ROLE_NOT_PERMITTED` |
| E41 dashboard (S1) | 401 | 403 `MANAGER_ONLY` | 200 |
| E42 approval queue (S2) | 401 | 403 `MANAGER_ONLY` | 200 |
| E43, E44 approve, reject payment (S2) | 401 | 403 `NOT_PERMITTED_TO_APPROVE` | 200 or domain refusal |
| E45 claimant email (S3) | 401 | 201 | 403 `ROLE_NOT_PERMITTED` |

### Required authorization tests (integration, `WebApplicationFactory`)

The waiver is withdrawn: **every endpoint has a 401 test and every role-restricted endpoint has a 403 test**, generated from one table so no endpoint can be missed.

| Test set | Content | Count (MVP / with stretch) |
|---|---|---|
| AUTH-401 | every endpoint except E01 called with no token, with an expired token (`FakeTimeProvider` advanced past the lifetime), and with a malformed or tampered token (one byte changed), returns 401 `UNAUTHENTICATED` ProblemDetails (SEC-10) | 39 / 44 endpoints × 3 |
| AUTH-403-ROLE | Manager token on E06, E07, E21–E40 (and E45) → 403 `ROLE_NOT_PERMITTED`; Adjuster token on E41, E42 → 403 `MANAGER_ONLY`; on E43, E44 → 403 `NOT_PERMITTED_TO_APPROVE` | 22 / 27 |
| AUTH-403-ASSIGNEE | adjuster B on a claim assigned to A for each assignee-only command and preview (E21, E22, E24–E28, E31–E36; previews refuse a non-assignee exactly like their command, SEC-09) → 403 `NOT_ASSIGNEE` with A's name; B may still call E37–E40 (201) and E30 take over | 13 + 4 |
| AUTH-ALLOW | both roles receive 200 on every shared read (E02–E05, E08–E20) | 2 × 17 |
| AUTH-COVERAGE | reflection test enumerates `EndpointDataSource` and fails unless every endpoint is either in the AUTH-401 table or in the explicit **anonymous allow-list** (E01, static assets, SPA fallback, `/api` 404 fallback, OpenAPI in `Development`); any other `AllowAnonymous` endpoint, or an endpoint without policy metadata, fails (SEC-03) | 1 |
| AUTH-ACTOR | a body field named like an actor (`actorId`, `assigneeId`) on a command is ignored; the audit event carries the token's user | 1 |
| AUTH-SCOPE | cross-claim access (SEC-09): claim B's document id via claim A (E16) → 404 `DOCUMENT_NOT_FOUND`; claim B's letter id via claim A (E20) → 404 `LETTER_NOT_FOUND`; a payment number absent on claim A (E34–E36) → 404 `PAYMENT_NOT_FOUND`; another claim's claimant as payee (E22, E33) → 422 `PAYEE_NOT_ALLOWED`; repairer or vendor of another market (E22, E33, E38, E39) → 422 `PAYEE_NOT_ALLOWED` / `RECIPIENT_NOT_ALLOWED`; `originalClaimNumber` on another policy (E28) → 422 `DUPLICATE_ORIGINAL_INVALID`; another actor's idempotency key is a new key | 9 |
| AUTH-NONAPI | `GET /api/does-not-exist` without a token → 404 `ROUTE_NOT_FOUND` ProblemDetails, not HTML; `GET /api/claims/<21 characters or bad characters>` → 404 `CLAIM_NOT_FOUND` with the fixed detail, value not echoed (SEC-03, SEC-11). The deep-link and static-bundle cases need the built SPA and the `Demo` mappings, which the `Development` test host and the CI test step do not have (SAR-3-02 option b): they run in the local Playwright `Demo` check (deep link `/claims/UK-MOT-000123` without a token → `index.html` with the LD-20 CSP header; a bundle without a token → 200) | 2 |
| AUTH-HOST | `Host: evil.example` on any endpoint → 400 (host filtering, SEC-01) | 1 |
| EXCESS-WARNING | integration replay of AC-30.3 on a fresh claim (policy excess GBP 500.00): E33 request A (gross 1,500.00, excess 500.00); E33 request B (gross 800.00, excess 0.00); E35 A fails → E11 shows remaining excess 500.00, B unchanged, `excessNotYetDeducted` 500.00, `flags` unchanged; E34 send B → B `Confirmed`, E11 still shows `excessNotYetDeducted` 500.00; E28 close as `Settled` then succeeds: the warning never blocks closing, and the normal close rules (no `Requested` payment, `PAYMENT_PENDING`; `Settled` needs Confirmed Indemnity) are met (H51, LD-22, SAR-3-06) | 1 |
| AUTH-PRIVACY | no seeded personal or free-text value appears in `platform.idempotency_records` after commands, appends and replays (SA-Q1) | 1 |

### Environments, binding and start-up checks (SEC-01, SEC-02; HLD-4)

Composition root order in `Program.cs` (host verbs `migrate` and `reseed` take the same path up to step 4):

1. **Environment allow-list:** `EnvironmentGuard` runs right after `WebApplication.CreateBuilder` and checks the **resolved** `builder.Environment.EnvironmentName` (`IHostEnvironment`), never a raw variable, so `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, `--environment` and `WebApplicationFactory` all work (SEC-22). It refuses to start unless the name is `Development` or `Demo` (clear message, exit code 1). `dotnet ef` commands therefore run with `ASPNETCORE_ENVIRONMENT=Development` set (Migration plan, SAR-3-03).
2. **Configuration:** `builder.Configuration.AddUserSecrets<Program>(optional: true)` in both environments, then environment variables (`ConnectionStrings__Workbench`, `Demo__Password`).
3. **Fail fast:** options validation (`ValidateOnStart`) for `BusinessDefaults`, `Documents:RootPath` (`DocumentRootValidator`), `ConnectionStrings:Workbench` (present, no `Include Error Detail`) and `Demo:Password` (present); never a built-in default.
4. **`reseed` guard:** `ReseedGuard` allows the verb only when the environment is allowed and the connection string's host is `localhost`, `127.0.0.1` or `::1`; the integration-test fixture additionally refuses any database other than `protectyou_test`.
   - **Test database connection (Q-01):** the fixture (`TestDatabase`) reads `ConnectionStrings:Workbench` from the same sources as the app (user-secrets of the Api project, then environment variables), sets `Database = "protectyou_test"` with `NpgsqlConnectionStringBuilder` (idempotent in CI, where the value already names it), asserts the host is loopback and the database name is `protectyou_test`, and hands the result to the factory with `UseSetting("ConnectionStrings:Workbench", …)`. No new configuration key; the same role owns both databases (HLD-4).
5. **Binding:** `Kestrel:Endpoints:Http:Url` = `http://localhost:5080` in `appsettings.json`. `LoopbackBindingCheck` (an `IHostedLifecycleService`, `StartedAsync`) reads `IServerAddressesFeature` and stops the host with exit code 1 if any address is not loopback (catches `ASPNETCORE_URLS`, `--urls`, `launchSettings.json`). `AllowedHosts` = `localhost;127.0.0.1;[::1]`: host filtering returns 400 for any other `Host` (test AUTH-HOST). `ng serve` runs with its defaults (localhost, host check on), never `--host 0.0.0.0` or `--disable-host-check`.
6. **Middleware:** exception handler → host filtering → security headers (LD-20, `nosniff`, `Referrer-Policy`, `no-store`, COOP) → `RequestLogMiddleware` → static assets → authentication → authorization → endpoints. `MapOpenApi()` only in `Development`.

### Non-API endpoints (SEC-03)

| Endpoint | Mapped in | Authorization | Notes |
|---|---|---|---|
| Static assets (`MapStaticAssets()`) | `Demo` (and `Development` when the built SPA is present) | `AllowAnonymous` (public build output, no data) | CSP via LD-20 on HTML |
| SPA fallback `MapFallbackToFile("index.html")` | `Demo` | `AllowAnonymous` | serves `index.html` with the LD-20 CSP for deep links; never answers `/api/*`, because the more specific `/api` fallback below wins |
| `/api` fallback `MapFallback("/api/{**rest}", …)` | always | `AllowAnonymous` (reveals nothing) | 404 ProblemDetails: `CLAIM_NOT_FOUND` (fixed detail) under `/api/claims/`, else `ROUTE_NOT_FOUND` |
| OpenAPI document `MapOpenApi()` | `Development` only | `AllowAnonymous` | read by `OpenApiExportTest` (SEC-07) |

These four plus E01 form the anonymous allow-list checked by AUTH-COVERAGE.

### Demo build and Playwright host (Q-02)

- **No launch profile.** `ProtectYou.Api` has **no** `Properties/launchSettings.json`; every documented `dotnet run` uses `--no-launch-profile` and sets the environment explicitly (PowerShell `$env:ASPNETCORE_ENVIRONMENT = 'Demo'` or `'Development'`), so a profile can never override the environment or the loopback URL.
- **SPA into `wwwroot`.** `angular.json` sets `outputPath` to `{ "base": "../backend/src/ProtectYou.Api/wwwroot", "browser": "" }`, so `ng build` (production) writes the built SPA straight into the API's web root, which is git-ignored (SEC-17); no copy step. CI's `ng build` (step 9) writes there too, after the backend tests, and nothing uses it.
- **Order for `Demo`.** `npm run build --prefix frontend`, then `dotnet build backend/src/ProtectYou.Api -c Release` (the static-assets manifest of `MapStaticAssets` is produced at build time from `wwwroot`, so the API must be built **after** the SPA), then `reseed`, then run, all with `--no-launch-profile` and `ASPNETCORE_ENVIRONMENT=Demo`.
- **Playwright.** `frontend/playwright.config.ts`: `webServer` = `{ command: 'dotnet run --project ../backend/src/ProtectYou.Api -c Release --no-build --no-launch-profile', env: { ASPNETCORE_ENVIRONMENT: 'Demo' }, url: 'http://localhost:5080/', reuseExistingServer: false, timeout: 120_000 }`; `globalSetup` runs `dotnet run --project ../backend/src/ProtectYou.Api -c Release --no-build --no-launch-profile -- reseed` with the same environment. The build steps above run before `npx playwright test` (documented in the README and in the E2E task proof); Playwright stops the server when the run ends.

### Other controls

- **Transport and headers:** plain HTTP on the loopback interface only (HLD-4, ADR-0013); **no HTTPS redirection and no HSTS** in any environment (SAR-1-04); HTTPS with the .NET development certificate stays possible by configuration. Responses carry `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cache-Control: no-store`. **CSP (LLD decision LD-20, not an HLD-7 mechanism; BF-02, SEC-04):** the API sets on **every** `index.html` response, the SPA fallback included, `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'` (fonts and icons only from `'self'`, SA-01; no `blob:`, because documents are downloaded and never rendered in the app; the Angular build has no inline scripts, `autoCsp` off and `optimization.styles.inlineCritical: false`); API JSON responses carry `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'`, and all responses `Cross-Origin-Opener-Policy: same-origin`. The Playwright CSP check (LD-20) fails on any violation.
- **Input limits:** Kestrel `MaxRequestBodySize` 1 MB by default; on E40 `MaxDocumentBytes` + form overhead; on E38/E39 **derived at start-up** from configuration as `MaxDocumentsPerMessage × MaxDocumentBytes + MessageText.Max × 4` (UTF-8 bytes) plus form overhead (about 31.5 MB with the defaults), never hard-coded (SA-04, ADR-0005); each file still obeys the 10 MB rule, counted while streaming; exceeding a Kestrel limit gives 413 ProblemDetails, `DOCUMENT_TOO_LARGE` on E38–E40 and `REQUEST_TOO_LARGE` elsewhere (SAR-2-05); the browser refuses more than `maxDocumentsPerMessage` files or a file over `maxDocumentBytes` before sending (values from E03). JSON depth default; reasons and texts are length-checked in the domain.
- **Files:** content sniffing (LLD-7), storage outside the web root, never executed and never rendered inside the app: served as `attachment` and offered by the SPA as a download only (SEC-08).
- **Logging (FR-128, DOM-45, SEC-12):** `appsettings.json` sets `Microsoft.AspNetCore.Hosting.Diagnostics` and `Microsoft.AspNetCore.Routing` to `Warning` and `Microsoft.EntityFrameworkCore.Database.Command` to `Warning`; EF sensitive-data logging stays off; `UseHttpLogging` is not used. The design's own `RequestLogMiddleware` writes one line per request: method, **route template** (from the endpoint, never the raw path or query), status, duration, trace id and user id. Exceptions are logged with type and stack only, never the request body. **Log-capture test** (runs the walkthrough commands with EF command logging raised to `Information`): no seeded personal value, no issued token, not `demo`, not `Bearer `, no uploaded file name and no note, reason or message text sent during the test appears in any log line.
- **Database access:** one PostgreSQL login role and one connection string (SA-Q3, HLD-4); the role is the dedicated non-superuser `protectyou` that owns the databases (SEC-16, HLD-4); the connection string never sets `Include Error Detail=true` (SEC-11). Append-only is enforced by code plus triggers (HLD-9.7).
- **SQL guard rails (SEC-13):** `Directory.Build.props` promotes the EF Core raw-SQL security diagnostics `EF1001`, `EF1002`, `EF1003` to errors; `FromSqlRaw`, `ExecuteSqlRaw` and `SqlQueryRaw` are used only with constant strings, and interpolated SQL goes through `FromSql` / `ExecuteSql` (parameters); the `reseed` `TRUNCATE` uses a constant table list in code; LD-10's per-market `CASE` is an expression tree of constants and parameters, never SQL text. `/verify-sdd-slice` (and CI) runs a grep check that fails on `FromSqlRaw(`, `ExecuteSqlRaw(` or `SqlQueryRaw(` followed by `$"`.
- **Error bodies (SEC-11):** the exception handler (`IExceptionHandler` + `IProblemDetailsService`) writes only `type`, `title`, `status`, `code`, a fixed `detail` and `traceId` in **every** environment; no developer exception page (HLD-4), `RouteHandlerOptions.ThrowOnBadRequest` false, and `BadHttpRequestException`, `DbUpdateException` and `PostgresException` messages never reach the body. `VALIDATION_FAILED.errors` names fields with fixed messages and never echoes submitted values. Fault-injection test in `Development`: the 500 body contains no exception type name, stack frame, SQL, schema or constraint name.
- **Route constraint (SEC-11):** every `{claimNumber}` route uses `{claimNumber:maxlength(20):regex(^[A-Za-z0-9 -]+$)}`; a non-matching value falls through to the `/api` fallback, which answers paths under `/api/claims/` with 404 `CLAIM_NOT_FOUND` and the fixed detail "No claim has this number." (no echo), and every other unknown `/api` path with 404 `ROUTE_NOT_FOUND`.
- **Secrets:** the connection string and demo password come from user secrets (loaded explicitly in both environments) or environment variables, never from a committed `appsettings*.json` (SEC-02, HLD-4).
- **SPA hygiene (SEC-15):** a front-end test step (`frontend/scripts/check-no-raw-html.mjs`, plain Node, no package) fails on `[innerHTML]`, `innerHTML =`, `outerHTML`, `insertAdjacentHTML`, `bypassSecurityTrust` or `document.write` anywhere in `frontend/src`; letter and message bodies are rendered with text interpolation only.
- **Repository hygiene (SEC-17):** the first infrastructure task adds to `.gitignore`: the API's static web root copy of the built SPA (`backend/src/ProtectYou.Api/wwwroot/`), `appsettings.*.local.json`, `.env.*`, `*.pfx`, `*.pem`, `*.key`, `TestResults/`, `artifacts/`.

### Supply chain and CI (SEC-14, ADR-0014, HLD-8.2)

**Pins and audits (first infrastructure task):** `Directory.Packages.props` with central package management and exact versions (`Microsoft.EntityFrameworkCore.Design` with `PrivateAssets="all"`); `.config/dotnet-tools.json` pins `dotnet-ef` exactly; `global.json` pins the SDK; `package.json` has exact versions and `package-lock.json` is committed (`npm ci` only); `Directory.Build.props` sets `NuGetAudit=true`, `NuGetAuditMode=all`, `RestorePackagesWithLockFile=true` and `WarningsAsErrors` `NU1903;NU1904;EF1001;EF1002;EF1003`; every project's `packages.lock.json` is committed and both CI and the local gate restore with `dotnet restore --locked-mode`, so transitive NuGet versions are frozen like the npm side (SEC-18, SAR-3-04, ADR-0014 point 6). `PROVENANCE.md` beside the vendored fonts records source URL, version, date, licence and the SHA-256 of each `woff2` file.

**Checks** (the same commands in `/verify-sdd-slice`, the Phase 4 merge check and CI): `dotnet list package --vulnerable --include-transitive` (fails on any result); `npm audit --omit=dev --audit-level=high` (gating) plus a full `npm audit` report (reviewed, not gating); `scripts/check-deny-list.mjs` (plain Node) fails if any `.csproj`, `Directory.Packages.props` or `package.json` names `Microsoft.Extensions.AI*`, `Microsoft.SemanticKernel*`, `OpenAI`, `Azure.AI.OpenAI`, `LangChain*`, `openai`, `@langchain/*` or `@anthropic-ai/*`; the raw-SQL grep (SEC-13); `check-no-raw-html.mjs` (SEC-15); `check-api-models.mjs` (SEC-07).

**Workflow `.github/workflows/ci.yml` (ADR-0014):**

| Part | Content |
|---|---|
| Triggers | `push`, `pull_request` only; **never `pull_request_target`** (SEC-18) |
| Permissions | `contents: read` only; no repository secrets |
| Runner and jobs | `ubuntu-latest`; one job `build-and-test` with sequential steps (so the OpenAPI export precedes the model check) and `timeout-minutes: 30` (SEC-18) |
| Service | `postgres:18@sha256:<digest>`, ports `5432:5432`, `POSTGRES_PASSWORD` set to a throwaway value in the workflow, health check `pg_isready` |
| Job environment | `ASPNETCORE_ENVIRONMENT=Development`; `ConnectionStrings__Workbench` = host `localhost`, port 5432, database `protectyou_test`, user `protectyou`, throwaway password; `Demo__Password=demo`; `Documents__RootPath` under `${{ runner.temp }}` |
| Steps | 1 `actions/checkout@<sha>` with `persist-credentials: false` (SEC-18); 2 `actions/setup-dotnet@<sha>` (SDK from `global.json`); 3 `actions/setup-node@<sha>` (Node 26, npm cache); 4 database set-up with `psql` as `postgres` against the service: `CREATE ROLE protectyou LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD …` and `CREATE DATABASE protectyou_test OWNER protectyou`; 5 `dotnet tool restore` and `dotnet restore --locked-mode` (against the committed `packages.lock.json` files); 6 `dotnet build -c Release --no-restore`; 7 `dotnet test` for the Domain, architecture and API integration tests with `--filter Category!=Performance` (includes `OpenApiExportTest`, the AUTH sets, privacy, log-capture and upload tests); 8 `npm ci` in `frontend/`; 9 `npx ng build`; 10 front-end unit tests (`npx ng test --watch=false`); 11 `node frontend/scripts/check-api-models.mjs` and `node frontend/scripts/check-no-raw-html.mjs`; 12 audits (`dotnet list package --vulnerable --include-transitive`, `npm audit --omit=dev --audit-level=high`); 13 `node scripts/check-deny-list.mjs` and the raw-SQL grep |
| Not run | Playwright E2E (the CSP check included) and performance runs: local, Phase 4 (ADR-0014 point 4) |
| Actions | only the three listed, each pinned to a full commit SHA with the version in a comment; everything else is a plain `run:` step |
| Passwords | the throwaway `POSTGRES_PASSWORD` and `protectyou` password in the workflow protect only the ephemeral container; the README says never to reuse them for the local role (SEC-18, ADR-0014 point 6) |

## Business-fit sign-off (solution-architect)

> Owner: `solution-architect`. Date: 2026-12-15. Scope: the whole of this `design.md` (HLD, LLD revision 4 after `software-architect` APPROVED in round 2), `ui-spec.md` with its wireframes, and ADR-0001…0013. Checked against `00-domain-rules.md` (DOM-01…107, H1–H50, §8 role-play, Appendix A) and `requirements.md` rev 2.1.

**Verdict: SIGNED_OFF (2026-12-15).** All six findings are closed (see "Closure" below), and the product owner decision H51 fits the business. The text below is the original FINDINGS round, kept as the record.

### Closure (2026-12-15)

| ID | Fixed in | Verified |
|---|---|---|
| BF-01 | HLD-7 (`solution-architect`) | NFR-04 and NFR-12h rows match SA-Q2. |
| BF-02 | LLD revision 5: LD-20 and Security "Other controls" | `style-src 'self' 'unsafe-inline'`; strict `script-src 'self'`; `inlineCritical: false`; CSP on every `index.html` including the fallback; `blob:` removed, so documents are download-only and match the `attachment` rule; Playwright CSP-violation check on the `Demo` host. Matches SEC-OQ-2. |
| BF-03 | LLD revision 5: Seed outline | New rows: UK-MOT-000190 Withdrawn; UK-MOT-000191 Duplicate of 000192, with the `DuplicateRecorded` entry on 000192; UK-PRP-000195 Expense paid on an open claim; IE-PRP-000196 Expense paid on a Declined claim. The integrity test checks DOM-59 item by item. "Excess partly used" is raised with the SME as SME-08. That question is correct: under DOM-88/89 the remaining excess is always either the full policy excess or zero, and the seed shows both. No rule is lost. |
| BF-04 | ui-spec §7.1, §7.3, OQ-UI-16 | Each reopen entry has a claim-number link to S-08 (read-only), the date and the reason text. |
| BF-05 | ui-spec §10.1, §10.4 | D-10 and D-09 take their figures only from the server previews (E22, E21). There is an idempotency key on every versioned command and append. The version and summary come from the command response. |
| BF-06 | ui-spec §8, §8.6.1, §8.6.2 | B is marked "chosen". Dark mode is "not in the MVP; next". (The dark column header still reads "optional", which is harmless.) |

**H51 (excess due but not deducted; DOM-91, AC-30.3): fits the business.**
- **What it covers.** It closes the one excess gap left by DOM-88/91. A payment that took the excess fails or is cancelled after a later payment went out net of nothing. The insurer would then pay the policyholder's share unless someone notices.
- **Why a warning fits.** A visible warning is the right weight for a demo. Nothing moves automatically, so recorded payments and letters stay as they are (DOM-75, H23). Closing is not blocked, so a claim is never stuck. The next Indemnity payment or a retry takes the excess back by the normal rule.
- **HLD placement.** HLD-6.8 (H51 note): a Domain predicate computed on read, like the coverage alert. It is not an eighth flag, so DOM-36's seven flags, flagged-first ordering and the dashboard counts are unchanged. It is not stored.
- **For the lead engineer.** The "waiting" states must match DOM-88: Requested, plus awaiting approval and Authorised in Stretch 2. Add a seed claim for it, or reuse AC-30.3's sequence in an integration test.
- **For the UX designer.** Place the warning text exactly as AC-30.3 gives it, on the claim header area and in D-05 step 2. Use the existing warning tone with an icon and text, never colour alone.

---

*Original round (2026-12-15), kept as the record:* **FINDINGS.** The design delivers the business outcome. One major finding (BF-02) would break the demo-mode walkthrough. When BF-02 and BF-03 are closed and `software-architect` has re-checked them, the design can be treated as SIGNED_OFF without another full review. The other findings are minor and may be closed in the same revision.

### What was checked and holds

- **Business outcome (B3, B4, B9, B10).** All five brief capabilities are covered: caseload, claim detail, status, documents and repairer messages. Liability is shown as reserve, paid, outstanding, available to pay and incurred, per cost type and per currency, with no cross-currency total (DOM-17, ADR-0011). All 69 user stories in `requirements.md` appear in LLD-8.
- **Walkthrough and role-play (§8).** Every role-play answer has a design element:
  - letters on three events, with the excess stated and the complaints-body line (LLD-2.9);
  - excess taken off automatically, and the repairer advice shows the balance to collect;
  - `Declined (BelowExcess)`, and no `InformationNotProvided` on IN claims (configuration, SA-Q4);
  - take over with a reason; reopen of a Duplicate; the closed list and number search;
  - cancel while Requested; "who approved this and why" (audit plus override reason);
  - per-currency exposure only; the "All open claims" summary for the stakeholder in the MVP.
- **MVP and stretch split.** It matches §3 and H31. Stretches 1–4 slot in without restructuring (HLD-9.17). For a take-home it is proportionate: four projects, one process, no worker, no extra packages beyond HLD-8.2, and one role and one connection string (SA-Q3).
- **Rules kept intact.** The following are carried faithfully from DR to FR, LLD and UI:
  - the seven flags, including the H50 exception to (g) and reply owed on closed claims;
  - close rules (DOM-02, FR-33) and reopen (FR-35, H33);
  - excess and the two refusals (DOM-89, SAR-1-02);
  - idempotency and stale handling (DOM-11, DOM-49…51, DOM-58), with the stored shape now free of personal data (SA-Q1);
  - letters (DOM-75…78) and H49.
- **UI fits the HLD.**
  - Fonts and icons are vendored `woff2` files with no package and no CDN (HLD-6.14, HLD-8.2, ui-spec §8.3).
  - Motion uses Angular's built-in enter/leave, CSS and Material transitions, with no animation package, honours reduced motion and never animates money (ui-spec §8.8).
  - The theme is palette B (OQ-UI-15), light only (OQ-UI-18), with the dashboard laid out as option B.
- **Dashboard (S1) against DOM-93…98 and H46–H48.** Both the UI (§7.1, §7.3) and the LLD `DashboardDto` meet the following:
  - Period-based figures (pick-up within 48 h, quality, outcome mix, average days to close, failed payments) are marked and labelled "claims reported in {period}".
  - Book figures (workload, ageing, flags, past deadline, overdue follow-ups, the IN tile, outstanding, paid, incurred, waiting) ignore the period.
  - Reopens are listed with their free-text reason and the total, with no categories.
  - There is one tile per currency, in currency-code order, with no grand total.
  - The IN tile carries the approximation label.

### Findings

| ID | Severity | Owner | Finding | Rule | Required change |
|---|---|---|---|---|---|
| BF-01 | minor | `solution-architect` (HLD) | HLD-7 rows NFR-04 and NFR-12h still said "command responses return the updated summary", which conflicts with SA-Q2. | HLD-6.13, DOM-51 | **Fixed** in HLD-7 with dated notes (BF-01). |
| BF-02 | **major** | `lead-engineer` (LLD) | The CSP in Security "Other controls" (LD-20) sets `style-src 'self'` and `script-src 'self'` with no nonce. In demo mode (the walkthrough and NFR-12i) this blocks two things. First, the `<style>` elements that Angular and Angular Material insert at run time for component styles. Second, the CLI's default critical-CSS inlining: an inline `<style>` plus an `onload` handler on the stylesheet link. The panel would see an unstyled or partly styled application. `ng serve` sends no such header, so development would not show the problem. | HLD-4/ADR-0013 (demo served by the API), NFR-12i, NFR-01; brief B14 (the walkthrough must run) | Make the CSP compatible with Angular's style injection. Either use a per-response nonce (the API writes `ngCspNonce` into `index.html` and the same nonce into `style-src`), or, proportionate for a loopback demo, use `style-src 'self' 'unsafe-inline'` with scripts kept at `'self'`. Turn off critical-CSS inlining (`optimization.styles.inlineCritical: false`) or cover it with the nonce. Add an E2E or integration check that the demo-mode page renders with the CSP header present. Also align "`blob:` for opened documents" with "never rendered inline (`attachment`)" in the same section. |
| BF-03 | minor | `lead-engineer` (LLD) | The seed outline does not name several DOM-59 scenarios that the walkthrough relies on: a claim closed `Withdrawn`; a claim closed `Duplicate` whose original shows the `DuplicateRecorded` entry (UK-MOT-000124 is only "a candidate"); Expense paid on an open claim and on a Declined claim (DOM-82); and "excess partly used". FR-129 and the HLD-6.12 integrity test require them, but `tasks.md` will be built from this table. | DOM-59, FR-129, HLD-6.12 | Add the missing rows, or a sentence that the seed and its integrity test cover DOM-59 item by item, and name these four. |
| BF-04 | minor | `ux-ui-designer` (ui-spec) | OQ-UI-16 is resolved (each reopen line shows its claim number as a link), but §7.1, §7.3 and the S-10 frame still show only date plus reason ("not drawn yet"). The LLD `DashboardDto` already carries the claim number. | H47, OQ-UI-16 | Add the claim-number link to the reopen line in §7.1, §7.3 and the frame, and to the drill-down rule in §7.1. |
| BF-05 | minor | `ux-ui-designer` (ui-spec) | §10.1 D-10 allows "a client calculation from server figures" for gross, excess and net, but HLD-6.7 forbids business arithmetic in the SPA. The LLD uses the server preview E22. §10.4 limits the idempotency key to payment instructions, but HLD-6.3 puts a key on every state-changing request. §10.4 says the view adopts the new version "from the reload", but the version comes in the command response (NFR-12h). | HLD-6.7, HLD-6.3, NFR-12h | Narrow D-10 to the server preview. Say that one key is used per user submission for every command and append. Say the version is adopted from the command response. |
| BF-06 | minor | `ux-ui-designer` (ui-spec) | §8.6.1 still marks palette B as "recommended" and offers the dark scheme as "optional". The product owner has chosen B and has ruled out dark mode in the MVP (OQ-UI-15, OQ-UI-18). | OQ-UI-15, OQ-UI-18 | Mark B as chosen and label the dark column "README next, not built". |

*Update 2026-12-15:* the product owner's SEC-OQ-2 decision (`style-src 'self' 'unsafe-inline'`, strict `script-src`, critical-CSS inlining off, and a Playwright CSP-violation check) fixes the shape of the BF-02 fix. BF-02 closes once LD-20 is updated to match.

### For the product owner (Phase 2 gate)

- OQ-UI-17 (money tiles in currency-code order) and OQ-UI-20 (D-02 copy and prefill) are still listed as open in ui-spec §13. OQ-UI-17 is effectively forced by DOM-17 and FR-104, so confirm it as recorded.
- OQ-HLD-1: move the working copy out of OneDrive before Phase 3 (RK-1).
- ADR-0001…0013 are "Proposed" until the gate approves `design.md`.
