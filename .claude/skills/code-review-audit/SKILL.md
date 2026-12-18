---
name: code-review-audit
description: Lead Engineer audit of a feature's specs (tasks.md against design.md) or of a code diff against design.md and .claude/rules. Reports only concrete, file:line findings in fixed categories and returns APPROVED or CHANGES_REQUESTED. Use for spec audits in Phase 2 and diff audits in Phase 3/4; not for style reviews or general security reviews.
context: fork
allowed-tools: Read, Grep, Glob, Bash
---
# Lead Engineer SDD Audit

Audit one target: either the specs of a feature (`specs/features/<feature>/tasks.md` against `design.md` and `requirements.md`), or a code diff (`git diff <base>...<branch>`) against `design.md` and `.claude/rules/`. The caller names the target and the base. Read only; never edit files.

Bash is for reading and checking only: `git diff`, `git log`, `git grep`, the build (`dotnet build src/backend/ProtectYou.slnx -c Release -warnaserror`), the DB-free tests (`dotnet test tests/backend/ProtectYou.Domain.Tests`) and the node check scripts. Do not run database-backed tests, migrations or Playwright: other agents may be using them.

## Report these (and only these)

| Category | Report when | Example |
|---|---|---|
| Contract | An endpoint, route, status code, DTO field name, type or field order differs from `design.md`, or the TypeScript model differs from the C# record | `MessageDto` has `subject` after `body`; design.md lists it before |
| Schema | A table, column, type, constraint, index or migration differs from the ER model, or a migration is not reversible | `payment.status` check omits `Rejected` |
| Layering | Domain code references EF Core, ASP.NET or Infrastructure; Api calls Infrastructure directly instead of an Application port; a component bypasses the store the Signal tree names | `ProtectYou.Domain` file uses `Microsoft.EntityFrameworkCore` |
| Behaviour | A state transition, guard, refusal code or call order differs from the state or sequence diagrams or an LD ruling | A Manager can send a claimant email; LD-32 says refused |
| Unapproved scope | A package, API field, column or feature not in `design.md` | New NuGet package in `Directory.Packages.props` |
| Security | A secret, password or connection string with a password in a tracked file; raw SQL built from interpolation; missing authorisation on an endpoint; stack traces or internal detail in a response | `Password=` with a value in `appsettings.json` |
| Incomplete | `TODO`, `NotImplementedException`, an empty `catch`, a stub returning a fixed value, a hard-coded user-facing string outside the text resources (H52) | Snackbar text typed in a component |
| Test gap | A requirement or AC, a new endpoint (happy path, validation failure, unauthorised: dotnet-backend.md) or a refusal path with no test | E44 reject has no unauthorised test |
| Tasks (spec audits) | A design element with no task, a task with no proof command, a dependency in the wrong order, a task touching files another parallel task also touches | Migration task scheduled after the endpoint that needs it |

## Do not report

- Style, naming or formatting a linter or `-warnaserror` would catch, or that is a matter of taste.
- Refactors that are not needed for correctness ("could be simpler").
- Anything `design.md` or the decision log already rules on or accepts (known gaps, accepted deviations, ADRs). Cite the ruling if unsure.
- Code outside the target diff, unless the diff breaks it.
- Generic topics with no code in this repo: disaster recovery, incident response, monitoring and alerting platforms, Angular NgModules (the app uses standalone components).

## Severity

- **BLOCKER**: Contract, Schema, Layering, Behaviour, Unapproved scope or Security finding, or a build or test failure. Any blocker means `CHANGES_REQUESTED`.
- **MAJOR**: a Test gap for a requirement or AC, or an Incomplete finding. Also means `CHANGES_REQUESTED`.
- **MINOR**: documentation or comments out of step with the code. Does not block; list it.

## Output

```
VERDICT: APPROVED | CHANGES_REQUESTED
Checked: <target and base, commands run with results>
Findings:
1. [BLOCKER|MAJOR|MINOR] <Category> — <file:line> — <what is wrong, citing design.md section or rule> — Fix: <one-line remedy>
```

Write `Findings: none` when there are none. Do not pad the list: a short, certain list is better than a long, doubtful one. If something is uncertain, say what you checked and why it is uncertain instead of raising it as a finding.
