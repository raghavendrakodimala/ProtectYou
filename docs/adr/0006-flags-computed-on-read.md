# ADR-0006: Needs-attention flags computed on read

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** DOM-36, DOM-37, DOM-101, DOM-102 (Stretch 4), R16, H35, H45; NFR-04, NFR-12a, NFR-14; [SDN] §6.4; design.md HLD-6.8.

## Context

Seven flags tell the adjuster what needs action: follow-up overdue, reply owed, pick-up overdue, coverage alert, no reserve set, no follow-up date, payment needs action (DOM-36). They are always worked out from the facts and never set by hand (R16). Several depend on "now" (48 clock hours, "today"). Lists sort flagged claims first and are paged on the server; list reads must meet p95 ≤ 200 ms on the demo data (NFR-12a). Flags must be testable against a fixed clock (NFR-14). Stretch 4 adds an advisory with the same character.

## Decision

1. **No stored flags**: no flag columns, no materialized views, no cache. Every list and summary computes flags at the moment of the request, using the request's reference instant, and returns its "as of" instant.
2. **One definition per flag, in the Domain**: a pure predicate over a small "flag facts" shape (status, follow-up date, reported instant, per-thread latest message direction, last pick-up or reopen instant, last Indemnity movement instant, unretried failed payment, oldest requested payment instant, cover dates) plus the reference instant and thresholds from configuration.
3. Predicates are **LINQ expression trees** (System.Linq.Expressions, BCL only). The read side projects claims to flag facts and applies the predicates **inside the SQL query**, so filtering, flagged-first ordering and paging run in PostgreSQL in one statement (the page's count and per-currency totals may be separate statements in the same read snapshot; amended 2026-12-15, SA-03). Unit tests compile and run the same predicates in memory with a fixed clock.
4. Indexes support the facts (follow-up date, assignee + status, payment status + requested instant, messages by claim and repairer, audit by claim and event type).
5. If a predicate cannot be translated by EF Core, the low-level design raises it and may use one hand-written SQL query for the facts, with a test proving it agrees with the Domain predicates. *(Refined 2026-12-15, SA-05:)* prefer hand-writing only the untranslatable fact as a parameterized statement composed into the LINQ query, so the predicate stays the rule's only definition and still runs in SQL; a whole hand-written query is the second resort (design.md RK-2). Revisit precomputation only if the D2 stress run misses its budget.

## Consequences

- Flags are always current (NFR-04) and cannot go stale or be tampered with.
- One source of truth for each rule: the list, the summary and the tests cannot disagree.
- List queries are more complex (subqueries per fact); acceptable at up to 500 claims, report-only at 5,000.
- Expression trees restrict what a predicate may contain (no arbitrary method calls); this keeps rules simple but needs care.

## Alternatives considered

- **Flags stored and updated on each command**: they go stale with time ("48 hours later" happens without any command), need a scheduler, and invite hand edits (R16).
- **Materialized view refreshed periodically**: stale between refreshes; breaks NFR-04.
- **Load all claims and compute flags in memory**: simple, but loads every claim for every page and breaks "no screen loads all claims".
- **Flag logic in SQL only**: fast, but the rule then lives outside the Domain (against H21) and cannot be unit-tested with a fixed clock.
