---
name: verify-sdd-slice
description: Run build, test, and spec-compliance checks across .NET 11 and Angular after implementing a task or feature.
context: fork
allowed-tools: Bash, Read, Grep, Glob
---
# Verify SDD Implementation Slice

Execute the following verification pipeline in order and report a concise PASS/FAIL summary per step. Skip a step only when the files it needs do not exist yet (early skeleton tasks), and say so in the summary. Commands mirror the "Checks" list in `design.md` (Security, "Supply chain and CI") and the CI workflow, so the local gate and CI agree.

1. **Locked restore:** `dotnet restore src/backend/ProtectYou.slnx --locked-mode` and `npm ci --prefix src/frontend`. Any lock-file drift fails.
2. **Backend Build & Tests:** `dotnet build src/backend/ProtectYou.slnx -c Release -warnaserror`, then `dotnet test tests/backend/ProtectYou.Domain.Tests -c Release --no-build` and `dotnet test tests/backend/ProtectYou.Api.IntegrationTests -c Release --no-build --blame-hang-timeout 90s` with `ASPNETCORE_ENVIRONMENT=Development` (the integration tests use `protectyou_test` under an advisory lock; never point them at the shared `protectyou` database). Capture compiler warnings and failed xUnit tests. The stress dataset tests (`StressDatasetTests`, which need `--blame-hang-timeout 600s`) and the performance category are excluded unless the task asks for them.
3. **Frontend Production Build & Unit Tests:** `npm run build --prefix src/frontend` (strict TypeScript and Angular template compilation, bundle budgets) and the frontend unit tests (`npm test --prefix src/frontend`).
4. **E2E Verification (if applicable):** `npx playwright test` from `src/frontend/` (specs live in `tests/e2e/`) for the active feature spec. Playwright runs locally only, not in CI.
5. **Supply chain and safety checks (design.md SEC-07, SEC-13, SEC-14, SEC-15):**
   - `dotnet list src/backend/ProtectYou.slnx package --vulnerable --include-transitive`: this exits 0 even when it finds problems, so check its output and fail on any vulnerable package listed.
   - `npm audit --omit=dev --audit-level=high --prefix src/frontend`: gating.
   - `node scripts/check-deny-list.mjs`: no AI SDK in any `.csproj`, `Directory.Packages.props` or `package.json`.
   - Raw-SQL grep: fail on `FromSqlRaw(`, `ExecuteSqlRaw(` or `SqlQueryRaw(` followed by `$"` under `src/backend/` or `tests/backend/`.
   - `node src/frontend/scripts/check-no-raw-html.mjs`: no `innerHTML` or `bypassSecurityTrust*` in `src/frontend/src`.
   - `node src/frontend/scripts/check-api-models.mjs`: the TypeScript models match the exported OpenAPI document.
6. **Spec Drift Check:** Compare modified files (`git status --short`) against `specs/features/` to verify that every changed endpoint/DTO matches `design.md` and no unapproved dependencies were added to `.csproj`, `Directory.Packages.props` or `package.json`. Also check architecture conformance: new or changed classes sit in the layer `design.md` assigns (no infrastructure or framework code in the domain layer), and implemented state transitions and call flows match the design's state and sequence diagrams.
7. **Task bookkeeping:** the task's own `**Proof:**` command from `tasks.md` passes, and only that task is checked off.
