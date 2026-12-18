# ADR-0012: One configuration seam for per-market business defaults

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** H12, H20, H21, [DR] §5, [SDN] §1.12, S10, DOM-16, DOM-69, DOM-102, DOM-103; NFR-15, VN-01…VN-03; design.md HLD-6.6.
- **Amended by:** ADR-0015 (2026-12-16, H52 and the product owner ruling). Display labels (decline reasons, document types, complaints-body line, reference-date rule label) leave this section and come from resource files keyed by code. `BusinessDefaults` keeps codes, structure and values. A label change, or a new code, needs a rebuild; a value change does not.

## Context

The business sets many values per market: thresholds (pick-up 48 h, payment needs action 48 h), lengths, decline reasons with an India exclusion, the complaints body per market, document limits, notification triggers, India settlement days and surveyor threshold, Stretch 2 approval thresholds, the currency table. Changing a value is not a rule change; adding or removing a rule or flag is (H20). H21 asks that market rules change without breaking other functionality, with one seam and **no rules engine**. VN-02 changes a threshold in a test set-up.

## Decision

1. One configuration section, **`BusinessDefaults`**, in the API's configuration (JSON), bound to typed options and **validated at start-up** (the host refuses to start if a value is missing or invalid).
2. Exposed to the Domain as a plain, read-only **snapshot object** through an Application port; the Domain receives it as a parameter, never reads configuration itself.
3. Contents: currency table (code → minor units); markets (code → currency, complaints-body line, reference-date rule); pick-up hours; payment-needs-action hours; follow-up rule; decline reasons with per-market exclusions; reason, message and note lengths; document types, allowed content types and size; notification triggers; token expiry; India settlement days and surveyor threshold (values only); ageing buckets (Stretch 1); payment-approval thresholds per currency (Stretch 2). Each value is labelled "SME default, to confirm".
4. A read-only reference endpoint gives the SPA the values it needs (decline reasons per market, limits), so the SPA hard-codes none.
5. Values change by editing configuration and restarting; tests override them through configuration.

## Consequences

- Market changes of value need no code change and no rebuild (NFR-15); VN-02 is a configuration override.
- Rule changes stay deliberate code changes in the Domain, reviewed as domain changes (H20).
- No hot reload: a restart is needed after editing values. Acceptable for a demo.
- Values are not audited or versioned in the database; Stretch 2 records the threshold in force on each approval decision so history stays explainable.

## Alternatives considered

- **Database tables for business defaults**: editable at run time, but needs admin screens and its own audit; not requested.
- **Rules engine or scriptable rules**: maximum flexibility, but opaque, hard to test and explicitly excluded (H21).
- **Constants in code**: simplest, but every value change becomes a code change, against H20 and NFR-15.
- **Hot-reloaded options (`IOptionsMonitor`)**: values could change mid-request or mid-test; not needed.
