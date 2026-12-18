# ADR-0013: Single-origin local hosting of the SPA and API

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** B7, B22, DOM-65, H45; NFR-12i, NFR-16, NFR-18; design.md HLD-3.1, HLD-4.

## Context

The workbench runs locally on one Windows machine with documented steps and no deployment pipeline (B7, NFR-16). First-load performance is measured on a production build served locally (NFR-12i). Two people sign in side by side in two windows (DOM-65). The bearer token is kept in `sessionStorage` and must not need cross-origin handling.

## Decision

1. **Development:** the Angular dev server (`ng serve`, port 4200) proxies `/api` to the API on port 5080. The browser sees one origin.
2. **Demo and measurements:** `ng build` produces the production SPA, which the API host serves as static files with a fallback to `index.html` on port 5080. One process, one origin.
3. **No CORS** configuration in either mode.
4. Kestrel binds to the **loopback interface only**, plain HTTP (declared demo limitation). HTTPS with the .NET development certificate remains possible by configuration without design change. *(Reaffirmed 2026-12-15, SAR-1-04.)* No HTTPS redirection and no HSTS in any environment: the demo host runs in Release outside `Development` and would redirect to an unbound port, and HSTS would persist for `localhost` in the browser.
   *(Added 2026-12-15, SEC-01.)* How loopback is enforced:
   - The Kestrel endpoint is set in configuration to `http://localhost:5080`.
   - The host **refuses to start** if any bound address is not loopback. *(Corrected 2026-12-16, OQ-R7-3a.)* Because `Kestrel:Endpoints` is configured, Kestrel ignores `ASPNETCORE_URLS` and `--urls`, and the Api has no `launchSettings.json`. The binding can change only through `Kestrel:Endpoints:<name>:Url` (in appsettings, as `Kestrel__Endpoints__Http__Url`, or as `--Kestrel:Endpoints:Http:Url=`), extra endpoints included. The check reads the addresses actually bound, so it catches every one of these.
   - `AllowedHosts` is `localhost;127.0.0.1;[::1]`, so any other `Host` gets 400. This is the defence against DNS rebinding from a page open in the demo browser. *(Clarified 2026-12-16, OQ-R7-3d.)* This is the framework's host filter, which wraps the whole application pipeline and runs before the exception handler; the refusal is the framework's empty 400, the one response that is not `ProblemDetails` (design.md HLD-4, HLD-6.2).
   - `ng serve` keeps its defaults (localhost binding, host check on). It is never run with `--host 0.0.0.0` or `--disable-host-check`.
5. Host CLI verbs on the same binary: `migrate` and `reseed` (dev only); no HTTP endpoint for reseeding. *(Amended 2026-12-15, SEC-02.)* There are two named environments:
   - `Development`: `dotnet run` and integration tests; OpenAPI is mapped.
   - `Demo`: the Release walkthrough; OpenAPI is not mapped.

   Any other environment name is refused at start-up. In both environments:
   - user-secrets are loaded explicitly (`AddUserSecrets<Program>(optional: true)`), or environment variables are used;
   - a missing connection string or demo password **fails fast**;
   - there is no developer exception page.

   "Dev only" for `reseed` means two conditions: the environment is `Development` or `Demo`, **and** the connection-string host is `localhost`, `127.0.0.1` or `::1`. Test set-up reseeds only `protectyou_test`.

   The database login is a dedicated **non-superuser** role that owns the `protectyou` and `protectyou_test` databases (SEC-16). The README asks for a `pg_hba.conf` check: loopback only, `scram-sha-256`. Details: design.md HLD-4.

## Consequences

- One command starts the whole demo; no CORS mistakes; the token never crosses origins.
- NFR-12i is measured on exactly what the panel sees.
- The API project serves static files, a small coupling between back-end hosting and the front-end build output (a copy step in the build script).
- Plain HTTP is only acceptable because nothing leaves the machine; production needs TLS (S1).

## Alternatives considered

- **Two origins with CORS** (SPA on 4200, API on 5080 in all modes): extra configuration and preflight requests; easy to misconfigure.
- **Separate static file server** (for example `npx serve`): another process and still two origins.
- **Reseed as an HTTP endpoint**: convenient, but an unauthenticated or role-based admin endpoint is an avoidable risk.
