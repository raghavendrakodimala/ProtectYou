# ADR-0007: PostgreSQL as the database

- **Status:** Proposed (2026-12-15). Records decision H15; accepted when `design.md` is approved at the Phase 2 gate.
- **Deciders:** product owner (H15); solution-architect (justification).
- **Related:** H15, B7 ("database is a free choice that must be justified"), DOM-14, DOM-18, DOM-39, DOM-50; NFR-05…09, NFR-16; design.md HLD-8.1.

## Context

The brief leaves the database free but asks for a justification (B7). The workbench needs real transactions with optimistic concurrency, exact decimals, date-only values, append-only protection, per-currency aggregates and indexes for flag queries. It must run locally on Windows without Docker. PostgreSQL 18 is already installed as a Windows service and the Npgsql EF Core provider 11.0.0 targets EF Core 11.

## Decision

Use **PostgreSQL 18** (local Windows service, port 5432) through **EF Core 11 with Npgsql 11.0.0**, code-first migrations applied with a locally pinned `dotnet-ef` 11.x. One database for the demo (`protectyou`) and one for integration tests (`protectyou_test`). One PostgreSQL schema per module. Use `numeric` for money, `date` for calendar dates, `timestamptz` for instants, text for enums, unique indexes for claim numbers and idempotency keys, and PL/pgSQL triggers to block update and delete on append-only tables.

## Consequences

- ACID transactions and concurrency tokens make the all-or-nothing and no-lost-update rules straightforward (NFR-05–07).
- Native `numeric`, `date` and `timestamptz` match the money and time rules without conversion tricks (DOM-14, DOM-18).
- Triggers, partial and expression indexes and lateral subqueries are available for append-only enforcement and flag queries.
- Integration tests run against the same engine as the demo, so SQL translation is tested for real; the cost is a dependency on the local service (no Docker or Testcontainers).
- Setup needs a local role and password; the connection string is kept in user secrets.

## Alternatives considered

- **SQLite**: zero install, but weak concurrency, no `numeric` semantics (decimals stored as text or real), limited date types; tests would not reflect a production engine.
- **SQL Server LocalDB**: good EF Core support on Windows, but not installed, and the product owner chose PostgreSQL (H15).
- **EF Core in-memory provider**: not a database (no transactions or SQL translation); unfit even for tests of these rules.
- **Document database**: the domain is relational (claims, movements, payments, audit) with strong transactional needs.
