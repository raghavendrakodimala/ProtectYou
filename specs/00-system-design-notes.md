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
| DOM-73 | `BackToAssessment` rejected with `PAYMENT_PENDING` while any Indemnity payment is `Requested` (W4), or `Authorised` once Stretch 2 is built (close likewise). Test: Approved claim with a Requested Indemnity payment cannot go back to assessment; with only a Requested Expense payment it can. |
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
| DOM-69 (Stretch 2, H44) | **Thresholds** held in per-market configuration (one amount per market/currency: GBP 5,000; EUR 6,000; INR 500,000; AUD 10,000; USD 7,500), part of the config seam (§1.12); never hard-coded. **Approval check** at request time, inside the **same transaction** as the payment insert and under the claim row-version check (DOM-50): `requiresApproval = net >= threshold OR (confirmedNet + requestedNet + authorisedNet + net) >= threshold`, summed across both cost types, per claim currency. Recommendation (design.md decides): keep the result on the payment (e.g. `requiresApproval`) so the UI and the send guard do not recompute it against a later threshold. **Approve / Reject** are payment state transitions (`Requested → Authorised`, `Requested → Rejected`), each a command carrying the claim version, bumping it, and writing one audit event in the same transaction with `approverId`, `decidedAt` (UTC), `thresholdInForce`, `amountAtDecision` and, for reject, `reason` (10–1000). Approve/Reject are idempotent per payment like Send/Cancel (DOM-72). **Authorisation:** Approve/Reject allowed for role Manager only (others → `NOT_PERMITTED_TO_APPROVE`); Manager remains `ROLE_NOT_PERMITTED` on every other command. Requester ≠ approver is guaranteed by role (Manager cannot request) and also asserted in the domain model. **Send guard:** Send on a payment with `requiresApproval` still in `Requested` → `APPROVAL_REQUIRED`; Send from `Authorised` re-runs the available-to-pay check (`PAYMENT_EXCEEDS_OUTSTANDING`). Cancel allowed from `Requested` and `Authorised`. Available to pay, reserve floor (DOM-08), remaining excess (DOM-88) and the `PAYMENT_PENDING` guards (DOM-73) treat `Authorised` like `Requested`; `Rejected` like `Cancelled`. Allowed-actions list (DOM-01) gains Approve/Reject for the Manager on a payment awaiting approval. No expiry, no new flag. Tests: at, just below and just above each threshold for both checks; split payments that together reach the threshold; requester cannot approve; reject without reason; send while awaiting approval; reserve lowered after approval then send refused; take over keeps the approval. |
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
| `APPROVAL_REQUIRED` | DOM-69, Stretch 2 (send while awaiting approval) |
| `NOT_PERMITTED_TO_APPROVE` | DOM-69, Stretch 2 (approve or reject by anyone other than the Claims Manager) |
| `REJECT_REASON_REQUIRED` | DOM-69, Stretch 2 (reject with a missing, too short or too long reason) |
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

One config holds: reference date rule (UTC calendar date), pick-up threshold (48 h), payment-needs-action threshold (`paymentNeedsActionHours`, 48 h = 2 days, per market), follow-up rule, decline reason list (with per-market exclusions: `InformationNotProvided` excluded for IN, H42), complaints-body line per market (H39), ageing buckets, `regulatorySettlementDays[IN]` (30), `surveyorThreshold[IN, Motor]` (INR 50,000, compared with Indemnity reserve plus policy excess), payment-approval threshold per market (Stretch 2, H44: GBP 5,000, EUR 6,000, INR 500,000, AUD 10,000, USD 7,500; compared at or above with the payment net and with the claim's paid + Requested + Authorised total), notification trigger list, token expiry, and the currency table (code → minor units). AI may tune values and log them; adding or removing a rule or flag is a domain change (ask). Production: per-market and per-line SLAs (S10).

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
| H45 | Performance and browsers | Performance targets and browsers accepted as recommended by the solution architect, including the optional 5,000-claim stress run (report only); Firefox best effort. See §6. | Solution architect recommendation accepted |
| H31 | Time budget | Build estimate about 8–9.5 h (build, tests, README, journal), **deliberately exceeding** the brief's 2–3 h target and 5 h hard cap (OR-9). Product owner chose to exceed and **declare it in the README**: actual build time, total elapsed time, and why. Scope order is in the domain rules §9. Supersedes H1. | No (SME flagged budget risk) |
| H52 | No hard-coded user-displayed text (2026-12-16, design change in Phase 3) | API error messages (titles, details, validation messages), Angular screen text, start-up and operator messages, and letter templates are stored in resource or template files and loaded from them, never written in code. The wording stays as specified ([DR] §4.18, LLD-2.7, SME-01); only where it is stored changes. Only English is shipped, but the structure must be ready for more languages: adding one means adding files and translations, not redesigning. The architects choose the format, with no new NuGet or npm package unless an ADR justifies it as a flagged scope change. Realised in design.md HLD-6.15 and ADR-0015 (`.resx` on the server, one JSON catalogue per language in the SPA, no new package). **Ruling (2026-12-16):** display labels held in `BusinessDefaults` also move to the resource files, keyed by their stable code. This covers decline reasons, document types, each market's complaints-body line and the reference-date rule label. `BusinessDefaults` keeps only codes, structure and values (which reasons exist per market, rules, thresholds), and the host refuses to start if a configured code has no default-language label. Changing a label or adding a code therefore needs a resource entry and a rebuild. | n/a (technical) |
| H53 | Parallel execution of independent tasks (2026-12-16, process change in Phase 3) | Overrides the "one unchecked task at a time" rule in `.claude/rules/sdd-workflow.md` (the rule file is left unchanged). Tasks whose dependencies are all checked and that do not depend on each other may be implemented at the same time by separate `full-stack-engineer` agents, each in its own git worktree. The orchestrator merges them one at a time; after each merge it runs that task's Proof and `/verify-sdd-slice` before checking the task off. Starts after the H52 gate. Refined the same day: two tracks run at the same time, a few engineers on Angular UI screen tasks (G9) and a few on backend tasks (G1–G8); `tasks.md` dependencies are restructured so the UI track can start early, subject to the `lead-engineer` audit. Team size: 10 `full-stack-engineer` agents, 5 on the UI track and 5 on the backend track, managed by the `lead-engineer` (decomposition, dependency and design rulings) and the orchestrator (dispatch, worktrees, merges, checks). Engineers coordinate when they depend on each other; large tasks may be split into sub-tasks when that lets more engineers work at once. | n/a (process) |
| H54 | Modern C# and .NET 11 features; runtime concerns (2026-12-16, design change in Phase 3) | Verbatim: "Leverage C# record classes, structs, record structs, readonly record structs, runtime-async and other features were introduced in .NET 11 wherever applicable. The lead engineer and the software architect can suggest where can these are placed. Also, engineers should take care of edge cases like concurrency, parallelism, application logs generation, global exception handling, rate limiting, etc., for improving API efficiency." Realised in design.md HLD-6.16 and ADR-0016 (built-in rate limiter and request timeouts, one global exception handler, source-generated structured logging, cancellation rules, GA language features only; no new package) and in LLD-H54 (type placement, runtime-async finding). **Reverses SEC-OQ-3 (§7) for rate limiting only:** rate limiting is now built (RK-7). Decided by solution-architect, 2026-12-16 (shape); open product-owner questions PQ-H54-1…4 in design.md HLD-10.2. | n/a (technical) |
| H55 | H54 gate and Phase 3 screen decisions (2026-12-16, product-owner decisions in Phase 3) | The product owner approved the H54 design and task changes, together with the Phase 3 design changes reviewed by `software-architect` (rounds 1–6) and signed off by `solution-architect`. The total estimate rises to about 13–18 h (RK-9). Four screen decisions, each as recommended: (1) the claim summary API adds `ClosedAt` (closed banner date) and `CoverageOverridden` (line "Approved with override reason."); both are read from the audit history, with no new column; (2) the coverage alert keeps the fixed sentence with no reason code, and four caseload items the requirements do not ask for are dropped: S-04 "Reported (UTC)", S-06 "Last assignee", the S-03 outcome on closed rows, and the S-05a "Unassigned" filter option; (3) the S-07 "claim not found" strip is replaced by opening the claim page, which shows "No claim has the number {n}." (AC-12.3 met either way); (4) `ClaimDomainEvent` is built as an abstract record (H54 P5). Why (draft for the author to rewrite): the two API fields keep approved screen text at little cost; the dropped items add API scope without serving a requirement; the strip would need an extra request before navigating. | n/a (scope) |
| H56 | Database connection string in appsettings.json: withdrawn (2026-12-16, product-owner decision in Phase 3) | The product owner first chose to enter the local database username and password in `appsettings.json` (committed with placeholders, local edits kept out of commits). After entering them, the product owner agreed to move them into dotnet user-secrets. The connection string now lives in user-secrets, as the approved design requires (SEC-02, HLD-4); `appsettings.json` has no connection string again, and the T0.07 proof passes. The design is unchanged. Why (draft for the author to rewrite): typing the credentials into a familiar settings file was the quickest way to supply them; moving them into user-secrets keeps the password out of the repository, as the security design intends. |
| H57 | History links and reduced screen details (2026-12-17, product-owner decisions in Phase 3) | The product owner made two decisions after the `solution-architect` business-fit review of the 2026-12-17 design changes. (1) AC-15.3: selecting a History entry for a payment, reserve movement, message or document opens its section and moves focus to that exact row, scrolled into view. A letter still opens that letter (D-19). This replaces an earlier ruling that opening the right section was enough. It needs no URL parameter and no API change; see design.md "History focus hint (AC-15.3)", U-2026-12-17-A. (2) Six details from the approved ui-spec are dropped for the MVP: the movement-row highlight from History (focus from decision 1 takes its place), the link from a release movement to its close, the per-payment filter on "View history" (it would need a new API parameter), the vendor-type abbreviation after the payee name, the "As of" line in History, and the "Set reserve" highlight after D-07. None of the six is in a functional requirement; see U-2026-12-17-B. Why (draft for the author to rewrite): focusing the exact row meets the acceptance criterion as written at little cost; the six details add work or API scope without serving a requirement. | n/a (scope) |
| H58 | Document upload feedback without a progress bar (2026-12-17, product-owner decision in Phase 3) | The product owner decided that the attach-document dialog (D-14) shows its in-flight state only through the busy primary button ("Saving…" with a spinner, the dialog content marked busy, Escape blocked, repeat clicks ignored). The upload progress bar listed in the ui-spec is dropped from the MVP and kept as a later item that would need its own design, review and task. Nothing new is built, because the busy button already exists. See ui-spec D-14 "In-flight feedback" and §13, U-2026-12-17-C. Why (draft for the author to rewrite): files are capped at 10 MB and upload almost instantly on the demo host; a bar would need upload-progress events in the shared command code that every dialog uses; and a full bar only shows the file arrived, not that it was filed. | n/a (scope) |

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

---

## 6. Performance and browser targets (solution architect, H45)

**Decision H45:** Performance targets and browsers accepted as recommended by the solution architect, including the optional 5,000-claim stress run (report only); Firefox best effort. These replace the requirements' single NFR-12 figure (OQ-11) with NFR-12a to NFR-12l, and set NFR-18. 200–300 ms is the target for server response time (p95) and for how fast the screen reacts to a click; it is not the target for the first app load or a 10 MB upload.

### 6.1 Assumptions (apply to every row)

- **Machine:** one developer laptop, 4+ cores, 16 GB RAM, SSD. API, PostgreSQL 18 and the browser all run on it. API built in Release mode, Angular production build, PostgreSQL default configuration.
- **Baseline data (D1):** the demo seed, up to 500 claims with their audit history. Thresholds are asserted only on D1.
- **Stress data (D2, optional):** 5,000 claims, about 50 audit events each (about 250,000 audit rows), 3 currencies, generated by a dev-only seed option. Results are reported in the README, not pass/fail.
- **Warm vs cold:** "warm" means after one warm-up call per endpoint (code compiled, data model built, connection pool filled). Every target is warm unless the row says cold.
- **One user at a time** (a demo), plus the two-window concurrency scenario. No load test.

### 6.2 Targets

| ID | Target | Condition | How measured |
|---|---|---|---|
| NFR-12a | API reads: **p95 ≤ 200 ms, p99 ≤ 400 ms** | Caseload list (one page, flags computed at read time, "as of" time), claim summary (derived balances per cost type and currency) and claim history page; D1, warm | Performance-tagged integration test: real PostgreSQL with the seed, API hosted in the test process, 20 warm-up calls then 200 timed calls per endpoint, assert p95 and p99 |
| NFR-12b | Search: **p95 ≤ 300 ms** | Search by claim number (exact match, H34), first page of results; D1, warm | Same harness |
| NFR-12c | All open claims summary (totals per currency, never added across currencies): **p95 ≤ 300 ms** | D1, warm | Same harness |
| NFR-12d | Commands: **p95 ≤ 300 ms, p99 ≤ 500 ms** | Status change, reserve change, payment request, send and cancel, assignment. Each includes the row-version check, the idempotency check, one all-or-nothing transaction and the audit record. Refusals (stale version, duplicate instruction, rule breach) meet the same budget. D1, warm | Same harness, with a fresh claim or a fresh idempotency key on each call |
| NFR-12e | Stress set: reads and commands **p95 ≤ 500 ms**, dashboard **p95 ≤ 1 s** | D2, warm | The same tests run against D2; results in the README (report only) |
| NFR-12f | Click to visible feedback (Interaction to Next Paint): **≤ 200 ms** at p75 | Any click or keypress (opening a dialog, starting a confirmation, showing a validation error); warm | Playwright smoke test collecting web-vitals INP, plus one manual Chrome DevTools trace |
| NFR-12g | Moving between screens until data is shown: **≤ 500 ms** | Caseload to claim page and back, D1, warm (app already loaded) | Playwright timing from click until the data-loaded marker is visible |
| NFR-12h | Action until the updated claim is shown: **≤ 500 ms** | Submit to "confirmed and claim updated" (NFR-04); D1, warm | Playwright timing |
| NFR-12i | First app load (Largest Contentful Paint): **≤ 1.5 s warm, ≤ 2.5 s cold** | Production build served locally; cold = new browser profile, nothing cached | One Lighthouse desktop run recorded in the README; Angular CLI size budgets enforced at build time (initial bundle ≤ 1 MB raw) |
| NFR-12j | 10 MB document upload: **≤ 3 s** from submit until stored and listed, per 10 MB file (a repairer message with up to 3 files, H49: about 9 s); a file over 10 MB is refused **≤ 300 ms** after the server receives its headers, and the browser refuses it before sending | Local disk; Windows Defender real-time scanning on | Integration test uploading a generated 10 MB file, plus a Playwright check |
| NFR-12k | Document download: **first byte ≤ 300 ms, whole 10 MB file ≤ 2 s** | Local disk | Same integration test |
| NFR-12l | API cold start: **first answered request ≤ 5 s after the process starts** | Includes database connection and startup checks | Manual measurement, recorded in the README (report only) |
| NFR-18 | Browsers: **current and previous major version of desktop Chrome and Edge** supported and tested. **Current Firefox best effort**, smoke-tested only if time allows. **Safari, mobile and tablet not supported** (declared limitation). Screen: **designed for 1280×720 or larger at 100% zoom**; for WCAG 2.1 AA (NFR-01) content still reflows at 400% zoom; wide data tables may scroll sideways (WCAG 1.4.10 allows this) | — | Playwright on Chromium and Edge (`msedge` channel), 1280×720 window; a manual 400% zoom check feeds the accessibility review |

### 6.3 Measurement approach

- Performance tests live in their own test category and run **on demand**, not in the normal test run.
- Measured figures are written into the README; that section also answers the brief's rubric item on "operational realities (latency…)" (B15).
- Thresholds are asserted for D1 only; D2, Lighthouse and cold start are report-only.
- Optional: a `Server-Timing` response header so browser developer tools show where the time goes.

### 6.4 Architectural implications (high level; the lead engineer decides the details)

1. **Lists are paginated on the server** (25–50 rows a page). Sorting and filtering happen in SQL. No screen ever loads all claims.
2. **Flags are computed at read time, inside the database query**, one query per list page, using the reference "now". Nothing is precomputed or cached as a materialized view, which keeps NFR-04 (freshness) and NFR-14 (testability) simple. Revisit only if D2 misses its budget.
3. **Indexes support the flag and list queries:** assignee + status, follow-up date, payment status + requested-at, the unique claim number, and the search columns. Simple prefix indexes; add `pg_trgm` only if "contains" search turns out to be required.
4. **No N+1 queries.** Reads project straight into response objects with one database round trip per list or summary. Derived balances and per-currency totals are SQL aggregates grouped by currency and cost type. The claim history loads separately and is paginated, so a long history does not slow the claim summary.
5. **Each command runs as one short transaction:** row-version check against stale updates, a unique key that blocks duplicate payment instructions, and the audit record written in the same transaction. No external locks or queues.
6. **Uploads are streamed to disk**, not held whole in memory. Request size limit just above 10 MB. The file is written to a temporary location and becomes visible only once its metadata row commits (all-or-nothing, NFR-07); orphaned temporary files are cleaned up. Downloads are streamed.
7. **The front end uses lazy-loaded routes and enforced bundle size budgets**, keeping the first-load target achievable.

## 7. Security decisions at the Phase 2 design review (product owner, 2026-12-15)

| ID | Decision |
|---|---|
| SEC-OQ-1 | **Add a CI workflow** (GitHub Actions, on push): build, unit and integration tests, `npm audit` and NuGet vulnerability audit, and the AI-SDK deny-list check. Local `/verify-sdd-slice` remains the per-task gate. |
| SEC-OQ-2 | **CSP `style-src 'self' 'unsafe-inline'`** with `script-src 'self'` kept strict and critical-CSS inlining off (SEC-04 option A). A demo trade-off declared in the README; a Playwright check fails on any CSP violation. |
| SEC-OQ-3 | The production gaps listed in `specs/features/claims-workbench/security-review.md` are **declared as known limitations in the README**, each with one line on what production would do. They are not built. *(Amended 2026-12-16, H54, decided by solution-architect: rate limiting is no longer in this list; it is built, see §2 H54 and design.md HLD-6.16. The other gaps stand.)* |
