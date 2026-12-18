# ADR-0009: ProblemDetails error model with stable domain codes

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** DOM-57, [DR] §4.18, [SDN] §1.10, OR-2, EC-01…EC-59, `.claude/rules/dotnet-backend.md`; NFR-02, NFR-03; design.md HLD-5.6, HLD-6.2.
- **Amended by:** ADR-0016 (2026-12-16, H54, decided by solution-architect). Two new codes: `RATE_LIMITED` (429, with a `Retry-After` header) and `REQUEST_TIMEOUT` (504). Each 500 is logged exactly once by the global exception handler, and `traceId` is the request's W3C trace id, shared with the log lines.
- **Amended by:** ADR-0015 (2026-12-16, H52). A `DomainError` carries its code, an optional variant and named, typed arguments, with no message. The Api reads `title`, `detail` and validation messages from its error resources by code. The English wording is unchanged.

## Context

Every refusal must give a clear, consistent reason and, where useful, what to do next; nothing changes when an action is refused (DOM-57). Each guard has a stable code (NFR-03); the HTTP mapping was left to the design (OR-2, consistency note 8). The repo rule requires RFC 9457 `ProblemDetails` for all 4xx/5xx and no leaked stack traces. Some refusals need structured data in the UI (gross, excess, net and available to pay; who changed the claim and when).

## Decision

1. Domain methods return either success (with one domain event) or a **`DomainError`**: stable `UPPER_SNAKE` code, the user-facing message from the refusal table, optional structured details. Expected refusals are values, not exceptions. The catalogue of codes lives in the Domain shared kernel.
2. The Api maps codes to HTTP status through **one table**: 400 malformed request (`VALIDATION_FAILED`, `IDEMPOTENCY_KEY_REQUIRED`); 401 not signed in; 403 not allowed (`ROLE_NOT_PERMITTED`, `NOT_ASSIGNEE`, `NOT_PERMITTED_TO_APPROVE`); 404 not found; 409 conflict with the claim's current state (`INVALID_TRANSITION`, `CLAIM_CLOSED`, `PAYMENT_PENDING`, `APPROVAL_REQUIRED`); 412 stale `If-Match` (`STALE_VERSION`); 413/415 file too large / wrong type; 422 values break a business rule (`COVERAGE_OVERRIDE_REQUIRED`, `PAYMENT_EXCEEDS_OUTSTANDING`, `PAYMENT_WITHIN_EXCESS`, `REJECT_REASON_REQUIRED`, `IDEMPOTENCY_KEY_REUSED`, and the codes the LLD names for the remaining EC rows); 428 missing `If-Match`; 500 unexpected.
3. Body: `type`, `title`, `status`, `detail` (exact user-facing wording), `code`, `traceId`, plus code-specific members (for example `gross`, `excessApplied`, `net`, `availableToPay`; `currentVersion`, `changedBy`, `changedAt`; `allowedActions`).
4. Shape validation uses the built-in Minimal API validation; rules that depend on business defaults (reason and text lengths, decimals, file limits) are Domain/Application rules with their own codes.
5. Unexpected exceptions go through the built-in exception handler: 500, generic `detail`, trace id, no stack trace, no personal data.

## Consequences

- The SPA shows `detail` verbatim and branches on `code`, so wording is defined once and is identical everywhere (NFR-03).
- Every guard test asserts its code; a mapping test covers the table.
- 409 versus 422 needs judgement for new codes; the rule is "current state of the claim" (409) versus "the values you sent" (422).

## Alternatives considered

- **Exceptions for refusals mapped by middleware**: hides control flow and makes "nothing changed" harder to reason about.
- **Single status (400 or 422) for every refusal**: simpler, but loses useful HTTP semantics for auth, not-found and stale preconditions.
- **Messages composed in the SPA from codes**: duplicates wording in two places and risks drift from [DR] §4.18.
