# ADR-0001: Modular monolith with light domain-driven design

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** H21, DOM-60, B17, H31; `specs/features/claims-workbench/design.md` HLD-3, HLD-5.
- **Amended by:** ADR-0015 (2026-12-16, H52). The Domain and Application also hold no user-displayed text or resource files; text is resolved in Api and Infrastructure. *(2026-12-16, OQ-R7-2.)* The one text formatter both need is a set of pure source files in Infrastructure, linked as source into the Api (`internal` in both); this is not a reference, so "Api references Infrastructure only to register it" holds unchanged.

## Context

The brief asks whether the backend is one service or several (B17) and leaves decomposition to us (B20). The product owner asked for business rules to drive the technology and to live in an isolated model, so that market rules (thresholds, lifecycle, money guards) can change without breaking other functionality (H21). The SME identified the bounded contexts: Claims (core: lifecycle and financials), Policy (reference), Repairer network (reference), Documents, Communications, and recommended one deployable (DOM-60). The build budget is about 8–9.5 h (H31) for one developer with AI help, running locally only.

## Decision

1. **One deployable**: a single ASP.NET Core API host (plus the Angular SPA it serves), one PostgreSQL database.
2. **Four layer projects**: `ProtectYou.Domain` (BCL only), `ProtectYou.Application` (use cases and ports, BCL only), `ProtectYou.Infrastructure` (EF Core, file store, auth adapters, seeding), `ProtectYou.Api` (Minimal API endpoints, composition root). Dependencies point inward: Api → Application → Domain; Infrastructure → Application and Domain; Api references Infrastructure only to register it.
3. **Bounded contexts as module folders/namespaces** in each layer: Claims, Policy reference, Repairer network, Documents, Communications, Audit, Identity, Caseload and reporting (read side), Shared kernel. One `DbContext`, one migration history, **one PostgreSQL schema per module**. No module writes another module's data; the read side may read across modules. *(Amended 2026-12-15, SA-02:)* one technical schema `platform` holds cross-cutting infrastructure that belongs to no module (idempotency records, shared database functions); it holds no business data (design.md HLD-9.1).
4. **Business rules live only in the Domain**: aggregate `Claim` (status, assignee, follow-up, reserve movements, payments), value objects (`Money`, …), policies (flags, allowed actions, letter rules). Expected refusals are `DomainError` values with stable codes.
5. **CQRS-lite without a framework**: commands go through the aggregate; queries project straight from the same tables.
6. A reflection-based architecture test (no package) checks that Domain and Application reference no framework assemblies and that modules use each other only through public types.

## Consequences

- The most important boundary — rules free of framework and database code — is enforced by the compiler, not by discipline.
- Market changes mostly touch configuration (ADR-0012) or one Domain type; tests prove rules without a database.
- Four projects add a little ceremony (project references, DI registration) compared with a single project.
- Module boundaries inside a layer rely on namespaces plus one test, which is weaker than separate projects; acceptable for one team.
- Splitting a module into its own service later is possible because modules share ids, not tables (except through the read side).

## Alternatives considered

- **Microservices per bounded context**: network calls, distributed transactions and deployment for a local demo with one user; contradicts DOM-60 and the budget.
- **Per-module layer projects** (about 28 projects): strongest isolation, but too costly in build time and ceremony for H31.
- **Single project, vertical slices**: fastest start, but nothing stops rules leaking into endpoints or EF code; weak answer to H21.
- **Clean Architecture template with mediator, generic repository and mapping libraries**: adds packages and indirection without a benefit at this size.
