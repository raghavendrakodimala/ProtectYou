# ADR-0014: Continuous integration on GitHub Actions with a PostgreSQL service container

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** product owner (the decision to have CI, SEC-OQ-1 in 00-system-design-notes.md §7); solution-architect (shape).
- **Related:** B7, K4, NFR-17; SEC-14, SEC-OQ-1; design.md HLD-4 "Continuous integration", HLD-8.2, HLD-8.3; ADR-0007, ADR-0013.

## Context

The local per-task gate is `/verify-sdd-slice`. The product owner wants a reviewer to see green gates on every push. Those gates are build, tests, dependency vulnerability audits and the AI-SDK deny-list (SEC-OQ-1). The brief rules out a deployment pipeline (B7). The integration tests need a real PostgreSQL 18 (HLD-8.3). The local machine is Windows and runs no Docker.

## Decision

1. **One workflow.** `.github/workflows/ci.yml` runs on push and on pull request, on `ubuntu-latest`. It builds and checks only. It deploys nothing.
2. **PostgreSQL in CI.** A `postgres:18` service container (pinned by digest) is mapped to `localhost:5432`. A set-up step creates the non-superuser role and `protectyou_test` (SEC-16).
   - Tests run as `Development`.
   - The connection string comes from a workflow environment variable with a throwaway password, not from a repository secret.
   - The `reseed` guard (loopback host, `protectyou_test`) holds unchanged.
3. **Steps.** The workflow runs:
   - restore with exact pins and lock files (`npm ci`);
   - `dotnet build`;
   - the Domain, architecture and API integration tests (performance category excluded);
   - `ng build` and front-end unit tests;
   - `dotnet list package --vulnerable --include-transitive` and `npm audit --omit=dev --audit-level=high`, both gating;
   - the AI-SDK deny-list check.
4. **Not in CI.** Playwright E2E and performance runs stay local (Phase 4 and on demand).
5. **Hardening.**
   - `permissions: contents: read`.
   - No repository secrets.
   - Only `actions/checkout`, `actions/setup-dotnet` and `actions/setup-node`, each pinned to a full commit SHA. Every other step is a plain `run:` step.
   - *(Added 2026-12-15, SEC-18.)* Checkout uses `persist-credentials: false`, so the job token is not left in `.git/config`.
   - The triggers are `push` and `pull_request` only, **never `pull_request_target`**.
   - The job has a `timeout-minutes` limit.
6. *(Added 2026-12-15, SEC-18.)* **NuGet lock files.** `Directory.Build.props` sets `RestorePackagesWithLockFile=true`, and every project's `packages.lock.json` is committed. CI and the local gate restore with `--locked-mode`, so transitive NuGet versions are locked as well as the direct pins (npm already uses `package-lock.json` with `npm ci`).
   - The throwaway passwords in the workflow protect only the ephemeral container.
   - The README says never to reuse them for the local `protectyou` role.

## Consequences

- Every push shows whether the build, tests, audits and deny-list pass. The local gate stays the per-task check.
- CI runs on Linux while the demo runs on Windows. Paths stay configuration-driven (the document storage root points at the runner's temporary folder in CI). A Windows-only problem would surface locally, not in CI.
- A container is used only in CI. The local set-up is unchanged (HLD-4).
- E2E regressions are caught only by the local Phase 4 run.

## Alternatives considered

- **No CI, local gate only:** cheapest, but the reviewer sees no gates (rejected by the product owner).
- **Windows runner with PostgreSQL installed per run:** matches the demo OS, but service containers are not available there, and installing PostgreSQL on every run is slow and fragile.
- **Integration tests skipped in CI:** leaves out the tests that guard money, concurrency and the privacy rules.
- **E2E in CI:** needs the demo host, browsers and a seeded database on every push. That is disproportionate for a take-home.
