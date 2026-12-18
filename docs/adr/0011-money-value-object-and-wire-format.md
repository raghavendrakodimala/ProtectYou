# ADR-0011: Money as a value object; decimal strings on the wire

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** DOM-14…17, DOM-80, DOM-99, DOM-100, R5, R6, OR-5; NFR-08; design.md HLD-6.7.

## Context

Every amount is exact and carries its ISO currency code (DOM-14). A claim has one currency, from its policy (DOM-15). Decimal places follow the ISO 4217 minor unit; too many decimals are refused; a 0- or 3-decimal currency must need no code change (DOM-16, OR-5). Totals are per currency and never added across currencies (DOM-17). INR uses Indian grouping, by currency and not by viewer; typed amounts accept only digits and a decimal point (DOM-100). JavaScript numbers are binary floating point.

## Decision

1. **`Money(decimal amount, Currency currency)`** value object in the Domain shared kernel. Arithmetic and comparison only between the same currency (a mismatch is a programming error, never a silent conversion). Validation of decimals against the currency's minor units from the **currency table** in configuration (ADR-0012).
2. **No `double` or `float`** in any money path; PostgreSQL `numeric` columns; aggregates grouped by currency in SQL.
3. **Wire format:** `{ "amount": "1250000.00", "currency": "INR" }` — amount as a **decimal string** formatted to the currency's minor units. Input amounts are also strings, so the server checks "digits and one decimal point" and the decimals rule exactly.
4. **No cross-currency total field** exists in any response.
5. **The SPA does no business arithmetic**: gross/excess/net previews, release amounts, balances and totals come from the server. The SPA only formats, with one function keyed by currency: `Intl.NumberFormat` with `en-IN` grouping for INR and standard grouping otherwise, always prefixed by the ISO code.

## Consequences

- No rounding drift (AC-59.2), no float surprises in the browser, no symbol ambiguity (R6).
- Adding a currency or market is a configuration change (DOM-99).
- Strings on the wire are slightly less convenient for clients; the TypeScript model makes this explicit.
- The payment confirmation step needs a server preview of the excess split; this keeps the excess rule in one place (H21).

## Alternatives considered

- **Minor units as integers (`long`)**: exact and simple, but every boundary must know the minor unit and errors in scaling are easy; decimals are native in .NET and PostgreSQL.
- **JSON numbers**: precise in .NET, but parsed as doubles in JavaScript.
- **Client-side excess and total calculation**: duplicates rules in TypeScript and risks disagreement with the server.
- **Viewer-locale formatting**: DOM-100 requires formatting by currency, not by viewer.
