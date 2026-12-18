# Walkthrough guide for the panel session

This guide is for the presenter. The audience is the hiring panel. It follows the panel's format: a presentation with a demo, a "why not X?" Q&A, a stakeholder role-play, and your own questions.

Sources:
- Claim numbers come from the seed (`src/backend/ProtectYou.Infrastructure/Seeding/SeedScenarioCatalogue.cs`).
- Screen IDs (S-xx, dialog IDs D-xx, flow IDs F-xx) and labels come from `specs/features/claims-workbench/ui-spec.md` and the message catalogue (`src/frontend/src/app/core/i18n/messages/en.json`).
- Every demo path below is also an automated Playwright spec in `tests/e2e/`: `walkthrough.spec.ts`, `two-windows.spec.ts`, `approvals.spec.ts`, `dashboard.spec.ts`, `claimant-email.spec.ts` and `surveyor-advisory.spec.ts`.

## Timing at a glance

| Part | What | Minutes |
|---|---|---|
| 1 | Your presentation: problem, architecture, decisions, demo, testing, AI | 18 (15-20 allowed) |
| 2 | Panel Q&A: "why not X?" and trade-offs | 10 |
| 3 | Stakeholder scenario: the panel plays a claims adjuster or business stakeholder | 10 |
| 4 | Your questions to the panel | 5 |

Part 1 in detail:

| Slot | Topic | Minutes | Running total |
|---|---|---|---|
| 1a | The problem and how it was decomposed | 1.5 | 1.5 |
| 1b | Architecture | 3 | 4.5 |
| 1c | Key decisions and their trade-offs | 2.5 | 7 |
| 1d | Demo: core adjuster path (6.5) plus stretch features (2) | 8.5 | 15.5 |
| 1e | Testing and quality | 1 | 16.5 |
| 1f | How AI was used and directed | 1.5 | 18 |

If you run late, cut the stretch part of the demo to S2 only (approvals). Never cut 1f: AI-human collaboration is a marked criterion.

---

## Before you start

### Setup checklist (allow 15 minutes)

1. Make sure nothing else listens on port 5080. Do not run Playwright just before the session: its global set-up reseeds `protectyou`, and its web server uses the same port.
2. Build in this order (README, "Running the application"). The SPA goes first because it writes into the API's web root.
   ```powershell
   npm run build --prefix src/frontend
   dotnet build src/backend/ProtectYou.slnx -c Release
   $env:ASPNETCORE_ENVIRONMENT = 'Demo'
   dotnet run --project src/backend/ProtectYou.Api -c Release --no-build --no-launch-profile -- reseed
   dotnet run --project src/backend/ProtectYou.Api -c Release --no-build --no-launch-profile
   ```
3. Run `reseed` on the day of the session. Seed dates are relative to the day you run it, so flags and ages only come out as described here if you reseed that day.
4. Open `http://localhost:5080/` in three browser windows. The session token is kept per tab (`sessionStorage`), so each window signs in on its own:
   - Window 1: `adjuster.a`
   - Window 2: `adjuster.b`
   - Window 3 (a private window): `manager`
5. The password for all three is the `Demo:Password` user-secret (or the `Demo__Password` environment variable). Never show it on screen; type it with the screen share paused.
6. Between rehearsals, stop the host, run `reseed` and start it again. The demo changes data (pick-up, payments, approvals), so a second run on the same data fails.

### Have these open in tabs

- `README.md`: the overview, the "Time spent" section, "Known gaps" and "What next".
- `specs/features/claims-workbench/design.md`, with the HLD diagrams: HLD-2 system context, HLD-3 containers and components, HLD-4 deployment, HLD-5 layering.
- `docs/adr/`: the 16 decision records.
- `AI_JOURNAL.md`.
- The GitHub Actions page with the latest green run of `ci.yml`. It shows Domain 1513 and integration 1832 tests passed.
- Optional: `specs/00-domain-rules.md` (section 6 gaps, section 8 role-play), `specs/features/claims-workbench/tasks.md` and `qa-report.md`.

### Roles

| Person | Plays | Sign-in |
|---|---|---|
| Presenter | Adjuster A and Adjuster B (demo); answers in Part 3 | `adjuster.a`, `adjuster.b` |
| Panel, Part 3 | Claims Manager or business stakeholder | `manager` (you drive it) |
| Panel, Part 3 | Claims adjuster or team lead with operational questions | any |
| Panel, Part 3 | Customer-side questions (policyholder, repairer) | none |

---

## Part 1: Presentation (18 minutes)

### 1a. The problem and how it was decomposed (1.5 min)

Key points:
- **The ask:** ProtectYou's adjusters juggle old screens, spreadsheets and email. They need one workbench to manage their caseload, review claims, update status, attach documents and talk to repairers. The business also needs to know its outstanding liability.
- **Domain first.** The brief is deliberately underspecified, so the first decision was the domain model, not the code. The order was:
  1. domain rules (`specs/00-domain-rules.md`);
  2. requirements (`requirements.md`);
  3. design (`design.md`, HLD and LLD);
  4. tasks (`tasks.md`), each with a proof command.

  Each step was approved by me before the next one started.
- **Entities:**
  - the **Claim** aggregate: status, assignee, follow-up date, reserve movements per cost type (Indemnity, Expense), and payments with their own lifecycle;
  - Policy (cover dates, excess), Repairer, Document, Message, File note, Letter, and the Audit event;
  - Money (amount plus ISO currency).
- **Lifecycle:** `Lodged → InAssessment ⇄ AwaitingInformation → Approved → Closed` (with an outcome), and Reopen.
- **The adjuster's day** (domain rules 1.3):
  1. triage and pick up;
  2. chase flagged claims;
  3. answer repairers;
  4. set reserves;
  5. decide;
  6. request a payment (the excess comes off automatically);
  7. send it;
  8. close.

  The Claims Manager oversees the book read-only and approves large payments.

### 1b. Architecture (3 min)

Show `design.md` HLD-3 (components) and HLD-5 (layering).

- **Modular monolith** ([ADR-0001](adr/0001-modular-monolith-light-ddd.md)): one ASP.NET Core host and one PostgreSQL database. Modules (Claims, Policy, Documents, Communications, Audit, Identity, Caseload) are folders, with one PostgreSQL schema each.
- **Four layers**, with dependencies pointing inwards:
  - **Domain:** the rules and state machine. It references the BCL only.
  - **Application:** use cases and the command pipeline.
  - **Infrastructure:** EF Core, the file store, seeding and resource text.
  - **Api:** minimal-API endpoints and DTOs.

  Architecture tests enforce the layering.
- **How a change flows:**
  1. The endpoint binds the request.
  2. The pipeline checks the role, the idempotency key and the claim version.
  3. The Domain method enforces the rules and returns one audit fact.
  4. The change, the audit event, any letter and the idempotency record are saved in one transaction.
- **Single origin** ([ADR-0013](adr/0013-single-origin-local-hosting.md)): the API serves the built SPA on `localhost:5080`. There is no CORS, and the token never crosses origins.
- **Angular state:**
  - signals with `httpResource`, zoneless, and no NgRx;
  - a `ClaimStore` per claim page holds the summary, the version (ETag) and the allowed actions;
  - section resources load only when a section is opened;
  - every dialog has a `CommandSubmission` state (`idle`, `inFlight`, `succeeded`, `refused`, `unknownOutcome`) that holds the idempotency key.

  See `design.md`, "Signal state tree".
- **API contract** (45 endpoints):
  - The C# DTOs generate the OpenAPI document (`artifacts/openapi/v1.json`, exported by a test).
  - `src/frontend/scripts/check-api-models.mjs` compares every TypeScript interface with its schema and fails CI on a missing or extra field.
  - Errors are RFC 9457 `ProblemDetails`, each with a stable `code`.

### 1c. Key decisions and trade-offs (2.5 min)

Pick three or four of these. Each is one decision, what it costs, and what was rejected.

| Decision | What it buys | What it costs (owned) | Rejected |
|---|---|---|---|
| Optimistic concurrency and idempotency, checked in a fixed order: key, then version, then rules ([ADR-0003](adr/0003-optimistic-concurrency-and-idempotency-ordering.md)) | No lost update and no double payment, without locks. A retry after a timeout returns the original result, not "stale". | The SPA must send `If-Match` and an `Idempotency-Key`, and handle 412. The idempotency table grows; production would expire keys. | Version check first (a retried payment would be reported as stale); pessimistic locks across think time. |
| Same-transaction append-only audit ([ADR-0004](adr/0004-same-transaction-append-only-audit.md)) | No change exists without its record. History is complete by construction. Database triggers block update and delete. | Derived facts (pick-up time, close time) need indexed queries on the audit table. | Async audit through an outbox; event sourcing (too costly to build). |
| Flags computed on read ([ADR-0006](adr/0006-flags-computed-on-read.md)) | Flags are always current: "48 hours later" happens without any command. One predicate per flag, in the Domain, translated to SQL. | List queries are more complex. Measured up to the D2 stress set of about 5,000 claims. | Stored flags plus a scheduler; materialized views. |
| Money as a value object, decimal strings on the wire ([ADR-0011](adr/0011-money-value-object-and-wire-format.md)) | No float drift. No cross-currency totals anywhere. The SPA does no money arithmetic. | Clients parse strings. One figure across six markets needs a reporting-currency policy (README "What next"). | JSON numbers (parsed as doubles in JavaScript); integer minor units. |
| PostgreSQL ([ADR-0007](adr/0007-postgresql-database.md)) | ACID, `numeric`, `date` and `timestamptz`, triggers, partial indexes. Tests run on the same engine as the demo. | A local service and login to set up. No Testcontainers. | SQLite, the EF in-memory provider, a document database. |
| User-displayed text in resource files ([ADR-0015](adr/0015-user-displayed-text-in-resource-files.md)) | Wording is reviewed in one place. A new language is a set of new files, not a code change. | About 3-5 h of extra build. Changing a label needs a rebuild. | Angular `@angular/localize` (one build per language); translation packages. |

### 1d. Demo (8.5 min)

#### Core adjuster path (6.5 min)

| Time | Window | Action | Claim | Screen | What to say |
|---|---|---|---|---|---|
| 0:00 | 1 `adjuster.a` | **My open claims**: flagged claims first, with chips such as "Follow-up overdue", "Reply owed" and "Payment needs action". | UK-MOT-000131, UK-PRP-000144, UK-MOT-000182 | S-03 | Flags are computed on every read; see the "As of" time. |
| 0:45 | 1 | **Unassigned (Lodged)**: open the claim marked "Pick-up overdue" (reported 72 h ago). | UK-MOT-000150 | S-04, S-08 | |
| 1:00 | 2 `adjuster.b` | Open the same claim. Do not act yet. | UK-MOT-000150 | S-08 | |
| 1:15 | 1 | **Pick up**: the claim becomes In assessment and assigned to Adjuster A. "No reserve set" and "No follow-up date" appear. | UK-MOT-000150 | S-08 | |
| 1:40 | 2 | **Pick up**: refused with "Updated by Adjuster A at … Review the changes and try again." Click **Reload claim**: the claim is now Adjuster A's, and **Take over** replaces **Pick up**. | UK-MOT-000150 | stale banner | That was the version check (412 `STALE_VERSION`): no lock, no lost update (F-01). |
| 2:15 | 1 | **Financials → Set reserve**: Indemnity 2,000.00. "No reserve set" clears. | UK-MOT-000150 | D-09, S-08b | |
| 2:45 | 1 | **Approve**. Open **Letters**: the Approved letter states the policy excess, GBP 500.00. | UK-MOT-000150 | D-04, S-08g | The letter is written in the same transaction as the approval. |
| 3:30 | 1 | **Request payment (Indemnity)** to the repairer Northside Motors, gross 1,500.00. Step 2 shows gross GBP 1,500.00, excess GBP 500.00, net GBP 1,000.00. Confirm: the payment is Requested. | UK-MOT-000150 | D-10, S-08c | The server computes the split; the SPA only formats it. |
| 4:30 | 1 | **Payments → Open transfer page → Send payment**: Confirmed with a `SIM-UK-MOT-000150-…` reference, and the payment advice is recorded. | UK-MOT-000150 | S-09, D-11 | Payments are simulated and synchronous ([ADR-0008](adr/0008-simulated-payments-and-letters.md)). |
| 5:15 | 1 plus a new tab, also `adjuster.a` | Open the same claim in both tabs. In tab 2, set its Indemnity reserve. In tab 1, **Ask for information**: refused as stale. **Reload claim**: the dialog keeps your reason and date. Submit again: accepted. | AU-MOT-000123 | D-02, stale alert | F-07: same person, two tabs. The input is never lost. |
| 6:30 | | End of the core path. | | | |

If you are ahead of time, show these extras (both are in `tests/e2e`):
- On a Requested payment, **Simulate bank rejection (demo)**: the payment fails. Then **Retry** and send.
- Close the claim as Settled: step 2 shows the unused reserve being released.

#### Stretch features (2 min)

| Time | Window | Action | Claim | Screen |
|---|---|---|---|---|
| 0:00 | 3 `manager` | **S2 payment approval.** Open the **Awaiting approval** tab (2). UK-MOT-000193 waits for approval because its net GBP 6,000.00 is at or above the GBP 5,000.00 threshold ("Payment amount"). UK-MOT-000194 waits because its claim total reaches the threshold. **Approve payment** #1 on UK-MOT-000193. | UK-MOT-000193, UK-MOT-000194 | S-11, D-20 |
| 0:30 | 1 `adjuster.a` | Open UK-MOT-000193 → Payments. The payment shows as approved by the Claims Manager. **Open transfer page → Send payment.** | UK-MOT-000193 | S-08c, S-09 |
| 0:50 | 3 `manager` | **S1 Dashboard**, period "Last 3 months". Show workload per adjuster, ageing buckets with the oldest open claim, and one money tile per currency, never added together. There are no action buttons. | all | S-10 |
| 1:20 | 1 | **S3 claimant email.** Click **New message**, choose recipient "Claimant (email, simulated)", enter a subject and text, then send. It appears under Messages → "Claimant emails" and in History, and the flags do not change. Nothing is delivered. | UK-MOT-000123 | D-15, S-08e |
| 1:40 | 1 | **S4 surveyor advisory.** IN-MOT-000201 shows the chip "Advisory: Surveyor required (IN motor)": Indemnity reserve INR 46,000.00 plus excess INR 5,000.00 is above INR 50,000.00. IN-MOT-000202 is exactly INR 50,000.00 and shows no chip. The advisory is not a flag and blocks nothing. | IN-MOT-000201, IN-MOT-000202 | S-08 header |

Points to make about S2:
- The Manager cannot request or send payments, and the requester cannot approve their own payment.
- Rejecting needs a reason of 10-1000 characters, and a rejection is final.
- Approvals do not expire. After 48 hours the payment raises the "Payment needs action" flag.

### 1e. Testing and quality (1 min)

The test pyramid, with the counts from the latest green CI run and `tasks.md`:

| Level | Count | Notes |
|---|---|---|
| Domain (xUnit, no database) | 1513 | Rules, state machines, money, letters. Runs in about 2 s. |
| API integration (xUnit, `WebApplicationFactory`, real PostgreSQL) | 1832 in CI | Every endpoint: happy path, validation, 401 and 403, concurrency, idempotency, rate limits, migrations |
| Front-end unit (Vitest) | 969 | Components, stores, dialogs |
| End to end (Playwright with axe) | 322, on Chromium and Edge | Real flows, accessibility, timing budgets. Run locally, not in CI ([ADR-0014](adr/0014-ci-on-github-actions.md)). |

Other quality gates:
- The build treats warnings as errors.
- Source checks: no hard-coded UI text, message keys exist, no raw HTML, the API models match the contract, and no AI SDKs.
- Vulnerability audits for NuGet and npm packages.
- Error handling: every refusal is a `ProblemDetails` with a stable code, shown in place. An unknown outcome shows "Check status", never "pay again".

### 1f. How AI was used and directed (1.5 min)

Show `AI_JOURNAL.md` and `.claude/agents/`.

- **SDD with separate agent roles:**
  - The domain expert wrote the domain rules.
  - The business analyst wrote the requirements.
  - The solution architect wrote the HLD, and the lead engineer the LLD.
  - An independent software architect reviewed the LLD until it approved it.
  - Full-stack engineers implemented one task at a time, each with a proof command.
  - QA and a final audit checked the result.
- **I set the gates and made the decisions.** I approved after Phase 1 and Phase 2. The decision log (H1-H54) records my rulings, including where I went against the AI: exceeding the time cap (H31), cost types built in from the start, text in resource files (H52), and a parallel team of 10 engineers in worktrees (H53).
- **Independent reviewers caught real mistakes:**
  - The final audit found an idempotency blocker in the approve and reject endpoints (E43/E44): the payment number was not part of the request fingerprint. Fixed in commit `53fedbe`, with replay and key-reuse tests.
  - QA found acceptance criteria for the stretch features with no automated test. They were closed with tests (`qa-report.md`, "Gap closure").
  - CI caught an order-dependent migration test (`bb197b8`) and a flaky test whose random hex trace id could contain "42" (`f53d81e`).
  - Before any code, the domain expert re-checked its own draft and found "reserve" used with two meanings, which would have produced wrong money figures (journal entry 002).
- **Guardrails:** `.claude/hooks/guard.mjs` blocks force pushes, new packages outside `design.md`, and passwords in tracked config. CI also has an AI-SDK deny list.

---

## Part 2: Q&A crib sheet ("why not X?", 10 min)

Keep each answer to two sentences, state the trade-off as a choice, then point at the evidence.

| Likely question | Short answer | Evidence |
|---|---|---|
| Why Angular, not React or Blazor? | The stack was fixed as .NET plus Angular (H16). Angular gives the router, forms, HTTP, DI and Material's accessible components in one framework, and signals with `httpResource` replace a store library. Blazor would share C# models, but the contract check already gives that safety without a WebAssembly runtime. | `design.md` HLD-8.1; `specs/00-system-design-notes.md` H16 |
| Why a monolith, not microservices? | One team, one user and one machine: network calls and distributed transactions would add failure modes and no benefit. The modules have their own schemas and share ids, not tables, so one can be split out later. | [ADR-0001](adr/0001-modular-monolith-light-ddd.md) |
| Why PostgreSQL, not SQL Server or MongoDB? | The domain is relational and transactional (claims, movements, payments, audit), and PostgreSQL gives `numeric`, `timestamptz`, triggers and partial indexes. SQL Server would also work but was not installed (H15). A document database fits the transactional rules badly. | [ADR-0007](adr/0007-postgresql-database.md) |
| Why not CQRS or event sourcing? | It is CQRS-lite without a framework: commands go through the aggregate and queries read the same tables directly. The audit trail is written in the same transaction and gives the full history without the cost of replaying events and maintaining projections. | [ADR-0001](adr/0001-modular-monolith-light-ddd.md), [ADR-0004](adr/0004-same-transaction-append-only-audit.md) |
| Why bearer tokens in `sessionStorage`? | It gives one identity per tab, which the two-window demo needs, and needs no CSRF handling. The cost is that script on the page can read the token: `script-src 'self'` and text-only rendering mitigate that, and there is no server-side revocation. Production would use OIDC SSO with MFA and a BFF with `HttpOnly` cookies. | [ADR-0002](adr/0002-demo-authentication-bearer-tokens.md); README "Known gaps" 2-3 |
| Why compute flags on read, not store them? | Time-based flags go stale without any command ("48 hours later"), so stored flags need a scheduler and can be edited by hand. The cost is more complex list queries, kept in SQL through Domain expression trees. | [ADR-0006](adr/0006-flags-computed-on-read.md) |
| Why decimal strings for money? | JavaScript parses JSON numbers as doubles, so a string keeps the exact amount from the database to the screen. The SPA does no money arithmetic; the server previews gross, excess and net. | [ADR-0011](adr/0011-money-value-object-and-wire-format.md) |
| Why synchronous commands? What would be async in production? | Synchronous commands give the adjuster a confirmed result at once and keep the money rules true immediately. In production, bank confirmation (a `Sent` payment state), letter delivery through an outbox, repairer delivery and virus scanning would be async. The idempotency key already carries over. | [ADR-0008](adr/0008-simulated-payments-and-letters.md); `design.md` HLD-2 |
| How do you handle stale data and double submits? | Every versioned command sends `If-Match`, and a stale one is refused with who changed the claim and when. Every write sends an `Idempotency-Key` that is reused on retry, so a repeat returns the original result. Lists show an "As of" time and a Refresh button; there is no push by design. | [ADR-0003](adr/0003-optimistic-concurrency-and-idempotency-ordering.md); `tests/e2e/two-windows.spec.ts` |
| Why simulated payments and letters? | Real providers need credentials and a network, and add async failure modes the scope cannot cover. Simulation keeps every outcome deterministic and testable, and bank rejection is an explicit demo action. | [ADR-0008](adr/0008-simulated-payments-and-letters.md) |
| How does the API contract stay in sync with the UI? | The OpenAPI document is generated from the C# DTOs by a test. `check-api-models.mjs` fails CI when a TypeScript interface misses or adds a field. | `design.md` "TypeScript interfaces"; `src/frontend/scripts/check-api-models.mjs` |
| Why did you exceed the 2-3 h guidance? | It was a deliberate, declared choice (H31). I chose a workbench whose core flows a claims team would recognise (who acts, money moving, letters, the excess) over a thin slice, and I state the real effort, about 13-18 h, in the README. Most of the extra is in tests and safeguards, not extra screens. | README "Time spent"; `specs/00-system-design-notes.md` H31 |
| Why is Phase 3 one squashed commit? | A deliberate choice for a readable history: one commit per phase (`d001232`), with later fixes as separate commits. The per-task record is kept in `tasks.md`: status, audit result and proof for every task. | `git log`; `specs/features/claims-workbench/tasks.md` |
| What would you do next? | In priority order: market-scoped access, reassignment and a team-lead view, Void payment and the `Sent` state, authority limits, real delivery, catastrophe events. Two performance items are also known: the cold start is 6.0 s against a 5 s target (warm up EF Core or use a compiled model), and the static bundles should be cached (only API responses need `no-store`). | README "What next" and "Measured performance" |
| How do you know the AI's output is right? | I do not trust any single agent. Separate reviewer agents check each other's work, and every task has a proof command. Over 4,600 automated tests run, and CI repeats them on every push. A guard hook blocks unapproved packages, force pushes and secrets in config. The evidence is the mistakes they caught (see 1f). | `AI_JOURNAL.md`; `.claude/hooks/guard.mjs`; `qa-report.md` |
| Why not a mediator or repository package (MediatR, AutoMapper, FluentValidation)? | They add packages and indirection without a benefit at this size. The pipeline is a few explicit steps, and validation of business rules lives in the Domain. | `design.md` HLD-5, HLD-8.1 |
| How fast is it? | Server reads and commands target 200-300 ms. Measured 75th percentiles in the browser are 68-397 ms, and the sign-in LCP is 0.85 s cold. | README "Measured performance" |

---

## Part 3: Stakeholder scenario (10 min)

A panel member asks the question. You answer in one or two sentences, then show the screen or state the gap. Sign in as `manager` for the business stakeholder and as `adjuster.a` for the adjuster.

### Adjuster and customer questions

| Question | Answer | Show (screen, claim) |
|---|---|---|
| "How do I contact the claimant?" | Letters go automatically on approval, decline and payment. For anything else, send a claimant email (simulated) from New message, or add a file note. | S-08g Letters and S-08e "Claimant emails" on UK-MOT-000123 |
| "Why can't I pay before approval?" | Interim indemnity is a later item that needs authority control. Expense (a surveyor) can be paid during assessment. | Payments on UK-PRP-000195 |
| "The repairer collects the excess." | The excess comes off the first Indemnity payment and we pay the repairer net. The repairer's advice shows the balance to collect from the policyholder. | D-10 gross, excess and net; the payment advice on UK-MOT-000180 |
| Customer: "Nobody told me about an excess." | The Approved letter states the policy excess before any repair is paid. | Approved letter on UK-MOT-000123 |
| "The claim is below the excess." | Close as Declined (BelowExcess) without approving. If this is found after approval, the payment is refused as absorbed by the excess. | UK-MOT-000187 |
| "The claimant never sends what we asked for." | Close as Declined (InformationNotProvided) with a customer explanation, never automatically. On an India claim the reason is not offered (H42): decide on the facts. | UK-MOT-000131 |
| "How does the customer complain about a decline?" | The Declined letter ends with a line naming the complaints body for the market. | Declined letter on IE-MOT-000170 |
| "My colleague is on leave." | Take over the claim with a reason. The follow-up date and any waiting payments stay, and History shows the former assignee. | D-08; History on UK-MOT-000185 |
| "I closed this as a duplicate by mistake." | Reopen with a reason such as "closed in error". The duplicate link stays. | UK-MOT-000191 (original UK-MOT-000192) |
| "A complaint overturned a decline." | Find the claim by number, reopen it, then settle it. | Find claim, IE-MOT-000170, D-07 |
| "How do I find a closed claim?" | Search by claim number, or use the Closed claims list with the outcome and final paid per cost type. | S-07, S-06 |
| "I typed the wrong payment amount." | Cancel while it is Requested; the confirmation step shows gross, excess and net. If it is already Confirmed, add a file note; finance recovers outside the workbench. Void payment is in README "What next". | D-12; UK-MOT-000184 (cancelled) |
| "Two of us opened the same claim." | The second change is refused, naming who changed the claim and when. Reload keeps your input. | Two windows, AU-MOT-000123 |
| "This India motor claim looks big. Do I need a surveyor?" | Above INR 50,000 (Indemnity reserve plus excess) the claim shows an advisory. It is a researched default, not enforced, and it blocks nothing. | IN-MOT-000201 (chip), IN-MOT-000202 (none) |
| "The Manager hasn't approved my payment for days." | Approvals do not expire. After 48 hours the payment raises "Payment needs action", and you can cancel it while it waits. | S-08c on UK-MOT-000193 |

### Business stakeholder (Claims Manager) questions

| Question | Answer | Show (screen, claim) |
|---|---|---|
| "What is our outstanding liability?" | Outstanding per currency, market, line and cost type, with a toggle for Outstanding or Incurred. | S-05b Exposure summary |
| "Give me one exposure figure for all six markets." | Totals are per currency by design. One figure needs an exchange-rate policy and a reporting currency (gap S12, README "What next"). | S-05b, S-10 money tiles |
| "Who is overloaded? What is ageing? Service levels? Reopen rate?" | The Dashboard shows workload per adjuster, ageing buckets with the oldest open claim, service levels and quality, filtered by market, line, adjuster and period. It is read-only. | S-10 Dashboard |
| "Who approved this and why?" | The audit record and the coverage-override reason, with the person and the time. | Summary and History on UK-MOT-000188 |
| "Who signs off a large payment?" | At or above a per-currency threshold (illustrative: GBP 5,000.00), on the payment itself or on the claim's paid plus committed total, the Claims Manager approves or rejects it with a reason. Real insurers use a multi-tier authority matrix (gap S7). | S-11 Awaiting approval, UK-MOT-000193 and UK-MOT-000194 |
| "Can the Manager change a claim?" | No. The Manager is read-only apart from approving and rejecting payments, and the server enforces this, not only the hidden buttons. | Any claim as `manager`: "View only" chip |
| "Which claims has nobody picked up?" | The Unassigned Lodged count on All open claims and on the Dashboard, and the "Pick-up overdue" flag after 48 hours. | S-05a, UK-MOT-000150 |
| "Can we review reserve adequacy?" | The reserve movement history, with a reason for each movement, supports it. A report is a later item. | S-08b reserve movements on UK-MOT-000180 |

### Stated gaps (say them plainly, do not apologise)

From `specs/00-domain-rules.md` section 6 and README "Known gaps":

| Question | Gap |
|---|---|
| "A storm caused hundreds of claims." | No catastrophe event linking claims (S17). |
| "Can a team lead reassign claims?" | Not built; adjusters take over with a reason (S16). |
| "Total loss and salvage?" | Not built (S15). |
| "What about tax on repair invoices?" | Not calculated; the invoice amount is used as entered (S21, DOM-104). |
| "How do new claims arrive?" | Claims are seeded; there is no new-claim intake (S3). |
| "Can adjusters only see their own market?" | Every signed-in user sees every claim. Market-scoped access is first on the "What next" list. |
| "Are there letters for every step?" | Only three letters: Approved, Declined and payment Confirmed (S23). |
| "Does it check the payee against the repair route?" | No invoice or repair-route matching (S24). |
| "Is this compliant in each market?" | Market rules are researched defaults, not claimed compliance (S22 and the regulatory notes). |

---

## Part 4: Questions to ask the panel (5 min)

Pick three or four:

1. When an adjuster's day goes wrong today, what is usually the cause: finding the claim, waiting on a repairer, or getting money approved?
2. How are authority limits set up in your claims teams: by role, by line, by market? Which approvals cause the most delay?
3. This workbench would sit on top of a separate backend team's services. How do your front-end and backend teams agree contracts today, and who owns the schema when they disagree?
4. Which markets and regulators drive most of your claims-handling rules? Do the rules differ enough that teams run separate processes?
5. How does your engineering team use AI today, and where do you draw the line between what an agent may change and what needs a human review?
6. What would success look like for someone in this role after the first six months?

---

## Seeded claims reference

All numbers come from the seed after `reseed`.

| Scenario | Claim |
|---|---|
| Approved, excess untouched, Indemnity reserve GBP 3,000.00, nothing paid | UK-MOT-000123 |
| Approved with a coverage-override reason and an active coverage alert | UK-MOT-000188 |
| Same policy as UK-MOT-000123, a candidate Duplicate; no follow-up date | UK-MOT-000124 |
| Closed Settled, excess fully used | UK-MOT-000101 |
| Unassigned Lodged, pick-up overdue | UK-MOT-000150 |
| AwaitingInformation, follow-up overdue | UK-MOT-000131 |
| Closed, with a reply owed to the contractor | UK-PRP-000144 |
| One claim per further currency (AUD, USD, EUR) | AU-PRP-000140, US-PRP-000160, FR-PRP-000210 |
| INR grouping; IN motor above and exactly at INR 50,000 | IN-PRP-000301, IN-MOT-000201, IN-MOT-000202 |
| InAssessment, AUD 600.00 excess (two-window scenario) | AU-MOT-000123 |
| Declined, to reopen after a complaint | IE-MOT-000170 |
| No reserve set | IE-MOT-000177 |
| Settled, reopened for a late invoice | UK-MOT-000180 |
| Closed Withdrawn | UK-MOT-000190 |
| Closed Duplicate, and its original | UK-MOT-000191, UK-MOT-000192 |
| Expense paid on an open claim; on a declined claim | UK-PRP-000195, IE-PRP-000196 |
| Requested payment older than 48 hours | UK-MOT-000182 |
| Failed payment, not retried | UK-MOT-000183 |
| Cancelled payment | UK-MOT-000184 |
| Taken over, former assignee in History | UK-MOT-000185 |
| GBP 150.00 left to pay on the reserve | UK-PRP-000186 |
| Declined BelowExcess | UK-MOT-000187 |
| Loss on the policy's expiry date (covered, no alert) | UK-MOT-000189 |
| Payment awaiting approval: by its amount; by the claim total | UK-MOT-000193 (Adjuster A), UK-MOT-000194 (Adjuster B) |

## Open Questions

- **AI_JOURNAL.md "Your words".** Every entry still has the placeholder "_(human-written — to fill in)_" and "Your time: _(fill in)_". The panel marks AI-human collaboration from this file, so fill these in before the session.
- **Reason for the Phase 3 squash.** The Q&A answer above ("readable history, per-task record in `tasks.md`") is inferred. Confirm it, or replace it with your own reason.
- **Angular versus Blazor.** The design records only that the stack was fixed (H16). The Blazor comparison in the crib sheet is a reasoned answer, not a recorded ADR; say it in your own words.
- **Vitest 969 and Playwright 322** come from the `tasks.md` final verification of 2026-12-18. They were not re-run for this guide. Domain 1513 was re-run locally, and integration 1832 comes from the latest CI run.
