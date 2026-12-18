# Claims Workbench: API usage guide

The API listens on `http://localhost:5080` only. The machine-readable contract is `artifacts/openapi/v1.json` (generated; see the README "API" section). All examples use the seeded demo data after `reseed`; replace the placeholders in angle brackets. Never paste a real password into shared notes.

## Conventions

| Item | Rule |
|---|---|
| Authentication | `Authorization: Bearer <accessToken>` from sign-in. Token lifetime 8 hours (`Auth:TokenLifetime`). |
| Roles | `Adjuster`: every command, append, preview, "My open claims" and "Unassigned". `Manager`: read-only, plus the dashboard and payment approvals (E41 to E44). Both: reference data, "All open claims", summary, "Closed claims", claim reads. |
| `Idempotency-Key` | Required on every claim command and append (not on the two previews). A new key per intended action; resend the same key to retry safely. Reusing a key with a different request returns `IDEMPOTENCY_KEY_REUSED`. |
| `If-Match` | Required on every claim command (not on notes, documents or messages, and not on previews). Holds the claim's `ETag` from `GET /api/claims/{claimNumber}`, for example `"7"`. Missing: `IF_MATCH_REQUIRED` (428). Stale: `STALE_VERSION` (412). |
| Money | Decimal strings, for example `"1900.00"`, in the claim's currency. |
| Enums | Names as strings (`Indemnity`, `Expense`, `Settled`, ...). |
| Dates | `DateOnly` as `YYYY-MM-DD`; instants in UTC. |
| Pagination | Lists take `page` and `pageSize`. |

### Errors

Every refusal is RFC 9457 `application/problem+json` with `type`, `title`, `status`, `detail`, `traceId` and a stable `code`, plus code-specific members. Status families (ADR-0009):

| Status | Meaning | Example codes |
|---|---|---|
| 400 | Malformed request | `VALIDATION_FAILED`, `IDEMPOTENCY_KEY_REQUIRED` |
| 401 | Not signed in | `UNAUTHENTICATED`, `SIGN_IN_FAILED` |
| 403 | Not allowed | `ROLE_NOT_PERMITTED`, `NOT_ASSIGNEE`, `MANAGER_ONLY`, `NOT_PERMITTED_TO_APPROVE` |
| 404 | Not found | `CLAIM_NOT_FOUND`, `PAYMENT_NOT_FOUND`, `DOCUMENT_NOT_FOUND`, `LETTER_NOT_FOUND`, `ROUTE_NOT_FOUND` |
| 504 | Request time limit expired | `REQUEST_TIMEOUT` |
| 409 | Conflicts with the claim's current state | `INVALID_TRANSITION`, `CLAIM_CLOSED`, `PAYMENT_PENDING`, `PAYMENT_NOT_AWAITING_APPROVAL`, `APPROVAL_REQUIRED` |
| 412 / 428 | Stale or missing `If-Match` | `STALE_VERSION`, `IF_MATCH_REQUIRED` |
| 413 / 415 | Body too large / wrong type | `REQUEST_TOO_LARGE`, `DOCUMENT_TOO_LARGE`, `DOCUMENT_TYPE_NOT_ALLOWED` |
| 422 | Breaks a business rule | `COVERAGE_OVERRIDE_REQUIRED`, `RESERVE_BELOW_FLOOR`, `PAYMENT_EXCEEDS_OUTSTANDING`, `PAYMENT_WITHIN_EXCESS`, `OUTCOME_MISMATCH`, `FOLLOW_UP_DATE_IN_PAST`, `REJECT_REASON_REQUIRED`, `TEXT_LENGTH_INVALID` |
| 429 | Rate limit | `RATE_LIMITED`, with a `Retry-After` header in seconds |
| 500 | Unexpected | `INTERNAL_ERROR` |

The exact status for each code is fixed by one table in the API (`ProblemDetailsMapper`); read `status` in the body rather than assuming. Rate limits are permissive on purpose and are not abuse protection on loopback (README "Known gaps").

## Endpoints

Routes are from `artifacts/openapi/v1.json`. Routes with `{claimNumber}` take a number such as `UK-MOT-000123`. "Adj" means `Adjuster` only; "Any" means any signed-in user.

### Identity and reference

| Method and route | Who | Purpose |
|---|---|---|
| `POST /api/auth/sign-in` | Anonymous | Body `{ "username", "password" }`; returns `accessToken`, `expiresAt`, `user` |
| `GET /api/me` | Any | The signed-in user |
| `GET /api/reference` | Any | Markets, currencies, decline reasons, document types, text limits |
| `GET /api/reference/repairers` | Any | Repairers (payees, message recipients) |
| `GET /api/reference/vendors` | Any | Vendors (surveyors, assessors, legal) |

### Caseload

| Method and route | Who | Query |
|---|---|---|
| `GET /api/caseload/mine` | Adj | `status`, `market`, `page`, `pageSize` |
| `GET /api/caseload/unassigned` | Adj | `market`, `page`, `pageSize` |
| `GET /api/caseload/open` | Any | `status`, `market`, `assigneeId`, `page`, `pageSize` |
| `GET /api/caseload/open/summary` | Any | `status`, `market`, `assigneeId`; totals per currency |
| `GET /api/caseload/closed` | Any | `market`, `page`, `pageSize` |

### Claim reads (any signed-in user)

| Method and route | Purpose |
|---|---|
| `GET /api/claims/{claimNumber}` | Claim summary; the `ETag` response header is the version for `If-Match` |
| `GET /api/claims/{claimNumber}/history` | Audit history |
| `GET /api/claims/{claimNumber}/reserve-movements` | Reserve movements |
| `GET /api/claims/{claimNumber}/payments` | Payments |
| `GET /api/claims/{claimNumber}/letters` | Letters |
| `GET /api/claims/{claimNumber}/letters/{letterId}` | One letter |
| `GET /api/claims/{claimNumber}/messages` | Messages |
| `GET /api/claims/{claimNumber}/notes` | File notes |
| `GET /api/claims/{claimNumber}/documents` | Document list |
| `GET /api/claims/{claimNumber}/documents/{documentId}/content` | File download |

### Claim commands (Adj; `Idempotency-Key` and `If-Match`; 200 with the updated claim summary unless noted)

| Method and route | Body |
|---|---|
| `POST /api/claims/{claimNumber}/pick-up` | none |
| `POST /api/claims/{claimNumber}/ask-for-information` | `{ "reason", "followUpDate" }` |
| `POST /api/claims/{claimNumber}/information-received` | none |
| `POST /api/claims/{claimNumber}/follow-up-date` | `{ "followUpDate" }` |
| `POST /api/claims/{claimNumber}/approve` | `{ "coverageOverrideReason" }` (required when a coverage alert is active) |
| `POST /api/claims/{claimNumber}/back-to-assessment` | `{ "reason" }` |
| `POST /api/claims/{claimNumber}/reserves/preview` | `{ "costType", "newTotal" }` (no headers needed) |
| `POST /api/claims/{claimNumber}/reserves` | `{ "costType", "newTotal", "reason" }` |
| `POST /api/claims/{claimNumber}/payments/preview` | Same as payment request (no headers needed); returns gross, excess applied, net |
| `POST /api/claims/{claimNumber}/payments` | `{ "costType", "payeeType", "payeeId", "expenseLabel", "grossAmount", "retryOfPaymentNumber" }`; 201 |
| `POST /api/claims/{claimNumber}/payments/{paymentNumber}/send` | none |
| `POST /api/claims/{claimNumber}/payments/{paymentNumber}/simulate-rejection` | none |
| `POST /api/claims/{claimNumber}/payments/{paymentNumber}/cancel` | `{ "reason" }` |
| `POST /api/claims/{claimNumber}/close` | `{ "outcome", "declineReason", "customerExplanation", "text", "originalClaimNumber" }` (fields depend on the outcome) |
| `POST /api/claims/{claimNumber}/reopen` | `{ "reason" }` |
| `POST /api/claims/{claimNumber}/take-over` | `{ "reason" }` |

### Appends (Adj; `Idempotency-Key`, no `If-Match`; 201; they do not change the claim version)

| Method and route | Body |
|---|---|
| `POST /api/claims/{claimNumber}/notes` | `{ "text" }` |
| `POST /api/claims/{claimNumber}/documents` | `multipart/form-data`: `documentType`, `confirmedClaimNumber`, `file` |
| `POST /api/claims/{claimNumber}/messages/outbound` | `multipart/form-data`: `repairerId`, `text`, `confirmedClaimNumber`, optional `files[]` with matching `documentTypes[]` |
| `POST /api/claims/{claimNumber}/messages/inbound` | Same fields as outbound |

Limits come from `BusinessDefaults` (default 10 MB per file; PDF, JPEG and PNG by file signature; up to 3 files per message; reason 10 to 1000 characters; notes and messages 1 to 4000). Uploads time out after 120 s, downloads after 300 s, other calls after 30 s.

### Stretch endpoints (E41 to E45)

#### E41 Dashboard (S1)

`GET /api/dashboard`: `Manager` only (an Adjuster gets 403 `MANAGER_ONLY`). Rate-limit policy `reads`.

| Query | Meaning |
|---|---|
| `market` | Market code, for example `UK` |
| `line` | `Motor` or `Property` |
| `adjusterId` | Adjuster's user id (GUID) |
| `periodFrom`, `periodTo` | `YYYY-MM-DD`, on the claim's reported date; the period defaults to the current month |

Response 200 `DashboardDto`: `asOf`, `filters`, `workload` (`openTotal`, `openByStatus`, `unassignedLodged`, `flagCounts`, `perAdjuster`), `ageing` (`buckets` of `fromDays`, `toDays`, `count`, from `BusinessDefaults:AgeingBuckets`; `oldest`), `serviceLevels` (`pickUpWithin48h`, `pastPickUpDeadline`, `followUpsOverdue`, `inOpenBeyondSettlementDays`), `quality` (`reopenRate`, `reopens`, `reopenTotal`, `outcomeMix`, `averageDaysToClose`) and `money`, one tile per currency (totals are never summed across currencies, LD-33). Figures that follow the period carry `usesPeriod: true`. A bad filter value returns 400 `VALIDATION_FAILED`.

```
curl -s "http://localhost:5080/api/dashboard?market=UK&periodFrom=2026-12-01&periodTo=2026-12-31" -H "Authorization: Bearer <managerAccessToken>"
```

#### E42 to E44 Payment approval (S2)

A payment whose net amount reaches the threshold for its currency (`BusinessDefaults:ApprovalThresholds`), or that takes the claim's net Confirmed, Requested and Authorised payments to the threshold, waits for the Claims Manager (trigger `PaymentAmount` or `ClaimTotal`). While it waits, send and simulate-rejection return 409 `APPROVAL_REQUIRED`. Approving moves it to `Authorised`; rejecting moves it to `Rejected` (final).

| Method and route | Who | Body and headers | Success |
|---|---|---|---|
| `GET /api/approvals` | Manager | Query `market`, `page`, `pageSize` | 200 page of rows, oldest request first |
| `POST /api/approvals/{claimNumber}/{paymentNumber}/approve` | Manager | `Idempotency-Key`, `If-Match` | 200 claim summary with new `ETag` |
| `POST /api/approvals/{claimNumber}/{paymentNumber}/reject` | Manager | `Idempotency-Key`, `If-Match`; `{ "reason" }` | 200 claim summary with new `ETag` |

Each E42 row: `claimNumber`, `paymentNumber`, `market`, `costType`, `payeeName`, `net`, `trigger`, `threshold`, `requestedBy`, `requestedAt`, `claimVersion`. Errors:

| Status and code | When |
|---|---|
| 400 `VALIDATION_FAILED` | E42: bad `market`, `page` or `pageSize`; E43 and E44: missing or invalid headers |
| 403 `MANAGER_ONLY` | E42 as an Adjuster |
| 403 `NOT_PERMITTED_TO_APPROVE` | E43 or E44 as an Adjuster |
| 404 `CLAIM_NOT_FOUND`, `PAYMENT_NOT_FOUND` | Unknown claim or payment |
| 409 `PAYMENT_NOT_AWAITING_APPROVAL`, `CLAIM_CLOSED` | Payment already decided, or claim closed |
| 412 / 428 | Stale or missing `If-Match` |
| 422 `REJECT_REASON_REQUIRED` | E44 with a missing or out-of-range reason |

Seed data after `reseed`: UK-MOT-000193 has a net GBP 6,000.00 payment awaiting approval (trigger `PaymentAmount`); UK-MOT-000194 has a net GBP 2,800.00 payment awaiting approval after a net GBP 3,000.00 one was sent (trigger `ClaimTotal`).

```
curl -s -X POST http://localhost:5080/api/approvals/UK-MOT-000193/1/reject ^
  -H "Authorization: Bearer <managerAccessToken>" ^
  -H "Idempotency-Key: <new-guid>" -H "If-Match: \"<etag>\"" ^
  -H "Content-Type: application/json" -d "{\"reason\":\"Estimate needs a second quote.\"}"
```

Take `<etag>` from `GET /api/claims/UK-MOT-000193` and the payment number from `GET /api/approvals`.

#### E45 Claimant email (S3, simulated)

`POST /api/claims/{claimNumber}/claimant-emails`: `Adjuster` only; an append (`Idempotency-Key`, no `If-Match`, claim version unchanged). Body `{ "subject", "text" }`. Response 201 `AppendResponse` of one message, with `Location` and the current `ETag`. Nothing is sent; the email is recorded only.

| Status and code | When |
|---|---|
| 400 | Missing or invalid `Idempotency-Key`, or a body that does not bind |
| 403 `ROLE_NOT_PERMITTED` | Called as a Manager |
| 404 `CLAIM_NOT_FOUND` | Unknown claim |
| 422 `TEXT_LENGTH_INVALID` (field `subject` or `text`), `IDEMPOTENCY_KEY_REUSED` | Length or key rule broken |

Related read change (E17, `GET /api/claims/{claimNumber}/messages`): each thread now has `recipientType` (`Repairer` or `Claimant`); `repairer` is null on the claimant thread ("Claimant emails"); each message has a `subject` (null for repairer messages).

#### S4 Surveyor advisory

Not an endpoint. The claim summary carries `surveyorAdvisory` (boolean). It is true for an open IN motor claim whose Indemnity reserve plus excess is above `BusinessDefaults:InMotorSurveyorThreshold` (INR 50,000.00). It is informational only: it blocks no action and is not counted as a flag or on the dashboard. The claim header shows the chip "Advisory: Surveyor required (IN motor)".

## Worked examples (PowerShell and `curl`)

```powershell
$base = 'http://localhost:5080'
$demoPassword = $env:Demo__Password   # the shared demo password; never commit it

# 1. Sign in
$body = @{ username = 'adjuster.a'; password = $demoPassword } | ConvertTo-Json
$signIn = Invoke-RestMethod -Method Post -Uri "$base/api/auth/sign-in" -ContentType 'application/json' -Body $body
$h = @{ Authorization = "Bearer $($signIn.accessToken)" }

# 2. Read a claim and keep its ETag
$r = Invoke-WebRequest -Uri "$base/api/claims/UK-MOT-000123" -Headers $h
$etag = $r.Headers['ETag']   # for example "4"

# 3. Find a payee id for a payment request
$repairers = Invoke-RestMethod -Uri "$base/api/reference/repairers" -Headers $h
```

Equivalent `curl`:

```
curl -s -X POST http://localhost:5080/api/auth/sign-in ^
  -H "Content-Type: application/json" ^
  -d "{\"username\":\"adjuster.a\",\"password\":\"<demo-password>\"}"

curl -s -i http://localhost:5080/api/claims/UK-MOT-000123 -H "Authorization: Bearer <accessToken>"

curl -s -X POST http://localhost:5080/api/claims/UK-MOT-000123/reserves ^
  -H "Authorization: Bearer <accessToken>" ^
  -H "Idempotency-Key: 6f0c1f55-2a3b-4d0e-9a51-0c9d2b7f4e10" ^
  -H "If-Match: \"4\"" ^
  -H "Content-Type: application/json" ^
  -d "{\"costType\":\"Indemnity\",\"newTotal\":\"3500.00\",\"reason\":\"Repairer's revised estimate.\"}"
```

A stale `If-Match` returns:

```json
{
  "type": "...",
  "title": "...",
  "status": 412,
  "code": "STALE_VERSION",
  "detail": "...",
  "traceId": "...",
  "currentVersion": 5,
  "changedBy": "...",
  "changedAt": "..."
}
```

Re-read the claim, then retry with the new `ETag` and a new `Idempotency-Key`.

## UI walkthrough

Sign in at `http://localhost:5080/` (Demo build) as `adjuster.a`, `adjuster.b` or `manager`.

1. **My open claims** is the adjuster's start page; flagged claims sort first. Unassigned Lodged claims are in the unassigned list.
2. **Claim page** shows status, assignee, reserves, payments, letters, messages, notes, documents and history. Buttons appear only for actions the claim and your role allow.
3. **Actions** open dialogs: pick up, ask for information, approve (asks for a coverage-override reason when an alert is active), set reserves, request a payment (shows gross, excess and net before you confirm), send, simulate bank rejection, cancel, close, reopen and take over.
4. **Stale change:** if a colleague changed the claim, the dialog shows the updated claim and asks you to try again.
5. **Manager** starts on **All open claims** with the exposure summary per currency; claim action controls are absent. **Closed claims** lists outcomes.
6. **Dashboard** (Manager, route `/dashboard`): workload, ageing buckets, service levels, quality and per-currency money tiles, with market, line, adjuster and period filters.
7. **Approvals** (Manager, route `/approvals`): payments waiting for approval, oldest first; approve, or reject with a reason. The claim's Payments section shows the waiting, `Authorised` and `Rejected` states.
8. **Claimant email** (Adjuster, on the claim's Messages section): write a subject and text; it appears in the "Claimant emails" thread and in History. Nothing is delivered.
9. **Surveyor advisory:** an IN motor claim above the threshold shows the advisory chip after the flags.

The timed demo script is [`walkthrough.md`](walkthrough.md).
