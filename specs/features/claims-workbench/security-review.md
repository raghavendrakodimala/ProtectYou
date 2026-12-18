# Claims Workbench: Security Review (Phase 2e)

> Commit references marked "(squashed)" point to the Phase 3 working history, which is kept under the local tag `phase-3-backup`.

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
    - *(Note 2026-12-16, H52 / OQ-R7-3a.)* This described the design before the fix. With `Kestrel:Endpoints` configured, Kestrel ignores `ASPNETCORE_URLS` and `--urls`, and the Api has no `launchSettings.json`. The remaining override path is `Kestrel:Endpoints:<name>:Url`, which `LoopbackBindingCheck` covers (HLD-4, ADR-0013 decision 4).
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
  1. A lint or grep check in the front-end test step fails on any of these in `src/frontend/src`:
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
   - Demo: seeded accounts with the shared, published password `demo`. No SSO/OIDC, MFA, password policy or lockout on sign-in. *(H54, devops-security-engineer, 2026-12-16.)* Sign-in has one shared anonymous rate-limit bucket (HLD-6.16 item 1). It caps how fast anyone can call sign-in on this machine. It is not a brute-force defence: it is not per account and not per client address, and the password is public anyway.
   - Production: OIDC SSO with MFA (S1, DOM-66). The identity provider adds lockout, a password policy and per-account and per-client-address throttling of sign-in.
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
    - Demo: *(H54, devops-security-engineer, 2026-12-16; replaces "no rate limiting or DoS protection beyond request-size limits and page-size caps", RK-7 reversed in part.)* Per-person and global limits with permissive local defaults: per-person token buckets for reads and commands, a per-person upload concurrency limit, one shared anonymous sign-in bucket and a global concurrency cap (built-in rate limiter, HLD-6.16 item 1). Request timeouts, request-size limits and page-size caps also apply. On loopback every caller is `127.0.0.1`, so these limits stop a runaway client (a retry loop, a script) from starving the host; they do not defend against abuse. Limiter state is in memory in one process. No backup or restore.
    - Production: would add distributed limits at the gateway, per client address and per tenant, DDoS protection at the edge, and backup and restore.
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
| SEC-01 DNS rebinding and loopback | **Closed** | HLD-4, ADR-0013 and the LLD "Environments" step 5 all have: a Kestrel URL in configuration; `LoopbackBindingCheck` reading the addresses actually bound (`IServerAddressesFeature`). *(Corrected 2026-12-16, H52 / OQ-R7-3a.)* With `Kestrel:Endpoints` configured, Kestrel ignores `ASPNETCORE_URLS` and `--urls`, and there is no `launchSettings.json`; the binding can change only through `Kestrel:Endpoints:<name>:Url` (appsettings, environment variable or command line, extra endpoints included), and the check catches any of these set to a non-loopback address; `AllowedHosts=localhost;127.0.0.1;[::1]` (framework host filter, wrapping the whole pipeline; its empty 400 is the recorded exception to HLD-6.2); `ng serve` defaults. The AUTH-HOST test is listed. |
| SEC-02 environment model and secrets | **Closed** (see SEC-22) | Environment table (`Development`, `Demo`); user-secrets loaded explicitly in both; fail fast on a missing connection string or demo password; `ReseedGuard` (allowed environment plus loopback host) and a test fixture that accepts only `protectyou_test`; no developer exception page; `MapOpenApi` only in `Development`. |
| SEC-03 endpoints outside `/api` | **Closed** | The "Non-API endpoints" table lists four entries with deliberate `AllowAnonymous`. With E01 they form the anonymous allow-list, and AUTH-COVERAGE fails on anything else. The `/api/{**rest}` fallback beats the SPA fallback by literal precedence and returns 404 `ProblemDetails` (`ROUTE_NOT_FOUND`, or `CLAIM_NOT_FOUND` with a fixed detail). AUTH-NONAPI covers a deep link, a bundle, an unknown `/api` path and a bad claim number. Anonymous access to the `/api` fallback reveals only that a path or format is invalid, which is acceptable. |
| SEC-04 CSP vs Angular | **Closed** | LD-20 and "Other controls": `style-src 'self' 'unsafe-inline'` (product owner, SEC-OQ-2), strict `script-src 'self'`, `inlineCritical: false`, the CSP on every `index.html` including the fallback, `default-src 'none'` on the API, COOP, `form-action 'self'`, and the Playwright CSP-violation check. Dropping `blob:` is consistent with download-only (an anchor download is not governed by `img-src`). |
| SEC-05 multipart streaming | **Closed** (see SEC-20) | LLD-7: `MultipartReader` over `Request.Body`, no form binding and no antiforgery metadata; fields before files; 16 KB field cap; unknown section → 400; repeated scalar → 400; file count checked while reading, with this request's files deleted; cut-off at max + 1; the UPLOAD-NO-RESIDUE test snapshots the document root and `Path.GetTempPath()`. |
| SEC-06 sweep and root safety | **Closed** (see SEC-19) | `DocumentRootValidator` at start-up; key pattern and under-root check in every store method; the sweep skips reparse points, matches only the key pattern, never deletes folders; decoy and junction tests. |
| SEC-07 OpenAPI package | **Closed** | `MapOpenApi()` in `Development` only, `AllowAnonymous`; `OpenApiExportTest` writes `artifacts/openapi/v1.json`; HLD-8.2 explicitly forbids `Microsoft.Extensions.ApiDescription.Server`; in CI the export runs before `check-api-models.mjs` (one sequential job). |
| SEC-08 file name and download | **Closed** | Name normalised (last segment, no control characters, ≤ 255, fallback) with `ck_doc_name_len`; `TypedResults.Stream(fileDownloadName:)`; the SPA rebuilds the `Blob` with an allow-listed type, downloads through an anchor with `download`, revokes the URL, never renders inline; the name is kept out of logs and audit. |
| SEC-09 IDOR and previews | **Closed** (documentation gap: SEC-21) | AUTH-SCOPE has 9 cases covering every lookup I listed. Previews: `EvaluateReserve` and `EvaluatePayment` run the same guard order as their commands (LLD-2.5 step 3 `EnsureAssignee`; SQ-03 and SQ-04 "same guards as …"), so a non-assignee gets `NOT_ASSIGNEE`. AUTH-403-ASSIGNEE now has 13 cases, E21 and E22 included. |
| SEC-10 token tests and stale actor | **Closed** | AUTH-401 ×3 (none, expired, tampered); bearer `TimeProvider` comes from DI; fixed seeded GUIDs plus a user-exists-and-same-role check that returns 401. |
| SEC-11 ProblemDetails leakage | **Closed** | Fixed-shape bodies in every environment; `ThrowOnBadRequest` false, so the framework answers binding failures itself and both answers get fixed bodies: parse failures through `ValidationProblemRewriter` (JSON-path keys folded into `body`), and the empty 413 from body binding through `RequestTooLargeWriter` (`UseStatusCodePages`, acts on 413 only; `REQUEST_TOO_LARGE`, later `DOCUMENT_TOO_LARGE` on E38–E40, via `RequestTooLargeMapping`; LLD-2.11, code audit T3.02, re-checked 2026-12-17); database and `BadHttpRequest` messages never reach the body; `VALIDATION_FAILED` does not echo values; `Include Error Detail` is refused at start-up; route constraint `maxlength(20)` plus a character set, with the fallback's fixed detail; fault-injection test in `Development`. |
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

---

## Addendum (2026-12-16): design change H52, text in resource files

> **Reviewer:** `devops-security-engineer`. **Reviewed:** HLD-6.15 "Security" and "Culture", ADR-0015 decision 8, LLD-2.11 (formatter, resolution and fallback, culture wiring, tests T-PH, T-INJ, T-CULT, T-LIT, T-ARCH), LD-23…LD-31; HLD-4 "Loopback binding enforced" and "Host-header filtering" and ADR-0013 decision 4 as corrected for OQ-R7-3(a) and (d).

**Verdict: APPROVED, no findings.** H52 moves text, not trust boundaries. Templates come only from `.resx` files and `en.json` shipped with the build; no API, database or configuration value is ever used as a template or format string, so there is no format-string injection surface. The formatter makes one left-to-right pass over the template and never re-scans a filled value, and it is strict (unknown, missing or extra placeholders throw), so a reason containing `{assignee}`, `{{` or `<script>` comes out literally; T-INJ proves this at unit and endpoint level. Templates carry no markup (T-PH), the Api returns them JSON-encoded, the SPA shows them only by interpolation (T-LIT next to the existing raw-HTML check), and letters stay plain text, so XSS hygiene (SEC-15) is unchanged. SEC-11 holds: the route-constraint `CLAIM_NOT_FOUND` variant has no placeholder, validation never echoes submitted values, and start-up and configuration texts never echo a connection string or secret. Logging stays within HLD-6.11 and DOM-45: a missing key or fill failure logs only the key, code and placeholder names, and falls back to `INTERNAL_ERROR` text, never a raw key or a value. `Accept-Language` is the only culture provider, matched against a fixed configured list with `SupportedCultures = [InvariantCulture]`, so a caller can change only the language of text, never number, money or date parsing or formatting (T-CULT); an unknown language gets English. No package is added, and Domain and Application hold no resources (T-ARCH). The OQ-R7-3 corrections are also accepted: the only binding override, `Kestrel:Endpoints:<name>:Url`, is covered by `LoopbackBindingCheck` reading the bound addresses, and the framework host filter's empty 400 is an acceptable, recorded exception to HLD-6.2, because it reveals nothing and no legitimate client receives it. SEC-01 stays closed (closure table corrected above).

---

## H54 addendum (2026-12-16): cross-cutting runtime concerns

> *(H54, devops-security-engineer, 2026-12-16.)* **Reviewer:** `devops-security-engineer`. **Reviewed:** design.md HLD-6.16 items 1–6 and its middleware order, HLD-6.2 rows 429 `RATE_LIMITED` and 504 `REQUEST_TIMEOUT`, HLD-7 RT-1…RT-7, the HLD-8.1/8.2/8.3 H54 rows, RK-7 (reversal) and RK-9, HLD-10.2 PQ-H54-1…4 (all decided by the product owner on 2026-12-16 as recommended); ADR-0016 and the amendment lines in ADR-0003 and ADR-0009; [SDN] H54 and SEC-OQ-3. LLD-H54 is not reviewed here; it is checked against the findings below once it exists.

### Verdict: **APPROVED** *(updated 2026-12-16 after the HLD fixes; see "Closure" at the end of this addendum)*

*First-pass verdict, kept for the record:* **CHANGES_REQUESTED.** There are no blockers. H54 adds no package (HLD-8.2 is unchanged and checked), moves no trust boundary, and keeps every earlier control: the fixed 500, SEC-11, SEC-12, NFR-04 `no-store`, host filtering and loopback binding. Two **major** findings (S54-01, S54-02) need a short HLD text change by the `solution-architect` before LLD-H54 is reviewed. The **minor** findings (S54-03…S54-09) can be answered in LLD-H54 or carried into `tasks.md` as acceptance criteria. No second security round is needed if the fixes follow the text below; I check them in the LLD-H54 review and the Phase 4 diff audit.

### Findings

#### S54-01 (major): a request that times out while it waits in a limiter queue gets an empty 200, not a 504

- **Location:** HLD-6.16 "Middleware order" (bullet "Timeouts **before** the rate limiter"), item 1 (queues on the `uploads` policy and the global cap), item 4 (504 `REQUEST_TIMEOUT`).
- **Issue:**
  - `UseRequestTimeouts` replaces `HttpContext.RequestAborted` with a token that fires on the timeout. The rate limiter waits in its queue on that token.
  - When the acquire is cancelled, the framework's `RateLimitingMiddleware` (behaviour of .NET 8–10; LLD-H54 confirms it on 11.0.101) treats the request as abandoned. It returns **without calling the next middleware, without `OnRejected` and without throwing**.
  - `RequestTimeoutsMiddleware` writes its 504 only when an `OperationCanceledException` reaches it. None does. So the response is the default status 200 with an empty body.
  - For a state-changing `POST` (an upload queued behind two others, or any command queued at the global cap), the SPA gets a success status with no summary, where the design promises a 504 and the "check again" unknown-outcome path (SQ-11). The request log also records 200 for a request that never ran. Nothing is written, so data stays safe, but the client gets a wrong signal.
  - The same silent return happens when the client itself aborts while queued. That case is harmless (nobody reads the response), but the log line should show 499, not 200.
- **Required change (solution-architect, HLD-6.16):** state the required outcome: *a request whose time limit expires while it waits for a limiter permit gets 504 `REQUEST_TIMEOUT` `ProblemDetails`, never an empty 2xx*. Then pick one mechanism:
  - (a) **No queues:** set the queue length of the global cap and of `uploads` to 0 (refuse at once with 429), and drop the "queue time counts toward the time limit" bullet. This is the simplest option and matches the fail-fast choice already made for the token buckets. Or:
  - (b) **Keep the queues** and require a small Api middleware between `UseRequestTimeouts` and `UseRateLimiter`. When the inner pipeline returns with no response started while the timeout has fired, it raises the cancellation, so the timeout middleware writes the 504.
  - Either way, add test **TIMEOUT-3**: with a lowered timeout and a full queue, a queued request gets 504 `REQUEST_TIMEOUT` `ProblemDetails`, and nothing is written.
- **Owner:** `solution-architect` (HLD text); `lead-engineer` (LLD-H54, test).

#### S54-02 (major): the sign-in log event would write a user name the caller typed

- **Location:** HLD-6.16 item 3, event-id range 7000–7999 "Identity (sign-in outcome by staff user name, never the password or token)"; HLD-6.11; SEC-12.
- **Issue:**
  - On a **failed** sign-in, the "staff user name" is whatever the caller sent. It is not a staff name.
  - People often type the password into the user-name field. The event would then log a password. For the demo that is `demo`, which the LOG-2 assertion set forbids.
  - The field is free text from the request. It can hold CR/LF, so the simple console formatter (which does not escape values) would write forged log lines. It can also hold a claimant name, which breaks DOM-45.
- **Required change (solution-architect, HLD-6.16 item 3):** reword the 7000 range to *"sign-in outcome; on success the staff user id and stored user name; on failure no submitted value, only the outcome (`SIGN_IN_FAILED`)"*. The submitted user name is logged only when it exactly matches a seeded account, and then the **stored** name is logged, never the request string. LOG-2 adds two failed sign-ins: one whose user name is the demo password, and one whose user name contains CR/LF. Neither value may appear in the logs.
- **Owner:** `solution-architect`; `lead-engineer` (event definition, LOG-2).

#### S54-03 (minor): a general rule against log injection

- **Location:** HLD-6.16 item 3, "Personal data" list.
- **Issue:** the allowed-values list is right, but it does not say where a value may come from. The simple console formatter writes string values unescaped, so any request-supplied string with CR/LF can forge a log line.
- **Required change:** LLD-H54 states that every string argument of a `[LoggerMessage]` method comes from one of:
  - a closed set (codes, command names, event types, resource keys);
  - a value whose format has already been validated (a claim number that passed the route constraint, ids, GUIDs, numbers);
  - the database (seeded staff names).

  Raw request strings (header, query, body, an unmatched route value) are never logged. LOG-2 sends a CR/LF probe in a query value and a header and asserts that no extra log line appears.
- **Owner:** `lead-engineer`.

#### S54-04 (minor): "scopes on" brings the raw request path into every line

- **Location:** HLD-6.16 item 3 ("scopes on"); SEC-12 item 1 (route template, not raw path).
- **Issue:** with scopes on, the ASP.NET Core hosting scope adds `RequestPath` (the raw path, without the query string) and `RequestId` to every entry. SEC-12 chose the route template to keep raw paths out of the logs. Today's paths hold only claim numbers and numeric or GUID ids, which HLD-6.11 permits, so this is acceptable. It should be a recorded decision, though, not a side effect.
- **Required change:** LLD-H54 either (a) records that the hosting scope's `RequestPath` is accepted, because no route carries personal data in its path (checked against E01–E45) and query strings are never in the scope, or (b) turns on only the `Activity` trace and span ids and leaves out the hosting scope. A future route with personal data in the path would then need a security re-check.
- **Owner:** `lead-engineer`.

#### S54-05 (minor): exception messages reach the log through the one `Error` event

- **Location:** HLD-6.16 item 2 ("one `Error` event with the exception"), item 3 "Never" list.
- **Issue:** logging the exception writes its message and stack. Messages built in `src` with interpolated input (`$"Invalid amount {x}"`, a name, a reason) would carry request data into the log. Npgsql and EF Core messages are safe only while `Include Error Detail` and sensitive-data logging stay off (SEC-11 item 3, HLD-6.11).
- **Required change:** LLD-H54 adds the rule *"exception messages thrown by `src` code contain no request value, personal data or free text; they name the rule, field or code only"*, and keeps both database settings off. LOG-2's 500 path stays as specified.
- **Owner:** `lead-engineer`.

#### S54-06 (minor): the anonymous `/api` fallback is not in the policy table, and the partition-key source is implied, not stated

- **Location:** HLD-6.16 item 1, policy table, "Partition key" and "Exempt" bullets; RATE-COVERAGE.
- **Issue:**
  - The `/api` fallback (404 `ROUTE_NOT_FOUND`, and the `CLAIM_NOT_FOUND` route-constraint variant) is anonymous, so it reaches the limiter without a user. It is not in the table and not exempt. Under the stated rule it would share the `anonymous` partition with sign-in, so a flood of unknown `/api` paths would empty the sign-in bucket. Exempting it with `DisableRateLimiting` would also take it out of the global cap.
  - The text says the key is "read from the same claim the current-actor port uses". It does not say that the key must **never** come from anything else. A key taken from a header, a query value, a route value or an unvalidated claim would let a caller create unlimited partitions (memory growth) and pick a fresh allowance on every request (bypass).
- **Required change:** HLD-6.16 item 1 (or LLD-H54 with the `solution-architect`'s agreement):
  - lists the `/api` fallback with its own fixed-partition token bucket (for example `not-found`), separate from `sign-in`, and still under the global cap. RATE-COVERAGE includes it.
  - states: *"the partition key is the user-id claim of an authenticated principal (`IsAuthenticated` true, set by the bearer handler); any other request maps to its policy's constant partition; the key is never derived from headers, query, route values, the client address or the raw token."* Partitions are then bounded by the number of seeded users.
  - states that there is no on/off switch, no environment, role or address exemption, and that options validation rejects zero.
- **Owner:** `solution-architect` (table row, one sentence); `lead-engineer`.

#### S54-07 (minor): the unit of work that ignores the request token must stay inside the request, and the upload boundary needs one sentence

- **Location:** HLD-6.16 item 4 ("Writes are never cut in half by cancellation"); TIMEOUT-2; SEC-06 (orphan sweep).
- **Issue:**
  - The rule is sound and makes outcomes deterministic. Two points are left open:
    - (1) If the token-free work were started detached (`Task.Run`, fire and forget), the limiter permit would be released early. The global cap and the per-person upload limit would then no longer bound the work, and a client could start and abort requests in a loop to pile up uncounted writes.
    - (2) An upload cannot write the file without the client, because the body comes from the request.
- **Required change:** LLD-H54 states:
  - the unit of work is **awaited inside the endpoint**, never detached, so its permits stay held until it ends;
  - for uploads, reading the multipart body honours the token; the token-free region starts once the body is fully on disk;
  - deleting a partial file after a cancellation or timeout runs with `CancellationToken.None`; the orphan sweep stays as the backstop.

  TIMEOUT-2 adds a cancellation **while the body is streaming**, which must leave no file.
- **Owner:** `lead-engineer`.

#### S54-08 (minor): no timeout on the document download lets a slow reader hold a global permit for hours

- **Location:** HLD-6.16 item 4 ("none for the streamed document download (E16)"); item 1 global cap.
- **Issue:** Kestrel's minimum response data rate is 240 bytes per second by default. A 10 MB document read at that rate keeps its connection, and its global-cap permit, for about 12 hours. 64 such readers fill the cap. On loopback the risk is low (a local attacker can simply stop the process), but "none" is an unbounded value with no benefit: 10 MB over loopback takes milliseconds.
- **Required change:** give E16 a long but finite configured timeout (for example 300 s) in place of "none". Once streaming has started, the timeout aborts the connection, which is correct. Alternatively, accept "none" explicitly in HLD-6.16 with this reason.
- **Owner:** `solution-architect`.

#### S54-09 (minor): one `Warning` per refused request turns a runaway client into a log flood

- **Location:** HLD-6.16 item 3 "Levels" (`Warning`: a 429, a request timeout).
- **Issue:** the limiter exists for a runaway client, and such a client produces thousands of refusals. Each refusal writes a `Warning` as well as its request line. The console logger queue is bounded and, by default, blocks writers when it is full, and console output on Windows is slow. The second line per refusal adds load exactly when the host is under pressure.
- **Required change:** LLD-H54 logs the 429 event at `Debug` per request, plus at most one `Warning` per partition and policy per replenishment period (or per 10 s). The request line still shows each 429. Request timeouts stay at `Warning`, because they are naturally rare.
- **Owner:** `lead-engineer`.

### Checked and found sound

- **Middleware order.** Authentication and authorization run before both new middlewares, so 401 and 403 from the fallback and role policies always come before 429, and unauthenticated requests never use a permit. Resource-level 403s (`NOT_ASSIGNEE`, `MANAGER_ONLY`) are domain results returned after the limiter, which is correct; RATE-4 should test the policy-level 401 and 403 only. Rate-limit and timeout responses run inside the exception handler, localization, security headers and the request log, so they get `ProblemDetails`, `no-store` and a log line. Sign-in's PBKDF2 cost sits behind the `sign-in` bucket, which bounds CPU use.
- **Partitioning.** The partition is per user, not per token (no token kept in server memory, and two tabs cannot double an allowance) and not per address (meaningless on loopback). The table covers E01–E45 completely. There are no `X-RateLimit-*` headers that would expose limiter state. Limiter state lives in the framework; idle partitions are cleaned up by the framework.
- **429 shape.** The status must be set explicitly (the framework's default rejection status is 503; LLD-H54 sets `RejectionStatusCode` to 429 and writes through `ProblemDetailsMapper`). `Retry-After` is whole seconds and at least 1, and the response names no limiter, partition or limit. The SPA keeps the idempotency key and never retries on its own, so there is no retry amplification.
- **Exception handling.** No exception detail in any environment, one handler, every exception reported as handled, client aborts recorded as 499 at `Debug`, and timeouts answered by the timeout middleware, which restores the original token before an abort reaches the outer handler. This matches SEC-11, and EXC-1 runs in `Development`. Exposing `traceId` is acceptable: it is a random W3C id that carries no data. *Note for LLD-H54:* ASP.NET Core accepts an inbound `traceparent`, so a caller can choose its own trace id. The value is format-checked hex, so it cannot inject anything into the log. On loopback this is acceptable; record it, or stop accepting inbound propagation.
- **Logging.** The never-log list now names headers including `Authorization` and `Idempotency-Key`, bodies, free text, file names, tokens, the demo password and exception data dictionaries; output goes to stdout only; `UseHttpLogging` stays off and no redaction package is added. CA1848 is not enabled by default in the SDK, so LLD-H54 must set it (and CA2254, CA2016, CA2012) to `error` explicitly for `src` projects in `.editorconfig` or `Directory.Build.props`, and `/verify-sdd-slice` must fail on them. Generated code and test projects may be excluded.
- **Timeouts and cancellation.** Honouring the token up to the domain decision and finishing the unit of work without it is the right security trade-off. A cut-off commit would leave an orphan file or skipped compensation; the bounded extra work (database command timeout, 10 MB file cap, upload concurrency 2 per person) is not a meaningful DoS lever, subject to S54-07. A 504 on a command is an unknown outcome, checked again with the same key (ADR-0003 amendment). Timeouts are off under a debugger by framework design; that is acceptable for a demo and has no production effect.
- **Rejected: response compression.** The conclusion is right. The BREACH reasoning is weaker than stated: over plain HTTP on loopback, an attacker who can measure response lengths can already read the plaintext, so BREACH is moot here. The decisive reasons are no bandwidth gain and extra CPU. Pre-compressed static assets through `MapStaticAssets` are fine, because they hold no secret and reflect no input. If TLS and a gateway are added in production, compression of token-bearing or reflecting responses stays off.
- **Rejected: output caching.** The conclusion is right. A stronger security reason should be added: a cache keyed by URL could serve one person's allowed actions and flags to another (cross-user leakage), and it would conflict with `no-store` (NFR-04).
- **Rejected: conditional GET (304).** Right (ADR-0006, stale flags).
- **Supply chain.** HLD-8.2's "explicitly not added" list (redaction, resilience/Polly, Serilog, NLog, OpenTelemetry, analyzer packages, a separate `System.Threading.RateLimiting` reference) is correct; all mechanisms ship with the shared framework or the SDK. No AI SDK.
- **Product-owner decisions (2026-12-16).** PQ-H54-1 (the architect's 429 and 504 wording): both messages are fixed resource texts that echo no value and reveal nothing about limits or internals, which is acceptable. PQ-H54-2 (RT-1…RT-7 stay at design level) has no security effect. PQ-H54-3 (permissive limits): accepted; on loopback stricter limits would protect nothing more, and the README framing in production-gap item 11 states it honestly. PQ-H54-4 (estimate) has no security effect.
- **Production gaps.** Items 2 and 11 above are updated as the RK-7 reversal asks. Every other gap stays declared and not built.

### Open Questions (for human sign-off)

None. S54-01, S54-02, S54-06 and S54-08 are HLD wording choices for the `solution-architect`. The rest are LLD detail. None changes scope, packages or a requirement.

### Closure (H54, devops-security-engineer, 2026-12-16)

> **Re-checked:** design.md HLD-6.16 (the edits marked "(H54 S54-xx, solution-architect, 2026-12-16)"), HLD-7 RT-3, and ADR-0016. LLD-H54 was not part of this re-check.

| Finding | HLD/ADR change | Status |
|---|---|---|
| S54-01 (major) | Option (a). Every row of the policy table, the global cap included, has "no queue" (`uploads` 2 in flight with no queue, global cap 64 in flight with no queue). The "queue time counts" rule is withdrawn. The middleware-order bullet states the required outcome: 504 `REQUEST_TIMEOUT`, never an empty 2xx. Queueing is listed under Rejected with this reason. TIMEOUT-3 is added, and RT-3 lists "no limiter queues" and TIMEOUT-3. ADR-0016 decision 1 matches. | **Closed** |
| S54-02 (major) | Range 7000–7999: on success, the staff user id and the stored user name; on failure, only `SIGN_IN_FAILED` and no submitted value. LOG-2 adds the two failed sign-ins (the password as the user name, and CR/LF) and checks that no line is forged. ADR-0016 decision 4 matches. | **Closed** |
| S54-06 (minor) | A new `not-found` policy covers the `/api` fallback and the route-constraint 404, with a constant partition, 60 tokens, 30 added per second and no queue. It is separate from `sign-in` and stays under the global cap. The partition key is stated as the authenticated user-id claim only, otherwise the policy's constant partition, never derived from request input. There is no on/off switch and no exemption, and validation rejects zero. RATE-3 and RATE-COVERAGE are updated. ADR-0016 matches. | **Closed** |
| S54-08 (minor) | E16 has a 300 s timeout from configuration, with the reason, in item 4, RT-3 and ADR-0016 decision 2. | **Closed** |
| S54-09 (minor) | Levels: each refusal at `Debug`, and at most one `Warning` per partition and policy per period. | **Closed at HLD level**; detail in LLD-H54 |
| Notes on the rejected options and the explicit 429 status | Compression: BREACH is called moot on loopback, and token-bearing or input-reflecting responses stay uncompressed in production. Output caching: cross-user leakage is now the first reason. The 429 status is set explicitly, because the framework default is 503. | **Closed** |
| S54-03, S54-04, S54-05, S54-07 (minor) | LLD-H54 items, not HLD. | To be checked in the LLD-H54 review |

**Residual consistency items for the LLD-H54 review (`lead-engineer`; not HLD findings).** While searching for the markers I saw three LLD-H54 sentences that still describe the queued design. They must match HLD-6.16 as amended:
- the partition-key bullet still says "queue oldest first" for the global cap;
- the timeouts bullet still offers "no queues, or a small Api middleware"; HLD-6.16 has chosen no queues;
- the TIMEOUT-3 test-map row still says "queued for a permit"; it should match the HLD's TIMEOUT-3 (429 at once with no queue, 504 for any request that expires before its response starts, never an empty 2xx).

None of them weakens a control once aligned. I will confirm them in the LLD-H54 security check.

**Re-check verdict: APPROVED.** The H54 high-level design and ADR-0016 meet the security requirements of this review. Both majors and the HLD-level minors are closed in the text. The LLD-level minors (S54-03, S54-04, S54-05, S54-07) and the three residual consistency items are carried into the LLD-H54 security check and the Phase 4 diff audit. No production-gap item changes beyond items 2 and 11 above.

### LLD check (H54 LLD check, devops-security-engineer, 2026-12-16)

> **Checked:** design.md "LLD-H54 Language and runtime features" as committed at `(squashed)`: the analyzer table, the rate-limit options, partition key, `OnRejected` and timeouts, `GlobalExceptionHandler`, the logging configuration and log classes (`PipelineLog`, `IdentityLog`), "Where log values come from", "Scopes", "Exception messages", "Analyzers", the CP cancellation split, SQ-09 and "Never detached", and the test map rows RATE-COVERAGE, LOG-2, TIMEOUT-2 and TIMEOUT-3.

| Item | LLD-H54 text | Status |
|---|---|---|
| S54-03 log values | Every string argument of a `[LoggerMessage]` method comes from a closed set, a value whose format was already validated, or the database. Raw headers, query, body and unmatched route values are never log arguments. LOG-2 sends CR/LF probes in a query value, a header and a path segment. | **Closed** |
| S54-04 scopes | `IncludeScopes` stays on, and `RequestPath` (no query string) is accepted with its reason: no route of E01–E45 carries personal data in its path. A future route that does needs a security re-check. Fallback if a probe forges a line: scopes off, with the trace id written by each event. Inbound `traceparent` is recorded as accepted. | **Closed** (see S54-10) |
| S54-05 exception messages | `src` exceptions name the rule, field or code only. `Include Error Detail` stays refused, and EF sensitive-data logging stays off. `UnhandledException` logs the exception, route template and trace id, never the body or `Data`. | **Closed** |
| S54-07 uploads and the unit of work | The body is read and streamed to disk under the request token. A partial file is deleted with `CancellationToken.None` on cancellation, timeout or failure, and the orphan sweep stays as the backstop. The token-free region starts only once the body is fully on disk. From CP-7 `BeginAsync` onward, the pipeline passes `CancellationToken.None`, bounded by the database command timeout. The work is awaited inside the endpoint, with no `Task.Run`, fire-and-forget or background queue. TIMEOUT-2 adds a cancellation while the body is still streaming. | **Closed** |
| S54-09 refusal logging | `RateLimited` (1002) at `Debug` for every refusal, and `RateLimitedWarning` (1005) at most once per (policy, partition) per 10 s. The gate is a framework `PartitionedRateLimiter<string>` with no queue. Its partitions are bounded (policies × seeded users plus the constant partitions), and its state is owned by the framework. Arguments: route template, policy, user id. | **Closed** |
| S54-02 detail | `IdentityLog` 7000 `SignInSucceeded` logs the user id and the stored name. 7001 `SignInFailed` logs no submitted value. | **Closed** |
| Analyzers | New `src/backend/.editorconfig` sets CA1848, CA2254, CA2016 and CA2012 to `error` explicitly, plus CA1849, CA2017 and CA1873. It applies to `src` only. The Release build with `-warnaserror` fails on them, and no analyzer package is added. | **Closed** |
| Queue sentences (three leftovers from the closure above) | The options say "no queue anywhere", with `QueueLimit = 0` in code and no queue option. The global cap has no queue and answers 429 at once. The timeouts bullet now says "no empty 2xx because no limiter queues". The TIMEOUT-3 row matches HLD-6.16. | **Closed** |
| Also checked | `RejectionStatusCode` is 429, and `Retry-After` is max(1, rounded-up retry-after) else 1. Partition key: the authenticated user-id claim only, otherwise a constant partition. There is no switch or exemption, and options validation rejects zero. `SuppressDiagnosticsCallback` stays at its default, so each 500 is logged once. A timeout during CP-7…CP-9 does not produce a 504: the command completes, which is deterministic and correct. | Sound |

#### S54-10 (minor): the CR/LF probes must also send a lone LF and a lone CR, percent-encoded in the path

- **Location:** LLD-H54 "Scopes (S54-04)" and the LOG-2 row (T8.06).
- **Issue:**
  - `HttpRequest.Path` is percent-decoded, so `/api/x%0Afake` puts a real LF into the hosting scope's `RequestPath`. That request reaches the `/api` fallback without a token.
  - The simple console formatter's `SingleLine` mode is expected to replace only `Environment.NewLine` (`\r\n` on Windows) in the message and exception, and not necessarily inside scope values. A lone `\n` or `\r` could therefore still break a line.
  - A probe that sends only `%0D%0A` could pass while a lone `%0A` forges a line.
- **Required change:** LOG-2's path, query and header probes each send three variants: `%0D%0A`, a lone `%0A` and a lone `%0D` (raw CR/LF in headers is refused by Kestrel, so the header probe uses whatever Kestrel accepts). The test asserts no extra log line for every variant. If any variant forges a line, the recorded fallback applies (`IncludeScopes` off, trace id as an event argument). No design change; one acceptance criterion for T8.06.
- **Owner:** `lead-engineer` (test map) / `full-stack-engineer` (T8.06).

**LLD check verdict: APPROVED** *(H54 LLD check, devops-security-engineer, 2026-12-16)*. LLD-H54 meets every security point of this addendum. S54-10 is a test-precision item for T8.06 and needs no further review round; I will confirm it in the Phase 4 diff audit, together with the analyzer `.editorconfig` (T0.02a), RATE-COVERAGE (T8.01), TIMEOUT-2 (T7.06) and TIMEOUT-3 (T3.02a).
