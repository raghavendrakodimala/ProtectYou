# ADR-0016: Cross-cutting runtime concerns: rate limiting, request timeouts, exception handling, logging, cancellation and language features

- **Status:** Accepted (2026-12-16): LLD-H54 APPROVED by the `software-architect` (round 2), security review APPROVED, business fit SIGNED_OFF by the `solution-architect` (H54 business-fit sign-off, solution-architect, 2026-12-16). Originally proposed 2026-12-16. A design change made in Phase 3 (H54, decided by solution-architect, 2026-12-16). It is accepted once the `lead-engineer` has written LLD-H54, the `software-architect` has approved it, the `devops-security-engineer` has reviewed the security-relevant parts, and the `solution-architect` has signed off business fit.
- **Deciders:** product owner (the decision itself, H54 in `specs/00-system-design-notes.md` §2); solution-architect (shape).
- **Related:** H54, H31, K4, K5; SEC-OQ-3, SEC-12, SEC-14; NFR-04, NFR-05, NFR-07, NFR-10, NFR-17; design.md HLD-1.4 (AD-10), HLD-6.2, HLD-6.3, HLD-6.11, **HLD-6.16**, HLD-7 (RT-1…RT-7), HLD-8.1, HLD-8.2, HLD-8.3, HLD-9.20, RK-7, RK-9, PQ-H54-1…4; LLD-H54.
- **Amends:** ADR-0009 (two new codes: `RATE_LIMITED` 429 and `REQUEST_TIMEOUT` 504); ADR-0003 (cancellation rule around the unit of work; the ordering is unchanged); the SEC-OQ-3 decision as recorded in RK-7 (rate limiting is now built).

## Context

The product owner asked for modern C# and .NET 11 features "wherever applicable" (records, record structs, `readonly record struct`, runtime-async), and for care with concurrency, parallelism, application logs, global exception handling, rate limiting and API efficiency (H54, 2026-12-16, verbatim in [SDN] §2).

Much of this was already designed:
- optimistic concurrency, idempotency and the race test (ADR-0003);
- the `ProblemDetails` model and the global exception handler (ADR-0009);
- console logging with a privacy policy and a log-capture test (HLD-6.11, SEC-12).

Rate limiting had been explicitly declared a production gap, "not built" (SEC-OQ-3, RK-7).

Constraints:
- the workbench runs on loopback for one presenter, so every caller has the address `127.0.0.1` and the demo password is public;
- no package outside HLD-8.2 and no AI SDK (K4, K5);
- exact pins and `-warnaserror` (SEC-14);
- the Domain and Application stay BCL-only (ADR-0001);
- the race and E2E tests must stay reliable.

## Decision

1. **Rate limiting is built (reverses SEC-OQ-3 for rate limiting only)** with the built-in `Microsoft.AspNetCore.RateLimiting`:
   - per-person token buckets for commands (100 tokens, 50 per second) and reads (300, 150 per second);
   - per-person concurrency for uploads (2 in flight, no queue);
   - one shared anonymous bucket for sign-in (30, 10 per second), and a separate constant-partition bucket `not-found` for the anonymous `/api` fallback (60, 30 per second) (H54 S54-06, solution-architect, 2026-12-16);
   - a global concurrency cap (64 in flight, no queue) below the connection pool;
   - **no limiter queues anywhere** (H54 S54-01, solution-architect, 2026-12-16): the framework treats a queued wait cancelled by the timeout as abandoned and would send an empty 200; with no queue a request gets a permit or a 429 at once, and a request whose time limit expires before its response starts always gets 504 `REQUEST_TIMEOUT`, never an empty 2xx (TIMEOUT-3);
   - the partition key is only the user-id claim of an authenticated principal, otherwise the policy's constant partition; never headers, query, route values, client address or the raw token (H54 S54-06, solution-architect, 2026-12-16);
   - values in validated technical configuration; no on/off switch and no exemption by environment, role or address; zero is rejected;
   - placed after authorization, so 401 and 403 come first;
   - refusal: 429 set explicitly (the framework default is 503) `ProblemDetails`, `code` `RATE_LIMITED`, `Retry-After` in whole seconds, text from resources (H52).
2. **Request timeouts** with the built-in middleware: 30 s for the API, 120 s for uploads, 300 s for the streamed download (long but finite, so a slow reader cannot hold a global permit for hours; (H54 S54-08, solution-architect, 2026-12-16)); 504 `ProblemDetails`, `code` `REQUEST_TIMEOUT`; the SPA treats a 504 on a state-changing request as an unknown outcome and retries with the same idempotency key.
3. **Global exception handling** keeps one `IExceptionHandler` and the fixed 500, never exposes exception detail in any environment, logs each 500 exactly once itself (the framework does not log exceptions a handler reports as handled), returns the request's W3C trace id in every `ProblemDetails`, and never treats a client abort as an error.
4. **Logging** (sign-in events: on success the staff user id and stored name, on failure only `SIGN_IN_FAILED` with no submitted value, (H54 S54-02, solution-architect, 2026-12-16)) stays `Microsoft.Extensions.Logging` to the console, with source-generated `[LoggerMessage]` methods only (CA1848 and CA2254 as build errors), event-id ranges per area, fixed levels, `Activity` trace-id correlation, and logging only in Api and Infrastructure. The personal-data rules and `RequestLogMiddleware` are unchanged, except that the request line of a 429 is written at `Debug`, not `Information`, so a runaway client cannot flood the console; a throttled `Warning` per partition and policy still reports refusals (H54 R8-4, solution-architect, 2026-12-16). `UseHttpLogging` stays off.
5. **Cancellation and parallelism.** Tokens are forwarded end to end (CA2016). The token is honoured up to the domain decision; once the unit of work starts, it completes without the request token, so cleanup always runs and the outcome is deterministic. One `DbContext` per request, never used in parallel; no sync over async; no shared mutable state. `DbContext` pooling only if the context has no request-scoped dependencies (LLD-H54).
6. **Efficiency** stays lean: what is designed (projections, flags in SQL, paging, summary in command responses, `MapStaticAssets` with pre-compressed assets) is enough. System.Text.Json source generation is allowed (LLD-H54 decides). Response compression, output caching and `If-None-Match` → 304 are rejected.
7. **Language features.** Generally available C# and .NET 11 features are used where they help; entities and aggregates are never records; no preview features. Runtime-async is used only if SDK 11.0.101 supports it without preview mode **and Microsoft does not document it as a preview feature** (on by default, or one supported central switch verified by the full build and test suites); otherwise it is deferred. (H54 R8-1, solution-architect, 2026-12-16) Microsoft's .NET 11 documentation (as of 2026-12-10) still calls runtime-async "a preview feature", so it is **not enabled**; the product owner declined a waiver (2026-12-16). The type-by-type placement and the runtime-async finding are in LLD-H54.

No package is added: all of the above is in the BCL, the .NET SDK or the ASP.NET Core shared framework the Api already references.

## Consequences

- API contract: two new codes (`RATE_LIMITED`, `REQUEST_TIMEOUT`), the `Retry-After` header, and 429 and 504 in the OpenAPI responses and TypeScript models. Two new English messages need product-owner wording (PQ-H54-1).
- Security review: the production-gap list in `security-review.md` changes for rate limiting (item 11) and keeps "no lockout" for sign-in (item 2); the `devops-security-engineer` reviews H54.
- Tests: RATE-1…5, RATE-COVERAGE (the `/api` fallback included), RATE-HEADROOM (no 429 in any suite under default values), EXC-1, EXC-2, LOG-1…3 (LOG-2 with two failed sign-ins: the password as user name, and CR/LF), TIMEOUT-1, TIMEOUT-2, TIMEOUT-3, analyzer rules as build errors.
- Build time: roughly 1.5–3 h more (RK-9), declared in the README under H31.
- Limits on loopback do not defend against abuse. They stop runaway clients, keep in-flight work below the connection pool, and show the mechanism; the README says so.

## Alternatives considered

- **Keep rate limiting as a declared gap (SEC-OQ-3):** overruled by the product owner (H54).
- **Partition by client address or by token:** loopback makes the address meaningless; a token key would double a person's allowance across tabs and keep the token in server memory.
- **Strict, visible limits:** would trip RACE-PARALLEL and parallel E2E runs, and protect nothing more on loopback.
- **Serilog, OpenTelemetry, the redaction library, Polly, threading-analyzer packages:** packages outside HLD-8.2.
- **Honouring cancellation during commit:** could stop between commit and cleanup.
- **Response compression:** no bandwidth gain on loopback and extra CPU (BREACH is moot over plain HTTP on loopback) (H54 S54-review note, solution-architect, 2026-12-16).
- **Output caching:** a shared cache could serve one person's allowed actions and flags to another, and it conflicts with `no-store` (NFR-04).
- **Conditional GET (304):** flags and allowed actions change with time and actor without a version change (ADR-0006).
- **Preview language or runtime features:** break exact pins and `-warnaserror`.
- **Records for entities and aggregates:** structural equality is wrong for identity-bearing objects.
