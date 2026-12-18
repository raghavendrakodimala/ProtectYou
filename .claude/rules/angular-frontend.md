---
paths:
  - "src/frontend/src/**/*.ts"
  - "src/frontend/src/**/*.html"
---
# Angular Frontend Standards
- Use 100% Standalone Components (`standalone: true`) with strict TypeScript (`strict: true`).
- Use Angular Signals (`signal`, `computed`, `input`, `output`) and `httpResource`/`rxResource` for state; avoid legacy `@Input()`/`@Output()` decorators and `BehaviorSubject` boilerplate.
- Use native control flow syntax (`@if`, `@for` with mandatory `track`, `@switch`)—never `*ngIf` or `*ngFor`.
- Keep TypeScript interfaces in `src/frontend/src/app/core/models/` strictly synchronized with .NET 11 DTOs in `design.md`.
