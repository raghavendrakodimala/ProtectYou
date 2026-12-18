---
description: Core Spec-Driven Development guardrails enforced across the entire workspace
---
# Spec-Driven Development (SDD) Guardrails
- **Spec-First Mandate:** Never create or modify production files in `src/backend/` or `src/frontend/src/` unless an approved `specs/features/<feature-name>/tasks.md` exists.
- **No Unapproved Scope:** Do not add NuGet packages, npm dependencies, API fields, or database columns not explicitly specified in `design.md`.
- **Design & Architecture Conformance:** Implementation must conform to the approved `design.md` as a whole, not only its contracts: the architecture and layer boundaries (the domain layer stays free of infrastructure and framework code), the high-level UML (context, component, deployment) and the low-level UML (domain class model, state machines, sequence diagrams, ER model). Code structure, class and method responsibilities, call order and state transitions must match the diagrams. Any deviation is a blocker: stop and escalate to `lead-engineer` (low-level design) or `solution-architect` (high-level design); the change is reviewed by `software-architect`; update `design.md` (and get it re-approved if scope or domain changes) before changing the code.
- **Single-Task Execution:** Each engineer implements one unchecked task at a time from `tasks.md`, runs its proof command, and checks it off (`[x]`) before taking the next. Several engineers may work in parallel only on tasks with no dependency between them, each in its own git worktree; their branches merge one at a time, each verified with `/verify-sdd-slice`.
- **No AI SDKs in App:** This web application is pure .NET 11 and Angular. Never install LangChain, Semantic Kernel, Microsoft.Extensions.AI, or OpenAI packages into `src/backend/` or `src/frontend/`.
