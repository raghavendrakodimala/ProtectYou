# ProtectYou Claims Workbench: System Design Notes

**What this is.** Technical, process and project notes split out of the domain document. They are **input to Phase 2 `design.md`**, not a domain document.

- **Subordinate to `00-domain-rules.md`.** If the two conflict, the domain rules win.
- Organised by rule ID (`DOM-nn`), decision ID (`Hnn`) and brief row (`Bnn`), so nothing from the earlier combined document is lost.
- Items here are SME/orchestrator recommendations for the architect unless a decision (H) fixes them. Final choices belong in `design.md` and ADRs.

---

## 1. Technical parts of domain rules, by ID

### 1.1 Identity, sign-in and access (DOM-40, DOM-62..66, H7, H17, H24, O6, S1, R13)

| ID | Technical note |
|---|---|
| DOM-62 | Seeded users: at least 2 adjusters (e.g. `adjuster.a`, `adjuster.b`) and 1 manager (`manager`), shared dummy password `demo`. Login returns a session token. The server resolves the **acting user from the token only**; no actor header or body field is accepted. User entity: `username`, `role` (Adjuster \| Manager). |
| DOM-40 | Actor resolved from the authenticated session, never from a header or the body. Test: an actor value in a header or body is ignored. Demo login, not production security (S1, DOM-66). |
| DOM-63 | Manager role is enforced server-side; Manager sees no command actions in the allowed-actions list. |
| DOM-64 | Every API endpoint except login requires a valid token: **401** if missing or invalid. Role violations return **403** with domain code `ROLE_NOT_PERMITTED`. Restores the repo rule "unauthorized access test per endpoint". |
| DOM-65 | Token stored **per browser tab** (`sessionStorage`) so two adjusters can be logged in at once in two tabs/windows for the concurrency demo. A logout action exists. Fixed expiry (e.g. 8 h, config). |
| DOM-66 | Credentials are demo-only and synthetic: no password policy, lockout, MFA or SSO. Login screen labelled "demo environment"; README says so. Failed logins return one generic message. No password is written to logs (DOM-45). The seeded password is stored as a **real hash**, not plaintext. |
| H7 (history) | Original answer to Q2 was an adjuster picker in the UI sent as a header (not a security boundary). Superseded by H24. Q2 options were: A picker+header, B one hard-coded user, C real auth, D fixed header with default. |
| H17 | **Auth rule waiver withdrawn (H24).** The per-endpoint unauthorized test applies (401 without token). Keep non-assignee 403 tests. No waiver ADR needed. (History: repo rule waived by ADR with header-based replacement tests.) |
| H24 (technical part) | Login page, seeded per-adjuster accounts plus one read-only Manager account, shared dummy password `demo`, token-based identity, actor from the token only. Supersedes H7. Market-scoped access (DOM-48) now cheap to add; README note. |
| O6 | Brief is silent on authentication and identity; resolved by H24. |
| S1 | MVP: demo login with seeded accounts and a shared dummy password (DOM-62..66). Production: SSO (OIDC), MFA, role-based access by market and authority. README "next" item 1: real authentication plus market-scoped access. |
| R13 | Naive: actor forged in request body or header. Mitigated by DOM-40 and DOM-62 (actor from the token only). Residual risk: the shared dummy password (DOM-66). |

### 1.2 Lifecycle and commands (DOM-01..03, DOM-35, DOM-52)

| ID | Technical note |
|---|---|
| DOM-01 | API exposes the list of allowed next actions, computed **per acting user** (non-assignee: append actions plus Pick up, Take over or Reopen where applicable; Manager: none). Disallowed transitions rejected with `INVALID_TRANSITION`; HTTP mapping decided in design.md. Test: every disallowed pair is rejected. |
| DOM-02 | Close and the reserve release (one `Release` movement per cost type) happen in the **same transaction**. Tests: close leaves outstanding = 0 with a Release per cost type; non-Settled close with Confirmed Indemnity fails; Settled close with no Confirmed Indemnity fails; Declined close with Expense paid succeeds; close with a `Requested` payment fails with `PAYMENT_PENDING`. Close command fields (H37): Declined → `declineReason` (enum incl. `InformationNotProvided`, H38; rejected on `market = IN` claims with a domain error, code to be named in design.md, H42; the UI omits it from the IN choice list) + `customerExplanation` (10–1000); Withdrawn → `reasonText`; Duplicate → `originalClaimNumber` + `reasonText`. Settled close: the UI confirmation shows the per-cost-type release amounts computed from current outstanding (W12). Duplicate close also writes an audit event on the **original** claim in the same transaction; it is an append there and does not bump the original's version (DOM-51). Duplicate allowed from `Approved` (W12). |
| DOM-03 | Test: money and status commands on a Closed claim rejected (`CLAIM_CLOSED`); appends succeed. Late-invoice handling needs no special code: reopen with reason text (W13). |
| DOM-35 | Test: unassigned `Lodged` claims appear in the "Unassigned" tab for all adjusters. Pick up sets the assignee in the same command. |
| DOM-52 | Non-assignee gets a 403-style domain error `NOT_ASSIGNEE`; its message points to Take over. Reopen fields: `reopenCount` + 1. Reopen allowed for every outcome including `Duplicate` (H33). |
| DOM-73 | `BackToAssessment` rejected with `PAYMENT_PENDING` while any Indemnity payment is `Requested` (W4). Test: Approved claim with a Requested Indemnity payment cannot go back to assessment; with only a Requested Expense payment it can. |
| DOM-85 | Reopen writes **no** reserve movement: after the close `Release`, each cost type's total already equals paid, so outstanding is 0 (W1). Approve guard checks Indemnity **outstanding** > 0, not reserve (DOM-81). Test: reopened claim with paid Indemnity cannot be approved until the reserve is raised above paid. |
| DOM-106 | `TakeOver(reason)` command (H32). Preconditions: claim open (not `Closed`), assigned, assignee ≠ acting user, acting user role Adjuster. It is an **assignment change**, so it carries the claim version (DOM-49/51) and bumps it. Sets assignee; follow-up date, reserves and Requested payments untouched. One audit event `TakenOver` with `previousAssignee`, `newAssignee`, reason. Manager → `ROLE_NOT_PERMITTED`. Error code for invalid target (closed, unassigned, already yours) to be named in design.md. Tests: take over then send the former assignee's Requested payment succeeds; stale version rejected. |
| DOM-107 | Read endpoints (Adjuster and Manager): get claim by exact claim number (open or closed); Closed claims list with outcome and final paid per cost type (derived). "All open claims" gains an assignee column and an `assignee` filter (H34). Paging/sorting decided in design.md. |

### 1.3 Reserves, payments and money (DOM-05..11, 14, 16, 18, 50, 67..74, 80..92)

| ID | Technical note |
|---|---|
| DOM-05 | Movements append-only rows storing delta and resulting total; never updated. Test: changing the reserve adds a row; history shows old and new values. |
| DOM-06 | Outstanding, incurred, available to pay are **derived**, never stored as editable columns (R3). Unit tests on arithmetic per cost type; only Confirmed payments reduce outstanding. |
| DOM-07 | Overpayment fails with **422** (HEAD wording; final status code is a design.md decision). Code `PAYMENT_EXCEEDS_OUTSTANDING` (compares net with available to pay). Test: raise reserve then pay succeeds. |
| DOM-08 | Boundary test at exactly the paid amount. |
| DOM-09 | Tests: Indemnity payment outside Approved fails; Expense in InAssessment succeeds. |
| DOM-10 | No update or delete endpoint for payments. Payment transitions stored as append-only status events. Fields include `requestedAt`, `confirmedAt`, `retryOf` (optional link to a failed payment). |
| DOM-11 | Each payment request carries a **client idempotency key**. Same key twice → one payment and the original response. The key is checked **before** the version check, so a retry is never reported as stale (C12; R19). |
| DOM-14 | `Money(amount: decimal, currency: ISO 4217)`. No `double`/`float` in money paths. JSON carries the currency code. |
| DOM-16 | Minor units come from a **currency table** (config/data: GBP, EUR, INR, AUD, USD, all 2). Adding a 0- or 3-decimal currency needs no code change. Validation rejects excess decimals. |
| DOM-18 | **Timestamps are UTC.** Date of loss, inception, expiry, cancellation date are **date-only types** end to end. No time-zone conversion in MVP (OR-6). Test: loss on expiry date covered, day after not. Follow-up "today" is the UTC date. Elapsed-hour thresholds computed in UTC. |
| DOM-50 | Financial commands check outstanding inside the same transaction as the write, under the version check. Test: parallel payments never exceed the reserve. |
| DOM-67 | Payment saved as `Requested` with its idempotency key. The `PAYMENT_EXCEEDS_OUTSTANDING` error payload carries `gross`, `excessApplied`, `net` and `availableToPay` so the UI shows them together (choice 1). |
| DOM-70 | Sim reference format `SIM-…`; `confirmedAt` in UTC; reason code `SimulatedRejection`. No real bank call. |
| DOM-72 | Send and Cancel idempotent per payment; repeat Send on `Confirmed` returns the original result. Key checked before version check (C12). |
| DOM-74 | `requestedAt`, `confirmedAt` in UTC; value date = `confirmedAt`. Each transition writes one audit event in the same transaction (DOM-39). **Each payment transition bumps the claim version** (it changes paid or available to pay). |
| DOM-80..86 | Field `costType` (Indemnity \| Expense) on reserve movements and payments. Expense subtype is an optional payment label (`Surveyor`, `Legal`, `Other`). |
| DOM-88..92 | Payment stores `gross`, `excessApplied`, `net`, currency. Remaining excess is derived from payments in Requested or Confirmed; never stored. |
| DOM-89 | Error code `PAYMENT_WITHIN_EXCESS`. |
| DOM-73 | Error code `PAYMENT_PENDING`. |
| DOM-99 | Currency table gets one INR row; no code change. |
| DOM-100 | Formatting via `Intl` with locale `en-IN` for INR only; one format function keyed by currency. Inputs accept digits and a decimal point only. |
| DOM-101 | The business "today" (domain DOM-101) = the **UTC calendar date**, shown labelled "UTC" (W16). India is UTC+5:30; UTC timestamps near midnight IST fall on a different calendar date. Show timestamps in UTC **with the label**, no conversion, for every market (OR-6 stands; declared limitation). Elapsed-hour thresholds (48 h pick-up, 2-day payment flag) are elapsed UTC hours, weekends included; no business-day calendar. The reference-date rule is a per-market config value with UTC as the only implemented option. |

### 1.4 Policy, cover and flags (DOM-20..22, DOM-36, DOM-96)

| ID | Technical note |
|---|---|
| DOM-19 | No endpoints that change the policy. |
| DOM-20, DOM-21 | Enforced as **seed integrity tests** (H4: no claim creation). |
| DOM-22 | Coverage alert computed **on read** from policy dates and status. Error code `COVERAGE_OVERRIDE_REQUIRED`. Close as Declined with `OutsidePolicyPeriod` is accepted only when the alert evaluates active at command time (W15); code to be named in design.md. |
| DOM-36 | Flags computed at read time, never stored. Each flag has a test with a **fixed clock**. Thresholds are values in **one config**, labelled SME defaults, "to confirm". Config also holds `regulatorySettlementDays[IN]` (default 30, DOM-103) and `surveyorThreshold[IN, Motor]` (default INR 50,000, DOM-102). Surveyor flag (Stretch 4, H41): fires when `indemnityReserve + policy.excess > surveyorThreshold[IN, Motor]` (strictly greater; no new stored field). Tests at, just above and just below the threshold. "Today" = UTC calendar date; hour thresholds = elapsed UTC hours (DOM-101). (b) clears when the latest message in the thread is outbound (F4). New flags (H35): **(g)** status not in {Lodged, Closed} and no reserve movement on any cost type after the latest pick-up or reopen audit event; **(h)** status not in {Lodged, Closed} and `followUpDate` is null (fires right after reopen, since close clears it); **(i)** any payment `Failed` with no later payment whose `retryOf` points to it, or any payment `Requested` with `now − requestedAt` > config `paymentNeedsActionHours` (default 48, per market). (g) and (i) need payment/movement/audit data in the caseload query: read model or join, design decision. |
| DOM-37 | "All open claims" summary returns `unassignedLodgedCount` separately (H35). Assignee column and filter (H34). |
| DOM-54 | Seed check: every claim has a risk object matching its line. |
| DOM-93, DOM-58 | Dashboard and caseload show the "as of" load time. |
| DOM-96 | `pickedUpAt` and `closedAt` derived from audit events, not stored columns; needs a **read model or audit queries** (design decision). IN tile (H40): counts open IN claims with `today − reportedDate > regulatorySettlementDays[IN]`; a reported-date proxy, because no survey-report or last-document date is stored (no new column). |

### 1.5 Documents (DOM-25..28, H14, Q12, S9, S19)

| ID | Technical note |
|---|---|
| DOM-25 | Metadata: type, uploader, UTC timestamp, original filename, size, content type. |
| DOM-26 | No hard-delete endpoint. A new version is a new record. |
| DOM-27 | Allow-list PDF/JPG/PNG verified by **content sniffing** (not just extension); max 10 MB. HEIC is a known gap (S19: production accepts HEIC and converts server-side). |
| DOM-28 | File and metadata written **atomically**. Test: if storage fails, no orphan metadata row remains. Answers B11 (partial writes). |
| H14 | **Local disk behind a storage interface plus DB metadata**, written atomically; PDF/JPG/PNG ≤ 10 MB, content-sniffed; no delete. |
| Q12 | Options were A local disk + DB metadata, B DB BLOB. Chose A: simpler streaming, realistic path to object storage; atomicity needs care. |
| S9 | MVP local filesystem storage. Production: object storage, antivirus, retention, OCR/classification. |

### 1.6 Messages, notifications (DOM-31, DOM-75..79)

| ID | Technical note |
|---|---|
| DOM-31 | Inbound messages store `fromRepairerId` and `recordedBy`. Message timestamps UTC. No edit/delete endpoints. Test: a message must reference an existing repairer. |
| DOM-75 | `Notification` record (append-only): claim, recipient, channel `Email (simulated)`, template key, subject, body, triggering audit event id, `createdAt` (UTC), status `Sent`. Written **in the same transaction** as the business command. |
| DOM-76 | Trigger list is a config list. One notification per (triggering audit event id, recipient). A new approval, decline or payment after reopen has a **new** audit event id, so it gets its own letter (W9, F2). A repeated command (idempotent retry, DOM-11/72) returns the original result and creates no new event, so no new letter. Decline template uses the `declineReason` display label and `customerExplanation` only; never file notes (H37). It ends with a per-market complaints-body line looked up from config by the claim's market (H39); a test per market. |
| DOM-77 | Approved template includes policy excess (H36). Repairer payment-advice template includes `gross`, `net` and "balance to collect from the policyholder" = `excessApplied`. Claimant payment advice: gross, excess applied, net. |
| DOM-78 | If template rendering throws, the command still succeeds and a **separate** audit event `NotificationFailed` is written, linked to the triggering event id (choice 6; resolves consistency note 6). Real delivery would be async. |
| DOM-79 | Message entity gains `recipientType` (Repairer \| Claimant); outbound claimant message stored as `Sent`. |

### 1.7 Audit and history (DOM-39, DOM-41, DOM-42, DOM-45)

| ID | Technical note |
|---|---|
| DOM-39 | Every state-changing command writes **one append-only audit event in the same transaction**: claim id, event type, actor, UTC time, before/after summary, reason. Appends (note, message, document) also emit an audit event but **do not change the claim version** (DOM-51). Test: each command adds exactly one event on its claim; audit write and business write fail together (R12). Two linked extras are allowed: `NotificationFailed` (DOM-78) and the `DuplicateOf` entry on the original claim (DOM-02). |
| DOM-41 | No update or delete of audit through the API. |
| DOM-42 | The UI timeline is built from audit events in time order, linking to message, document, financial movement, payment transition or notification. |
| DOM-45 | Personal data never written to **application logs**; **request bodies are not logged**; notification bodies stored in the database but never logged; no password logged. Check by a log test or review. |

### 1.8 Concurrency, idempotency, freshness (DOM-49..51, DOM-58)

| ID | Technical note |
|---|---|
| DOM-49 | Claim has a **version** (row version or ETag). Every command sends the version it read. Stale write rejected with no side effects (`STALE_VERSION`). Response gives the current version, who last changed it and when. UI shows "updated by X at T, reload". HTTP mapping decided in design.md (OR-2: a failed `If-Match` is 412; 409 fits a business conflict). Test: two writes with the same version, first succeeds, second rejected. |
| DOM-51 | Appends do not need the claim version. Status, reserve, payment, assignment do. Test: concurrent message plus status change both succeed. |
| DOM-58 | A payment request or Send that times out has an **unknown outcome**: client retries with the **same idempotency key**, never a new one; UI doesn't offer "pay again" until known. Caseload shows its "as of" load time. **Every command response returns the updated claim summary and version.** Test: retry with the same key returns the first result. |

### 1.9 Sync vs async (DOM-56)

**Synchronous:** status, reserve, payment request, the simulated transfer (Send, Cancel), pick up, note and message recording — the adjuster must see the confirmed result and money invariants hold at once. The transfer simulation is synchronous; a real bank confirmation would be async. **Async-capable:** repairer delivery (message status `Recorded/Sent/Failed`; MVP sets `Sent` at once; outbox Later), document virus scanning (Later). Notifications recorded in-transaction in MVP; real delivery async Later. Flags computed on read. Answers B12.

### 1.10 Domain error codes (DOM-57)

Each guard has a stable domain error code and message; each guard test asserts its code. HTTP status mapping is a design.md decision.

| Code | Guard |
|---|---|
| `INVALID_TRANSITION` | DOM-01 |
| `NOT_ASSIGNEE` | DOM-52 |
| `ROLE_NOT_PERMITTED` | DOM-63, DOM-64 (403) |
| `CLAIM_CLOSED` | DOM-03 |
| `COVERAGE_OVERRIDE_REQUIRED` | DOM-22 |
| `PAYMENT_EXCEEDS_OUTSTANDING` | DOM-07 (compares net with available to pay; name kept for traceability) |
| `PAYMENT_WITHIN_EXCESS` | DOM-89 |
| `PAYMENT_PENDING` | DOM-73 |
| `STALE_VERSION` | DOM-49 |
| Reason codes / events (not errors) | `SimulatedRejection` (DOM-70), `NotificationFailed` (DOM-78) |

The domain document's §4.18 refusal table lists further guards (Indemnity outstanding > 0 to approve, wrong payee, currency/decimals, reserve below paid, outcome mismatch, invalid Duplicate, OutsidePolicyPeriod without coverage alert, missing decline reason or customer explanation, invalid take-over target, file type/size, reason length, past follow-up date). Back to assessment with a Requested Indemnity payment reuses `PAYMENT_PENDING`. "Reopen Duplicate" is no longer a guard (H33). Codes for the others are to be named in design.md.

### 1.11 Seed and demo mechanics (DOM-59, DOM-43)

- All seed dates relative to app start (`now − n`) so flags stay true.
- A **dev-only reseed command** restores the demo state.
- Seed integrity test checks scenario coverage (DOM-59), DOM-20/21 and DOM-54, including flags (g), (h), (i), a `TakenOver` audit event, closed claims of every outcome and a `DuplicateOf` entry on an original claim. The "every claim past Lodged has an Initial Indemnity movement" check exempts the one claim seeded for flag (g).
- A stale Requested payment is seeded with `requestedAt = now − 3 days` so flag (i) holds.
- Two IN motor claims for the surveyor flag (H41): one with Indemnity reserve plus excess above INR 50,000 (flag on) and one below (flag off); the seed integrity test checks both.
- Repairers, vendors, policies and users are seeded reference data (S2).
- Claim number format `{market}-{MOT|PRP}-{6-digit seq}`, seeded and unique.

### 1.12 Config seam (H12, H20, S10)

One config holds: reference date rule (UTC calendar date), pick-up threshold (48 h), payment-needs-action threshold (`paymentNeedsActionHours`, 48 h = 2 days, per market), follow-up rule, decline reason list (with per-market exclusions: `InformationNotProvided` excluded for IN, H42), complaints-body line per market (H39), ageing buckets, `regulatorySettlementDays[IN]` (30), `surveyorThreshold[IN, Motor]` (INR 50,000, compared with Indemnity reserve plus policy excess), payment-approval threshold per currency (stretch 2), notification trigger list, token expiry, and the currency table (code → minor units). AI may tune values and log them; adding or removing a rule or flag is a domain change (ask). Production: per-market and per-line SLAs (S10).

### 1.13 Bounded contexts and architecture (DOM-60, H21)

- **DOM-60:** bounded contexts are Claims (core: lifecycle and financials), Policy (reference, owned elsewhere), Repairer network (reference), Documents, Communications. SME view: **one deployable with these as modules** suits the time budget. The contract follows adjuster commands (pick up, set reserve, pay, close), not generic CRUD. Answers B17.
- **H21:** light domain-driven design: business rules drive the technology. Rules live in an isolated domain model so market rules (thresholds, lifecycle, money guards, per-market policy) can change without breaking other functionality. Discuss with `solution-architect` in Phase 2; record in an **ADR** with trade-offs against the budget (H31). Per-market variation in the MVP limited to currency and config thresholds through **one seam; no rules engine**. **Aggregate:** Claim (status, assignee, follow-up, reserve movements, payments). Notes, messages and documents are separate append-only records referencing the claim.
- **Entities** (former §3.0): Claim (aggregate root) [B8]; Claimant (own record) [B8]; Policy (read-only reference, DOM-19) [B8]; RiskObject (DOM-54); LossEvent (embedded in claim for MVP; catastrophe entity Later, S17) [B8]; Document (DOM-25..28) [B8]; Repairer (seeded, DOM-30) [B4]; Message (append-only, DOM-31) [B4]; Note (DOM-53); ReserveMovement (DOM-05, per cost type); Payment (DOM-10, 67..74; gross/excess/net); Vendor (seeded per market, DOM-82); Notification (DOM-75); AuditEvent (DOM-39); User (seeded; username, role; DOM-62). Event "embedded" still counts as modelling all five prompted entities (B8).

---

## 2. Project, process and technical decisions

| ID | Topic | Decision | SME advice |
|---|---|---|---|
| H1 | Time budget (history) | Superseded by H31. Was: 4 h for build, tests, README and journal; spec/review time not counted; README states both build and total elapsed time. | n/a |
| H14 | Documents (technical part) | See §1.5. | Yes |
| H15 | Database | **PostgreSQL**, local 18 install, no Docker. | n/a (technical) |
| H16 | UI library | **Angular Material** (stack fixed by repo rules: .NET 11 + Angular). | n/a (technical) |
| H17 | Auth rule waiver | Withdrawn; see §1.1. | n/a (process) |
| H18 | Git | **Branch per SDD phase**, small local commits; the human pushes. | n/a (process) |
| H19 | AI Working Journal | AI drafts the factual log (prompt, output summary, files touched, decision) and, for each accept/challenge/override reason and each reflection, a plain-language explanation of the "why". The human rewrites that explanation in their own words. Such entries are marked *AI-assisted, human-edited*; purely factual entries *AI-drafted*. The product owner is not a domain expert and asked for this help. (History: Rev 2 had the human write every reason unaided, marked *human-written*; originally AI drafted everything.) | Changed on SME advice; revised by product owner |
| H20 | Escalation | AI decides technical choices inside the approved specs and logs them; asks the human about any scope or domain-rule change, plus the two approval gates. Threshold values are config (AI may tune and log); adding/removing a rule or flag is a domain change. | n/a (process) |
| H21 | Architecture direction | See §1.13. | n/a (human direction) |
| H24 | Login (technical part) | See §1.1. | Yes |
| H31 | Time budget | Build estimate about 8–9.5 h (build, tests, README, journal), **deliberately exceeding** the brief's 2–3 h target and 5 h hard cap (OR-9). Product owner chose to exceed and **declare it in the README**: actual build time, total elapsed time, and why. Scope order is in the domain rules §9. Supersedes H1. | No (SME flagged budget risk) |

---

## 3. Technical and process brief rows

| # | Statement (quoted or close paraphrase) | Page | Note |
|---|---|---|---|
| B5 | "The backend … is being built by a separate team. Your task is to build both the backend and frontend" | 2 | Read as: the API contract must be explicit and stable, as if another team consumed it (links to B17). |
| B6 | "scope, the API contract, the data model, and the frontend structure are yours to define"; "deliberately underspecified" | 2 | Choices must be justified and documented. |
| B7 | Backend C#/.NET or Java/Spring Boot; frontend and database are free choices that must be justified; runs locally; README with run instructions; no deployment pipeline | 2 | Local-only; no integrations required. |
| B11 | "How does the system handle failure — partial writes, stale data, slow responses?" | 3 | Concurrency (DOM-49), atomic writes (DOM-28, DOM-39), idempotency (DOM-11, DOM-58). |
| B12 | "What operations need to be synchronous? What can be async?" | 3 | DOM-56. |
| B13 | README must include "how to run locally; key design decisions; known gaps and what you would tackle next" | 3 | Domain rules §6 feeds this. |
| B15 | Rubric: "data model covers the core claims lifecycle" (Strong Pass); "edge cases, trade-offs, and consequences considered" (Exceptional); "awareness of operational realities (latency, error states, data freshness)" | 4 | Lifecycle and edge cases graded directly. |
| B16 | AI Working Journal is mandatory. Missing journal means automatic rejection. | 2, 5 | Overridden SME recommendations are logged there (H19). |
| B17 | "Is the backend one service or more than one? What is the contract between frontend and backend, and who defines it?" | 3 | DOM-60. |
| B20 | "You decide how to decompose the problem, what the service boundaries are, what the data model looks like, what a claims adjuster needs to see, and what to prioritize." | 2 | |
| B22 | Deliverables: "meaningful commit history", "Working application (frontend + backend) that can be started locally", "Any supporting documentation you feel is appropriate". Private repository preferred. | 3 | |
| B23 | Rubric, Problem Decomposition: "API contract designed with the adjuster's workflow needs in mind"; "UX choices justified by adjuster workflow analysis; state management approach reasoned explicitly". Code Quality: "meaningful test coverage on core paths", "comprehensive error handling". Technical Decision-Making: "Formal or informal ADRs". | 4 | Adjuster workflow (domain rules §1.3) answers the first point. |
| B24 | Panel Q&A: "'why not X?', trade-off deep-dive" (10 min) | 3 | |
| B25 | Rubric weights: Decomposition 25%, Technical 25%, Code 20%, AI collaboration 20% (all critical), Communication 10% | 4–5 | |

---

## 4. Orchestrator review of the first draft (history, OR-1..OR-9)

| # | Concern | Outcome |
|---|---|---|
| OR-1 | Most of the first 52 rules were tagged MVP; likely more than the time budget allows. | Scope cut accepted (H2); budget answered by H31. |
| OR-2 | "Version mismatch → 409": a failed `If-Match` is 412; 409 fits a business conflict. | Architect decides; domain rule is "reject stale writes, show who changed it". |
| OR-3 | A reopened Settled claim can never close as Declined again. | Confirmed: reopened claim with Indemnity paid closes only as Settled (DOM-02). |
| OR-4 | Closed read-only blocked late invoices. | Appends allowed on Closed (DOM-03). |
| OR-5 | Adding a 0-decimal currency is a deliberate complexity choice. | Table-driven minor units; 2-decimal seeds (DOM-16). |
| OR-6 | Per-market time zones for date of loss. | Date-only values, no time-zone math; documented (DOM-18, DOM-101). |
| OR-7 | Repairer assignment adds an entity and a write. | Seeded repairers; message references a repairer; assignment Later (DOM-30). |
| OR-8 | Lodged → Declined shortcut. | Allowed and consistent. |
| OR-9 | Brief: 2–3 h target, 5 h hard cap. | Exceeded deliberately and declared (H31). |

---

## 5. Consistency notes found while splitting

The later or more specific statement was kept in the domain rules. To confirm in Phase 1/2:

1. **DOM-67 vs DOM-88/89:** DOM-67 said "amount > 0 and ≤ available to pay"; the later excess rules check **net**. Net kept.
2. **DOM-36 vs scope-cut table:** the scope cut said "Lodged for more than N days"; DOM-36 and H12 say 48 h. 48 h kept.
3. **DOM-24:** rule said "Later, or MVP if cheap"; scope cut said "Defer". Later kept.
4. **DOM-33:** rule says "MVP (guidance in the UI)"; scope cut (H2) said "Defer, UI polish". The rule text was edited later (Rev 3), so MVP guidance kept.
5. **Withdrawn reason:** the transitions table said "reason code required" for Withdrawn; field defaults (H23) say free text, no code list. Free text kept.
6. **DOM-78 vs DOM-39:** resolved by the SME workflow review (choice 6): one action gives one record; a failed letter is a separate linked `NotificationFailed` event.
7. **Insured vs R18:** resolved (choice 7): policyholder and claimant are two roles (two references on the claim, possibly the same person); no separate insured field (S11).
8. **DOM-07** test said "fails with 422" while DOM-49/OR-2 defer HTTP mapping to design. Treated as design-open.
9. **DOM-37:** line, claim-age and outstanding filters were listed but the MVP subset was status and market only; the rest shown as Later.
