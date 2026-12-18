# ADR-0010: UTC time, date-only calendar dates and a clock abstraction

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** DOM-18, DOM-20, DOM-36, DOM-101, OR-6, R15, A7; NFR-13, NFR-14; design.md HLD-6.5.

## Context

Cover is decided on calendar dates, inclusively (DOM-18); calendar dates must never shift by time of day or the user's location (DOM-101). "Today" is one reference date for the whole business, shown with its label; the SME confirmed the UTC calendar date (A7). Pick-up and payment thresholds count elapsed clock hours, weekends included. Flags and deadlines must be testable against a fixed time (NFR-14). India is UTC+5:30, so near midnight a user's local date differs from the business date (EC-42).

## Decision

1. **Instants** (reported, requested, confirmed, audit, message times) are UTC: `DateTimeOffset` in .NET, `timestamptz` in PostgreSQL, ISO 8601 with `Z` on the wire.
2. **Calendar dates** (date of loss, inception, expiry, cancellation, follow-up) are **date-only** end to end: `DateOnly`, PostgreSQL `date`, `YYYY-MM-DD`. No time-zone conversion anywhere.
3. **"Today"** is computed by one business-calendar function: the UTC calendar date of the reference instant. The rule is a per-market configuration value with UTC as the only implemented option.
4. **Clock:** the BCL `TimeProvider`. The Application reads "now" once per request and passes it into Domain methods; the Domain never reads a clock. Tests use the fake time provider.
5. The SPA shows times in UTC with the label "UTC" and dates as `14 Dec 2026`, using `Intl.DateTimeFormat` with `timeZone: 'UTC'` — never the browser's zone.

## Consequences

- No off-by-one cover decisions at midnight (R15); the same claim shows the same dates to every user.
- Every time-dependent rule is deterministic in tests.
- Users in India see UTC times and a UTC "today", which can differ from their wall clock near midnight; declared and labelled (DOM-101).
- Per-market local "today" stays possible later by adding a rule value, without touching callers.

## Alternatives considered

- **Server local time**: depends on the machine's zone; wrong for six markets.
- **Per-market time zones now**: correct in principle but adds zone rules, DST and tests for no requested benefit (OR-6).
- **`DateTime` for calendar dates**: invites accidental time-of-day and zone shifts.
- **Custom `IClock` interface**: the BCL `TimeProvider` already provides this with test support.
