# Claims Workbench: Security Review (Phase 2e)

> **Reviewer:** `devops-security-engineer`. **Date:** 2026-12-15. **Scope:** design documents only (no code exists yet).
> **Reviewed:** `design.md` (HLD revision of 2026-12-15, LLD revision 4): HLD-4, HLD-6, HLD-8, HLD-9, RK-6; LLD-0, LLD-7, SQ-09, SQ-12, CP-1…CP-9, LLD-2.7, "Database Schema", ".NET 11 API Contracts", "Angular Component & Signal State Tree", "Security & Authorization". ADR-0002, ADR-0005, ADR-0013 (others as needed). `specs/00-system-design-notes.md` §1.1, §1.7; `specs/00-domain-rules.md` DOM-29, DOM-45, DOM-47; `requirements.md` FR-04, FR-05, FR-112, FR-127, FR-128, NFR-10, Out of Scope. `.gitignore`.
> **Judged as:** a local, single-machine demo with synthetic data. Production gaps are listed separately for the README.

## Verdict: **CHANGES_REQUESTED**

There are no blockers. Six **major** findings (SEC-01…SEC-06) must be fixed in the design before the Phase 2 gate. Each fix is small and needs no new package. The eleven **minor** findings (SEC-07…SEC-17) can be fixed in the same revision, or carried into `tasks.md` as named acceptance criteria.

### The two items the solution-architect asked about

**(1) Plain HTTP on loopback, with no HTTPS redirect and no HSTS (RK-6, ADR-0013): ACCEPTED for the demo, on condition of SEC-01.**
- Nothing leaves the machine. `http://localhost` is a secure context in Chromium and Edge, so `crypto.randomUUID()`, which the SPA uses for idempotency keys, works there.
- The reason for leaving out HSTS is correct. HSTS for `localhost` would stick in the browser and break every other local HTTP project on the machine.
- The reason for leaving out the HTTPS redirect is also correct, because no HTTPS port is bound.
- The real local threat is **DNS rebinding**. A web page the presenter opens during the demo can resolve its own host name to 127.0.0.1. It can then sign in with the public password `demo` and read or change claims. Plain HTTP on loopback is acceptable only with Host-header filtering and an enforced loopback-only binding (SEC-01).

**(2) The built-in bearer token, kept per tab in `sessionStorage`, with password `demo` (ADR-0002): ACCEPTED for the demo, on condition of SEC-03, SEC-04, SEC-10 and SEC-15.**
- The token is opaque and protected by data protection.
- No package or signing key is needed.
- One identity per tab is exactly what DOM-65 needs.
- CSRF does not apply.
- The actor comes only from the token, and this is tested.
- The password is hashed with `PasswordHasher<User>` (PBKDF2), and the dummy-hash path on sign-in makes timing uniform.
- The remaining risk is that any script injected into the page can read the token in `sessionStorage`. This is acceptable only because the CSP stays strict on scripts (`script-src 'self'`, SEC-04) and the SPA never renders HTML from data (SEC-15).
- The tokens cannot be revoked, last 8 hours, and use a shared, known password. These are declared production gaps (see below), not demo defects.

---

## Findings

Severity scale:
- **blocker:** unsafe even for the demo.
- **major:** must change in the design before approval.
- **minor:** fix in this revision, or carry into `tasks.md` as an explicit acceptance criterion.

### SEC-01 (major): DNS rebinding and binding to loopback only

- **Location:** HLD-4 "Transport"; ADR-0013 decision 4; LLD "Security & Authorization › Other controls › Transport and headers".
- **Issue:**
  - The design says "bound to loopback" but never says how this is enforced. `ASPNETCORE_URLS`, `launchSettings.json` or a `--urls` argument can silently bind to `*` or to `0.0.0.0`.
  - The design does not restrict the `Host` header. The `AllowedHosts: "*"` from the template, together with the publicly known password `demo`, makes the API reachable by DNS rebinding from any web page opened in the demo browser. Such a page could read synthetic personal data and issue payments.
  - The Angular dev server has the same exposure if it is started with `--host 0.0.0.0` or with its host check disabled.
- **Required change:**
  1. Set the Kestrel endpoint in configuration to `http://localhost:5080`. Add a start-up check: the host **refuses to start** if any bound address is not loopback.
  2. Set `AllowedHosts` to `localhost;127.0.0.1;[::1]` so that host filtering returns 400 for any other `Host`. Add an integration test that sends `Host: evil.example` and expects 400.
  3. State that `ng serve` runs with its defaults: bound to localhost, host check on, never `--host 0.0.0.0` and never `--disable-host-check`.
  4. Add these points to ADR-0013 decision 4 and to the LLD "Other controls".
- **Owner:** `solution-architect` (HLD-4, ADR-0013); `lead-engineer` (LLD "Other controls", test).

### SEC-02 (major): The environment model is not defined, so secrets and "dev only" guards do not work

- **Location:** HLD-4 steps 2 and 5 ("the demo runs in Release, usually not as `Development`"); ADR-0013 decision 5 ("`reseed` (dev only)"); LLD "Other controls › Secrets"; Seed outline ("demo password from configuration").
- **Issue:**
  - `WebApplication.CreateBuilder` loads **user-secrets only when the environment is `Development`**. The demo host runs in Release and outside `Development`, so it finds no connection string and no demo password. The obvious workaround is to paste the connection string into `appsettings.json`, which is exactly what must never be committed.
  - "`reseed` dev only" cannot be enforced by `IsDevelopment()`, because the walkthrough runs `reseed` against the non-Development demo host.
  - The design never says in which environments the OpenAPI document and the developer exception page are active.
- **Required change:** define the environments explicitly in HLD-4, for example `Development` (`dotnet run`, tests) and `Demo` (Release walkthrough). For each environment, list:
  - the configuration sources;
  - whether `reseed` is allowed;
  - whether OpenAPI is exposed;
  - the error-page behaviour.

  Then:
  1. Load user-secrets explicitly in both environments, with `AddUserSecrets<Program>(optional: true)`, or document environment variables (`ConnectionStrings__Workbench`) for `Demo`.
  2. The host **fails fast** with a clear message when the connection string or the demo password is missing. It never falls back to a built-in default.
  3. `reseed` is guarded by the environment allow-list **and** by a check that the connection-string host is `localhost`, `127.0.0.1` or `::1`. Integration-test set-up refuses to reseed any database except `protectyou_test`.
  4. The demo password `demo` is public (SDN DOM-62). Treat it as a documented, non-secret demo value supplied through the same configuration source. Keep the rule "never a credential in a committed `appsettings*.json`".
- **Owner:** `solution-architect` (HLD-4, ADR-0013); `lead-engineer` (composition root, Seed outline, "Other controls").

### SEC-03 (major): Endpoints outside `/api` have no explicit authorization rule

- **Location:** LLD "Authorization policies" (fallback policy "authenticated"); AUTH-COVERAGE test; ADR-0013 decision 2 (static SPA with fallback to `index.html`); ".NET 11 API Contracts" (OpenAPI document).
- **Issue:**
  - In demo mode the host also exposes:
    - the static-asset endpoints (`MapStaticAssets` or `UseStaticFiles`);
    - the SPA fallback (`MapFallbackToFile("index.html")`);
    - the OpenAPI document endpoint, if one is mapped.
  - The fallback authorization policy applies to every endpoint without metadata. As designed, it will return **401 for deep links such as `/claims/UK-MOT-000123` and possibly for JS and CSS bundles**. AUTH-COVERAGE will fail on these endpoints or force ad-hoc exceptions later.
  - An unrestricted fallback also answers unknown `/api/...` routes with `200 index.html` instead of a 404 `ProblemDetails`.
  - The design says nothing about any of this.
- **Required change:**
  1. List the non-API endpoints in "Security & Authorization", with `AllowAnonymous` stated deliberately for static assets and the SPA fallback. These serve only public build output and no data.
  2. Restrict the SPA fallback to paths outside `/api` (for example, map the fallback with a pattern or a `MapWhen` that excludes `/api`). Unknown `/api/*` returns 404 `ProblemDetails`.
  3. Decide on the OpenAPI document: either expose it only in `Development` and mark it `AllowAnonymous`, or require authentication. See also SEC-07.
  4. Extend AUTH-COVERAGE so that every endpoint is either in the AUTH-401 table or in an explicit **anonymous allow-list** (E01 plus the static, SPA-fallback and OpenAPI entries above). Any other anonymous endpoint fails the test.
  5. Add tests: a deep link returns `index.html` without a token; `GET /api/does-not-exist` returns 404 `ProblemDetails`, not HTML.
- **Owner:** `lead-engineer`.

### SEC-04 (major): The CSP as written will break the Angular app

- **Location:** LLD "Other controls › Transport and headers" (LD-20 CSP): `style-src 'self'`.
- **Issue:**
  - Angular adds component styles at runtime as `<style>` elements. Static `style="…"` attributes in templates are also set as attributes. Both are blocked by `style-src 'self'` unless there is `'unsafe-inline'` or a nonce, so Angular Material would render unstyled.
  - The CLI's default critical-CSS inlining (`optimization.styles.inlineCritical`) writes a `<link … onload="this.media='all'">` handler. `script-src 'self'` blocks that handler, so the global stylesheet never applies.
  - The policy is also attached only to "the SPA's HTML responses", but the fallback that serves `index.html` (SEC-03) is not named.
- **Required change:** choose and record one of these options, and test it.
  - **Option A (recommended for the demo):**
    - `style-src 'self' 'unsafe-inline'`;
    - keep `script-src 'self'` strict, with no `'unsafe-inline'` and no `'unsafe-eval'`;
    - set `inlineCritical: false` in `angular.json`.

    Style injection is a far smaller risk than script injection, and `script-src` is what protects the token in `sessionStorage`.
  - **Option B:** a per-response nonce. The host rewrites `index.html` with `ngCspNonce` and sends `style-src 'self' 'nonce-…'`.

  In both cases:
  - the policy is applied to every `index.html` response, including the fallback;
  - a Playwright check on the demo-mode host fails on any `securitypolicyviolation` event or CSP console error on every screen.

  Optional hardening:
  - API JSON responses carry `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'`;
  - add `Cross-Origin-Opener-Policy: same-origin`.
- **Owner:** `lead-engineer` (LD-20, "Other controls", E2E criterion).

### SEC-05 (major): The multipart upload is "streamed", but the binding mechanism is not specified

- **Location:** HLD-6.10, ADR-0005 decision 2, SQ-09, LLD-7, "Other controls › Input limits", E38–E40.
- **Issue:**
  - If E38–E40 bind `IFormFile`, `IFormFileCollection` or `IFormCollection`, ASP.NET Core **buffers the whole form before the handler runs**: anything over 64 KB goes to temp files in `%TEMP%`. As a result:
    - "counted while streaming" and "nothing written" become false;
    - a 31.5 MB message is spooled to disk before the count check runs;
    - copies of personal evidence land in a folder that is neither the configured store nor covered by the orphan sweep.
  - Minimal API endpoints that bind form data also carry antiforgery metadata in .NET 8 and later. They fail at runtime unless antiforgery is disabled for them. A developer might "fix" that by adding cookie antiforgery, which serves no purpose for bearer auth.
  - SQ-09 checks `confirmedClaimNumber` and the document type **before** writing the file. With a streaming reader, that only works if the form fields arrive before the file sections.
- **Required change:** state in LLD-7 or SQ-09:
  1. E38–E40 read `Request.Body` with `MultipartReader`. They take no form-binding parameters, so there is no buffering to `%TEMP%` and no antiforgery metadata. If form binding is ever used instead, `.DisableAntiforgery()` is explicit and documented as "bearer auth, CSRF not applicable".
  2. The SPA appends every text field to `FormData` **before** the files. The server returns 400 `VALIDATION_FAILED` if a file section arrives before the required fields.
  3. Limits enforced while reading:
     - each non-file field is capped (for example 16 KB, which covers the 4,000-character text in UTF-8);
     - unknown section names return 400;
     - the number of file sections is checked as it is read, so the (max + 1)th file returns `MESSAGE_DOCUMENT_LIMIT_EXCEEDED` before it is written;
     - each file is cut off at `MaxDocumentBytes + 1`;
     - `MultipartBoundaryLengthLimit` and `HeadersLengthLimit` keep their defaults.
  4. An integration test uploads a file over the limit and asserts that nothing appears in the document root **or** in the ASP.NET temp folder.
- **Owner:** `lead-engineer`.

### SEC-06 (major): The orphan sweep and the storage root need guard rails

- **Location:** LLD-7 (`LocalDiskDocumentStore`, `OrphanFileSweeper`: "deletes files older than one hour that have no `documents` row"); HLD-6.10; ADR-0005.
- **Issue:**
  - `Documents:RootPath` is configurable. The sweep deletes **every** file under the root that is older than one hour and has no row.
  - A wrong value would make the start-up sweep delete the presenter's own files without warning. Examples: a drive root, `%USERPROFILE%`, or the repository.
  - Junctions or symbolic links under the root would also be followed.
  - Nothing says that the read and write paths re-validate the storage key before `Path.Combine`.
- **Required change:**
  1. At start-up the host validates the root and refuses to start if it is invalid. The root must be:
     - absolute;
     - not a drive root;
     - not the user-profile folder itself;
     - not inside the repository or the web root.

     The host creates the root if it is missing.
  2. The sweep deletes only files whose path relative to the root matches the storage-key pattern exactly (`^\d{4}/\d{2}/[0-9a-f]{32}$`). It skips reparse points (junctions and links), never recurses through them, and never deletes folders.
  3. `OpenRead`, `OpenWrite` and `Delete` accept only keys that match the same pattern, and check that the full path stays under the root. This is defence in depth: keys are generated by the server.
  4. Add a unit test: a decoy file with another name or depth, and a junction, survive the sweep.
- **Owner:** `lead-engineer`.

### SEC-07 (minor): Generating OpenAPI at build time needs a package outside the allow-list

- **Location:** ".NET 11 API Contracts" header ("OpenAPI document generated at build time by `Microsoft.AspNetCore.OpenApi`"); "TypeScript interfaces › Contract check"; HLD-8.2.
- **Issue:** build-time generation needs `Microsoft.Extensions.ApiDescription.Server`, which HLD-8.2 does not allow. Without it, the document exists only at runtime through `MapOpenApi()`, which is an endpoint and has the authorization questions of SEC-03.
- **Required change:** choose one of these.
  - **(a)** An integration test (WebApplicationFactory) fetches `/openapi/v1.json` and writes it to a file for `check-api-models.mjs`. `MapOpenApi()` runs only in `Development`.
  - **(b)** The `solution-architect` adds the package to HLD-8.2.

  Option (a) needs no new package.
- **Owner:** `lead-engineer`; `solution-architect` only if (b) is chosen.

### SEC-08 (minor): Handling of the original file name and of downloads

- **Location:** `documents.original_file_name text` (no constraint); LLD-7 downloads (`filename*=UTF-8''{original}`); "Authentication › Document download" (the SPA "opens it through an object URL"); "Other controls › Files" ("never … rendered inline").
- **Issue:**
  - The file name is stored as the client sent it, with no length cap and no sanitisation. It can contain control characters, path segments (`C:\fakepath\…`) or several kilobytes of text.
  - If the header is built by string formatting rather than RFC 5987 encoding, it will throw on CR/LF or emit an invalid header.
  - Opening the blob URL renders the file inline in the SPA's origin. That contradicts "never rendered inline" and depends on the blob's type.
  - The file name can also hold personal data, so it must stay out of logs and audit summaries. LD-12 already keeps it out of summaries; logs need the same rule.
- **Required change:**
  1. Normalise the name on upload:
     - keep the last path segment only;
     - remove control characters;
     - cap it at 255 characters;
     - use a fallback such as `document.pdf` if the name is empty.

     Add a `char_length` check constraint.
  2. Build `Content-Disposition` through the framework (`TypedResults.Stream(..., fileDownloadName:)` or `ContentDispositionHeaderValue.SetHttpFileName`), never by string concatenation.
  3. In the SPA:
     - build the `Blob` with a type taken from `ReferenceStore.allowedContentTypes`, never from an unchecked header;
     - offer **download** through an anchor with the `download` attribute, or open PDF and images only, in a new tab with `noopener`;
     - revoke the object URL afterwards.

     Then align the wording "never rendered inline" with whatever is chosen.
  4. Add the file name to the log-privacy assertion set (SEC-12).
- **Owner:** `lead-engineer`.

### SEC-09 (minor): No tests for cross-claim access (IDOR) or for previews by a non-assignee

- **Location:** "Required authorization tests"; LLD-2.7 (`DOCUMENT_NOT_FOUND`, `LETTER_NOT_FOUND`: "not on this claim"); INV-27 and INV-38; E21, E22.
- **Issue:**
  - The design scopes lookups correctly to the claim:
    - documents and letters by `(claim_id, id)`;
    - payments by per-claim number;
    - payees and recipients by the claim's market or claimant.
  - However, no test set proves this scoping.
  - AUTH-403-ASSIGNEE leaves out the previews E21 and E22. The design says "domain guards apply" but does not say whether a non-assignee gets `NOT_ASSIGNEE` on a preview.
- **Required change:**
  1. Add a test set **AUTH-SCOPE** with these cases:
     - claim B's document id through claim A's route (E16) returns 404 `DOCUMENT_NOT_FOUND`;
     - claim B's letter id through claim A (E20) returns 404 `LETTER_NOT_FOUND`;
     - a payment number that does not exist on claim A (E34–E36) returns 404 `PAYMENT_NOT_FOUND`;
     - a claimant id of another claim as payee (E22, E33) returns 422 `PAYEE_NOT_ALLOWED`;
     - a repairer or vendor from another market (E22, E33, E38, E39) returns 422;
     - `originalClaimNumber` on another policy (E28) returns 422 `DUPLICATE_ORIGINAL_INVALID`;
     - an idempotency key replayed by another actor is treated as a new key.
  2. State the rule for previews by a non-assignee. Recommended: the same `NOT_ASSIGNEE` as the command. Add E21 and E22 to AUTH-403-ASSIGNEE, which makes 13 tests.
- **Owner:** `lead-engineer`.

### SEC-10 (minor): Token-validation tests and stale actors after `reseed`

- **Location:** AUTH-401; ADR-0002 Consequences ("tokens survive an API restart"); Seed outline (user ids); `CurrentActorFromPrincipal`.
- **Issue:**
  - AUTH-401 covers "no token" and "expired" but not a **tampered or garbage** token, which ADR-0002 decision 6 names ("invalid token").
  - The expired-token test is meaningful only if the bearer scheme's `TimeProvider` is the injected fake one.
  - Tokens outlive `reseed`. If seeded users get new ids on each reseed, a token from before the reseed carries a `sub` that no longer exists. Every write then fails with an FK violation (500), and reads run as a ghost actor.
- **Required change:**
  1. Add a third AUTH-401 variant: a malformed or tampered token, giving 39/44 × 3.
  2. State that the bearer scheme options use the DI `TimeProvider`.
  3. Give the seeded users fixed, constant GUIDs. Alternatively, have the current-actor port check that the user exists and has the same role, and return 401 `UNAUTHENTICATED` otherwise.
- **Owner:** `lead-engineer`.

### SEC-11 (minor): ProblemDetails can leak internals outside the domain-error path

- **Location:** HLD-5.6, CP-9 (`INTERNAL_ERROR`), "Status code rules", LLD-2.7 (`CLAIM_NOT_FOUND` echoes `{claimNumber}`).
- **Issue:**
  - The domain-error path is clean. The other paths are not specified, and all of them can put exception text in the body:
    - in `Development`, which is the default environment for `WebApplicationFactory`, the developer exception page and `RouteHandlerOptions.ThrowOnBadRequest`;
    - `BadHttpRequestException` messages;
    - `DbUpdateException` and `PostgresException`, which can include constraint names, SQL and, with `Include Error Detail=true`, key values.
  - `CLAIM_NOT_FOUND` reflects an unbounded route value back to the client.
- **Required change:**
  1. The exception handler writes only `type`, `title`, `status`, `code`, `detail` (fixed text) and `traceId`, in **every** environment. It never writes an `exception`, `stackTrace` or `errors` built from exception messages.
  2. `VALIDATION_FAILED.errors` names fields and gives fixed messages. It never echoes the submitted values.
  3. No connection string sets `Include Error Detail=true`.
  4. Add a route constraint on `{claimNumber}`: maximum length 20 and the claim-number character set. Anything else gets 404 `CLAIM_NOT_FOUND` without echoing the value.
  5. Add an integration test, run in `Development`, that injects a fault and asserts the 500 body contains no exception type name, stack frame, SQL, schema or constraint name.
- **Owner:** `lead-engineer`.

### SEC-12 (minor): Logging details beyond the stated policy

- **Location:** HLD-6.11; "Other controls › Logging"; log-capture test (HLD-6.11, NFR-10).
- **Issue:**
  - The built-in `Microsoft.AspNetCore.Hosting.Diagnostics` "Request starting/finished" logs at `Information` include the raw path and query string, not the route template. Claim numbers in paths are permitted by HLD-6.11. Even so, the policy "route template, never query strings with claim content" will not hold unless the framework log is configured.
  - The log-capture test asserts on seeded personal data only. Its assertion set does not include:
    - the bearer token;
    - the demo password;
    - the `Authorization` header;
    - uploaded file names;
    - note, reason or message text.
- **Required change:**
  1. Raise `Microsoft.AspNetCore.Hosting.Diagnostics` to `Warning` and log the design's own request line (method, route template, status, duration, trace id, user id). Alternatively, accept and document that raw paths are logged.
  2. Leave `UseHttpLogging` and `HttpLoggingFields.RequestBody`/`RequestHeaders` off.
  3. The log-capture test also asserts that none of these appear in the logs:
     - the issued token;
     - `demo`;
     - `Bearer `;
     - an uploaded file name;
     - a note, reason or message text sent during the walkthrough.

     It runs with EF Core command logging at `Information`.
- **Owner:** `lead-engineer`.

### SEC-13 (minor): Guard rails against SQL injection

- **Location:** RK-2 and SA-05 (`FromSql` fallback); LD-10 (per-market `CASE`); the `reseed` `TRUNCATE`; migrations `0002` (raw SQL).
- **Issue:** the posture is correct: `FromSql` with interpolation, "never string concatenation", and expression-built `CASE`. Nothing, however, enforces it in the build.
- **Required change:**
  1. `FromSqlRaw`, `ExecuteSqlRaw` and `SqlQueryRaw` are used only with constant strings. Interpolated SQL goes through `FromSql` or `ExecuteSql`.
  2. The EF Core analyzer warning **EF1002** (and the other EF1xxx security diagnostics) is promoted to an error in `Directory.Build.props`.
  3. The `reseed` `TRUNCATE` uses a constant table list in code.
  4. LD-10's `CASE` is built as an expression tree (constants and parameters), never as SQL text.
  5. Add a reflection or grep check to `/verify-sdd-slice` that fails on `FromSqlRaw(`, `ExecuteSqlRaw(` or `SqlQueryRaw(` given an interpolated string (`$"`).
- **Owner:** `lead-engineer`.

### SEC-14 (minor): Supply-chain controls

- **Location:** HLD-8.2 ("11.x" versions), NFR-17 ("Package check in `/verify-sdd-slice`"), "Fonts and icons" (`PROVENANCE.md`).
- **Issue:**
  - The allow-list is tight and has no AI SDKs, which is sound.
  - Floating versions ("11.x") are not reproducible.
  - No lock files are named.
  - The design names no vulnerability scan.
  - Vendored font files have no integrity record.
- **Required change:**
  1. Pin exact versions in the `.csproj` files, for example central package management in `Directory.Packages.props`, with `PrivateAssets` on EF Design.
  2. Commit `package-lock.json` and install with `npm ci`.
  3. Keep the SDK's NuGet audit on (`NuGetAudit`, `NuGetAuditMode=all`) and treat `NU1903` and `NU1904` (high and critical) as errors.
  4. `/verify-sdd-slice` and the Phase 4 merge check run:
     - `dotnet list package --vulnerable --include-transitive`;
     - `npm audit --omit=dev --audit-level=high`, plus a full `npm audit` report that is reviewed, not gating.
  5. Run a deny-list check for AI SDKs over every `.csproj` and `package.json`: `Microsoft.Extensions.AI*`, `Microsoft.SemanticKernel*`, `OpenAI`, `Azure.AI.OpenAI`, `LangChain*`, `openai`, `@langchain/*`, `@anthropic-ai/*`.
  6. `PROVENANCE.md` records the SHA-256 of each vendored `woff2` file beside its source, version, date and licence.
- **Owner:** `lead-engineer` (pins, checks and provenance into `tasks.md`); `solution-architect` to replace "11.x" in HLD-8.2 with "exact 11.0.x, pinned".

### SEC-15 (minor): XSS hygiene in the SPA and `returnUrl`

- **Location:** HLD-6.1 ("letter and message bodies are rendered as text"); "Refusal handling" (`/sign-in?returnUrl=…`).
- **Issue:**
  - Everything that protects the token in `sessionStorage` depends on never rendering data as HTML. Nothing checks this rule.
  - After sign-in, `returnUrl` is followed without any stated validation, which is an open-redirect pattern.
- **Required change:**
  1. A lint or grep check in the front-end test step fails on any of these in `frontend/src`:
     - `[innerHTML]`;
     - `innerHTML =`;
     - `outerHTML`;
     - `insertAdjacentHTML`;
     - `bypassSecurityTrust`;
     - `document.write`.
  2. Accept `returnUrl` only if it is a relative app path: it starts with a single `/`, has no `//`, no `\` and no scheme. Navigate with `Router.navigateByUrl`, never with `window.location`. Fall back to the start page otherwise.
- **Owner:** `lead-engineer`.

### SEC-16 (minor): The PostgreSQL login role

- **Location:** HLD-4 (SA-Q3, one login role); "Other controls › Database access".
- **Issue:**
  - One role is accepted for the demo, which is reasonable.
  - The design does not forbid the default `postgres` **superuser**. A superuser can bypass the append-only triggers with `session_replication_role` and can reach every other database on the machine.
  - The PostgreSQL Windows installer usually sets `listen_addresses='*'`, so network reach depends on `pg_hba.conf`.
- **Required change:**
  1. State in HLD-4 and the README that the connection string uses a dedicated **non-superuser** role (for example `protectyou`) that owns `protectyou` and `protectyou_test`. Ownership is enough for migrations, triggers and `TRUNCATE`.
  2. The README tells the presenter to confirm that `pg_hba.conf` allows only `127.0.0.1/32` and `::1/128` with `scram-sha-256`.
- **Owner:** `solution-architect` (HLD-4).

### SEC-17 (minor): `.gitignore` coverage and one diagram label

- **Location:** repository `.gitignore`; "Architecture & Data Flow" diagram (edge `INT → EP` labelled "HTTPS JSON, bearer token").
- **Issue:**
  - `.gitignore` already covers `bin/`, `obj/`, `node_modules/`, `storage/`, `.env` and `appsettings.Development.local.json`. It does not cover:
    - the built SPA copied into the API's static web root;
    - `appsettings.*.local.json` in general;
    - `.env.*`;
    - certificates and keys (`*.pfx`, `*.pem`, `*.key`);
    - `TestResults/`.
  - The data-flow diagram says HTTPS, which contradicts HLD-4.
- **Required change:**
  1. Name the `.gitignore` additions in `tasks.md`, as the first infrastructure task.
  2. Relabel the edge "HTTP (loopback) JSON, bearer token".
- **Owner:** `lead-engineer`.

---

## Production gaps the README must declare

The README needs a "Demo security: not production" section with one line per gap. Each line says what the demo does and what production would do.

1. **Transport:**
   - Demo: plain HTTP on loopback, with no TLS and no HSTS.
   - Production: TLS 1.2 or later at a reverse proxy or gateway, HSTS, managed certificates.
2. **Authentication:**
   - Demo: seeded accounts with the shared, published password `demo`. No SSO/OIDC, MFA, password policy, lockout, or rate limit on sign-in.
   - Production: OIDC SSO with MFA (S1, DOM-66).
3. **Session tokens:**
   - Demo: opaque bearer tokens in `sessionStorage`, readable by any script on the page. They last 8 hours, cannot be revoked, have no rotation, and sign-out only discards them in the browser.
   - Production: short-lived access tokens, a server-side session or a BFF with `HttpOnly` cookies and CSRF protection, and revocation.
4. **Key management:**
   - Demo: the data-protection key ring is in the user profile, protected by DPAPI.
   - Production: a shared, protected key store with rotation.
5. **Authorization:**
   - Demo: every signed-in user can read every claim, including claimant contact details. There is no market-scoped access and no authority limits.
   - Production: see DOM-48, DOM-13 and DOM-69.
6. **Reads are not audited:**
   - Demo: who viewed a claim's personal data or downloaded a document is not recorded. Only changes are audited.
7. **Database privileges:**
   - Demo: one login role owns the schema and can `TRUNCATE` or disable the append-only triggers. Migrations run from the developer machine.
   - Production: separate migrator, application and read-only roles; migrations from a pipeline; audit copied to tamper-evident (WORM) storage.
8. **Secrets:**
   - Demo: the connection string is in user-secrets or environment variables, in plain text on the developer machine.
   - Production: a secret vault or managed identity.
9. **Documents:**
   - Demo: no malware scanning and no content disarm. The type check is a file-signature check only. Files sit on local disk without encryption at rest.
   - Production: object storage with encryption, scanning and retention (DOM-29, S9).
10. **Personal data:**
    - Demo: synthetic data only. No retention periods, erasure, subject access or market privacy rules (DOM-47). No encryption at rest for the database.
11. **Availability:**
    - Demo: no rate limiting or DoS protection beyond request-size limits and page-size caps. No backup or restore.
12. **Monitoring:**
    - Demo: console logging only. No central log store, security-event alerting or intrusion detection.
13. **Delivery pipeline:**
    - Demo: no CI security gates (SAST, secret scanning, dependency scanning, container scanning). Checks run locally through `/verify-sdd-slice`, unless the Open Question below decides otherwise.
14. **Browser hardening (only if Option A of SEC-04 is chosen):**
    - Demo: the CSP allows inline styles.
    - Production: nonce-based styles.
15. **Payments and letters:** simulated only. No bank data model, no sanctions, KYC or real channels (FR-127, ADR-0008).

## Checked and found sound

- **Authorization model:**
  - Fallback policy "authenticated".
  - Role policies on every command, append and preview.
  - Domain guards for assignee, take-over and Manager rules, so there are two layers.
  - 401 and 403 written as `ProblemDetails` through `OnChallenge` and `IAuthorizationMiddlewareResultHandler`.
  - Every row of the role × endpoint matrix is consistent with the endpoint catalogue.
- **Test counts check out:**
  - AUTH-401: 39 MVP endpoints (40 minus E01), 44 with stretch.
  - AUTH-403-ROLE: 22 (E06, E07, E21–E40), 27 with stretch.
  - AUTH-403-ASSIGNEE: 11 (E24–E28, E31–E36).
  - AUTH-ALLOW: 17 (E02–E05, E08–E20).
  - The AUTH-COVERAGE reflection test prevents an endpoint being missed (extend it as in SEC-03).
- **Actor from the token only:** no actor field in any DTO, the AUTH-ACTOR test, and the idempotency store keyed by actor, so one person's key cannot replay another's outcome.
- **Sign-in:**
  - One generic 401 `SIGN_IN_FAILED`.
  - A dummy-hash verification for unknown users makes timing uniform.
  - `PasswordHasher<User>`, so passwords are never stored in plain text.
  - No refresh token is issued (LD-07).
  - Tokens are never accepted in query strings.
  - Downloads use `HttpClient` with a blob, not token-bearing links.
- **CORS and CSRF:** single origin with no CORS (ADR-0013); CSRF does not apply because the token travels in a header.
- **Idempotency replay safety:**
  - Replay happens after authentication and the role policy.
  - The fingerprint covers method, route values (so it is bound to the claim) and the canonical body, or the file hashes for multipart.
  - The same key with another body gives `IDEMPOTENCY_KEY_REUSED`.
  - Refusals are not stored.
  - The key is validated as 1–100 printable ASCII characters.
  - A record stores the outcome reference only: no body, no personal or free-text field (SA-Q1, LD-05). The AUTH-PRIVACY test proves this.
  - The re-check after a concurrency failure, and the deletion of files written by the losing twin, are specified.
  - Cleanup keeps records for at least the token lifetime.
- **Scoping to the claim (IDOR):**
  - Document and letter lookups are claim-scoped ("not on this claim").
  - Payments are addressed by per-claim number.
  - Payees are limited to the claim's claimant or market (INV-27), and message recipients to the claim's market (INV-38).
  - Duplicate originals must be on the same policy.
  - Proof tests are requested in SEC-09.
- **Upload design:**
  - Storage keys are generated by the server (`{yyyy}/{MM}/{guid:N}`, no extension), so no user input reaches a path. The original name is metadata only.
  - The type is decided by content sniffing; the client's `Content-Type` and extension are ignored.
  - Database check constraints restrict the content type to the three allowed types and the size to 1…10,485,760 bytes.
  - Kestrel limits are derived from configuration, with a 1 MB global default.
  - Files are written, then committed, and stay invisible until their row exists.
  - There is no delete or overwrite path.
  - Downloads are served as `attachment` with `nosniff` and `no-store`.
  - Storage is outside the repository, OneDrive and the web root.
- **Headers:**
  - `nosniff`, `Referrer-Policy: no-referrer` and `Cache-Control: no-store` on all API responses.
  - `script-src 'self'`, `object-src 'none'`, `frame-ancestors 'none'` and `base-uri 'self'` in the CSP.
  - Fonts and icons only from `'self'`.
- **Personal data:**
  - Audit summaries are typed and built only from non-personal fields (LD-12).
  - Free text is kept only with the claim.
  - Letter and message bodies are rendered as text.
  - List rows have no contact data.
  - EF sensitive-data logging is off.
  - A log-capture test exists (extend it as in SEC-12).
- **Secrets:** nothing committed. The connection string comes from user-secrets or environment variables (fix how they load, SEC-02). The repository `.gitignore` already excludes local secret files and `storage/`.
- **SQL:**
  - EF Core LINQ is parameterised by default.
  - The RK-2/SA-05 fallback is `FromSql` with interpolation and the reference instant and thresholds as parameters.
  - Migration SQL is static.
  - There is no dynamic `ORDER BY` from user input.
  - Sizes are bounded: `pageSize` and `limit` 1–50, and the key cursor is a validated base64url value.
- **Supply chain:**
  - The allow-list in HLD-8.2 is minimal.
  - There are no AI SDKs (K4, NFR-17).
  - Fonts are vendored `woff2` files under OFL or Apache 2.0 with licence and provenance files, and no CDN is used.
  - `reseed` is a CLI verb only, never an HTTP endpoint.

## Open Questions (for human sign-off)

| ID | Question | Recommendation |
|---|---|---|
| SEC-OQ-1 | Should the repository have a CI workflow (`.github/workflows/`) that runs `dotnet test`, `ng build`, the unit tests, the vulnerability checks of SEC-14 and secret scanning? Or do local `/verify-sdd-slice` runs suffice for a take-home demo (B7: no deployment pipeline)? | Add one small, optional GitHub Actions workflow. It runs build, unit tests and dependency checks, without PostgreSQL integration or E2E, so a reviewer sees green gates. If declined, list it as production gap 13. |
| SEC-OQ-2 | If SEC-04 Option A is chosen, is `style-src 'unsafe-inline'` accepted as a declared demo trade-off? | Accept it. `script-src` stays strict, which is the control that protects the token. |
| SEC-OQ-3 | Accept the production gaps listed above as declared README limitations rather than demo defects. | Accept. |

---

## Re-check (2026-12-15, after LLD revision 5 and the HLD and ADR amendments)

> **Re-reviewed:** `design.md`:
> - HLD-4 "Environments, binding and secrets" and "Continuous integration";
> - HLD-8.2 supply-chain block and CI actions allow-list;
> - LD-20; LLD-7; SQ-03 and SQ-04 preview flows; LLD-2.5 guard order; LLD-2.7 `ROUTE_NOT_FOUND`;
> - Architecture & Data Flow;
> - "Security & Authorization", including the new subsections "Environments, binding and start-up checks", "Non-API endpoints", "Other controls", and "Supply chain and CI";
> - LLD-10 "Security and business-fit response".
>
> Also: ADR-0013 amendments, the new ADR-0014, and [SDN] §7 (product owner decisions SEC-OQ-1…3).
>
> **Method:** each finding was checked against the design text itself; the response table was used only as an index. I then looked for regressions the changes introduced.

### Closure table

| Finding | Closed? | Note |
|---|---|---|
| SEC-01 DNS rebinding and loopback | **Closed** | HLD-4, ADR-0013 and the LLD "Environments" step 5 all have: a Kestrel URL in configuration; `LoopbackBindingCheck` in `IHostedLifecycleService.StartedAsync`, reading `IServerAddressesFeature`, so it catches `--urls`, `ASPNETCORE_URLS` and `launchSettings`; `AllowedHosts=localhost;127.0.0.1;[::1]`; `ng serve` defaults. The AUTH-HOST test is listed. |
| SEC-02 environment model and secrets | **Closed** (see SEC-22) | Environment table (`Development`, `Demo`); user-secrets loaded explicitly in both; fail fast on a missing connection string or demo password; `ReseedGuard` (allowed environment plus loopback host) and a test fixture that accepts only `protectyou_test`; no developer exception page; `MapOpenApi` only in `Development`. |
| SEC-03 endpoints outside `/api` | **Closed** | The "Non-API endpoints" table lists four entries with deliberate `AllowAnonymous`. With E01 they form the anonymous allow-list, and AUTH-COVERAGE fails on anything else. The `/api/{**rest}` fallback beats the SPA fallback by literal precedence and returns 404 `ProblemDetails` (`ROUTE_NOT_FOUND`, or `CLAIM_NOT_FOUND` with a fixed detail). AUTH-NONAPI covers a deep link, a bundle, an unknown `/api` path and a bad claim number. Anonymous access to the `/api` fallback reveals only that a path or format is invalid, which is acceptable. |
| SEC-04 CSP vs Angular | **Closed** | LD-20 and "Other controls": `style-src 'self' 'unsafe-inline'` (product owner, SEC-OQ-2), strict `script-src 'self'`, `inlineCritical: false`, the CSP on every `index.html` including the fallback, `default-src 'none'` on the API, COOP, `form-action 'self'`, and the Playwright CSP-violation check. Dropping `blob:` is consistent with download-only (an anchor download is not governed by `img-src`). |
| SEC-05 multipart streaming | **Closed** (see SEC-20) | LLD-7: `MultipartReader` over `Request.Body`, no form binding and no antiforgery metadata; fields before files; 16 KB field cap; unknown section → 400; repeated scalar → 400; file count checked while reading, with this request's files deleted; cut-off at max + 1; the UPLOAD-NO-RESIDUE test snapshots the document root and `Path.GetTempPath()`. |
| SEC-06 sweep and root safety | **Closed** (see SEC-19) | `DocumentRootValidator` at start-up; key pattern and under-root check in every store method; the sweep skips reparse points, matches only the key pattern, never deletes folders; decoy and junction tests. |
| SEC-07 OpenAPI package | **Closed** | `MapOpenApi()` in `Development` only, `AllowAnonymous`; `OpenApiExportTest` writes `artifacts/openapi/v1.json`; HLD-8.2 explicitly forbids `Microsoft.Extensions.ApiDescription.Server`; in CI the export runs before `check-api-models.mjs` (one sequential job). |
| SEC-08 file name and download | **Closed** | Name normalised (last segment, no control characters, ≤ 255, fallback) with `ck_doc_name_len`; `TypedResults.Stream(fileDownloadName:)`; the SPA rebuilds the `Blob` with an allow-listed type, downloads through an anchor with `download`, revokes the URL, never renders inline; the name is kept out of logs and audit. |
| SEC-09 IDOR and previews | **Closed** (documentation gap: SEC-21) | AUTH-SCOPE has 9 cases covering every lookup I listed. Previews: `EvaluateReserve` and `EvaluatePayment` run the same guard order as their commands (LLD-2.5 step 3 `EnsureAssignee`; SQ-03 and SQ-04 "same guards as …"), so a non-assignee gets `NOT_ASSIGNEE`. AUTH-403-ASSIGNEE now has 13 cases, E21 and E22 included. |
| SEC-10 token tests and stale actor | **Closed** | AUTH-401 ×3 (none, expired, tampered); bearer `TimeProvider` comes from DI; fixed seeded GUIDs plus a user-exists-and-same-role check that returns 401. |
| SEC-11 ProblemDetails leakage | **Closed** | Fixed-shape bodies in every environment; `ThrowOnBadRequest` false; database and `BadHttpRequest` messages never reach the body; `VALIDATION_FAILED` does not echo values; `Include Error Detail` is refused at start-up; route constraint `maxlength(20)` plus a character set, with the fallback's fixed detail; fault-injection test in `Development`. |
| SEC-12 logging | **Closed** | `Hosting.Diagnostics`, `Routing` and EF `Database.Command` at `Warning`; no `UseHttpLogging`; `RequestLogMiddleware` logs the route template only; the log-capture assertion set now includes the token, `demo`, `Bearer `, file names and free text, with EF command logging raised to `Information` for the test. |
| SEC-13 SQL guard rails | **Closed** | EF1001–EF1003 are errors; raw-SQL rule; constant `TRUNCATE` list; `CASE` built as an expression tree; grep check in `/verify-sdd-slice` and CI. |
| SEC-14 supply chain | **Closed** (see SEC-18) | Exact pins (CPM, tool manifest, `global.json`, exact npm versions, committed `package-lock.json`, `npm ci`); NuGet audit with NU1903 and NU1904 as errors; gating `dotnet list package --vulnerable` and `npm audit`; deny-list script; font SHA-256 in `PROVENANCE.md`. |
| SEC-15 SPA hygiene and `returnUrl` | **Closed** | `check-no-raw-html.mjs` (plain Node, no package) in the front-end step and CI; `returnUrl` validated and followed with `navigateByUrl`. |
| SEC-16 database role | **Closed** | HLD-4 and ADR-0013: `protectyou` role `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE` owning both databases; never `postgres`; README `pg_hba.conf` check. CI creates the same role. |
| SEC-17 `.gitignore` and diagram | **Closed** | The `.gitignore` additions (including `wwwroot/` and `artifacts/`) are named for the first infrastructure task; the data-flow edge now reads "HTTP on loopback, JSON, bearer token". |

### CI workflow (ADR-0014, HLD-4, LLD "Supply chain and CI")

Checked and found sound:
- `permissions: contents: read` only, and no repository secrets.
- Triggers are `push` and `pull_request`. Fork pull requests get a read-only token and no secrets.
- Only three first-party actions, each pinned to a full commit SHA, with every other step a plain `run:` step.
- The `postgres:18` image is pinned by digest, with a `pg_isready` health check.
- The application uses a dedicated non-superuser role, created by a `psql` set-up step as `postgres`. The `postgres` superuser is used only inside the throwaway container.
- The connection string points at `localhost` and `protectyou_test`, so `ReseedGuard` and the fixture guard hold unchanged.
- The document root is under `runner.temp`, which passes `DocumentRootValidator` (absolute, outside the checkout).
- The job runs Release build, tests (performance excluded), `ng build`, unit tests, the contract and raw-HTML checks, both audits, the deny-list and the raw-SQL grep.
- Nothing is deployed or published.
- The throwaway passwords in the workflow file are acceptable: they protect an ephemeral container on an ephemeral runner, and `demo` is public. They must never be reused as the local `protectyou` password (see SEC-18).

Points to tighten are in SEC-18.

### New findings

#### SEC-18 (minor): CI and NuGet lock-file details

- **Location:** LLD "Supply chain and CI", workflow steps 1 and 5; HLD-8.2 "Exact pins"; ADR-0014 decision 5.
- **Issue:**
  - Step 5 runs `dotnet restore --locked-mode`, but no `packages.lock.json` is designed. `RestorePackagesWithLockFile` is not set, so locked mode has nothing to enforce, and transitive NuGet versions are not locked (CPM pins only direct references).
  - `actions/checkout` defaults to `persist-credentials: true`, which leaves the job token in `.git/config` for every later step. The impact is low with `contents: read`, but it is unnecessary.
  - The trigger list does not explicitly rule out `pull_request_target`, the trigger that gives fork code a privileged token.
- **Required change:**
  1. `Directory.Build.props` sets `RestorePackagesWithLockFile=true`, and every project's `packages.lock.json` is committed. The local gate uses `--locked-mode` too.
  2. Checkout uses `persist-credentials: false`.
  3. ADR-0014 states "never `pull_request_target`". Add a `timeout-minutes` limit on the job.
  4. The README notes that the CI throwaway passwords must not be reused for the local `protectyou` role.
- **Owner:** `lead-engineer` (LLD workflow table, pins); `solution-architect` (one line in ADR-0014).

#### SEC-19 (minor): Precision of the storage-key pattern, and the junction test in CI

- **Location:** LLD-7, store key check and sweep (`^\d{4}/\d{2}/[0-9a-f]{32}$`); sweep unit test ("a junction to an outside folder"); ADR-0014 (Linux runner).
- **Issue:**
  - In .NET, `\d` matches any Unicode decimal digit, and `$` also matches just before a trailing `\n`. A file named `2026/12/<32 hex>\n` (possible on Linux) or one with non-ASCII digits would pass the pattern. Keys are generated by the server, so this is defence in depth, but the sweep is the destructive path and should be exact.
  - Junctions exist only on Windows. On the `ubuntu-latest` CI runner that test either fails or silently tests nothing.
  - The "stays under the root" check must compare against the root **with a trailing separator** (so `C:\docs2` is not "under" `C:\docs`), case-insensitively on Windows.
- **Required change:**
  1. Use `^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z` with `RegexOptions.CultureInvariant`, or `RegexOptions.ECMAScript` plus `\z`.
  2. State the separator rule for the under-root check.
  3. The reparse-point test creates a junction on Windows and a symbolic link elsewhere (`Directory.CreateSymbolicLink`, which works on both), so it runs meaningfully in CI.
- **Owner:** `lead-engineer`.

#### SEC-20 (minor): Status for a missing confirmation field under the streaming rules

- **Location:** LLD-7 streaming rule 1 (a file before the required fields, including `confirmedClaimNumber` → 400 `VALIDATION_FAILED`) versus SQ-09 and the E40 row in the endpoint catalogue ("number not confirmed or different" → 422 `CLAIM_NUMBER_CONFIRMATION_REQUIRED`, AC-43.3, EC-53).
- **Issue:**
  - The two rules overlap. A request with no `confirmedClaimNumber` field gets 400 under LLD-7 and 422 under SQ-09. This is security-neutral, because nothing is written either way.
  - It matters for the tests and the AC wording. It also matters for the SPA's in-place message: 422 shows the EC-53 text, while 400 shows the generic "malformed" text.
- **Required change:** state that the SPA **always** sends `confirmedClaimNumber`, possibly empty, before any file.
  - If the field is absent, or arrives after a file, the request is malformed: 400.
  - If it is present but empty or different, the request fails the rule: 422 `CLAIM_NUMBER_CONFIRMATION_REQUIRED`.
  - Align SQ-09 and the E38–E40 rows with this.
- **Owner:** `lead-engineer`.

#### SEC-21 (minor): The preview non-assignee rule is documented only in the tests

- **Location:** endpoint catalogue E21 and E22 (refusal column "403"); "Role × endpoint matrix" row "E21, E22 previews: 200 (domain guards apply)".
- **Issue:** the behaviour is correct and tested: the shared evaluation includes `EnsureAssignee`, and AUTH-403-ASSIGNEE covers E21 and E22. However, the contract tables still do not name `NOT_ASSIGNEE` for the previews. A reader of the API contract, or the OpenAPI metadata generated from it, would not learn of it.
- **Required change:**
  - Add `NOT_ASSIGNEE` to the E21 and E22 refusal columns (and `ROLE_NOT_PERMITTED` for completeness).
  - Change the matrix cell to "200, or 403 `NOT_ASSIGNEE` for a non-assignee on an assigned claim".
- **Owner:** `lead-engineer`.

#### SEC-22 (minor): What `EnvironmentGuard` reads, and the `dotnet ef` path

- **Location:** LLD "Environments, binding and start-up checks" step 1 ("refuses to start unless `ASPNETCORE_ENVIRONMENT` is …"); HLD-4 step 3 (`dotnet ef database update`, or the host's `migrate` verb).
- **Issue:**
  - `WebApplicationFactory` sets the environment through the host builder, not through the environment variable. `DOTNET_ENVIRONMENT` and `--environment` can also set it. A guard that reads the raw variable can refuse a valid test host, or miss a real override.
  - When `dotnet ef database update` runs `Program` with no variable set, the environment defaults to `Production`. The guard then refuses it, by design, but HLD-4 still offers that command as an equal option.
- **Required change:**
  1. `EnvironmentGuard` checks `builder.Environment.EnvironmentName` (from `IHostEnvironment`).
  2. HLD-4 step 3 and the README either make the host's `migrate` verb the documented path, or say to run `dotnet ef` with `ASPNETCORE_ENVIRONMENT=Development` set. CI does the latter already, through the job environment.
- **Owner:** `lead-engineer` (LLD); `solution-architect` (one line in HLD-4 step 3).

### No regressions found in
- **Middleware order:** the exception handler is first; host filtering comes before everything else that answers; security headers come before static assets; `MapStaticAssets` and the fallbacks have explicit anonymous metadata.
- **Authorization:** the fallback authorization policy still covers every `/api` endpoint, and AUTH-COVERAGE enforces the anonymous allow-list.
- **Download path:** removing `blob:` from the CSP does not break download-only document handling.
- **CI database role:** the role and guards keep CI isolated to `protectyou_test`.
- **Count consistency:**
  - AUTH-401: 39/44 × 3;
  - AUTH-403-ROLE: 22/27;
  - AUTH-403-ASSIGNEE: 13 + 4;
  - AUTH-ALLOW: 17;
  - AUTH-SCOPE: 9;
  - AUTH-NONAPI: 4;
  - AUTH-HOST: 1.
- **Allow-list:** HLD-8.2 is unchanged apart from tighter pins and three pinned CI actions. There are no new packages and no AI SDKs.
- **Open questions:** SEC-OQ-1…3 are decided by the product owner ([SDN] §7) and reflected in HLD-4, LD-20 and ADR-0014. The production-gap list above stands for the README. Item 13 changes to: "CI runs build, tests, audits and the deny-list; there is no SAST, secret scanning or E2E in CI".

### Re-check verdict: **APPROVED**

All seventeen original findings are closed in the design text. The five new findings (SEC-18…SEC-22) are minor and change no architecture. Either fix them in the next LLD revision (SEC-22 and SEC-18 also need one line each from the `solution-architect`), or carry them into `tasks.md` as explicit acceptance criteria of the first infrastructure, upload and authorization tasks. They do not need another security review round. I will check them in the Phase 4 diff audit.
