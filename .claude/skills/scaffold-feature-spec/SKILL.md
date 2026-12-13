---
name: scaffold-feature-spec
description: Create the standardized SDD folder and Markdown templates (requirements.md, design.md, tasks.md) for a new feature. Use when starting any new feature.
argument-hint: "[feature-kebab-name]"
---
# Scaffold SDD Feature Directory

Create `specs/features/$ARGUMENTS/` with three structured files:

1. **`requirements.md`:** Include sections for `## Problem Statement`, `## User Stories`, `## Acceptance Criteria` (strict Given/When/Then format), `## Edge Cases & Error States`, and `## Out of Scope`.
2. **`design.md`:** Include sections for `## Architecture & Data Flow` (Mermaid diagram), `## Database Schema & EF Core Migrations`, `## .NET 11 API Contracts` (routes, request/response DTOs, status codes), `## Angular Component & Signal State Tree`, and `## Security & Authorization`.
3. **`tasks.md`:** Create a numbered checklist (`- [ ] Task 1: ...`) ordered strictly from DB migration -> .NET backend -> unit/integration tests -> Angular UI -> Playwright E2E tests. Every task must include a `**Proof:**` CLI command.

Ensure all three files adhere to the Spec-Driven Development (SDD) guardrails defined in `.claude/rules/sdd-workflow.md`.
