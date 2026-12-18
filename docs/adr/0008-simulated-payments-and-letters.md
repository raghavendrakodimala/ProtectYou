# ADR-0008: Simulated payments and letters; no external integrations

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** H26, H28, DOM-32, DOM-56, DOM-70…78, S5, S8, S20, B7, B12; NFR-07; design.md HLD-2, HLD-6.9.
- **Amended by:** ADR-0015 (2026-12-16, H52). Letter **content rules** (which letter and which facts) stay in the Domain, but the **wording** moves from code to Infrastructure `.resx` templates. The letter is rendered once at write time and stored as text, and a render failure counts as a compose failure (DOM-78).

## Context

No real money moves and no real email is sent (H26, H28, DOM-75). The transfer page sends a payment (`Confirmed` with a `SIM-` reference) or, with a labelled demo control, simulates a bank rejection (`Failed`, `SimulatedRejection`) (DOM-70). Letters on Approved, Declined and payment Confirmed are kept on the claim as evidence, created together with the action or not at all; a letter failure never stops the action and is recorded as `NotificationFailed` (DOM-75–78). Repairer replies are logged by adjusters (DOM-32). The brief asks which operations are synchronous and which could be asynchronous (B12).

## Decision

1. **Payments:** Send and Simulate bank rejection are **synchronous commands** on the Claim aggregate, through the normal command pipeline (ADR-0003). A small **bank transfer simulator** adapter behind an Application port provides the `SIM-…` reference on Send; it always accepts. Rejection is the explicit demo command, not random behaviour. No bank details are modelled; payee labels are fictional and masked.
2. **Letters:** a letter is a **record written in the same transaction** as its triggering action, linked to that action's audit event; one per (event, recipient). Letter content rules live in the Domain (Communications) as plain templates in code. If composing throws, the action still commits and a linked `NotificationFailed` audit event is written instead, in the same transaction. **No outbound adapter exists**; status is "Sent (simulated)".
3. **Repairer messages:** outbound messages are recorded as sent at once; inbound replies are logged by an adjuster. No email or portal integration.
4. **No broker, outbox or background worker** in the MVP. Where production would be asynchronous (bank confirmation, letter delivery, repairer delivery, virus scanning), the README names the seam: a `Sent` payment state with asynchronous confirmation (README next), an outbox with a delivery worker for letters.

## Consequences

- Every outcome the walkthrough needs (Confirmed, Failed, letters, letter failure) is deterministic and testable.
- The adjuster always sees the confirmed result immediately (DOM-56); money invariants hold at once.
- The design does not prove behaviour under a slow or failing real bank; the idempotency-key mechanism (ADR-0003) is what would carry over.
- Templates in code are easy to test but need a developer to change wording; acceptable for three templates.

## Alternatives considered

- **Real or sandbox payment / email providers**: not requested, need credentials and network, and would add asynchronous failure modes the budget cannot cover.
- **Simulator as a separate process or mock server**: more moving parts to start for no demo benefit.
- **Letters created asynchronously after commit**: a letter could be missing for an action that happened, or exist for one rolled back; violates DOM-75 without an outbox.
- **Templating library (Razor, Scriban)**: an extra package for three short templates.
