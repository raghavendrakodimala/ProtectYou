# ADR-0004: Audit trail as same-transaction append-only events; history from audit

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** DOM-39, DOM-41, DOM-42, DOM-45, DOM-75, DOM-78, R12, R14, B11; NFR-07, NFR-09; design.md HLD-6.4.

## Context

Every change to a claim must be recorded — what, who, when, before and after, and the reason where required — together with the change or not at all (DOM-39). One action gives one record covering everything it did. Records can never be edited or deleted (DOM-41). The claim history is the claim's audit records in time order, linking to the thing involved (DOM-42). Audit summaries must not contain personal data (DOM-45). A letter failure is a separate linked entry (DOM-78); a Duplicate close adds a linked entry on the original claim.

## Decision

1. **One command = one transaction = one audit event**, written by the Application layer from the single domain event the aggregate returns, in the same unit of work as the business change, any letter and the idempotency record. Allowed linked extras: `NotificationFailed` and the `DuplicateOf` entry on the original claim. Appends (note, message, document) also write one audit event.
2. **Content:** claim id, event type, actor id, UTC instant, before-and-after summary, reason, and a link (entity type + id) to the reserve movement, payment step, message, document or letter. Summaries are built only from **non-personal fields** (status, amounts, codes, dates, staff names).
3. **Append-only, enforced twice:** no update or delete paths in code; PostgreSQL triggers raise an error on `UPDATE` or `DELETE` of audit events and of the other append-only tables (reserve movements, payment state history, messages, file notes, letters, document records). The dev-only reseed uses `TRUNCATE`.
4. **The claim history is read from the audit events**, paged, newest or oldest first as the UI needs; dashboard facts such as picked-up and closed instants (Stretch 1) are read from audit events too.
5. **Not event sourcing:** current state is stored in normal tables; the audit log records it but is not replayed to rebuild state.

## Consequences

- No change can exist without its record and vice versa (R12); a failed or refused command leaves no trace (AC-56.5).
- The history is complete by construction; there is no second timeline to keep in step.
- Triggers protect against accidental updates by future code or ad-hoc SQL, at the cost of one migration with a small PL/pgSQL function.
- Reading derived facts (pick-up time, close time) from audit needs indexed queries on event type and claim; fine at demo size.

## Alternatives considered

- **Audit written asynchronously (outbox, background worker)**: allows a change without its record for a while and adds infrastructure (no broker in this design).
- **EF Core change-tracking interceptor that logs every row change**: produces row diffs, not business events with reasons, and cannot guarantee "one action, one record".
- **Event sourcing**: the history would be perfect, but rebuilding state, projections and migrations are far beyond the budget.
- **PostgreSQL row-level audit triggers only**: database-level diffs without actor intent or reason; still needs the application event.
