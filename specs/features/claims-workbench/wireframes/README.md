# Claims Workbench: colour frames (Excalidraw)

Colour frames of the ProtectYou Claims Workbench. ProtectYou is a fictional insurer; no real insurer's name, logo or colours are used. The frames are drawn in **palette B "Indigo Ledger"**, the palette the product owner chose (ui-spec §8.6, OQ-UI-15). Light mode only: dark mode is not in the MVP and is planned as "next"; its palette B values are already in ui-spec §8.6.2. They **illustrate [`../ui-spec.md`](../ui-spec.md)**, which is the source of truth: **if a frame and the spec differ, the spec wins** and the frame gets corrected.

These colour frames replace the earlier grey wireframes. The grey set was replaced by these colour frames and is not kept.

- Frame size is 1280×720 (the NFR-18 design target). Each screen or dialog is one named Excalidraw **frame**.
- All frames use the one sample book in ui-spec §4.0: claim UK-MOT-000123 and the 10-claim open book. D-05 uses IE-MOT-000170, and D-02 and D-22 use AU-MOT-000123, because the sample claim cannot be closed or asked for information in its current state. Two frames draw a **variant** of UK-MOT-000123 for H51 (ui-spec §4.0), because no claim in the book shows the excess warning; they are appended at the end of their files.
- Labels and messages come from `ui-spec.md`. Every amount carries its ISO code, and INR uses Indian grouping.
- The dashboard is drawn as **Option B, split view** only (OQ-UI-02). Period-based tiles carry **ⓟ** and the label "claims reported in {period}" (H46, H48).
- `motion-demo.html` is a small self-contained page (plain HTML and CSS, no external links) that plays the motion spec in ui-spec §8.8. It honours `prefers-reduced-motion` and has a switch to simulate it. Open it in any browser. It is an illustration, not production code.

## Index of frames

| PNG | Excalidraw file | ui-spec ID | What it shows | User stories |
|---|---|---|---|---|
| [palette-comparison-a-b-c](png/palette-comparison-a-b-c.png) | `00-palette-comparison.excalidraw` | §8.6, §8.7 | Palettes A, B and C side by side on the same mini-screen, each with its swatches and contrast summary. The status and semantic colours are shared by all three. | — |
| [s-01-sign-in](png/s-01-sign-in.png) | `01-sign-in-and-system-pages.excalidraw` | S-01 | Demo sign-in with the failed-attempt alert; demo account names only, no password | US-01, US-02, US-63 |
| [s-12-system-pages](png/s-12-system-pages.png) | `01-sign-in-and-system-pages.excalidraw` | S-12 | Claim not found, page not for this role, session ended, unexpected error | US-12, US-65, US-01 |
| [s-02-s-03-my-open-claims](png/s-02-s-03-my-open-claims.png) | `02-caseload-lists.excalidraw` | S-02, S-03 | App shell (DEMO, Find claim with visible label, Today UTC, user menu, caseload tabs) and My open claims (6) with the per-currency footer | US-01, US-02, US-06, US-08, US-09, US-10, US-52, US-59, US-60, US-62 |
| [s-04-unassigned](png/s-04-unassigned.png) | `02-caseload-lists.excalidraw` | S-04 | Unassigned (Lodged), oldest reported first, **no row-level Pick up** | US-07, US-08, US-16, US-23, US-52 |
| [s-05a-all-open-claims](png/s-05a-all-open-claims.png) | `02-caseload-lists.excalidraw` | S-05a | All open claims (the Manager's start page): count strip, assignee, Indemnity and Expense outstanding | US-04, US-08, US-09, US-10, US-53, US-55 |
| [s-05b-exposure-summary](png/s-05b-exposure-summary.png) | `02-caseload-lists.excalidraw` | S-05b | Exposure summary per currency → market → line → cost type, in two columns; counts by status and flag | US-09, US-54, US-55, US-59, US-60 |
| [s-06-s-07-closed-and-search-not-found](png/s-06-s-07-closed-and-search-not-found.png) | `02-caseload-lists.excalidraw` | S-06, S-07 | Closed claims list, and the "No claim has the number …" strip under the top bar with Dismiss | US-11, US-12, US-24, US-25 |
| [s-08a-claim-summary](png/s-08a-claim-summary.png) | `03-claim-detail-and-transfer.excalidraw` | S-08 frame, S-08a | Claim header, flags, action bar, section tabs; Summary (loss event, policy, claimant, risk object, money) | US-05, US-13, US-14, US-30, US-31, US-33, US-52 |
| [s-08b-claim-financials](png/s-08b-claim-financials.png) | `03-claim-detail-and-transfer.excalidraw` | S-08b | Balances per cost type, excess, reserve floor, reserve movements (one row highlighted from a History link) | US-32, US-33 |
| [s-08c-claim-payments](png/s-08c-claim-payments.png) | `03-claim-detail-and-transfer.excalidraw` | S-08c | Payments #1–#5 with gross, excess and net, sub-rows, and the row menu open on Confirmed #3 | US-39, US-40, US-41, US-42 |
| [s-08b-excess-not-yet-deducted](png/s-08b-excess-not-yet-deducted.png) | `03-claim-detail-and-transfer.excalidraw` | S-08 frame (Excess warning), S-08b | **H51 variant of UK-MOT-000123:** payment #3 failed after #4 was requested, so the excess came back. Warning strip under the flags (warning tone, icon and text; not a flag) and "⚠ not yet deducted" next to Remaining excess | US-30, US-33 (AC-30.3) |
| [s-09-simulated-transfer](png/s-09-simulated-transfer.png) | `03-claim-detail-and-transfer.excalidraw` | S-09 | Simulated transfer page: SIMULATED banner, payment cards #4 and #5, dashed DEMO CONTROL strip, after-send state | US-37, US-38, US-39, US-63 |
| [s-10-manager-dashboard-option-b](png/s-10-manager-dashboard-option-b.png) | `04-manager-dashboard-and-approvals.excalidraw` | S-10 (§7.3) | Manager dashboard, Option B. The Quality tile lists each reopen as a claim-number link, its date and its reason text, plus the total (H47, OQ-UI-16). Money tiles in currency-code order. | US-65 |
| [s-11-awaiting-approval](png/s-11-awaiting-approval.png) | `04-manager-dashboard-and-approvals.excalidraw` | S-11 | Payments awaiting approval (Stretch 2), with the Requested by column; one row expanded to gross, excess and net | US-66 |
| [d-02-ask-for-information](png/d-02-ask-for-information.png) | `05-dialogs.excalidraw` | D-02 | Ask for information: reason, follow-up date (today or later), "* Required" | US-17, US-26 |
| [d-10-payment-confirmation](png/d-10-payment-confirmation.png) | `05-dialogs.excalidraw` | D-10 step 2 | Request payment confirmation for payment #3 on 13 Dec: gross − excess = net, available to pay after | US-34, US-35, US-36, US-37 |
| [d-05-step-1-decline](png/d-05-step-1-decline.png) | `05-dialogs.excalidraw` | D-05 step 1 | Close claim with Declined preselected (still changeable); only the Declined fields are shown | US-20, US-21, US-22 |
| [d-05-step-2-close-confirmation](png/d-05-step-2-close-confirmation.png) | `05-dialogs.excalidraw` | D-05 step 2 | Close confirmation: reserve released per cost type, follow-up cleared, letter line | US-20, US-21, US-22, US-49 |
| [d-05-step-2-settled-excess-warning](png/d-05-step-2-settled-excess-warning.png) | `05-dialogs.excalidraw` | D-05 step 2 (Excess warning) | **H51 variant of UK-MOT-000123**, later on 15 Dec: close as Settled with the excess warning above the buttons; Close claim stays enabled | US-20, US-30 (AC-30.3) |
| [d-08-take-over](png/d-08-take-over.png) | `05-dialogs.excalidraw` | D-08 | Take over (signed in as Adjuster B), over the non-assignee information line | US-28, US-29 |
| [d-09-set-reserve](png/d-09-set-reserve.png) | `05-dialogs.excalidraw` | D-09 | Set reserve: cost type, current total, lowest allowed, new total with the GBP text prefix, change preview | US-32, US-61 |
| [d-07-reopen](png/d-07-reopen.png) | `05-dialogs.excalidraw` | D-07 | Reopen a closed claim, over the closed banner | US-24 |
| [d-22-stale-change-reload](png/d-22-stale-change-reload.png) | `05-dialogs.excalidraw` | D-22 (in D-02) | Stale-change refusal at the top of the Ask for information dialog, with **Reload claim**; the input is kept | US-57, US-17, US-26 |

## How to read the frames

- **Yellow sticky notes are reviewer annotations, not UI.** They quote the behaviour and the rule IDs from `ui-spec.md`.
- **Colours** follow ui-spec §8.6. The roles used are the Material 3 system tokens plus a few `--py-*` app tokens. Every text and component colour pair was checked by calculation (§8.7).
- **Colour never carries meaning alone.** Statuses, flags and banners always have a glyph and text. Selected toggles show a ✓, and selected tabs show an indicator bar.
- **Icons are placeholders.** A small text glyph stands for each Material Symbol named in ui-spec §8.1 and §8.2, for example:
  - ◷ Pick-up overdue
  - ⚠ Coverage alert
  - ¤ Payment needs action
  - ⚑ Follow-up overdue
  - ∅ No reserve set
  - ☐ No follow-up date
  - ✉ Reply owed

  All seven flags share **one neutral tone** (§8.2).
- The font is Excalidraw's Helvetica, not Roboto. The real UI uses the Material type scale (§8.3).
- Dialogs are drawn over a dimmed claim page so the context is visible; the dimmed part is only illustrative.

## Smaller defaults chosen while drawing

These are drawing choices the spec leaves open. None of them changes a business rule.

- `{reason}` and `{n}` stand for values the spec gives no sample for. Examples: the closed claim's reason in D-07, ages on background pages, and caseload counts on the days before 15 Dec (D-10 on 13 Dec, D-05 on 10 Dec).
- D-02 and D-22 show the sample input from AC-17.1 ("Need police report for theft", 22 Dec 2026).
- On the claim page, no caseload tab is marked active, because the claim is not one of the lists. The Back link names the list the user came from.
- In the D-05 background (IE-MOT-000170 on 10 Dec), the section tabs have no counts, because the spec gives none for that claim.
- The money-breakdown rows show ▸ and ▾ without a "show / hide" caption. The button's accessible name carries that text (§9.3).
- The reopens on the dashboard are sample data: UK-MOT-000101 and UK-MOT-000124, each a claim-number link with its date and its free-text reason (H47, OQ-UI-16). Both claims were closed again later, as S-06 shows.
- In S-08c, Payments, the payments strip is wider than the table because of the action buttons. This is only a drawing artefact.

## How to open and edit

The `.excalidraw` files are plain Excalidraw JSON (`"type": "excalidraw"`, version 2). You can open them with either free tool:

1. **excalidraw.com** (in the browser, no account needed):
   - Open the menu (☰) → **Open**, then choose a `.excalidraw` file.
   - After editing, use menu → **Save to…** to download the file, and replace the copy in this folder.
2. **VS Code**: install the free **Excalidraw** extension (`pomdtr.excalidraw-editor`), then open any `.excalidraw` file in the editor.

To refresh a PNG after an edit, select the frame → **Export image…** → PNG, background on, scale 1×. Save it under `png/` with the same file name.

The text uses Excalidraw's *Helvetica* font family so that labels stay plain and legible. Newer Excalidraw versions may not list it in the font picker for new text, but existing text keeps it.

## How the PNGs were made, and changing the palette

The PNGs are real exports of the frames in these `.excalidraw` files. They were made with the `exportToBlob` function of `@excalidraw/excalidraw` 0.18.1, running in headless Chrome: one PNG per frame, using `exportingFrame`, at 1280×720.

The generator and the contrast script live only in a temporary folder outside the repository. Nothing related to Excalidraw is installed in `src/backend/` or `src/frontend/`.

The palette is a single parameter of the generator. If the product owner picks A or C, all frames are re-generated in that palette with the same layout and content.
