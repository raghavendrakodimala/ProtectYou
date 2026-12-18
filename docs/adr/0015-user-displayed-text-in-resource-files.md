# ADR-0015: User-displayed text in resource files, ready for more languages

- **Status:** Accepted (2026-12-17). Proposed 2026-12-16; a Phase 3 design change, accepted with the design gate (product owner, 2026-12-17).
- **Deciders:** product owner (the decision itself, H52 in `specs/00-system-design-notes.md` §2); solution-architect (shape).
- **Related:** H52, K7, C7; [DR] §4.18, EC-01…EC-59, SME-01; NFR-01, NFR-02, NFR-03, NFR-15; SEC-11; design.md HLD-5.3, HLD-5.4, HLD-5.6, HLD-6.2, HLD-6.9, HLD-6.14, **HLD-6.15**, HLD-8.1, HLD-8.2, HLD-8.3, HLD-9.19, RK-8, LLD-2.7, LLD-2.9.
- **Amends:** ADR-0001 (the Domain also holds no text), ADR-0008 (letter templates are no longer in code), ADR-0009 (a `DomainError` no longer carries its message), ADR-0012 (display labels leave `BusinessDefaults`).

## Context

The product owner decided that no user-displayed string may be hard-coded (H52, 2026-12-16). The decision covers four kinds of text:
- API error messages;
- screen text in the Angular UI;
- start-up and operator messages;
- letter templates.

Only English ships, but adding a language later must mean adding files, not redesigning.

The approved design had put the text in code:
- refusal wording in the Domain's `DomainErrors` catalogue (LLD-2.7);
- letter templates in the Domain (ADR-0008);
- start-up messages in `Program` and the guards;
- screen labels in the Angular HTML.

Three constraints bound the choice:
- the Domain stays BCL-only and free of framework code (ADR-0001);
- no new NuGet or npm package without an ADR and a scope flag (K5, HLD-8.2);
- the English wording is fixed and must not change (NFR-02, [DR] §4.18).

## Decision

1. **The Domain speaks in codes and typed values, never text.**
   - A `DomainError` carries its stable code, an optional variant and named, typed arguments.
   - A letter is a template key plus typed facts.
   - Domain and Application contain no resource files and do not use `System.Resources` or `Microsoft.Extensions.Localization`.
2. **Server text lives in `.resx` files** in Api (error titles and details, validation messages, start-up and operator messages) and in Infrastructure (letter templates, `BusinessDefaults` validation messages).
   - *(Amended 2026-12-16, OQ-R7-1.)* Text is read through each file's `ResourceManager` (BCL), always with an **explicit culture**: the request's language for API text and reference labels, the default language for letters, start-up and operator texts. The same rule applies before and after dependency injection exists.
   - `IStringLocalizer` is not used. It follows the ambient UI culture, which is not set where the global exception handler writes a 500 (it runs outside request localization) and must not be followed for letters, which use the default language inside a request.
   - Labels of configured codes are in Infrastructure, and so are the messages of the checks Infrastructure runs (including the missing-label check): configuration-message resources, not the Api's start-up resources.
   - This adds no package.
3. **SPA text lives in one JSON message catalogue per language.**
   - The English file is imported at build time, and its keys type-check every lookup.
   - A small signal-based message service resolves keys and fills placeholders.
   - Later languages are sibling files loaded on demand.
4. **Both sides use named `{placeholders}`**, filled in a single pass from typed values. Values are formatted by the fixed money, date and time rules, which never follow the language.
   - *(Decided 2026-12-16, OQ-R7-2.)* On the server there is **one formatter, as one set of source files** in Infrastructure, compiled into Infrastructure and **linked as source into the Api**, `internal` in both. The Api needs it for error texts and for start-up texts before dependency injection; Infrastructure needs it for letters.
   - This keeps ADR-0001's rule that the Api uses Infrastructure only to register it: no new reference direction, no namespace exception. The linked files are pure and use only the BCL and public Domain types. They are tested once, through the Infrastructure copy.
   - Rejected: letting the Api use the Infrastructure text namespace directly (a rule exception the architecture test would have to encode), and putting the formatter in Application (presentation machinery does not belong there).
5. **Culture is kept minimal.**
   - One configured list of supported languages (`en`), whose first entry is the default.
   - The server picks the language from `Accept-Language` through the built-in request localization, and that changes text only.
   - Start-up messages and letters use the default.
   - The SPA sends its language and sets `<html lang>`.
6. **Records store codes and values.** The letter is the exception: it is rendered once, at write time, and stored as the text sent.
7. **Labels of configured codes also come from resource files** *(product owner ruling, 2026-12-16)*.
   - This covers decline reasons, document types, each market's complaints-body line, the reference-date rule label and any other display label held in `BusinessDefaults`. The text comes from server `.resx` files, keyed by list and code.
   - `BusinessDefaults` keeps only codes, structure and values: which reasons exist, their market exclusions, markets and currencies, thresholds and limits.
   - The host refuses to start if any configured code has no label in the default language.
   - *(Confirmed 2026-12-16, OQ-R7-3e.)* The reference endpoint returns each configured code with its label (document types become code and label pairs, like decline reasons). This is a contract shape change inside FR-73 and FR-125, not a new requirement.
8. **Security.**
   - Templates come only from the shipped resources, never from request, database or configuration data.
   - Templates are plain text.
   - A filled value is never re-scanned.
   - A missing key falls back to the default language, then to the generic `INTERNAL_ERROR` text, and is never shown raw.
   - Logs carry keys and codes only.
9. **Tests are part of the decision:**
   - completeness for every code, variant, template part and message key;
   - no orphan keys;
   - placeholders match the arguments;
   - parity for any non-default language;
   - SPA and server agree on mirrored messages;
   - no literal text in Angular templates;
   - an architecture check that Domain and Application hold no resources;
   - the existing exact-wording tests stay unchanged.

## Consequences

- **H52 is met** with built-in mechanisms only. No package, API field or database column is added. No scope change is needed in the dependency envelope.
- **The Domain is purer.** It no longer formats money or times into sentences. Domain tests assert codes and arguments, and wording is proven once, at the API boundary.
- **Adding a language later** takes four steps:
  1. add `*.<lang>.resx` files;
  2. add `<lang>.json`;
  3. translate the configured-code labels in the same `.resx` files;
  4. add the code to the supported list.

  The parity test then checks it is complete. The letter's language (from the recipient) would be a separate business decision with its own data field.
- **Configured labels need a rebuild.** Changing a decline reason, document type or complaints-body label, or adding a new code (including a new market), now takes a configuration entry, a resource entry and a rebuild. Before, it was a configuration edit and a restart. Values, thresholds and market exclusions still change in configuration only. This narrows ADR-0012's "no rebuild" consequence to values. Whether that fits [DR] §5 "Who may change it: Business", VN-01 and NFR-15 is raised with the product owner.
- **Wording changes become resource edits.** They still go through review, because the wording is specified ([DR] §4.18).
- **There is a cost.** Completed and in-progress tasks need a retrofit (T0.05 start-up messages, T0.06 loopback message), and every later slice uses keys instead of literals. The estimate is about 1–2 h across the build (RK-8), declared in the README alongside H31.
- **One duplication remains.** A few client-side format checks in the SPA mirror server refusals (for example EC-27). They are kept consistent by a test, not by sharing one file, because sharing would add an endpoint or a build step.

## Alternatives considered

- **Angular built-in i18n (`@angular/localize`, XLIFF).**
  - It needs a new package, although it is in the `@angular/*` family.
  - It produces one build per language, which complicates the single-origin hosting of ADR-0013.
  - It cannot switch language at run time.
  - The English source text stays written in the templates, which goes against H52.
  - Rejected.
- **ngx-translate or Transloco.** Mature, but new npm packages for something a small service and a JSON file already do. Rejected.
- **Server JSON files with a hand-made loader.** This re-implements the culture fallback and satellite handling that `.resx` gives for free. Rejected.
- **`.resx` in the Domain through `ResourceManager`.** This is technically BCL, but it puts language into the business model and couples rules to wording. Rejected.
- **Keep configured labels in `BusinessDefaults`, with per-language values added later.** These labels could then change without a rebuild, and each value would stay in one place. This was the first proposal; the product owner overruled it (2026-12-16) in favour of one home for all display text.
- **Texts in the database.** Run-time editable, but it needs admin screens, an audit trail and seeding. Not requested. Rejected.
- **Server sends a full message catalogue to the SPA.** This would remove the duplication of mirrored messages, but it adds an API endpoint and a start-up request (K5, NFR-12g). Rejected for now.
