# ADR-0002: Demo authentication with bearer tokens; auth-test waiver withdrawn

- **Status:** Proposed (2026-12-15). Accepted when `design.md` is approved at the Phase 2 gate. To be reviewed by `devops-security-engineer` (Phase 2e).
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** H24 (supersedes H7), H17, DOM-40, DOM-62…66, S1, R13; NFR-11; design.md HLD-6.1.

## Context

Every action must be recorded under the person who did it (DOM-62), and nobody can act in someone else's name (DOM-40). There are at least two adjusters and one read-only Claims Manager (DOM-63). Two people must be able to work side by side on one computer for the concurrency demo (DOM-65). The brief is silent on authentication (O6); the product owner chose a demo login with seeded accounts and a shared dummy password (H24). An earlier plan (H7) sent the acting user in a header and waived the repo rule "unauthorized-access test per endpoint"; H24 withdrew that waiver (H17).

## Decision

1. **Seeded users** (`adjuster.a`, `adjuster.b`, `manager`, more if needed) with role Adjuster or Manager. The shared demo password is stored as a **salted, iterated hash** from the platform password hasher; never plaintext, never logged.
2. **Sign-in** returns a token from ASP.NET Core's **built-in bearer token** authentication (opaque, protected by data protection, fixed expiry from configuration, default 8 h). One generic failure message. Sign-in page and README label it "demo environment, not real security".
3. The SPA keeps the token in **`sessionStorage`** (one identity per tab) and sends it in the `Authorization` header. Sign-out discards it on the client.
4. **Acting user comes from the token only.** No request DTO or header carries an actor; any such value is ignored (tested).
5. **Authorization in two layers:** a fallback policy requires an authenticated user on every endpoint except sign-in (401); role policies on commands (Adjuster) and, in Stretch 2, approve/reject (Manager) return 403 `ROLE_NOT_PERMITTED` / `NOT_PERMITTED_TO_APPROVE` as `ProblemDetails`. The Domain re-checks assignee, take-over and Manager rules (`NOT_ASSIGNEE`, `ROLE_NOT_PERMITTED`).
6. **The waiver is withdrawn:** every endpoint has integration tests for 401 (no or invalid token) and 403 (wrong role; non-assignee where relevant), in addition to happy path and validation failure.

## Consequences

- Attribution cannot be forged through the API (R13); the Manager's read-only role is enforced on the server, not only by hidden buttons.
- No extra package and no signing keys to manage; data-protection keys live in the user profile, so tokens survive an API restart.
- Tokens cannot be revoked server-side before expiry; sign-out is client-side. Accepted for a demo.
- `sessionStorage` is readable by script on the page; mitigated by Angular's output encoding and rendering letter and message bodies as text. CSRF does not apply (no auth cookie).
- Residual risk: the shared dummy password (DOM-66). Production would use SSO (OIDC), MFA and market-scoped roles (S1, DOM-48).

## Alternatives considered

- **Actor picker sent as a header (H7)**: not a security boundary; superseded by H24.
- **JWT bearer package with a symmetric key**: standard and stateless, but adds a package and key handling for no demo benefit.
- **Cookie authentication**: one identity per browser profile (breaks the two-window demo without separate profiles) and needs anti-forgery handling.
- **ASP.NET Core Identity with its database tables and endpoints**: far more than seeded demo accounts need.
