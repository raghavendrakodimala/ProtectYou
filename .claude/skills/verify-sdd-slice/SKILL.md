---
name: verify-sdd-slice
description: Run build, test, and spec-compliance checks across .NET 11 and Angular after implementing a task or feature.
context: fork
allowed-tools: Bash, Read, Grep, Glob
---
# Verify SDD Implementation Slice

Execute the following verification pipeline in order and report a concise PASS/FAIL summary:

1. **Backend Build & Tests:** Run `dotnet test backend/` and capture any compiler warnings or failed xUnit tests.
2. **Frontend Production Build:** Run `npm run build --prefix frontend` to verify strict TypeScript and Angular template compilation.
3. **E2E Verification (if applicable):** Run `npx playwright test --prefix frontend` for the active feature spec.
4. **Spec Drift Check:** Compare modified files (`git status --short`) against `specs/features/` to verify that every changed endpoint/DTO matches `design.md` and no unapproved dependencies were added to `.csproj` or `package.json`. Also check architecture conformance: new or changed classes sit in the layer `design.md` assigns (no infrastructure or framework code in the domain layer), and implemented state transitions and call flows match the design's state and sequence diagrams.
