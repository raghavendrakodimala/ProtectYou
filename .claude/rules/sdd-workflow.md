---
description: Core Spec-Driven Development guardrails enforced across the entire workspace
---
# Spec-Driven Development (SDD) Guardrails
- **Spec-First Mandate:** Never create or modify production files in `backend/` or `frontend/src/` unless an approved `specs/features/<feature-name>/tasks.md` exists.
- **No Unapproved Scope:** Do not add NuGet packages, npm dependencies, API fields, or database columns not explicitly specified in `design.md`.
- **Single-Task Execution:** Implement one unchecked task at a time from `tasks.md`, run its proof command, and check it off (`[x]`) before moving to the next task.
- **No AI SDKs in App:** This web application is pure .NET 11 and Angular. Never install LangChain, Semantic Kernel, Microsoft.Extensions.AI, or OpenAI packages into `backend/` or `frontend/`.
