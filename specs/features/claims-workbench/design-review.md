# Claims Workbench: Low-Level Design Review

> Reviewer: `software-architect`. Subject: the lead engineer's Low-Level Design (revision 2) in `design.md`: "Low-Level Design (lead-engineer)", "Architecture & Data Flow", "Database Schema & EF Core Migrations", ".NET 11 API Contracts", "Angular Component & Signal State Tree", "Security & Authorization".
> Reviewed against: HLD-1…HLD-10 with the SA-01…SA-06 amendments, ADR-0001…0013, `specs/00-domain-rules.md` (DOM-01…107, H1–H49), `specs/00-system-design-notes.md` (§1.10, §6), `requirements.md` rev 2.1, `ui-spec.md` (screen and dialog list only; its sample data is being edited), `.claude/rules/*`.

## Round 1 (2026-12-15)

### Verdict: CHANGES_REQUESTED

| Severity | Count |
|---|---|
| Blocker | 0 |
| Major | 7 |
| Minor | 15 |

The design is strong overall. The command pipeline order, the version-based money serialisation, the state machines, the invariant table, the error catalogue and the flag predicates all conform to the HLD and the DOM rules. Seven major findings remain, and each needs only a contained fix. One of them (SAR-1-01) needs a decision from the `solution-architect` first.

### Findings

#### SAR-1-01 (major): idempotency records store the full claim summary, including claimant contact data, in the `platform` schema

- **Location:** LD-05; Schema `platform.idempotency_records.response_body jsonb`; CP-7 ("add the idempotency record (status, body, ETag)"); SQ-01 step "Idem: Add(actor, k1, fingerprint, 200, body, ETag 5)".
- **Problem:** every versioned command response is a `ClaimSummaryDto`. That DTO carries `ClaimantDto(Name, Phone, Email, Address)`, the policyholder name, the closure customer explanation and payee names. The design stores this body verbatim in `platform.idempotency_records`. That has two consequences:
  - The schema that HLD-9.1 allows only because "it holds no business data" now holds business data and personal data.
  - Personal data is copied into an operational record, outside the claim. It is kept for `ReplayWindowHours`, which is not part of the claim's own retention.
- **Rule:** HLD-9.1 (SA-02 exception: "no business data"); DOM-45 ("personal data never appears in … operational records"); FR-128; HLD-6.11.
- **Required change:** do not store personal data in `platform`. Take the shape from the `solution-architect`'s answer to SA-Q1 below. Two options are compatible with HLD-6.3:
  - (a) Store only `{status, ETag, claimNumber, resource ref (for example payment number), fingerprint}`. On replay, return the stored status and ETag with a summary re-assembled for the claim.
  - (b) Store the body with the claimant, policyholder and free-text closure fields removed, and re-hydrate them from the claim on replay.

  Whichever is chosen, state it in LD-05, CP-3 and CP-7. Add an integration test asserting that no seeded personal field appears in `idempotency_records`.

#### SAR-1-02 (major): a negative gross amount is refused with the wrong code and message

- **Location:** LLD-2.1 notes (`Money.Parse` accepts only `^[0-9]+(\.[0-9]+)?$`, everything else `AMOUNT_INVALID`); P1 guard order ("amount (`AMOUNT_INVALID`); gross > 0"); SQ-04.
- **Problem:** a submitted gross such as `"-500.00"` fails `Money.Parse` and returns 422 `AMOUNT_INVALID` ("Amounts on this claim are in GBP with 2 decimals."). AC-36.3 requires "a negative gross is submitted by any means → refused with 'The amount must be more than zero.' (not the excess message)".
- **Rule:** AC-36.3, FR-59, EC-48, DOM-89.
- **Required change:**
  - In `Claim.RequestPayment` and `PreviewPayment`, recognise a well-formed signed decimal (an optional leading `-`, then the FR-120 pattern) and refuse it with `PAYMENT_AMOUNT_NOT_POSITIVE` before the decimals rule. Every other malformed input stays `AMOUNT_INVALID` (AC-61.2).
  - Write this order into P1 and INV-28, and add a unit test.
  - Reserve inputs keep `AMOUNT_INVALID` for negatives (AC-32.9 only says "refused").

#### SAR-1-03 (major): the preview sequences show the Api calling the aggregate directly

- **Location:** SQ-03 steps 2–4 (`API->>Claim: PreviewReserve`, `Claim-->>SPA`); SQ-04 steps 2–6 (`API->>Claim: PreviewPayment`, `Claim->>Ex`).
- **Problem:** the diagrams bypass the Application layer. LLD-1 has the use cases `PreviewReserve` and `PreviewPayment`, and the "Architecture & Data Flow" section says previews run CP-1, CP-4 and CP-6. Under `sdd-workflow.md`, call order in code must match the diagrams, so these diagrams would license an endpoint that loads and calls the Domain itself.
- **Rule:** HLD-5.3 (Api references Domain only "to map results"); HLD-5.4 (orchestration lives in Application, never in endpoints); HLD-5.5 (SA-06); `.claude/rules/sdd-workflow.md` (Design & Architecture Conformance).
- **Required change:** redraw both previews as Api → `PreviewReserve`/`PreviewPayment` use case → `IClaimStore.Load` → aggregate method → figures, with no unit of work and no idempotency store. Show the 200 response going back through the Api.

#### SAR-1-04 (major): the transport controls contradict the HLD and would break demo mode

- **Location:** Security, "Other controls" ("HTTPS only with HSTS outside Development").
- **Problem:** the demo runs the API alone on `http://localhost:5080`, built in Release and typically not in the Development environment. HTTPS redirection with HSTS would redirect the demo to an unbound HTTPS port. HSTS would also persist in the browser for `localhost`.
- **Rule:** HLD-4 ("plain HTTP on the loopback interface only"); ADR-0013 §4; HLD-3.1.
- **Required change:**
  - Remove HTTPS redirection and HSTS. Keep loopback-only plain HTTP, and keep "HTTPS with the development certificate remains possible by configuration" as the ADR says.
  - Keep the other headers.
  - Point the CSP statement at the right source. HLD-7 does not define a CSP, so either name it as an LLD decision or drop the HLD citation.

#### SAR-1-05 (major): the database role split conflicts with seed-on-start and is not in the HLD

- **Location:** Security, "Database roles"; "Append-only enforcement", last bullet; Migration plan.
- **Problem:**
  - `protectyou_app` has only `SELECT` on `policy` and `repairer_network`. Yet HLD-4 step 4 and HLD-6.12 make the host seed an empty database on normal start, which needs `INSERT` on those reference tables, so first start fails under the app role.
  - The split needs two connection strings, while HLD-4 has one in user-secrets. It also needs a `GRANT` for every table in every migration. Neither is designed.
  - The LLD attributes "the application role has no TRUNCATE privilege" to HLD-7, which does not contain it.
- **Rule:** HLD-4 (deployment and configuration), HLD-6.12, HLD-9.18 (proportion), HLD-9.7 (triggers are the second line; the HLD does not require role separation).
- **Required change:** choose one of the following:
  - (a) Drop the role split. One role; append-only is enforced by code plus triggers, as HLD-9.7 already requires.
  - (b) Keep it. Then specify which connection the start-up seed-if-empty, the orphan sweep and the idempotency cleanup use; how the grants are applied in `0001`/`0002`; and the second user-secret. Raise it with the `solution-architect` as SA-Q3, because it changes HLD-4.

  Option (a) is the proportionate choice.

#### SAR-1-06 (major): the reference endpoint omits limits the SPA must enforce, so the SPA would hard-code business numbers

- **Location:** `ReferenceDataDto`; Angular "No business arithmetic" note (the SPA checks "length, amount pattern and decimals, file kind and size"); Security, "Input limits" ("the browser refuses more than 3 files").
- **Problem:** the DTO carries no `MaxDocumentsPerMessage` (H49, ui-spec D-15 "{n} of 3 documents") and no allowed file kinds. It merges `NoteText` and `MessageText` into one `Text` rule, although LLD-4 keeps them as separate configuration keys. As specified, the SPA must hard-code 3, the PDF/JPG/PNG list and one shared length.
- **Rule:** HLD-9.12 ("no business number or per-market list hard-coded anywhere else (Angular included: the SPA reads decline reasons, lengths and limits from a reference endpoint)"); HLD-6.6; H49.
- **Required change:** add `MaxDocumentsPerMessage`, `AllowedFileKinds` (or the accepted MIME types), and separate `NoteText` and `MessageText` `LengthRuleDto`s to `ReferenceDataDto` and to `models.ts`. Make `ReasonFieldComponent`, `AmountFieldComponent` and the attachment control read them from `ReferenceStore`.

#### SAR-1-07 (major): the TypeScript models live in the wrong folder

- **Location:** Angular "Folder layout" (`core/api/models.ts`); heading "TypeScript interfaces (`core/api/models.ts` …)".
- **Problem:** the repository rule and the HLD both fix the location of the DTO mirrors. Tasks generated from this LLD would break the rule, and `/verify-sdd-slice` checks it.
- **Rule:** `.claude/rules/angular-frontend.md` ("Keep TypeScript interfaces in `src/frontend/src/app/core/models/`"); HLD-6.13; HLD-9.16.
- **Required change:** move the models to `src/frontend/src/app/core/models/` (for example `core/models/api.models.ts`, split per area if preferred). Update the folder layout and the contract-test path.

#### SAR-1-08 (minor): the MVP Send does not re-check available to pay

- **Location:** P2 guards; INV-29 ("re-checked by `Claim.SendPayment` from `Authorised` (S2)" only).
- **Problem:** DR §4.7 says "Requested → Confirmed … Send. Re-checks available to pay" for the MVP as well. The floor rule (INV-23) makes a failure unreachable today, but the binding rule names the check, and it guards against future changes to the floor.
- **Rule:** DR §4.7 transition table, DOM-07, DOM-67.
- **Required change:** add the re-check, excluding the payment's own commitment, to P2 and INV-29 for MVP Send. Give it the same code (`PAYMENT_EXCEEDS_OUTSTANDING`), and add it to the E34 refusal list without the S2 label.

#### SAR-1-09 (minor): class, sequence and table signatures disagree

- **Location and required change:**
  - **(a)** `Claim.ReleasesOnClose()` returns `IReadOnlyList<Money>` with no cost type, but `MoneyReleaseDto(CostType, Amount)` and the `Closed` audit summary need one. Return a list of `(CostType, Money)`.
  - **(b)** INV-46 puts the attachment-count check in `Message.CreateOutbound`/`LogInbound`, but their signatures take no attachments. The SQ-09 note also says the count is checked "before any file is written", which would come before those factories run. Add the attachment facts, or a separate `Message.CheckAttachmentCount(int, snapshot)`, call it before the first file write, and show the call in SQ-09's message note.
  - **(c)** `ReserveMovement.Reason` is `string` in the class model but `reason text null` in the table; `Release` has no reason. Make it `string?`.
  - **(d)** In P1, "retry target" is checked last, after the figures. That contradicts LLD-2.5, where input values (5) come before figures (6). Move it before gross > 0.
  - **(e)** The `Claim` class has no creation factory, yet INV-42 says the currency is "set at creation by the seeder". Add an internal `Claim.Lodge(...)` (or equivalent) that the seeder uses, with the DOM-20/21 checks.
- **Rule:** `software-architect` checklist item 4 (diagram consistency); LLD-2.5.

#### SAR-1-10 (minor): preview and command must share one evaluation

- **Location:** `Claim.PreviewReserve`/`SetReserve`, `Claim.PreviewPayment`/`RequestPayment` (four separate public methods).
- **Problem:** HLD-5.5 and LD-06 say a preview runs "the **same** aggregate method as its command". Two independent implementations can drift, and then the D-10 confirmation shows figures that the command later contradicts.
- **Rule:** HLD-5.5 (SA-06), LD-06, DOM-67.
- **Required change:** state that each pair calls one private evaluator, for example `EvaluatePaymentRequest(...) → Result<PaymentPreview>`, and that the command applies the evaluated result. Add a unit test showing that preview figures equal the recorded payment.

#### SAR-1-11 (minor): closing two claims as duplicates of each other at the same time

- **Location:** SQ-05 note (Duplicate close); INV-16; SME-05.
- **Problem:** the `DuplicateRecorded` entry does not bump the original's version, which is correct (SME-05). But the original is read without a lock. Closing A as a duplicate of B while B is closed as a duplicate of A can then commit both, which breaks "the original … not itself closed as Duplicate".
- **Rule:** DR §4.2 duplicate details; INV-16; HLD-6.4.
- **Required change:** inside the close transaction, lock the original's row (`SELECT … FOR UPDATE` through `IClaimStore`, with no version bump) and re-check `CurrentOutcome`, or use an equivalent conditional check. Refuse with `DUPLICATE_ORIGINAL_INVALID` if it changed. Add one concurrency integration test.

#### SAR-1-12 (minor): history order inside one command is not deterministic

- **Location:** LD-04 (`Guid.CreateVersion7(now)` for every id from the same `now`); LLD-6 history order `occurred_at desc, id desc`.
- **Problem:** a command can write two audit events with the same `occurred_at`, for example `Approved` with `NotificationFailed`, or `Closed` with `DuplicateRecorded`. The random bits in a version 7 GUID then decide their order, so the failure entry can appear before the event that caused it.
- **Rule:** DOM-42 ("in time order"), DOM-78 (linked entry), HLD-6.4.
- **Required change:** add a deterministic tie-breaker. Either give `audit_events` an identity `sequence` (as LD-13 does for messages) and order by `(occurred_at, sequence)`, or define the write order and use it. Update `ix_audit_claim_time` and the history cursor.

#### SAR-1-13 (minor): stretch members appear unlabelled in MVP types

- **Location:**
  - `Payment` (`RequiresApproval`, `Authorise`, `Reject`), `PaymentStateChange` (`ThresholdInForce`, `AmountAtDecision`), `Claim` (`ApprovePayment`, `RejectPayment`), `BusinessDefaultsSnapshot` (`ApprovalThresholds`, `InMotorSurveyorThreshold`, `AgeingBuckets`): all unlabelled.
  - `ClaimSummaryDto.SurveyorAdvisory /* S4, false until built */`, `PaymentSummaryDto.AwaitingApproval`, `PaymentPreviewDto.RequiresApproval/ApprovalThreshold` and the TypeScript unions: these ship stretch fields in the MVP contract.
- **Rule:** HLD-9.17 ("Do not pre-build them in the MVP"); `sdd-workflow.md` (no API field without its scope).
- **Required change:** label every stretch member `S1`…`S4` in the class diagrams. State that stretch DTO fields, enum values and configuration keys are added only by their stretch task, together with migrations 0004/0005, and keep them out of the MVP OpenAPI document and `models.ts`.

#### SAR-1-14 (minor): several transitions have no sequence diagram

- **Location:** LLD-5. T2, T3, T5, T6–T8 (Withdrawn), P4 Cancel and `SetFollowUpDate` have no sequence.
- **Rule:** `software-architect` checklist item 4 ("every state transition appears in a state diagram and a sequence diagram").
- **Required change:** add one generic "simple versioned command" sequence (CP-1…CP-9 with a named domain method). Add a table mapping each of T1–T11, P1–P9 and `SetFollowUpDate` to its sequence, use case and endpoint.

#### SAR-1-15 (minor): appends have no domain role guard

- **Location:** `FileNote.Create`, `Message.CreateOutbound`/`LogInbound`, `DocumentRecord.Create`; INV-04 names only `Claim.EnsureAdjuster`.
- **Problem:** the Manager is blocked from appends only by the endpoint policy. HLD-6.1 and NFR-11 want two layers, and the DR §4.3 matrix says Manager → "Add a note, message or document: No".
- **Rule:** HLD-6.1 (authorization in two layers), DOM-63, INV-04.
- **Required change:** each append factory refuses a non-Adjuster with `ROLE_NOT_PERMITTED`. Extend INV-04's owner list and add a unit test for each factory.

#### SAR-1-16 (minor): upload and authentication-error paths are under-specified

- **Location and required change:**
  - **(a)** CP-3's fingerprint for multipart E38, E39 and E40: say how the canonical body is formed (form fields plus a SHA-256 of each file computed while streaming), and when the key check happens relative to the file write. Say what happens on `IDEMPOTENCY_KEY_REUSED` after the files are written: delete them.
  - **(b)** SQ-09: say how the size is known while streaming (count bytes, abort at the limit plus one), and add the CP-8 path. On a unique violation of the idempotency key, delete this request's files and replay. Do not return 500.
  - **(c)** Map Kestrel's request-size `BadHttpRequestException` (413) to a ProblemDetails `DOCUMENT_TOO_LARGE` body.
  - **(d)** Produce the 401 `UNAUTHENTICATED` ProblemDetails explicitly, as the authentication challenge or through the same `IAuthorizationMiddlewareResultHandler`.
  - **(e)** `problemInterceptor` must not treat E01's 401 `SIGN_IN_FAILED` as an expired session.
- **Rule:** HLD-6.2, HLD-6.3, HLD-6.10, ADR-0005, ADR-0009, NFR-07.

#### SAR-1-17 (minor): list page size above the agreed range

- **Location:** LLD-6 (`pageSize` default 50, **max 100**).
- **Rule:** HLD-6.13 ("server-paged (25–50 rows)"); SDN §6.4(1).
- **Required change:** cap `pageSize` at 50, and return 400 `VALIDATION_FAILED` outside 1–50.

#### SAR-1-18 (minor): the market list is hard-coded outside the configuration seam

- **Location:** `ck_policies_market` CHECK (UK, IE, FR, AU, US, IN); LLD-4 validator "six markets present" and "`InformationNotProvided` excludes IN".
- **Problem:** adding a market becomes a migration plus a code change. The H42 decline-reason exclusion is frozen in the validator instead of being a configuration value.
- **Rule:** DR §4.9 ("adding a market does not change the rules"); HLD-6.6; NFR-15; HLD-9.12.
- **Required change:**
  - Drop the market CHECK, or validate market codes against the configured list at seed time.
  - Make the validator check consistency (every market's currency is configured; every excluded market exists), not a fixed list.
  - If the `solution-architect` wants the six markets pinned for the demo, record it under SA-Q4.

#### SAR-1-19 (minor): `Money.Parse` sets no upper bound

- **Location:** LLD-2.1 notes; schema `numeric(18,4)`.
- **Problem:** an input with more than 14 integer digits overflows the column, or `decimal` overflows first. Either way the user gets a 500, not a refusal.
- **Rule:** HLD-5.6 (expected refusals are values), NFR-03, DOM-16.
- **Required change:** `Money.Parse` refuses amounts beyond the column precision with `AMOUNT_INVALID`, and a unit test covers the boundary.

#### SAR-1-20 (minor): seed outline and generated values

- **Location:** "Seed outline"; `payeeMaskedLabel` ("generated").
- **Problem:**
  - The masked label must not change between reloads or screens, and no derivation is specified.
  - Seed rows contradict the ACs that name them. AC-24.1 has `UK-MOT-000101` with Expense paid GBP 250.00, whereas the seed gives "excess 250.00". The AC-34.x and AC-36.x figures assume excess GBP 500.00.
- **Rule:** FR-127, DOM-70, FR-129…FR-132, DOM-59.
- **Required change:** derive the label deterministically from the payee id, for example 4 digits from a stable hash, and say so. Align the named seed claims with the ACs that reference them, or state that the seed table defers to the AC values.

#### SAR-1-21 (minor): Angular implementation details that cannot work as written

- **Location:** Signal state tree; Stores table; "TypeScript interfaces" closing paragraph.
- **Required change:**
  - **(a)** `ClaimStore.claimNumber: input signal`: `input()` exists only on components and directives. Make it a `signal` set by `ClaimPageComponent` from its routed `input()`.
  - **(b)** `/claims/:claimNumber/transfer` is not a child of `ClaimPageComponent`, so "ClaimStore reused" is a second instance. Either say so, or make the transfer page a child route.
  - **(c)** `httpResource` has no debounce. Specify the debounced request signal, for example a `linkedSignal` or a `toSignal(toObservable(x).pipe(debounceTime(300)))` source.
  - **(d)** The Vitest contract test cannot read TypeScript interfaces at runtime, because they are erased. Name the mechanism, for example the TypeScript compiler API from the CLI's existing `typescript` dev dependency, or a checked JSON key list. Do not add a package outside HLD-8.2.
- **Rule:** `.claude/rules/angular-frontend.md`; HLD-6.14; HLD-8.2.

#### SAR-1-22 (minor): editorial and citation errors

- **Required change:**
  - Migration `0001` says "seven schemas", but there are eight including `platform`.
  - The API conventions cite HLD-6.5 for money; it should be HLD-6.7.
  - The migration plan cites HLD-5.6 for `migrate`; it should be HLD-4 / ADR-0013.
  - LLD-7's sweep cites HLD-6.6; it should be HLD-6.10.
  - E35 says "as E34", which wrongly includes S2 `PAYMENT_EXCEEDS_OUTSTANDING`.
  - E22 says "same as E33", which wrongly includes 412 and 428.
  - The `AdjusterOnly` policy row says "transfer page reads through E11", but E11 is `Authenticated`.
  - LLD-0 refers to H1–H46 in the inputs line, while H47–H49 are applied.
- **Rule:** traceability (`software-architect` checklist items 3 and 4).

### Checked and found sound

- **Layering (HLD-5, HLD-9.1, HLD-9.2):**
  - Four projects; Domain and Application are BCL only. `TimeProvider` stays in Application and Infrastructure; the Domain receives `CommandContext`.
  - No mediator, no generic repository, no mapping package. EF maps entities directly with private setters (LD-15).
  - One `DbContext`, one schema per module, and `platform` as the SA-02 exception.
- **Aggregate boundary (HLD-9.3):** `Claim` owns status, assignee, follow-up, reopen count, claimant, loss, reserve movements and payments with their state history. Notes, messages, documents, letters and audit events are separate append-only records. Policy and payees are read-only inputs.
- **Command pipeline (HLD-6.3, ADR-0003):**
  - CP-1…CP-9 follow the mandated order: key, then version, then rules, then one transaction. CP-8 re-checks the key after a concurrency failure or a unique violation.
  - Refusals are not stored. Keys are scoped per actor. Appends skip If-Match. Previews store nothing and take no key.
  - Natural idempotency of Send and Cancel (LD-09) records nothing and does not bump the version. Same-total reserve is a no-op after the guards (SME-06).
- **Concurrency and money serialisation (DOM-49, DOM-50, DOM-51, EC-25, EC-34):**
  - Every payment step bumps the version through `Touch`, enforced by an EF concurrency token (`UPDATE … WHERE version = expected`).
  - The `ux_audit_claim_version` partial unique index makes "who changed it" (LD-03) unambiguous, with no stored derived column.
  - The aggregate is loaded before the transaction, which is safe because the version check at save rejects decisions made on a moved claim.
- **Claim state machine (LLD-3.1)** matches DR §4.2 exactly:
  - T1–T11 cover every allowed transition; Settled only from Approved.
  - Reopen is allowed for every outcome; take over only on open, assigned, other-assignee claims.
  - Closing releases only cost types with something left and records no zero-value release (`ck_rm_release`, `ck_rm_nonzero`).
  - The side-effect table (assignee, follow-up, closure, reopen count) agrees with DR §4.13 and DOM-35.
- **Payment state machine (LLD-3.2)** matches DR §4.7 including Stretch 2:
  - Final states are final. P3 is refused while the payment awaits approval (AC-67.1).
  - `Authorised` counts as waiting in the floor, available to pay, remaining excess and `PAYMENT_PENDING`.
  - Retry linking and one retry per failure (`ux_payments_retry_of`).
  - The `payments_guard` trigger (LD-08) keeps ledger fields immutable.
- **Guard order (LLD-2.5)** yields each AC's stated message: `PAYMENT_PENDING` before the close details (AC-20.4), `TAKE_OVER_NOT_ALLOWED` (AC-29.5), `NOT_ASSIGNEE` before status.
- **Money (HLD-6.7, ADR-0011):**
  - `Money` value object, decimal strings on the wire, minor units from configuration, `numeric` columns.
  - Excess split per DOM-87…91 matches the worked example. Derivations of reserve, paid, waiting, outstanding, available, incurred, floor and remaining excess match DOM-06, 08, 68 and 88.
  - No cross-currency field. `MoneyPipe` passes the decimal string to `Intl.NumberFormat`, `en-IN` for INR only.
- **Error model (HLD-6.2, ADR-0009, SDN §1.10):**
  - Every SDN §1.10 code is present with the HLD status. Every "design" EC row from EC-06 to EC-57 has a named code and exact wording.
  - The 409/422 split is consistent. ProblemDetails extensions match HLD-6.2.
- **Flags (ADR-0006, DOM-36):**
  - Seven predicates over `ClaimFlagFacts` follow DR wording rather than the older SDN wording for (g): Indemnity only, since pick-up or reopen, Release excluded.
  - Strict 48-hour cut-offs; inclusive cover dates (DOM-18); (b) on closed claims; (i) open only.
  - The advisory is excluded from ordering and counts (AC-69.6). The fallback follows SA-05 in two steps.
- **Schema against NFR-12:**
  - Indexes required by HLD-9.15 are present: assignee+status, follow-up (partial), payment status+requested, unique claim number, message thread, audit claim+type+time for (g) and the closed instant.
  - Three list statements run in one `REPEATABLE READ` snapshot (SA-03). History uses a keyset.
  - CHECK constraints encode DOM-20, 35, 54, 87 and DOM-02's closure shape.
- **Append-only (HLD-9.7, DOM-10, DOM-41):** triggers on every ledger and evidence table. `reseed` uses statement-level `TRUNCATE`. No update or delete endpoints.
- **Letters (DOM-75…78):** same-transaction records; one letter per (trigger event, recipient) with a unique index; `NotificationFailed` with no actor, linked by `related_event_id`; no letter on replay; repairer advice content per DOM-77; no vendor letter.
- **Documents (HLD-6.10, ADR-0005, SA-04):** port, streaming, content sniffing by signature, write then commit, orphan sweep, storage outside OneDrive; the per-message cap and the derived request limit; messages all-or-nothing with no separate `DocumentAttached` event.
- **Authorization (HLD-6.1, NFR-11):**
  - Fallback authenticated policy, Adjuster-only and Manager-only policies, actor from the token only (AUTH-ACTOR test), per-tab `sessionStorage`.
  - The matrix covers E01–E45. Test counts are correct: 39 MVP endpoints × 2 for 401; 22 for the role 403; 11 for the assignee 403. The reflection coverage test guarantees no endpoint is missed.
- **API standards:** Minimal API groups, `TypedResults`, OpenAPI from `Microsoft.AspNetCore.OpenApi`, `Cache-Control: no-store`, 201 + `Location` for payment requests, ETag on every versioned response.
- **Angular (HLD-6.14):**
  - Standalone components, zoneless, Signals, `httpResource` for reads, `HttpClient` for commands, two interceptors, functional guards, lazy routes.
  - Idempotency key per confirm step, reused on retry; "Check again", never "Pay again" (SQ-11, DOM-58).
  - No business arithmetic: previews, releases, financials, flags, age and allowed actions all come from the server. Vendored fonts per SA-01.
- **Dependency envelope (HLD-8.2):** no package outside the allow-list. `PasswordHasher<User>`, bearer token, data protection and ProblemDetails are all from the shared framework.
- **Traceability:** LLD-8 covers all 69 user stories (US-01…US-69) with domain element, endpoint, component and sequence. LLD-9 maps every in-scope DOM group to an owner. Stretch items are separated by label and migration, apart from SAR-1-13.
- **UI spec:** every screen S-01…S-12 and dialog D-01…D-22 has a component, endpoint and store. D-09 and D-10 figures come from E21 and E22, and D-22 is handled by `StaleChangePanelComponent`.

### Domain questions for `insurance-domain-expert` (not decided here)

| ID | Question | Why it matters to the LLD |
|---|---|---|
| DQ-1 | A Settled claim is reopened for a late vendor invoice (DOM-03, EC-38). Expense is paid in `InAssessment`. The claim can then close only as Settled (DOM-02, AC-24.4), Settled is allowed only from `Approved`, and approving needs Indemnity outstanding above zero (DOM-81). So the adjuster must raise the Indemnity reserve above paid just to approve and close, which records an artificial reserve movement. Is that the intended business path, or should a different close path apply here? | INV-09, INV-13, T9 and the seed are built exactly to the current rules; a different answer would change them. |
| DQ-2 | Stretch 2: does flag (i) "payment Requested for more than 48 h" apply to a payment **awaiting approval**? The adjuster can only cancel it, and DOM-69(7) says flags are unchanged. | `OldestRequestedPaymentAt` counts it today. |
| DQ-3 | Retry of a Failed Indemnity payment after the claim has gone back to `InAssessment`. SME-02 lets a retry change cost type, but LLD-2.6 offers Retry only "when the claim's status allows requesting that cost type". Should Retry be offered (as an Expense payment) or hidden? | `AllowedActionsPolicy.ForPayment`, D-10 retry mode. |
| DQ-4 | Is the server-side record of a request's response, kept up to 24 h to answer retries, an "operational record" under DOM-45 and FR-128, so that it must not hold claimant contact data? | SAR-1-01, together with SA-Q1. |
| DQ-5 | A second, separate Send of an already Confirmed payment, from a stale view with a new key, gets "Updated by {name} at {time}…" (412) rather than the original result. No second transfer can happen. Is that acceptable under DOM-72 and R19, which concern a repeat of the same instruction? | Pipeline order is fixed by ADR-0003; this only confirms the behaviour. |

### HLD items for `solution-architect` (not changed here)

| ID | Item |
|---|---|
| SA-Q1 | HLD-6.3 and ADR-0003 say the stored *original response* is returned on replay. HLD-9.1 says `platform` holds no business data, and DOM-45 bars personal data from operational records. Decide the stored shape: (a) a reference plus re-assembly, (b) a body with personal fields removed and re-hydrated, or (c) a documented exception. See SAR-1-01. |
| SA-Q2 | HLD-6.13 and HLD-9.5 say "every command response returns the updated claim summary". The LLD returns `AppendResponse { item, flags }` for appends (ui-spec §10.2), so that an append never advances the stale-check version. Confirm that "command" here means versioned commands only, or amend the wording. |
| SA-Q3 | The LLD introduces two PostgreSQL roles (migrator and app) and two connection strings, neither of which is in HLD-4 or HLD-7. Accept and amend HLD-4, or reject. See SAR-1-05. |
| SA-Q4 | Should the six markets be pinned for the demo (a DB CHECK and a validator), or kept purely table-driven per NFR-15 and DR §4.9? See SAR-1-18. |

### Status of earlier findings

None. This is round 1.

## Round 2 (2026-12-15)

Reviewed: LLD revision 3, the lead engineer's "Round 1 response" table (LLD-10), the solution-architect's SA-Q1…SA-Q4 decisions and SAR-1-04 note (HLD-4, 6.3, 6.6, 6.13, 9.1; ADR-0003 point 7, ADR-0013 point 4), the SME answers DQ-2…DQ-5, and product-owner decision H50 (DOM-81, DOM-36(g), FR-27, FR-100, AC-18.5, EC-06).

### Verdict: APPROVED

Counts: 0 blocker, 0 major, 6 minor. Every Round 1 finding is resolved in the design text itself, not only in the response table (closure table below). The six minors below do not block approval. The `lead-engineer` should fix them in the next edit of `design.md`, before the `project-manager` derives `tasks.md` from it. SAR-2-01 matters most, because a contract check would fail on it.

### Findings

#### SAR-2-01 (minor): stretch members are still inside the MVP C# records, so the contract check would fail
- **Where:** API Contracts, DTOs. `ClaimSummaryDto.SurveyorAdvisory /* S4 only, absent in MVP */`, `PaymentSummaryDto.AwaitingApproval /* S2 only */`, `PaymentPreviewDto.RequiresApproval` and `ApprovalThreshold /* S2 only */`.
- **Problem:** these are positional record parameters. A positional member cannot be "absent in MVP": whoever builds the record as written also builds the S2/S4 fields. The TypeScript mirror correctly leaves them out (`/* S4: surveyorAdvisory */`, `/* S2: … */`). As a result, `check-api-models.mjs`, which compares `api.models.ts` with the OpenAPI document, would report extra properties in the MVP build.
- **Rule:** LD-18, API Conventions ("absent from the MVP contract"), HLD-9.17 (no pre-build), SAR-1-13.
- **Change:** remove the four members from the MVP record definitions. Write them as comments in the TypeScript style, for example `// S4 adds: bool SurveyorAdvisory`, so that the C# and TypeScript definitions match one to one.

#### SAR-2-02 (minor): the Retry-unavailable condition is generic, but its text is Indemnity-only
- **Where:** LLD-2.6, payment row `Failed`, no linked retry (line 1422). Also `PaymentSummaryDto.RetryUnavailableReason`.
- **Problem:** the condition is "the claim's status does not allow the failed payment's cost type". The only text is "Indemnity can be paid only on an approved claim…". Expense is allowed in every assignee state (`InAssessment`, `AwaitingInformation`, `Approved`), so today only Indemnity can reach this case. The design should say so, rather than leave a generic condition with a text that is wrong for any other case. The field is traced to FR-65 and DQ-3, which is acceptable.
- **Rule:** FR-65, DQ-3, LLD-2.7 (wording owned by one catalogue).
- **Change:** state the condition as "failed payment is Indemnity ∧ status ≠ `Approved`". State that `retryUnavailableReason` is null in every other case. Put the text in the LLD-2.7 wording catalogue, or in the same place as the other server-owned strings, so it is not defined inline.

#### SAR-2-03 (minor): the own-Send `STALE_VERSION` variant is chosen too broadly, and its citation is wrong
- **Where:** CP-5 (Architecture, CP table) and the LLD-2.7 row for `STALE_VERSION` (own Send, DQ-5).
- **Problem 1, condition:** "target payment already Confirmed and its PaymentSent actor is the caller" is also true when a colleague changed the claim after the caller's Send. Example: A sends payment 3, then B takes over, then A's second tab sends payment 3. A would be told only "already sent by you … Refresh". The fact that B now holds the claim is hidden, while EC-24 and AC-29.x require the 412 to name the latest change.
- **Problem 2, citation:** the row cites EC-25, which is the pick-up race. The repeated Send is EC-33 (DOM-72).
- **Rule:** EC-24, EC-33, DOM-49, DOM-72, FR-113.
- **Change:** use the variant only when the audit event at the claim's current version is that payment's `PaymentSent` by the caller. Otherwise return the generic `STALE_VERSION` naming the latest change. Cite EC-33.

#### SAR-2-04 (minor): no-change responses and payment replays are described in two different ways
- **Where:** SQ-12 branch "no change, LD-09 or same reserve total"; the note under SQ-03 (line 1796); CP-7; the Status code rules.
- **Problem 1:** the note under SQ-03 says the same-total response "is still stored as an idempotent response". SQ-12's no-change branch stores nothing. CP-7 creates the record only inside the change transaction. A developer cannot tell whether a no-change request writes an idempotency record. The difference is observable: a second request with the same key and a different body gives 422 `IDEMPOTENCY_KEY_REUSED` only if a record exists.
- **Problem 2:** a replay of E33 returns the stored 201, but nothing says it also sets `Location: …/payments/{n}` from `resource_ref`.
- **Rule:** CP-3, CP-7, DOM-11, EC-32; HLD-6.3 (SA-Q1); API Conventions.
- **Change:** choose one behaviour: store the record for a no-change outcome in its own short transaction, or store none. Show it in SQ-12 and CP-7 and align the note under SQ-03. Add to the Status code rules that a replayed 201 for E33 carries `Location` built from `resource_ref`.

#### SAR-2-05 (minor): every oversized request body is reported as `DOCUMENT_TOO_LARGE`
- **Where:** Status code rules ("Request body over the endpoint's Kestrel limit → 413 `DOCUMENT_TOO_LARGE`"); Security, Input limits.
- **Problem:** the 1 MB default limit applies to every JSON endpoint, including notes, reasons and payments. A note body over 1 MB would then be refused with a document code and its document message.
- **Rule:** LLD-2.7 (one code, one meaning), SDN §1.10, NFR-03 (plain refusal text).
- **Change:** map the Kestrel 413 to `DOCUMENT_TOO_LARGE` only on E38–E40 (and S3 E45 if it takes files). On every other endpoint, return 413 ProblemDetails with a code from the LLD-2.7 catalogue. If a new code is needed, add it there with its SDN §1.10 trace.

#### SAR-2-06 (minor): editorial and consistency points
- (a) `Claim.Lodge(LodgeFacts facts, …)` (line 865): `LodgeFacts` is not defined in the class diagram or the notes (SAR-1-09 (e)). Add its members: claimant, policy, loss facts, reported instant, claim number.
- (b) The snapshot key is `AllowedFileKinds` (`Pdf`, `Jpeg`, `Png`, LLD-4). The DTO field is `ReferenceDataDto.AllowedContentTypes` (strings). State the mapping, for example `application/pdf`, `image/jpeg`, `image/png`, and where it is done, so the SPA's file check (HLD-9.12) and `FileSignature` use one list.
- (c) In the Signal state tree, the edge `CL --> TS` suggests the transfer page derives from the claim page's `ClaimStore`. The store table says the transfer page has **its own instance** (SAR-1-21). Remove the edge, or relabel it "same class, separate instance".
- (d) The H50 seed row (line 2797) has no claim number, while every other seed row has one. AC-18.5 tests and demo scripts need a stable number. Assign one in the market and sequence scheme of FR-124.

### Round 1 closure

| Finding | Resolved? | Note |
|---|---|---|
| SAR-1-01 (major) | Yes | LD-05, CP-3/CP-7/CP-8: the record holds an outcome reference only (`resource_type`, `resource_ref`, `committed_version`), with no body. The schema row says so explicitly. AUTH-PRIVACY and the migration privacy test cover it. Matches HLD-6.3 and ADR-0003 point 7 (SA-Q1). |
| SAR-1-02 (major) | Yes | LLD-2.1 notes, INV-28 and P1: a signed negative gross returns `PAYMENT_AMOUNT_NOT_POSITIVE` before `Money.Parse`. E22 and E33 list it. SQ-04 shows it. |
| SAR-1-03 (major) | Yes | SQ-03 and SQ-04 go Api → `PreviewReserve`/`PreviewPayment` use case → `ClaimStore` → aggregate, with no unit of work. |
| SAR-1-04 (major) | Yes | Security "Transport and headers": no HTTPS redirection and no HSTS in any environment. Agrees with HLD-4 and ADR-0013. |
| SAR-1-05 (major) | Yes | One login role and one connection string (Database access; append-only enforcement), per SA-Q3. `reseed` uses TRUNCATE. |
| SAR-1-06 (major) | Yes | `ReferenceDataDto` has `NoteText`, `MessageText`, `MaxDocumentsPerMessage`, `AllowedContentTypes`. `ReferenceStore` exposes them, and the form controls read them. Mapping detail in SAR-2-06 (b). |
| SAR-1-07 (major) | Yes | `core/models/api.models.ts` (folder layout and interfaces heading). |
| SAR-1-08 | Yes | INV-29 and P2: every Send re-checks net against available to pay, excluding the payment's own commitment. Shown in SQ-04 and SQ-10. E34 lists the 422. |
| SAR-1-09 | Yes | `ReleasesOnClose` returns `CostTypeRelease`; `Message.CheckAttachmentCount` is first (INV-46); `ReserveMovement.Reason` is nullable; the P1 order is fixed; `Claim.Lodge` added. `LodgeFacts` is undefined, see SAR-2-06 (a). |
| SAR-1-10 | Yes | LD-19: private `EvaluateReserve` and `EvaluatePayment`, used by preview and command (class diagram, SQ-03, SQ-04). |
| SAR-1-11 | Yes | INV-16 and the note under SQ-05: `LockDuplicateCandidate` (`FOR UPDATE`, no version bump) and a re-check inside the transaction. |
| SAR-1-12 | Yes | LD-16: `audit_events.sequence`, order (occurred_at desc, sequence desc), keyset cursor, index `ix_audit_claim_time`. |
| SAR-1-13 | Partly | Class diagrams, TypeScript and the catalogue are labelled. The C# DTO records still carry stretch members, see SAR-2-01. |
| SAR-1-14 | Yes | SQ-12 (generic CP-1…CP-9) plus the transition-to-sequence mapping table. T2, T3, T5, T8, P4 and follow-up date are covered, and every row names its method, use case and endpoint. |
| SAR-1-15 | Yes | INV-04: the append factories refuse a non-Adjuster. SQ-09 shows the check. |
| SAR-1-16 | Yes | Multipart fingerprint paragraph; byte counting and abort in SQ-09; CP-8 delete-then-replay in SQ-09; Kestrel 413 as ProblemDetails (scope issue in SAR-2-05); `OnChallenge` 401; interceptor exemption for E01. |
| SAR-1-17 | Yes | LLD-6: `pageSize` 1–50; history `limit` 1–50; outside the range gives 400. |
| SAR-1-18 | Yes | `ck_policies_market` dropped; the validator checks consistency only (SA-Q4). |
| SAR-1-19 | Yes | `Money.Parse` accepts at most 14 integer digits. |
| SAR-1-20 | Yes | LD-17 deterministic masked label; seed rows follow the ACs, which are declared governing; H50 row added (missing number, see SAR-2-06 (d)). |
| SAR-1-21 | Yes | `claimNumber` signal set from the routed input; separate transfer-page instance (diagram edge, see SAR-2-06 (c)); `toSignal(toObservable(...).pipe(debounceTime(300)))`; contract check uses the TypeScript compiler API with no new package. |
| SAR-1-22 | Yes | Citations corrected as listed (eight schemas, HLD-6.7, HLD-4 / ADR-0013, HLD-6.10, E22 and E35 refusal lists, inputs line H1–H50). |

### Checked in Round 2 and found sound
- **Replay with the current ETag (SA-Q1):** the replay body and the ETag are both re-assembled from the current state. The SPA's `baseVersion` therefore always matches what it shows, and a replay cannot lead to a silent overwrite: a later command still goes through CP-5. Consistent across CP-3, SQ-08, SQ-11, SQ-12, the API Conventions and the Status code rules.
- **H50 across the design:** the same condition, `ReopenCount > 0` with net Confirmed Indemnity paid above zero, is used in INV-09, T4, the flag (g) predicate (`IndemnityPaid` = sum of net Confirmed Indemnity) and the facts projection. INV-13 and T9 give the late-invoice path to Settled with no Indemnity reserve movement. The seed row and AC-18.5 agree. `IndemnityPaid` is an MVP fact, separate from the S4 additions. No contradiction with DOM-81 or DOM-36(g).
- **DQ-2:** `OldestRequestedPaymentAt` includes S2 payments awaiting approval and excludes `Authorised`. The S2-only text is marked as S2.
- **DQ-5:** the own-Send variant is present (scope correction in SAR-2-03).
- **SA-Q2:** appends return `AppendResponse { item, flags }` without advancing `baseVersion`, consistently in the API Conventions, the store table and the Signal tree.
- **Read side (LLD-6), document storage (LLD-7), traceability (LLD-8, LLD-9), Security matrix and test sets:** complete for US-01…US-69. AUTH-COVERAGE guards against an endpoint missing from the 401 table.

### Status of earlier findings
All 22 Round 1 findings are closed: 21 resolved, and SAR-1-13 resolved except the remainder carried forward as SAR-2-01. No blocker or major finding is open.

## Round 2 closure (2026-12-15, LLD revision 4)

| Finding | Closed? | Note |
|---|---|---|
| SAR-2-01 | Yes | The four stretch fields are now comments in the C# records: `// S4 adds: bool SurveyorAdvisory`, `/* S2 adds: bool AwaitingApproval */`, `// S2 adds: bool RequiresApproval, MoneyDto? ApprovalThreshold`. They match the TypeScript mirror one to one, so `check-api-models.mjs` has nothing extra to report in the MVP build. The «S2»/«S4» members in the domain class diagrams stay labelled, as LD-18 requires. |
| SAR-2-02 | Yes | LLD-2.6 now reads "Indemnity ∧ status ≠ `Approved`", says Expense cannot reach the case, and makes `retryUnavailableReason` null in every other case. The text is in the LLD-2.7 catalogue as `RETRY_INDEMNITY_NOT_APPROVED`, marked "server-owned text, not a refusal", traced to DOM-09, DOM-71 and DQ-3. The API field trace is updated. |
| SAR-2-03 | Yes | CP-5 uses the own-Send text only when the audit event at the claim's **current** version is that payment's `PaymentSent` by the caller. In every other case, including a take-over after the caller's Send, the generic text names the latest change (EC-24, AC-29.x). The rule is deterministic: it reads the single event LD-03 already reads, so no extra query is needed. The LLD-2.7 row now cites EC-33. No regression: a repeat with the same key still replays at CP-3, before CP-5 runs. |
| SAR-2-04 | Yes | One behaviour everywhere. CP-7, the SQ-12 branch ("no transaction, no idempotency record") and the note under SQ-03 all say that a no-change outcome opens no transaction and writes no record. Consequence, accepted: if a no-change response is lost and a colleague changes the claim before the retry, the retry gets 412. Nothing was done, so the 412 is truthful. EC-32 is not affected, because a payment request always creates a payment and never takes the no-change path. The Status code rules now give the replayed 201 of E33, and replayed appends, a `Location` built from `resource_ref`. |
| SAR-2-05 | Yes | `DOCUMENT_TOO_LARGE` applies only on E38–E40 (and E45 if it takes files). On every other endpoint the response is `REQUEST_TOO_LARGE` (413, "This request is too large."). The change is consistent across LLD-2.7, the paragraph after the CP table, the Status code rules and Security "Input limits". SQ-09 is still correct, because E40 is a document endpoint. **Check against HLD-6.2:** the HLD 413 row reads "File over 10 MB … LLD names the codes", so naming 413 codes is the LLD's job, and the new code adds no field, column or package. The row itself is about files only, so a generic oversized body sits just outside its wording. This is not a contradiction, but the `solution-architect` may wish to note it at sign-off. |
| SAR-2-06 | Yes | (a) The LLD-2.1 notes define `LodgeFacts` (number, policy id, claimant, loss, reported instant). (b) There is one kind-to-MIME table in `DetectedFileKind`, shared by `DocumentFileRules`, `documents.content_type` and `ReferenceDataDto.AllowedContentTypes` (LLD-4). (c) The Signal tree edge now reads "same class, separate instance". (d) The H50 seed claim is `UK-MOT-000180`, which is used by no other seed row and follows the FR-124 format. |

No regression found. The `RETRY_INDEMNITY_NOT_APPROVED` and `REQUEST_TOO_LARGE` catalogue rows follow LLD-2.7's format. The status header (line 615) correctly records revision 4. One stale line, not a finding: the DQ-3 row of the historical "Round 1 response" table still gives the old generic condition. It is a record of revision 3, and LLD-2.6 is authoritative.

**The verdict stands: APPROVED.** All SAR-1 and SAR-2 findings are closed; no blocker, major or minor finding is open.

## Round 3 (delta) (2026-12-15, LLD revision 5)

Scope: only the revision 5 delta listed in LLD-10 "Security and business-fit response":
- LD-20 and LD-21;
- the Security subsections "Environments, binding and start-up checks", "Non-API endpoints", "Other controls" and "Supply chain and CI";
- LLD-7 (streaming upload, root validation, sweep, file names);
- the AUTH-401 variants, AUTH-403-ASSIGNEE (previews), AUTH-SCOPE, AUTH-NONAPI and AUTH-HOST;
- `ROUTE_NOT_FOUND` and `REQUEST_TOO_LARGE`;
- `SectionCountsDto`;
- the seed additions and SME-08.

I checked the delta against the solution-architect's HLD-4 notes ("Environments, binding and secrets", "Continuous integration"), HLD-6.13, HLD-8.2 (SEC-14) and ADR-0014.

### Verdict: APPROVED

Counts: 0 blocker, 0 major, 5 minor.

The delta conforms to the HLD:
- **Environments and start-up:** the environment allow-list, fail-fast, `reseed` guard, loopback binding, `AllowedHosts`, non-superuser role and unhandled-error shape match the HLD-4 table and bullets one for one.
- **CI:** the workflow matches ADR-0014 points 1–5: triggers, `contents: read`, three SHA-pinned actions, a digest-pinned `postgres:18`, `Development`, a throwaway password, and E2E kept local.
- **OpenAPI:** export through a test, with no `ApiDescription.Server`, as in HLD-6.13.
- **LD-20:** matches the product owner's SEC-OQ-2 decision and closes BF-02. The `blob:` contradiction is gone, because documents are now download-only.
- **New codes:** `ROUTE_NOT_FOUND` is a catalogue code traced to SEC-03. It adds no field or column.
- **`SectionCountsDto`:** traced to the decision on ui-spec OQ-UI-19. C# and TypeScript match.
- **Seed:** the additions name the four DOM-59 scenarios of BF-03.
- **Previews:** refusing a non-assignee is not a new rule, since `EvaluateReserve` and `EvaluatePayment` already share the command guards (LD-19). E21 and E22 now also appear in AUTH-403-ASSIGNEE, and the count of 13 is correct (E21, E22, E24–E28, E31–E36).

The five minors do not block approval. They should be fixed in the next LLD edit. Because `tasks.md` now exists in the folder, the `project-manager` should also carry the fixes into the affected tasks before the Phase 2 gate.

### Findings

#### SAR-3-01 (minor): section counts go stale after appends, and the field is untraced in two places
- **Where:**
  - LD-21;
  - the DTO "Fields traced" line (line 3116);
  - the LLD-6 row "Claim summary (E11)", column "Statements";
  - the `ClaimStore` row of the store table.
- **Problem 1:** appends return only `{ item, flags }` (SA-Q2), so `summary.sectionCounts` is not refreshed after an append. LD-21 says the tab switches to the loaded list's length "when the affected section reloads", but an outbound message or logged reply with files changes **two** counts: Messages and Documents. If the Documents section has not been opened, its tab keeps the old count. The same applies to Notes after E37 and Documents after E40 when that section is closed.
  - Reloading E11 to fix this is not allowed, because it would move `baseVersion` on an append (ui-spec §10.2).
- **Problem 2:** `sectionCounts` is missing from the "Fields traced" sentence.
- **Problem 3:** LLD-6 still lists the E11 statements as "aggregate load + read model". The five counts are extra work in every summary assembly, including every command response (NFR-12h).
- **Rule:** LD-21, SA-Q2, ui-spec §10.2, HLD-6.13 (every field traced), NFR-12h.
- **Change:**
  - Specify, per append endpoint, how each affected count is refreshed without touching `baseVersion`. Either reload every affected section resource (E37 Notes; E38/E39 Messages and, with files, Documents; E40 Documents), or have `applyAppend` adjust the counts by the number of items created. Counting is display only, as LD-21 says.
  - Add `sectionCounts` (LD-21, OQ-UI-19) to the field trace.
  - State in LLD-6 how the counts are read. One grouped statement, or count subqueries inside the read-model projection, keeps the statement count fixed.

#### SAR-3-02 (minor): two AUTH-NONAPI cases cannot run where the tests run
- **Where:** AUTH-NONAPI; "Non-API endpoints" (the SPA fallback and static assets are mapped in `Demo` only); HLD-4 table (integration tests run as `Development`); CI steps (step 7 `dotnet test` runs before step 9 `ng build`).
- **Problem:** "deep link without a token → 200 `index.html` with the LD-20 CSP" and "static bundle without a token → 200" need the SPA fallback and the built SPA. Neither exists in a `Development` `WebApplicationFactory` run, and in CI the SPA is not yet built when the tests run. As written, these two cases fail or are skipped, and the CSP-on-fallback guarantee goes untested in CI.
- **Rule:** HLD-4 environment table; ADR-0014 point 3; LD-20 (CSP on every `index.html`, the fallback included).
- **Change:** choose one approach and state it.
  - (a) Run these two cases in a factory configured as `Demo`, with a fixture web root holding a minimal `index.html` and one asset. Say how the static-assets mapping is satisfied without the SPA build.
  - (b) Move them to the local Playwright `Demo` check, which already visits every screen for LD-20, and keep only the two `/api` cases in AUTH-NONAPI. Adjust the count.

#### SAR-3-03 (minor): the environment guard would break `dotnet ef` at design time
- **Where:** "Environments, binding and start-up checks", step 1 (`EnvironmentGuard`), and the migration plan (`dotnet ef database update`, migrations created with `dotnet-ef`).
- **Problem:** `dotnet ef migrations add` and `dotnet ef database update` build the application's host from `Program.cs`. With `ASPNETCORE_ENVIRONMENT` unset, the environment is `Production`. If the guard runs in the composition root as written ("refuses to start … exit code 1"), every `dotnet ef` command fails unless the developer sets the environment first. The design does not say how to handle this.
- **Rule:** HLD-4 / ADR-0013 (`dotnet ef database update` or the `migrate` verb); SEC-02 (the guard); `.claude/rules/dotnet-backend.md` (EF Core migrations).
- **Change:** choose one and state it.
  - (a) An `IDesignTimeDbContextFactory<WorkbenchDbContext>` in Infrastructure that reads the connection string from user-secrets or environment variables, so that tooling does not run `Program.cs`.
  - (b) Run the guard in `Run`/`StartAsync` only, not while the host is being built.
  - (c) Document `-- --environment Development` for every `dotnet ef` command in the README and the task proof commands.

#### SAR-3-04 (minor): `dotnet restore --locked-mode` without NuGet lock files
- **Where:** "Supply chain and CI", CI step 5.
- **Problem:** `--locked-mode` only means something with `packages.lock.json` files, which need `RestorePackagesWithLockFile=true`. The pins list covers `Directory.Packages.props`, `dotnet-tools.json`, `global.json` and `package-lock.json`, but neither the property nor committed NuGet lock files. The step is either a no-op or fails, depending on SDK behaviour, and the transitive set is not frozen as the npm side is.
- **Rule:** HLD-8.2 "Exact pins" (SEC-14); NFR-17.
- **Change:** either add `RestorePackagesWithLockFile=true` to `Directory.Build.props` and commit `packages.lock.json` per project, which is consistent with the npm side, or drop `--locked-mode` from step 5.

#### SAR-3-05 (minor): editorial and consistency points
- (a) **`CLAIM_NOT_FOUND` now has two details.** The catalogue's "No claim has the number {claimNumber}." and the fallback's fixed "No claim has this number." Add the fixed variant to LLD-2.7 as its own row, as was done for the own-Send `STALE_VERSION` variant (one catalogue, LLD-2.7). Confirm that S-12's text for AC-12.3 still names the number the user typed.
- (b) **UPLOAD-NO-RESIDUE takes a before/after snapshot of `Path.GetTempPath()`.** That folder is shared with parallel tests and other processes, so the test will be flaky. Point `ASPNETCORE_TEMP` at a dedicated folder for the test host and snapshot that folder instead.
- (c) **The E38/E39 "required fields before files" list** names `repairerId`, `text` and `confirmedClaimNumber`, but not the per-file `documentTypes[]` fields. State their position, before the files, consistent with "every text field before the files".
- (d) **The API Conventions line "401 (no or expired token)"** should also name the tampered-token and unknown-user cases added by SEC-10.

### Notes (not findings)
- **SME-08 is open** for the `insurance-domain-expert`. The LLD's default changes no rule, and the seed shows excess fully used and fully remaining. The DOM-59 integrity test cannot assert "excess partly used" until SME-08 is answered. The `tasks.md` seed task should carry that dependency.
- **BF-02 and BF-03** are closed by revision 5 as far as the LLD is concerned. The business-fit sign-off section still says "FINDINGS", and the `solution-architect` owns its final status.

### Status of earlier findings
SAR-1-01…SAR-1-22 and SAR-2-01…SAR-2-06 stay closed. The delta reopens none of them: the idempotency record shape, the replay rule, the no-change rule, the own-Send rule, the stretch labelling and both 413 mappings are unchanged.

## Round 3 closure (2026-12-15, LLD revision 6)

| Finding | Closed? | Note |
|---|---|---|
| SAR-3-01 | Yes | LD-21 makes `ClaimStore.sectionCounts` the one source. It is set from every full load and every versioned command response, and `applyAppend(flags, created)` adjusts it for each append endpoint (a message with files changes both Messages and Documents) without touching `baseVersion`. `sectionCounts` is in the field trace. The LLD-6 E11 row reads the five counts as correlated subqueries inside the same projection, so the statement count stays fixed. |
| SAR-3-02 | Yes | Option (b). AUTH-NONAPI keeps the two `/api` cases (count 2). The deep-link and static-bundle cases move to the local Playwright `Demo` check. |
| SAR-3-03 | Yes | Option (c), plus SEC-22. `EnvironmentGuard` checks the resolved `builder.Environment.EnvironmentName`. The `migrate` verb is the documented path, and `dotnet ef` always runs with `ASPNETCORE_ENVIRONMENT=Development`, in the README, the task proof commands and CI. This is consistent with HLD-4 step 3. |
| SAR-3-04 | Yes | `RestorePackagesWithLockFile=true` and committed `packages.lock.json` files; `--locked-mode` in CI and in the local gate. |
| SAR-3-05 | Yes | (a) LLD-2.7 has a `CLAIM_NOT_FOUND` route-constraint variant row with a fixed detail, and the S-12 text is built from the number the user typed, so AC-12.3 still holds. (b) The test sets `ASPNETCORE_TEMP` to a dedicated folder and snapshots that. (c) `documentTypes[]` go before the files, and SEC-20 keeps `confirmedClaimNumber` always present. (d) The 401 convention names tampered tokens and unknown users. |

**H51 check (LD-22):** sound and consistent apart from one test step (SAR-3-06):
- **One rule throughout:** the domain predicate (LLD-2.2: remaining excess above zero ∧ an Indemnity payment waiting or Confirmed; S2 states labelled), `ClaimSummaryDto.ExcessNotYetDeducted` (`MoneyDto?`), the TypeScript `excessNotYetDeducted: Money | null`, the "Domain warnings" row in LLD-2.7, the D-05 step 2 component row, the SQ-05 note, the field trace, LLD-8 (US-30) and LLD-9 (DOM-91) all use the same rule. They all trace to H51, DOM-91 and AC-30.3.
- **Placement:** the warning is placed like the coverage alert (HLD-6.8 note). It is not an eighth flag, is not stored and never blocks. Flags, ordering, dashboard counts and the money derivations are unchanged.
- **Wording:** the warning text matches H51 and AC-30.3 word for word.

**SAR-3-06 (minor, new): the EXCESS-WARNING test's close step contradicts the close rule.**
- **Problem:** the test (Security, Required tests) ends with "E28 close then succeeds (not blocked)" while payment B is still `Requested`. Close refuses any claim with a `Requested` payment (409 `PAYMENT_PENDING`, INV-12, SQ-05, FR-33), and Settled also needs Confirmed Indemnity above zero (INV-13). As written, the test cannot pass. AC-30.3's "closing is not blocked" means not blocked **by the warning**, not that `PAYMENT_PENDING` is lifted.
- **Change:** in EXCESS-WARNING, send B first (B becomes `Confirmed` with excess 0.00). Then assert that the summary still shows `excessNotYetDeducted` 500.00, and that E28 close as Settled succeeds. Add one sentence to LD-22 saying that the warning never blocks, while the existing close rules still apply.

No regression found in the rest of revision 6. SEC-18…SEC-22 touch only LLD-7 and the CI and security text, and they agree with the amended HLD-4 and ADR-0014. SME-08 is recorded as closed.

**The verdict stands: APPROVED.** SAR-3-01…SAR-3-05 are closed. SAR-3-06 is the only open item; it is minor, sits in one test row and needs no design change, and it should be fixed in that row and in the corresponding `tasks.md` test task before the Phase 2 gate.

## Final delta (pre-gate) (2026-12-15, LLD revision 6 with the Q-answers, plus the TA-01 HLD amendment)

Scope: the dated rows at the end of LLD-10, namely Q-01, Q-02, Q-03, Q-07, Q-08, Audit TA-02 and "Audit minors", plus the solution-architect's TA-01 note (HLD-5.2 table, HLD-8.2). I reviewed them for soundness, consistency, HLD conformance and scope. As instructed, I read the design text only and did not look at the diff.

### Verdict: CHANGES_REQUESTED

Counts: 0 blocker, 1 major, 3 minor.

The major is in the newly specified CP-8 / `EfUnitOfWork` contract (TA-02). The fix is two sentences and one test assertion, and a closure check is enough to re-approve. Everything else in the delta is sound.

**Checked and sound:**
- **TA-01:** `Microsoft.EntityFrameworkCore.Design` in the Api uses `PrivateAssets="all"` with no compile assets and the central pin. The reference direction is unchanged, the architecture test is unaffected, and it follows from SAR-3-03 option (c).
- **Q-01:** the test database connection is built from the app's own sources with `NpgsqlConnectionStringBuilder` and passed with `UseSetting`, with no new key. The loopback and database-name checks are kept.
- **Q-02:** there is no launch profile, the SPA is built into `wwwroot` before the Release API build (so the static-assets manifest is correct), and the Playwright `webServer` and `globalSetup` run as `Demo` on loopback.
- **`Documents:RootPath`:** the `%LOCALAPPDATA%` default is expanded before validation and agrees with HLD-6.10 and RK-1. On Linux an unexpanded value is not absolute, so the validator fails fast, which is the right outcome.
- **E38/E40 field order:** the catalogue now matches LLD-7.
- **DTO placement:** Api wire records with `From(...)` and Application read records follow the HLD-5.2 reference direction.
- **E12 `order`:** traced to ui-spec OQ-UI-06, a product-owner decision.
- **Q-08 dashboard records:** they match DOM-93…98 and FR-133…138 item by item:
  - every open status and all seven flags, with zeros included;
  - the 0–7, 8–30, 31–90 and >90 buckets, plus the oldest claim;
  - pick-up within 48 h as numerator, denominator and rate, with counts next to rates;
  - the IN tile only for an empty or IN market filter, with the settlement days;
  - each reopen listed with its reason and a total, with no categories (H47);
  - one money tile per currency in code order with no grand total (DOM-17);
  - `UsesPeriod` only on the period figures (H46), and the period always means the reported date (H48).
  
  No figure goes beyond the FRs.

### Findings

#### SAR-4-01 (major): CP-8 recovery can return a phantom summary or a 500
- **Where:** CP-7 ("assemble the response from the same `DbContext` (reads own writes)"), CP-8 (`SaveOutcome`, `EfUnitOfWork` mapping, "rolls back … repeat CP-3 … re-assembled"), SQ-08 (race), SQ-12 (CP-8 branch).
- **Problem 1, stale tracked state after rollback:** after a failed `SaveChanges`, rolling back the database transaction does not reset EF's change tracker. The losing request's `Claim` (Modified, at version N+1) and its new `Payment`, audit event and letters (Added) stay tracked in the scoped `DbContext`. CP-8 then repeats CP-3 and re-assembles the replay "through the normal read side". The E11 summary includes an aggregate load (LLD-6), and a tracked query returns the tracked instance with its in-memory values, with navigation fix-up adding the Added payment. The replay body and its ETag would therefore show the loser's uncommitted change, for example a payment that does not exist, instead of the committed state. This breaks "the original result" (EC-32, DOM-11) and the replay rule decided in SA-Q1 (HLD-6.3).
- **Problem 2, version-derived unique keys are not mapped:** the mapping turns only `ux_idempotency_actor_key` into a non-`Saved` outcome. In the parallel race of SQ-08 (both requests pass CP-5 at the same version), EF does not guarantee that the claim `UPDATE … WHERE version` runs before the inserts in the same batch. The loser's `INSERT` into `audit_events` (`ux_audit_claim_version`, same `claim_version`) or `payments` (`ux_payments_number`, same number) can wait on the winner's lock and then fail with 23505. Under the current mapping, that propagates as 500 instead of 412 `STALE_VERSION` (AC-57.x, EC-24, FR-113).
- **Rule:** HLD-6.3 / ADR-0003 (replay re-assembled from the **current committed** state, SA-Q1); DOM-11, DOM-49; EC-24, EC-32; AC-57.x; LD-03 (one event per version).
- **Change:**
  1. `EfUnitOfWork`, on any non-`Saved` outcome, rolls back **and clears the change tracker** (`ChangeTracker.Clear()`), or the pipeline runs CP-3 again in a fresh scope, before any re-lookup or re-assembly. State this in CP-8 and SQ-12.
  2. Also map 23505 on `ux_audit_claim_version` and `ux_payments_number` to `ConcurrencyConflict`. These are the version-derived uniques, and the claim's concurrency token is the primary guard.
  3. Extend the SQ-08 race integration test. The loser receives either a 412 naming the winner, or a replay whose body matches the committed state: payment numbers, version and ETag. It never receives a 500.

#### SAR-4-02 (minor): the E12 cursor is not tied to the order that produced it
- **Where:** LLD-6 History row, E12, `HistorySectionComponent` ("keyset 'Show older'"), ui-spec S-08h ("Load older entries").
- **Problem:** a `{occurredAt}|{sequence}` cursor means "older than" with `newest` and "newer than" with `oldest`. A cursor sent with the other order gives a silently wrong page. The component row and the button text assume newest-first only.
- **Rule:** OQ-UI-06; LD-16; HLD-6.13 (exact contracts).
- **Change:** put the order inside the cursor (for example `{order}|{occurredAt}|{sequence}`) and refuse a mismatch with 400 `VALIDATION_FAILED`, or state that the SPA resets the cursor on toggle and the server refuses a mismatch. Make the component row and button label depend on the order ("Load older entries" / "Load newer entries"). The ui-spec wording belongs to the `ux-ui-designer`.

#### SAR-4-03 (minor): the contract check says nothing about unpaired schemas
- **Where:** TypeScript interfaces, "Pairing" rule.
- **Problem:** the rule pairs interfaces with schemas and ignores "Schemas for Stretch records … until their task adds the interface". It never says what happens to an MVP schema that has no interface. If unpaired schemas are skipped, a missing MVP interface passes the check silently, which defeats SEC-07 and HLD-6.13. Stretch endpoints are not mapped in the MVP, so their schemas should not appear in the MVP document anyway.
- **Rule:** HLD-6.13; SAR-1-07; LD-18.
- **Change:** the script fails on any schema that has no paired interface. The only exceptions are an explicit, named list (request-only or framework schemas such as `ProblemDetails`, if they are not mirrored). Stretch schemas need no special case, because their endpoints are absent in the MVP.

#### SAR-4-04 (minor): the D2 sanity test has no test category
- **Where:** Seed "Stress dataset D2" ("a separate test checks only the claim count and that every claim passes the domain checks").
- **Problem:** the test needs the 5,000-claim dataset, about 250,000 events. It is not marked `Category=Performance`, so it would run in CI step 7 (`--filter Category!=Performance`, ADR-0014) and in every `/verify-sdd-slice`.
- **Rule:** ADR-0014 points 3–4; NFR-12e (report-only).
- **Change:** put that test in the same `Category=Performance` / `Dataset=D2` trait as the performance run.

### Status of earlier findings
SAR-1, SAR-2 and SAR-3 (SAR-3-06 included) all stay closed. SAR-4-01 concerns the CP-8 recovery path that SAR-1-16 and SAR-2-04 touched. The idempotency record shape and the replay rule themselves are unchanged; what is missing is that the recovery runs against committed state.

## Final delta closure (2026-12-15)

| Finding | Closed? | Note |
|---|---|---|
| SAR-4-01 (major) | Yes | **CP-8:** on every non-`Saved` outcome, `EfUnitOfWork` rolls back **and** calls `ChangeTracker.Clear()`. Every later read (key re-lookup, aggregate load, summary re-assembly) therefore sees only committed state. The same applies to appends.<br>**Duplicate keys:** 23505 on `ux_audit_claim_version` or `ux_payments_number` maps to `ConcurrencyConflict`; 23505 on `ux_idempotency_actor_key` maps to `DuplicateIdempotencyKey`; any other exception still gives 500.<br>**Diagrams:** SQ-09 and SQ-12 show "rolled back, change tracker cleared", and the note under SQ-08 states the rule.<br>**Test:** RACE-PARALLEL uses a `Barrier` so both requests pass CP-5 at the same version. It covers (a) two different payment requests and (b) the same request with the same key twice. It asserts a 412 naming the winner or a replay matching committed state (payment numbers, `version`, `ETag`), never a 500, and exactly one new version, one event per version and no orphan payment, over 20 runs.<br>**Regressions:** none. The new mappings cover only uniques that depend on the version and that the version check already guards, so a genuine data error still surfaces as 500. The `CommandPipeline` stays free of EF types (HLD-5.3). |
| SAR-4-02 | Yes | **Cursor:** it now encodes the order (`{order}|{occurredAt}|{sequence}`). A mismatched order, an unknown order or a bad cursor gives 400 `VALIDATION_FAILED`.<br>**SPA:** toggling the order reloads from the first page with no cursor. The `HistorySectionComponent` row says "Show older" for newest-first and "Show newer" for oldest-first. ui-spec S-08h (line 689 and the §13 note) was changed to the same labels by its owner, so the LLD and the ui-spec agree. |
| SAR-4-03 | Yes | The contract check fails on any schema with no paired interface, except a named exclusion list held in the script, for framework schemas such as `ProblemDetails` if the generator emits them. Stretch schemas need no exception because their endpoints are absent from the MVP document. Consistent with LD-18 and HLD-6.13. |
| SAR-4-04 | Yes | The D2 sanity test carries `Category=Performance` and `Dataset=D2`, so CI step 7 (`Category!=Performance`, ADR-0014) and `/verify-sdd-slice` never run it. |

No regression found. The fixes change only CP-8, the notes on SQ-08, SQ-09 and SQ-12, the E12 contract and its component row, the contract-check rule and one test trait. No new field, column, package or HLD element is introduced.

**Final verdict: APPROVED.** Every finding from SAR-1 through SAR-4 is closed, and no blocker, major or minor finding is open. The low-level design is ready for the Phase 2 gate.
