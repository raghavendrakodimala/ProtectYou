# Claims Workbench: UI Specification

> **Status:** **APPROVED by the product owner at the Phase 2 gate (2026-12-16).** Author: `ux-ui-designer`.
> **Binding inputs:** `requirements.md` (approved SRS, revision 2), `specs/00-domain-rules.md` (DOM-01…DOM-107, H1–H45), `.claude/rules/angular-frontend.md`. UI library: **Angular Material** (H16, `00-system-design-notes.md`). If this document disagrees with the SRS or the domain rules, they win and this document is corrected.
> **Scope of this document:** screens, dialogs, layout, states, wording placement, accessibility and UI-state guidance. It does **not** define API contracts, DTOs, the Signal tree or TypeScript logic; those belong to the low-level design in `design.md` (`lead-engineer`).
> **Product name:** "ProtectYou Claims Workbench", a fictional insurer. No real insurer brand, logo or colour scheme is used anywhere.
> **Domain terms:** every label uses the SME glossary (`00-domain-rules.md` §2) and the refusal wording of §4.18 / SRS Edge Cases verbatim. No new insurance term is introduced, so no SME consultation was needed for this draft; OQ-UI-08 (flag colour grouping) may be passed to `insurance-domain-expert` if the product owner wants.

---

## Contents

1. Design principles
2. Information architecture and navigation
3. Global layout, roles and "allowed actions"
4. Screen specifications (S-01 … S-12)
5. Dialog specifications (D-01 … D-22)
6. Key user flows
7. Manager dashboard mockups (Stretch 1): options A, B, C and recommendation
8. Visual system
9. Accessibility (WCAG 2.1 AA)
10. UI state guidance for the lead engineer
11. Component inventory (Angular Material, standalone)
12. Traceability: user story → screen / dialog
13. Open Questions

Colour frames (Excalidraw + PNG, palette B) of every screen and dialog drawn so far, the palette comparison and a motion demo illustrate this document: [wireframes/README.md](wireframes/README.md). If they differ, this document wins.

---

## 1. Design principles

The workbench serves one adjuster's working day ([DR] §1.3): triage → chase → answer repairers → reserve → decide → pay → close. Every principle below is tied to the rule it protects.

| # | Principle | What it means on screen | Why (rule) |
|---|---|---|---|
| P1 | **Triage first** | Every caseload list opens with flagged claims on top in the business order (FR-13), shows the "as of" time, and needs one click to open a claim. The adjuster lands on "My open claims"; the Manager on "All open claims". | FR-08, FR-13, FR-107, H43; G1, G2 |
| P2 | **Flags always visible, always explained** | Active flags appear as text chips with an icon in every list row and in the claim header. A flag is never only a colour or only an icon. Flags have no "dismiss" or "clear" control. | FR-95, AC-52.1, NFR-01 |
| P3 | **Money always carries its ISO code** | Every amount reads `GBP 1,250.00`, never `£1,250` or a bare number in a mixed context. INR uses Indian grouping (`INR 12,50,000.00`). Different currencies are never added; per-currency totals sit side by side. Amounts are exact, never abbreviated (no "1.2k"). | FR-118, FR-119, FR-121, DOM-14, DOM-17, DOM-100 |
| P4 | **Refusals explained in place** | A refused action shows the verbatim business message exactly where the user acted (inside the dialog, or in a banner directly under the claim action bar), keeps everything the user typed, and offers the next step where one exists (e.g. "Reload claim", "Set reserve"). Refusals are never only a transient toast. | NFR-02, NFR-03, DOM-57, EC-01…EC-59 |
| P5 | **Nothing destructive, nothing hidden** | There is no delete or edit control on any note, message, document, payment, letter or history entry. Every money-moving or closing action has a confirmation step that shows the figures (payment: gross, excess, net; close: release per cost type). The simulated parts (transfer, bank rejection, letters) are labelled "simulated" or "demo". | FR-58, FR-29, FR-77, FR-111, DOM-70, NFR-02 |
| P6 | **Show only what this person can do** | The action bar shows only the actions open to the signed-in person for the claim's current status and assignment. The Manager sees "View only" and no action controls. Business guards that depend on figures (e.g. approve needs Indemnity outstanding above zero) are checked by the server and explained in place (P4). | FR-07, AC-05.1…AC-05.4, AC-04.1 |
| P7 | **Confirmed truth for money** | Money figures, payment states and status changes are only shown once the server confirms them. The UI never shows a payment as sent, or a balance as changed, before the server says so. "Pay again" is never offered while an outcome is unknown. | FR-62, FR-115, AC-37.3, NFR-05 |
| P8 | **Always know how current the view is** | Lists, the claim page and the dashboard show "As of {date, time} UTC" with a Refresh control. "Today" is shown once, globally, as the labelled UTC business date. | FR-17, FR-123, NFR-04, DOM-101 |
| P9 | **Minimum personal data** | Lists show claim number and claimant name only. Full contact details appear only on the claim summary, read-only. | FR-14, FR-20, DOM-46 |

---

## 2. Information architecture and navigation

### 2.1 Route map

| Route (indicative; final paths in `design.md`) | Screen | Adjuster | Manager |
|---|---|---|---|
| `/login` | S-01 Sign in (demo) | yes | yes |
| `/caseload/mine` | S-03 My open claims (adjuster start page) | yes | no |
| `/caseload/unassigned` | S-04 Unassigned (Lodged) | yes | no |
| `/caseload/all` | S-05 All open claims (Manager start page) with sub-views "Claims" and "Exposure summary" | yes | yes |
| `/caseload/closed` | S-06 Closed claims | yes | yes |
| (top bar) | S-07 Find claim by number + "not found" message | yes | yes |
| `/claims/:claimNumber/:section` | S-08 Claim detail (sections: summary, financials, payments, documents, messages, notes, letters, history) | yes | yes (read-only) |
| `/claims/:claimNumber/transfer` | S-09 Simulated transfer page | assignee only | no |
| `/dashboard` | S-10 Manager dashboard (Stretch 1) | not offered | yes |
| `/approvals` | S-11 Payments awaiting approval (Stretch 2) | not offered | yes |
| `/not-found`, `/session-ended` | S-12 System pages | yes | yes |

### 2.2 Navigation map

```mermaid
flowchart TD
  L["S-01 Sign in<br/>(Demo environment, not real security)"] -->|Adjuster| MINE
  L -->|Claims Manager| ALL

  subgraph SHELL["S-02 App shell: top bar (product, DEMO, Find claim, Today UTC, user menu) + caseload tabs"]
    MINE["S-03 My open claims<br/>(adjuster start)"]
    UNA["S-04 Unassigned (Lodged)"]
    ALL["S-05 All open claims<br/>(Manager start)"]
    ALLC["S-05a Claims list"]
    ALLS["S-05b Exposure summary"]
    CLO["S-06 Closed claims"]
    SRCH["S-07 Find claim by number"]
    DASH["S-10 Dashboard<br/>(Stretch 1, Manager only)"]
    APPR["S-11 Awaiting approval<br/>(Stretch 2, Manager only)"]
  end

  ALL --> ALLC
  ALL --> ALLS
  MINE --> CD
  UNA --> CD
  ALLC --> CD
  CLO --> CD
  SRCH -->|found| CD
  SRCH -->|not found| SRCH
  DASH -->|drill-down: status, adjuster, market| ALLC
  DASH -->|oldest open claim| CD
  APPR --> CD

  subgraph CD["S-08 Claim detail"]
    H["Header: number, status, flags, assignee, follow-up, age, as-of + action bar"]
    T1["Summary"]
    T2["Financials (per cost type, reserve movements)"]
    T3["Payments"]
    T4["Documents"]
    T5["Repairer messages"]
    T6["File notes"]
    T7["Letters"]
    T8["History (timeline)"]
  end

  T3 --> TR["S-09 Simulated transfer page"]
  TR --> T3
  T8 -.links to.-> T2
  T8 -.links to.-> T3
  T8 -.links to.-> T4
  T8 -.links to.-> T5
  T8 -.links to.-> T7
  CD --> DLG["Dialogs D-01…D-22<br/>(pick up, approve, reserve, payment, close, reopen, take over, ...)"]
```

### 2.3 Caseload tabs per role

| Role | Tabs in order (first = start page) |
|---|---|
| Adjuster | **My open claims** · Unassigned (Lodged) · All open claims · Closed claims |
| Claims Manager | **All open claims** · Closed claims · Dashboard (Stretch 1) · Awaiting approval (Stretch 2) |

Each tab label carries a count where it helps triage: "My open claims (6)", "Unassigned (Lodged) (3)", "Awaiting approval (2)". Counts come from the same load as the list and show their "as of" time on the page. *(code audit T9.06, ux-ui-designer, 2026-12-16)* A tab shows "{label} ({count})" only when its list has been loaded in this browser tab; otherwise it shows the label alone, with no count. Counts are cleared on sign-out.

---

## 3. Global layout, roles and "allowed actions"

### 3.1 App shell (S-02)

Designed for 1280×720 at 100% zoom (NFR-18). Usable viewport after browser chrome is about 1280×640; the shell uses 104 px (top bar 56 px + tab bar 48 px), leaving about 536 px for content.

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ ◆ ProtectYou Claims Workbench [DEMO]   Find claim [ e.g. UK-MOT-000123            🔍 ]                     │
│                                         Today 15 Dec 2026 (UTC calendar date)   Adjuster A · Adjuster ▾   │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│  My open claims (6)    Unassigned (Lodged) (3)   All open claims   Closed claims                         │
│  ═══════════════════                                                                                     │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│  <page content>                                                                                          │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **[DEMO]** chip is always visible (reminds the panel that sign-in is not real security; FR-04).
- **Today** label: "Today 15 Dec 2026 (UTC calendar date)" (FR-123, AC-62.2). Plain text, not focusable, but included in the landmark so screen readers reach it.
- **User menu** (mat-menu): name, role, "Sign out". The button reads "{name} · {role}": "Adjuster A · Adjuster", "Adjuster B · Adjuster", and for the Manager "Manager · Claims Manager" (display name "Manager"; wherever this spec writes `{Manager}`, the text is "Manager"). *(code audit T9.06, ux-ui-designer, 2026-12-16)* The browser tab title is "{Page} · ProtectYou Claims Workbench", where {Page} is the page's `h1` text (the claim number on the claim page), for example "My open claims · ProtectYou Claims Workbench" and "UK-MOT-000123 · ProtectYou Claims Workbench". It never contains a person's name, because the title spreads into browser history and shared screens. The two side-by-side windows of the concurrency demo are told apart by the user menu button "{name} · {role}" in each top bar (FR-05, AC-02.2).
- First focusable element is a "Skip to main content" link.

### 3.2 Allowed actions matrix (what the action bar may show)

The server decides the allowed actions for the acting person on the claim as loaded; the UI renders exactly that list and never re-implements the guards (P6). The matrix below is the expected result, from [DR] §4.2, §4.3 and AC-05.x. "Appends" = Add file note, Send / log repairer message, Attach document (and, Stretch 3, Email claimant).

| Claim state | Assignee | Other adjuster | Claims Manager |
|---|---|---|---|
| `Lodged`, unassigned | — | Pick up · Close as Declined / Withdrawn / Duplicate · Appends | View only |
| `InAssessment` | Ask for information · Approve · Close as Declined / Withdrawn / Duplicate · Set reserve · Set follow-up date · Request payment (Expense) · Cancel payment · Open transfer page (if a payment is waiting) · Appends | Take over · Appends | View only |
| `AwaitingInformation` | Information received · Close as Declined / Withdrawn / Duplicate · Set reserve · Set follow-up date · Request payment (Expense) · Cancel payment · Open transfer page · Appends | Take over · Appends | View only |
| `Approved` | Back to assessment · Close as Settled / Declined / Withdrawn / Duplicate · Set reserve · Set follow-up date · Request payment (Indemnity or Expense) · Retry failed payment · Cancel payment · Open transfer page · Appends | Take over · Appends | View only |
| `Closed` | Reopen · Appends (the last assignee is treated like any adjuster) | Reopen · Appends | View only |
| Payment awaiting approval (Stretch 2) | Cancel (Send and Simulate bank rejection not shown) | — | Approve · Reject |

**Rendering rules**

1. An action not in the list is **not rendered** (FR-07). It is not shown disabled, because a disabled control without a reason fails P4.
2. A non-assignee sees an information line in place of the assignee actions: "Assigned to Adjuster A. Only Adjuster A can change status, reserves, follow-up date or payments. You can take over the claim with a reason, or add notes, messages and documents." This mirrors EC-02 so the rule is visible before anyone is refused.
3. The Manager sees a "View only" chip in the claim header and no action bar (AC-04.1). Stretch 2 adds only the Approve / Reject controls on payments awaiting approval.
4. Closed claims show a banner "Closed · {Outcome} on {date}. Close reason: {reason}. Final paid: Indemnity {amount} · Expense {amount}." and only Reopen and Appends (FR-22, FR-37). The close-reason sentence is omitted when the outcome has no reason (Settled). {date} is the closing date (UTC calendar date). *(H55, product-owner decision, 2026-12-16)*
5. If a request is refused anyway (stale view, figure-dependent guard, or any hand-crafted request), the refusal is shown in place (§3.3).

### 3.3 Where refusals, confirmations and feedback appear

| Situation | Placement | Component | Announced as |
|---|---|---|---|
| Refusal of an action submitted from a dialog | Top of the dialog body, above the fields, with an error icon and the verbatim message; the user's input is kept; focus moves to the message | Inline alert block inside `mat-dialog-content` | `role="alert"` (assertive) |
| Refusal of a one-click action (Pick up, Information received, Send payment, Simulate bank rejection) | Banner directly under the claim action bar (or on the transfer card that was acted on); stays until dismissed or the claim is reloaded | Inline alert banner | `role="alert"` |
| Field validation before submit (empty reason, too many decimals, date before today) | Under the field | `mat-error` inside `mat-form-field` | Field `aria-describedby`; summary alert on submit |
| **Stale change** (`Updated by {name} at {time}. Review the changes and try again.`) | Same place as other refusals, plus a **Reload claim** button. After reloading, the dialog (if any) stays open with the user's input kept; if the action is still allowed the user can submit again (AC-57.5); if not, the dialog says "This action is no longer available on the updated claim." and offers Close | Alert + button | `role="alert"` |
| Success of any command | The updated claim is shown (FR-115) and a short snackbar confirms (~~"Reserve updated"~~ "Indemnity reserve updated." *(code audit T9.16, ux-ui-designer, 2026-12-17: D-09 as built, "{costType} reserve updated.", see D-09 "Copy")*, ~~"Payment sent: SIM-000123"~~ "Payment #3 sent."; *(T3.08 B-4, ux-ui-designer, 2026-12-17)* the D-11 success message as built, `announce.paymentSent` "Payment #{paymentNumber} sent.", names the payment number and not the reference, so the longer reference never reaches it). *(code audit T9.17a item 1, ux-ui-designer, 2026-12-17)* **This row covers the payment steps too; no exception.** D-11, D-12 and D-13 confirm success with this snackbar, like every other dialog: "Payment #{paymentNumber} sent." (D-11, as built), "Payment #{paymentNumber} cancelled." (D-12) and "Payment #{paymentNumber} marked as Failed (simulated rejection)." (D-13) ("Payment #4 sent.", "Payment #4 cancelled.", "Payment #4 marked as Failed (simulated rejection)."). The snackbar is the only announcement: a success is never also announced by a separate live-region message, so a screen reader hears it once. Reason: one feedback pattern for every command; a sighted user sees the confirmation the same way after a Send as after a reserve change, and the changed row or card (where focus returns, §5) stays the lasting evidence (§9.3 "Success"). *(code audit T9.18 item 3, ux-ui-designer, 2026-12-17)* **The appends too:** D-14 "Document attached.", D-15 "Message sent (simulated).", D-16 "Reply logged.", D-17 "File note added." (confirmed as built). They do not name the claim, because an append never changes the claim's status and the new item is listed in its section; "(simulated)" stays on D-15 so no one takes it for a real email, matching "Sent (simulated)" in S-08e | `MatSnackBar`, 5 s, with no action needed | polite live region |
| Long-running command | Submit button shows a spinner and the label changes ("Sending…"); the dialog cannot be closed by Escape while in flight; second clicks are ignored | `mat-progress-spinner` (diameter 18) in button | `aria-busy="true"` on the dialog |
| Network failure / outcome unknown (payment instruction) | Card or dialog shows "Outcome not known yet." and a **Check status** button that repeats the same instruction (same idempotency key). *(R2-3, ux-ui-designer, 2026-12-16)* While that repeated request is in flight, the button shows the busy label "Checking…" with the spinner and is disabled (the M-07 pattern, like "Sending…"); "Checking…" is not part of the status message. No "Request again" or "Send again" control appears until the outcome is known | Inline status block | `role="status"` |
| Letter failure after a successful action | Not an error for the user: the action succeeded. The history shows a separate "Letter not produced (NotificationFailed)" entry with a warning icon (FR-93, AC-51.1) | History entry | — |

### 3.4 "As of" and "Today"

- Lists, dashboard and claim page: "As of 15 Dec 2026, 10:42 UTC" next to a **Refresh** icon button (`aria-label="Refresh, last refreshed 15 Dec 2026, 10:42 UTC"`).
- No automatic polling in the MVP (keeps the two-window stale demo honest). The claim page refreshes itself after every own action (FR-115).

---

## 4. Screen specifications

### 4.0 Sample data used in this spec

All sample figures in this document and in the wireframes come from **one demo book, as of 15 Dec 2026, 10:42 UTC** (business today 15 Dec 2026). They are illustrations, not test data; the arithmetic follows DOM-07, DOM-08, DOM-68, DOM-88 and DOM-91.

**Sample claim UK-MOT-000123** (Motor · UK · GBP; claimant and policyholder Jane Doe; assignee Adjuster A; status **Approved**; reported 5 Dec 2026, 09:14 UTC, so age 10 days; reopened 0 times; follow-up date 20 Dec 2026)

| Item | Value |
|---|---|
| Policy | MOT-UK-778812; cover 1 Jan 2026 – 31 Dec 2026; **cancelled 1 Dec 2026**; policy excess GBP 500.00; no sum insured |
| Loss | Rear-end collision at junction, Leeds; date of loss 3 Dec 2026 (on or after the cancellation date, so a **coverage alert** is active, DOM-22) |
| Active flags | **Coverage alert**; **Reply owed** (the latest Northside Motors message is inbound). No other flag is true: the follow-up date is set and in the future, an Indemnity reserve exists, and no payment is Failed without a retry or Requested for more than 48 h. |
| Reserve movements | 05 Dec 2026, 10:20 Indemnity Initial +GBP 3,000.00 → 3,000.00 · 06 Dec 2026, 15:40 Expense Initial +GBP 500.00 → 500.00 · 12 Dec 2026, 11:02 Indemnity Adjustment +GBP 500.00 → 3,500.00 |
| Payment #1 | Expense · Kestrel Surveys (Vendor · Surveyor) · gross 250.00, excess 0.00, net 250.00 · requested 09 Dec 2026, 12:00 · **Cancelled** ("Wrong invoice amount entered") |
| Payment #2 | Expense · Kestrel Surveys · 250.00 / 0.00 / 250.00 · requested 10 Dec 2026, 14:00 · **Failed** (simulated rejection) · retried as #5 |
| Payment #3 | Indemnity · Jane Doe (Claimant) · gross 1,500.00, excess 500.00, net 1,000.00 · requested 13 Dec 2026, 10:00 · **Confirmed** 13 Dec 2026, 10:05 · ~~SIM-000123~~ SIM-UK-MOT-000123-3 *(T3.08 B-4, ux-ui-designer, 2026-12-17)* · claimant payment advice recorded |
| Payment #4 | Indemnity · Northside Motors (Repairer) · 800.00 / 0.00 / 800.00 · requested 15 Dec 2026, 09:30 · **Requested** |
| Payment #5 | Expense · Kestrel Surveys · 250.00 / 0.00 / 250.00 · requested 14 Dec 2026, 16:00 · **Requested** · retry of #2 |
| Excess | Policy excess GBP 500.00, all taken by #3 → **remaining excess GBP 0.00** |
| Balances (GBP) | Indemnity: reserve 3,500.00 · paid 1,000.00 · outstanding 2,500.00 · waiting 800.00 · available to pay 1,700.00 · incurred 3,500.00. Expense: reserve 500.00 · paid 0.00 · outstanding 500.00 · waiting 250.00 · available to pay 250.00 · incurred 500.00. Total: reserve 4,000.00 · paid 1,000.00 · outstanding 3,000.00 · available to pay 1,950.00 · incurred 4,000.00 |
| Reserve floor (DOM-08) | Indemnity 1,000.00 + 800.00 = **GBP 1,800.00**; Expense 0.00 + 250.00 = **GBP 250.00** |
| Other history | 05 Dec 10:00 picked up · 11 Dec 14:22 approved with coverage override "Policyholder paid renewal on time; bank delay"; the Approved letter failed (NotificationFailed), so it is in History, not in Letters · 12 Dec 09:10 outbound message to Northside Motors · 14 Dec 15:02 inbound reply logged by Adjuster B with estimate-northside-v2.pdf |
| Section counts | Payments (5) · Documents (3) · Messages (3) · File notes (2) · Letters (1) |

**Variant of UK-MOT-000123 for H51 / AC-30.3 (excess not yet deducted).** No claim in the open book shows this warning, so two frames draw a variant of UK-MOT-000123. Everything is as above except payment #3, which **failed** on 15 Dec 2026 at 10:20, after #4 (gross 800.00, excess 0.00) was requested at 09:30. The excess on #3 comes back (DOM-88); #4 is unchanged (DOM-91).
- At 10:42: remaining excess **GBP 500.00**. Indemnity: reserve 3,500.00 · paid 0.00 · outstanding 3,500.00 · waiting 800.00 · available to pay 2,700.00. Expense: as above. Total available to pay 2,950.00. Reserve floor: Indemnity GBP 800.00, Expense GBP 250.00. Flags: Coverage alert, Payment needs action (#3 is Failed with no retry), Reply owed. The claim shows "Excess GBP 500.00 not yet deducted. It comes off the next Indemnity payment or a retry." (S-08, frame `s-08b-excess-not-yet-deducted`).
- Later that day (11:00), #4 and #5 have been sent and are Confirmed; #3 is still Failed. Paid Indemnity 800.00 and Expense 250.00; nothing is waiting, so the claim can be closed as Settled. Step 2 of D-05 releases Indemnity GBP 2,700.00 and Expense GBP 250.00 and shows the same warning (frame `d-05-step-2-settled-excess-warning`). Closing is not blocked.

**Open book (10 open claims; S-03, S-04, S-05, S-10).** Stretch 2 claims UK-MOT-000188 and UK-PRP-000190 (S-11) exist only in the Stretch 2 demo data and are not counted here.

| Claim | Claimant | Status | Assignee | Age | Follow-up | Flags | Outstanding Indemnity / Expense |
|---|---|---|---|---|---|---|---|
| AU-PRP-000140 | Liam Corrowee | Lodged | — | 5 | — | Pick-up overdue | AUD 0.00 / 0.00 |
| UK-MOT-000150 | Sara Quillon | Lodged | — | 4 | — | Pick-up overdue, Coverage alert | GBP 0.00 / 0.00 |
| US-PRP-000160 | Dana Whitlock | Lodged | — | 1 | — | — | USD 0.00 / 0.00 |
| UK-MOT-000131 | Priya Fernsby | Awaiting information | Adjuster A | 41 | 15 Nov 2026 | Follow-up overdue | GBP 2,400.00 / 0.00 |
| IN-MOT-000201 | Arjun Mehvar | Approved | Adjuster A | 22 | 18 Dec 2026 | Payment needs action | INR 1,20,000.00 / 15,000.00 (paid INR 30,000.00) |
| UK-MOT-000123 | Jane Doe | Approved | Adjuster A | 10 | 20 Dec 2026 | Coverage alert, Reply owed | GBP 2,500.00 / 500.00 |
| AU-MOT-000123 | Kylie Barrowmin | In assessment | Adjuster A | 3 | — | No follow-up date | AUD 1,250.00 / 0.00 |
| IE-MOT-000177 | Ciarán Dowley | In assessment | Adjuster A | 2 | — | No reserve set, No follow-up date | EUR 0.00 / 0.00 |
| FR-PRP-000210 | Élise Marvant | Approved | Adjuster B | 18 | 16 Dec 2026 | Coverage alert | EUR 10,000.00 / 0.00 |
| AU-PRP-000099 | (not shown) | In assessment | Adjuster B | 91 | 1 Dec 2026 | Follow-up overdue | AUD 8,000.00 / 0.00 |

Derived: Lodged 3 · In assessment 3 · Awaiting information 1 · Approved 3; unassigned Lodged 3. Flag counts on open claims: Follow-up overdue 2 · Reply owed 1 · Pick-up overdue 2 · Coverage alert 3 · No reserve set 1 · No follow-up date 2 · Payment needs action 1. Outstanding: AUD 9,250.00 · EUR 10,000.00 · GBP 5,400.00 · INR 1,35,000.00 · USD 0.00. Adjuster A: 5 open, 5 flagged (plus closed UK-PRP-000144 with a reply owed, so "My open claims (6)"); Adjuster B: 2 open, 2 flagged. Closed claims are those in S-06.

Wireframes are drawn at about 112 characters ≈ 1280 px. `[Button]`, `[Field ▾]` select, `( )` radio, `[x]` checkbox, `▸` expandable, `⋮` overflow menu. Flag chips are written `[!Follow-up overdue]`; in the real UI each chip has an icon and full text (§8.2).

### S-01 Sign in (demo)

**Purpose:** identify the person; make clear this is a demo. **Stories:** US-01, US-02 (sign-out returns here), AC-01.3…01.5.

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│                                                                                                          │
│                         ┌──────────────────────────────────────────────────────┐                         │
│                         │ ◆ ProtectYou Claims Workbench                        │                         │
│                         │                                                      │                         │
│                         │ ┌──────────────────────────────────────────────────┐ │                         │
│                         │ │ ⓘ DEMO ENVIRONMENT — NOT REAL SECURITY           │ │                         │
│                         │ │ Accounts, claims and people are fictional.       │ │                         │
│                         │ │ Do not enter real passwords or personal data.    │ │                         │
│                         │ └──────────────────────────────────────────────────┘ │                         │
│                         │                                                      │                         │
│                         │  User name  [______________________________]         │                         │
│                         │  Password   [______________________________] 👁       │                         │
│                         │                                                      │                         │
│                         │  ┌ alert (after a failed attempt) ────────────────┐  │                         │
│                         │  │ ✖ Sign-in failed. Check your details and try   │  │                         │
│                         │  │   again.                                       │  │                         │
│                         │  └────────────────────────────────────────────────┘  │                         │
│                         │                                        [ Sign in ]   │                         │
│                         │  Demo accounts: adjuster.a · adjuster.b · manager    │  (see OQ-UI-05)         │
│                         └──────────────────────────────────────────────────────┘                         │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Components | `mat-card`, `mat-form-field` + `matInput` (×2), `mat-icon-button` (show/hide password, `aria-pressed`), `mat-flat-button` "Sign in", inline alert. |
| Data shown | No claim data at all before sign-in (AC-01.5). |
| Actions | Sign in (Enter submits). |
| Failure | One generic message, identical for wrong name and wrong password: "Sign-in failed. Check your details and try again." (FR-04, AC-01.3, EC-45). Focus moves to the alert; the password field is cleared, the user name is kept. *(code audit T9.06, ux-ui-designer, 2026-12-16)* A failure with no server message (no connection, or a response that is not a refusal) shows "Couldn't reach the server. Check your connection and try again." in the same alert. Any other refusal shows the server's message there. Sign-in never shows the snackbar. |
| Loading | Button shows spinner, label "Signing in…". |
| Redirects | Adjuster → S-03 My open claims (AC-01.1). Manager → S-05 All open claims (AC-01.2, H43), also once the dashboard exists. A deep link opened while signed out returns to that link after sign-in. |
| Session ended | `/session-ended` shows "Your session has ended. Sign in again." above the same form (EC-46). |

### S-02 App shell

Specified in §3.1. Additional states: **Sign out** clears the session for this browser tab only and shows S-01 (AC-02.1). Sign-in in a second window does not affect the first (session per tab, DOM-65).

### S-03 My open claims (adjuster start page)

**Purpose:** the adjuster's own workload, most urgent first. **Stories:** US-06, US-08, US-09, US-10, US-52 (flag display), US-59, US-60, US-62.

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ (shell)                                                                                                  │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ My open claims                                           As of 15 Dec 2026, 10:42 UTC  [⟳ Refresh]       │
│ Status [All ▾]   Market [All ▾]   [Clear filters]          Sorted: flagged first, then follow-up date     │
├────────────────┬─────────────────┬──────────────┬──────┬──────────┬────────────────────────┬─────┬────────────┬──────────────────┤
│ Claim number   │ Claimant        │ Status       │ Mkt  │ Line     │ Flags                  │ Age │ Follow-up  │      Outstanding │
├────────────────┼─────────────────┼──────────────┼──────┼──────────┼────────────────────────┼─────┼────────────┼──────────────────┤
│ UK-MOT-000131  │ Priya Fernsby   │ Awaiting inf.│ UK   │ Motor    │ [!Follow-up overdue]   │  41 │ 15 Nov 2026│     GBP 2,400.00 │
│ IN-MOT-000201  │ Arjun Mehvar    │ Approved     │ IN   │ Motor    │ [!Payment needs action]│  22 │ 18 Dec 2026│  INR 1,35,000.00 │
│ UK-MOT-000123  │ Jane Doe        │ Approved     │ UK   │ Motor    │ [!Coverage alert]      │  10 │ 20 Dec 2026│     GBP 3,000.00 │
│                │                 │              │      │          │ [✉Reply owed]          │     │            │                  │
│ UK-PRP-000144  │ Tom Halvery     │ Closed       │ UK   │ Property │ [✉Reply owed]          │  63 │ —          │       GBP 0.00   │
│ AU-MOT-000123  │ Kylie Barrowmin │ In assessment│ AU   │ Motor    │ [!No follow-up date]   │   3 │ —          │     AUD 1,250.00 │
│ IE-MOT-000177  │ Ciarán Dowley   │ In assessment│ IE   │ Motor    │ [!No reserve set]      │   2 │ —          │       EUR 0.00   │
│                │                 │              │      │          │ [!No follow-up date]   │     │            │                  │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ Outstanding on this list (all pages):  AUD 1,250.00  ·  EUR 0.00  ·  GBP 5,400.00  ·  INR 1,35,000.00     │
│                                                                                      1–6 of 6  ‹ ›        │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Exactly FR-14: claim number (link), claimant name, status (chip), market, line, active flags (chips), claim age in whole days (FR-15), follow-up date, outstanding with currency code. **No** phone, email, address or policyholder (AC-06.4). A closed claim with a reply owed is included, with status "Closed" (the outcome is shown on the claim page) (FR-08, AC-06.2). *(H55, product-owner decision, 2026-12-16)* |
| Order | Business order only (FR-13, AC-08.3…08.5); column headers are not sortable in the MVP, and a caption line states the order. |
| Filters | Status (`mat-select`, multi-select off: "All" or one status), Market (All, UK, IE, FR, IN, AU, US) (FR-12). Filters are kept in the URL query so Back and Refresh keep them. |
| Totals | Footer shows outstanding **per currency** across all rows matching the filters (not just the page), never a combined figure (FR-16, AC-09.1). |
| Row interaction | Whole row is clickable; the claim number is the real link (keyboard target). Opens S-08 on the Summary section. |
| Paging | `mat-paginator`, 25 rows default (D1 has up to 500 claims). *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* **Fixed at 25 rows per page; no rows-per-page selector** (the API always pages by 25, T9.07 ruling (2)). The paginator shows only the range ("1–6 of 6") and the First, Previous, Next and Last page buttons. No user need calls for a selector: filters narrow a list faster than a longer page, and the per-currency totals already cover all pages. This applies to every list (S-03, S-04, S-05a, S-06) and replaces the "Rows per page [25 ▾]" drawn earlier. |
| Caption | *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* Visually hidden table caption (§9.3), also the accessible name of the table's scroll region: "My open claims, {count} claims, sorted flagged first then by follow-up date"; singular in §9.8. {count} is the number of claims matching the filters on all pages (the paginator total). |
| Loading | Indeterminate `mat-progress-bar` under the header + 8 skeleton rows (grey bars, `aria-hidden`), table `aria-busy="true"`; announcement "Loading my open claims". |
| Empty | "You have no open claims. Pick up a new claim from Unassigned (Lodged)." with a link to S-04. With filters: "No claims match these filters. [Clear filters]". |
| Error | Inline alert "Couldn't load your claims. [Check again]". Keeps the last good data greyed with its old "as of" if one exists. *(A-T9.11, ux-ui-designer, 2026-12-16)* The button label changes from "Try again" to "Check again" (H54 QH54-05); the message is unchanged. *(H55, product-owner decision, 2026-12-16)* |
| Stale | Data are as of the shown time; flags are worked out at load time. No auto refresh. |
| Role | Adjusters only. A Manager navigating here is redirected to S-05. |

### S-04 Unassigned (Lodged)

**Purpose:** triage queue shared by all adjusters, oldest reported first. **Stories:** US-07, US-16 (entry point), US-23 (entry point), US-52 (pick-up overdue).

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Unassigned (Lodged)                                      As of 15 Dec 2026, 10:42 UTC  [⟳ Refresh]       │
│ Market [All ▾]   [Clear filters]                           Sorted: oldest reported first                 │
├────────────────┬─────────────────┬──────┬──────────┬───────────────────────────────────────────────┬─────┤
│ Claim number   │ Claimant        │ Mkt  │ Line     │ Flags                                         │ Age │
├────────────────┼─────────────────┼──────┼──────────┼───────────────────────────────────────────────┼─────┤
│ AU-PRP-000140  │ Liam Corrowee   │ AU   │ Property │ [!Pick-up overdue]                            │   5 │
│ UK-MOT-000150  │ Sara Quillon    │ UK   │ Motor    │ [!Pick-up overdue]                            │   4 │
│                │                 │      │          │ [!Coverage alert]                             │     │
│ US-PRP-000160  │ Dana Whitlock   │ US   │ Property │                                               │   1 │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ 3 unassigned claims. Lodged claims carry no reserve, so no outstanding is shown.        1–3 of 3  ‹ ›     │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Claim number, claimant, market, line, flags, age (days). Status column omitted (always Lodged); outstanding omitted (no reserve on Lodged). *(H55, product-owner decision, 2026-12-16)* |
| Order | Oldest reported first (server; FR-09, AC-07.3). *(H55, product-owner decision, 2026-12-16)* |
| Actions | Open claim. **Pick up and close happen on the claim page** (S-08), after the adjuster has seen the claim; see OQ-UI-10 for a row-level "Pick up" option. |
| After pick-up | The claim leaves this list on the next load (AC-07.2). When the adjuster returns from the claim, the list reloads. |
| Empty | "No unassigned claims. New claims will appear here." |
| Footer | *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* "{count} unassigned claims. Lodged claims carry no reserve, so no outstanding is shown." Singular: "1 unassigned claim. Lodged claims carry no reserve, so no outstanding is shown." (§9.8). {count} is the paginator total. |
| Caption | *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* "Unassigned (Lodged), {count} claims, sorted oldest reported first"; singular "Unassigned (Lodged), 1 claim, sorted oldest reported first" (§9.8). Confirmed as built. |
| Loading / error | As S-03. *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* Announcement "Loading unassigned claims" (confirmed as built). The error text is "Couldn't load the claims. [Check again]", as on S-06, not S-03's "Couldn't load your claims.", because these claims are not the user's (a change from the build, which uses the S-03 text). |

### S-05 All open claims (Manager start page; also adjusters)

**Purpose:** the stakeholder view of the open book: who holds what, and what we still expect to pay per currency. **Stories:** US-53, US-54, US-55, US-08, US-09, US-10, US-04 (Manager read-only), G7.

Two sub-views as a `mat-button-toggle-group` under the page title: **Claims** (default) and **Exposure summary**. Both use the same filters (status, market, assignee) and the same "as of" time.

#### S-05a Claims

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ All open claims          [ Claims | Exposure summary ]           As of 15 Dec 2026, 10:42 UTC [⟳ Refresh]│
│ Status [All ▾]  Market [All ▾]  Assignee [All ▾]  [Clear]    Sorted: flagged first, then follow-up date  │
│ Open 10 · Lodged 3 · In assessment 3 · Awaiting information 1 · Approved 3   │  Unassigned Lodged: 3      │
├───────────────┬───────────────┬──────────────┬─────┬──────────┬──────────────┬──────────────────┬─────┬───────────┬────────────────┬────────────────┤
│ Claim number  │ Claimant      │ Status       │ Mkt │ Line     │ Assignee     │ Flags            │ Age │ Follow-up │ Indemnity out. │  Expense out.  │
├───────────────┼───────────────┼──────────────┼─────┼──────────┼──────────────┼──────────────────┼─────┼───────────┼────────────────┼────────────────┤
│ FR-PRP-000210 │ Élise Marvant │ Approved     │ FR  │ Property │ Adjuster B   │ [!Coverage alert]│  18 │ 16 Dec 26 │ EUR 10,000.00  │      EUR 0.00  │
│ IE-MOT-000177 │ Ciarán Dowley │ In assessment│ IE  │ Motor    │ Adjuster A   │ [!No reserve set]│   2 │ —         │      EUR 0.00  │      EUR 0.00  │
│               │               │              │     │          │              │ [!No f-up date]  │     │           │                │                │
│ AU-PRP-000140 │ Liam Corrowee │ Lodged       │ AU  │ Property │ Unassigned   │ [!Pick-up overd.]│   5 │ —         │      AUD 0.00  │      AUD 0.00  │
│ …                                                                                                        │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ Outstanding on this list: AUD 9,250.00 · EUR 10,000.00 · GBP 5,400.00 · INR 1,35,000.00 · USD 0.00        │
│                                                                                 1–10 of 10  ‹ ›          │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | S-03 columns plus **Assignee** ("Unassigned" for Lodged; *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* no leading dash, see S-08 header), and outstanding split into **Indemnity outstanding** and **Expense outstanding**, each with currency code (FR-103, AC-53.1). No closed claims (AC-53.4). |
| Filters | Status, market, **assignee** (adjusters list) (FR-103, AC-53.2). Unassigned Lodged claims are reached through the count strip link "Unassigned Lodged: N". *(H55, product-owner decision, 2026-12-16)* |
| Count strip | Counts by status and "Unassigned Lodged: N" separated by a divider from everything money-related (FR-105, FR-106, AC-55.1). Each count is a link that applies the status filter. |
| Order | Business order (FR-13, AC-08.4). |
| Copy *(T9.10 follow-up, ux-ui-designer, 2026-12-17)* | **Sub-view toggle:** group name (`aria-label`) "All open claims view"; options "Claims" and "Exposure summary". **Sorted line** (right of the filter bar, as on S-06): "Sorted: flagged first, then follow-up date" (the S-03 words; confirmed as built). **Caption** (visually hidden, also names the scroll region, §9.3): "All open claims, {count} claims, sorted flagged first then by follow-up date"; singular "All open claims, 1 claim, sorted flagged first then by follow-up date" (§9.8). {count} is the paginator total. No claimant, assignee or filter value goes in the caption. **Loading announcement:** "Loading all open claims" (confirmed). **Empty**, no filter active: "No open claims." (confirmed); with a filter active the shared "No claims match these filters." as on S-03. **Count strip items:** "Open {count}" first, from the server's `OpenCount` (never a sum made in the SPA), then one "{label} {count}" link per status in status order ("Lodged 3"), then the divider and "Unassigned Lodged: {count}". The counts cover the filtered set, as the summary does (OQ-UI-11). |
| Manager | Same list, read-only; rows open S-08 read-only. |
| Wide table | 11 columns fit 1280 px with compact density; at narrower widths the table scrolls horizontally inside its region with the claim-number column sticky (§9.6). |
| Error | Inline alert "Couldn't load the claims. [Check again]". Keeps the last good data greyed with its old "as of" if one exists. *(A-T9.11b, ux-ui-designer, 2026-12-16)* "Check again" as on S-03 (H54 QH54-05). *(H55, product-owner decision, 2026-12-16)* |

#### S-05b Exposure summary

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ All open claims          [ Claims | Exposure summary ]           As of 15 Dec 2026, 10:42 UTC [⟳ Refresh]│
│ Status [All ▾]  Market [All ▾]  Assignee [All ▾]  [Clear]     Totals are per currency. Currencies are     │
│                                                                never added together. IBNR not included.  │
│ Filtered: market IN                                                                                      │
├─ Counts ─────────────────────────────────────────┬─ Flags (open claims) ─────────────────────────────────┤
│ By status: Lodged 3 · In assessment 3 ·          │ Follow-up overdue 2 · Reply owed 1 · Pick-up overdue 2 │
│ Awaiting information 1 · Approved 3              │ Coverage alert 3 · No reserve set 1 ·                 │
│ Unassigned Lodged: 3 (no reserve; not in figures)│ No follow-up date 2 · Payment needs action 1          │
├──────────────────────────────────────────────────┴───────────────────────────────────────────────────────┤
│ Show  ( • ) Outstanding   ( ) Incurred                                                                    │
├─ AUD ──────────────────────────────────────────────────┬─ EUR ───────────────────────────────────────────┤
│              Indemnity (AUD)  Expense (AUD) Total (AUD) │               Indemnity (EUR) Expense (EUR) Total│
│ ▾ AU Motor      AUD 1,250.00     AUD 0.00  AUD 1,250.00 │ ▾ FR Property  EUR 10,000.00  EUR 0.00  EUR 10,…│
│ ▾ AU Property   AUD 8,000.00     AUD 0.00  AUD 8,000.00 │ ▾ IE Motor          EUR 0.00  EUR 0.00  EUR 0.00│
│ AUD total       AUD 9,250.00     AUD 0.00  AUD 9,250.00 │ EUR total      EUR 10,000.00  EUR 0.00  EUR 10,…│
├─ GBP ──────────────────────────────────────────────────┼─ INR ───────────────────────────────────────────┤
│ ▾ UK Motor      GBP 4,900.00   GBP 500.00  GBP 5,400.00 │ ▾ IN Motor  INR 1,20,000.00 INR 15,000.00 INR 1,…│
│ GBP total       GBP 4,900.00   GBP 500.00  GBP 5,400.00 │ INR total   INR 1,20,000.00 INR 15,000.00 INR 1,…│
├─ USD ── ▾ US Property  USD 0.00 · USD 0.00 · USD 0.00 ── USD total USD 0.00 ──────────────────────────────┤
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | Outstanding (or incurred, via the "Show" toggle) per **currency → market → line → cost type**, Indemnity and Expense in separate columns, a total per currency, no cross-currency total (FR-104, AC-54.1, AC-54.2). Counts by status and by flag; unassigned Lodged shown separately (FR-105, FR-106, AC-55.2). Closed claims excluded (AC-54.3). |
| Currency display | Every amount cell carries its ISO code (see OQ-UI-03 for a lighter alternative). Currency sections are ordered by currency code; markets inside a currency by market code (FR, IE under EUR). At 1280 px the sections sit in two columns (AUD │ EUR, GBP │ INR, then USD); narrower widths stack them in one column. |
| Filters | Same as S-05a; the page shows "Filtered: market IN" when a filter is active (OQ-UI-11). *(T9.10 follow-up, ux-ui-designer, 2026-12-17)* The filter bar shows on both sub-views, and every S-05b figure (counts, flags, unassigned Lodged, amounts) covers the filtered set (design.md, code audit T9.10, B-2). |
| Filtered label *(T9.10 follow-up, ux-ui-designer, 2026-12-17)* | Plain text on its own line under the filter bar, shown on S-05b only when at least one filter is active; with no filter there is no label (no "Filtered: none"). Format: "Filtered: {filters}", where {filters} lists the active filters in filter-bar order (status, market, assignee), each as "{name} {value}", joined with ", ". Parts: "status {status}" with the status label ("status Awaiting information"), "market {market}" with the market code ("market IN"), "assignee {name}" with the adjuster's name exactly as the filter list shows it. Example: "Filtered: status Lodged, market IN". It is not a live region (the filter control already reports the change) and is not repeated in any table caption. The joiner ", " is its own resource entry so a language can change it. |
| Columns and totals *(T9.10 follow-up, ux-ui-designer, 2026-12-17)* | One native table per currency. Column headings: "Market and line" (row headers), "Indemnity ({currency})", "Expense ({currency})", **"Total ({currency})"**, e.g. "Total (AUD)". Each line row: row header "{market} {line}" ("AU Motor"), then the line's Indemnity, Expense and Total for the chosen measure, all from the server (`ExposureLineDto`; the SPA adds nothing, HLD-6.7). Last row, the **currency total row**: row header "{currency} total" ("AUD total"), then the currency's Indemnity, Expense and Total from `CurrencyExposureDto`, in bold, separated by a top rule (not by weight alone). Caption (visually hidden): "{measure} per market and line, {currency}", e.g. "Outstanding per market and line, AUD"; no filter values. No row expander: the cost types are the columns. |
| Measure toggle *(T9.10 follow-up, ux-ui-designer, 2026-12-17)* | Visible label "Show" before a single-selection `mat-button-toggle-group` ("Outstanding", "Incurred"), one tab stop, arrow keys move the choice; the group is named by the "Show" label (`aria-labelledby`). Counts block: title "Counts", "By status:" then "{label} {count}" items, then "Unassigned Lodged: {count} (no reserve; not in figures)"; flags block title "Flags (open claims)". All confirmed as built. |
| Empty | "No open claims match these filters." *(T9.10 follow-up, ux-ui-designer, 2026-12-17)* Accurate now that the summary follows the filters. Shown when `OpenCount` is 0 and a filter is active; when no filter is active and `OpenCount` is 0 the text is "No open claims." (the S-05a text). The empty text replaces the counts, flags, measure toggle and currency tables; the title, sub-view toggle, filter bar, note, "Filtered:" label and "as of" stay. |
| Error | Inline alert "Couldn't load the exposure summary. [Check again]". Keeps the last good figures greyed with their old "as of" if they exist. *(A-T9.11b, ux-ui-designer, 2026-12-16)* "Check again" as on S-03 (H54 QH54-05). *(H55, product-owner decision, 2026-12-16)* |

### S-06 Closed claims

**Purpose:** review finished files; reach a closed claim to answer a complaint or reopen. **Stories:** US-11, US-12 (alternative path), US-24 (entry point), US-25.

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Closed claims                                            As of 15 Dec 2026, 10:42 UTC  [⟳ Refresh]       │
│ Market [All ▾]  [Clear]                                    Sorted: newest closed first                    │
├───────────────┬───────────────┬─────┬──────────┬────────────────────┬─────────────┬────────────────┬──────────────┬──────────────┤
│ Claim number  │ Claimant      │ Mkt │ Line     │ Outcome            │ Closed (UTC)│ Indemnity paid │ Expense paid │ Flags        │
├───────────────┼───────────────┼─────┼──────────┼────────────────────┼─────────────┼────────────────┼──────────────┼──────────────┤
│ UK-MOT-000101 │ Ben Ashcombe  │ UK  │ Motor    │ Settled            │ 14 Dec 2026 │  GBP 1,800.00  │  GBP 250.00  │              │
│ UK-PRP-000144 │ Tom Halvery   │ UK  │ Property │ Settled            │ 12 Dec 2026 │  GBP 9,200.00  │    GBP 0.00  │ [✉Reply owed]│
│ IE-MOT-000170 │ Aoife Brennick│ IE  │ Motor    │ Declined (Excluded)│ 10 Dec 2026 │      EUR 0.00  │  EUR 300.00  │              │
│ UK-MOT-000124 │ Jane Doe      │ UK  │ Motor    │ Duplicate          │ 09 Dec 2026 │      GBP 0.00  │    GBP 0.00  │              │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Claim number, claimant, market, line, **outcome** (Declined shows the decline reason label in brackets), closed date (column "Closed (UTC)"), **final Indemnity paid** and **Expense paid** (FR-10, AC-11.1). Flags column shows only "Reply owed" (the only flag that applies to closed claims). *(H55, product-owner decision, 2026-12-16)* |
| Order | Newest closed first (AC-11.4). |
| Filters | Market. (Status is always Closed; an outcome filter is not in scope.) |
| Empty | "No closed claims yet." |
| Caption | *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* "Closed claims, {count} claims, sorted newest closed first"; singular "Closed claims, 1 claim, sorted newest closed first" (§9.8). Confirmed as built. |
| Loading | *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* As S-03, with the announcement "Loading closed claims" (confirmed as built). |
| Paging | As S-03: fixed 25 rows per page, no selector. |
| Error | Inline alert "Couldn't load the claims. [Check again]". Keeps the last good data greyed with its old "as of" if one exists. *(A-T9.11b, ux-ui-designer, 2026-12-16)* "Check again" as on S-03 (H54 QH54-05). *(H55, product-owner decision, 2026-12-16)* |

### S-07 Find claim by number (top bar)

**Purpose:** answer a call or complaint about any claim, open or closed. **Stories:** US-12.

```text
 top bar:   Find claim [ US-PRP-999999          🔍 ]
```

| Aspect | Specification |
|---|---|
| Behaviour | *(H55, product-owner decision, 2026-12-16)* Exact match on the whole number, ignoring case and surrounding spaces (FR-11, AC-12.4). Found or not, Enter or the search button navigates to the claim page (`/claims/{trimmed value}`). Found → S-08 (read-only for the Manager, AC-12.2). Not found or partial → the claim page shows S-12 "No claim has the number {typed value, trimmed}." with "Back to the previous list" (AC-12.3, EC-44). No suggestions, no partial results, no autocomplete list (partial search is Later). |
| Accessibility | `role="search"` landmark; visible label "Find claim" to the left of the input in the top bar (§9.7), and the input's accessible name "Find claim by number" (it starts with the visible words); the placeholder "e.g. UK-MOT-000123" only shows the format. *(H55, product-owner decision, 2026-12-16)* There is no not-found strip and no live-region text in the top bar: the result is a page, and focus moves to its `h1` after navigation (§9.1), so the claim number or the S-12 message is announced. |
| Loading | Search icon becomes a small spinner; input stays editable. |

### S-08 Claim detail

**Purpose:** one place to review and work a claim. **Stories:** US-13…US-58 (see §12); every role.

#### S-08 frame: header, action bar, section tabs

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ (shell)                                                                                                  │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ ‹ Back to My open claims                                     Loaded 15 Dec 2026, 10:42 UTC [⟳ Reload]    │
│ UK-MOT-000123  [✓ Approved]   Motor · UK · GBP                                                            │
│ Assignee Adjuster A   Follow-up 20 Dec 2026   Age 10 days   Reopened 0   Claimant Jane Doe               │
│ Flags: [!Coverage alert]  [✉Reply owed]                                                                  │
│ ┃⚠ Excess GBP 500.00 not yet deducted. It comes off the next Indemnity payment or a retry.  (H51 only)   │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ [Set reserve] [Set follow-up date] [Request payment] [Close claim ▾]  ⋮ (Back to assessment)              │
│                              [+ Add file note] [✉ New message] [Log repairer reply] [📎 Attach document]  │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ ┌ refusal banner (only after a refused one-click action) ───────────────────────────────────────────────┐│
│ │ ✖ Updated by Adjuster B at 10:15 UTC. Review the changes and try again.        [Reload claim] [✕]    ││
│ └───────────────────────────────────────────────────────────────────────────────────────────────────────┘│
│  Summary   Financials   Payments (5)   Documents (3)   Messages (3) ✉   File notes (2)   Letters (1)  History │
│  ═══════                                                                                                 │
│  <section content>                                                                                       │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Element | Specification |
|---|---|
| Header | `h1` = claim number. Status chip (§8.1); for closed claims "Closed · Settled" and a closed banner. Line · market · currency. Assignee ("— Unassigned" on Lodged; the dash is dropped, see Empty values below), follow-up date ("—" if none, with hidden text, see Empty values below), claim age, reopen count, claimant name. Active flags as chips (FR-95, FR-47). *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* **Empty values:** an unassigned claim shows the word "Unassigned" (no leading dash, the same word as the list column), so a screen reader says "Assignee, Unassigned" and not "dash". No follow-up date shows "—" marked `aria-hidden="true"`, followed by the visually hidden text "None", so it is read as "Follow-up, None". Claim age uses "{days} days", singular "1 day" (§9.8). Stretch 4 advisory "Surveyor required (IN motor)" appears as an **outlined info chip labelled "Advisory"**, visually distinct from the seven flags and after them (FR-144, AC-69.6). "Loaded {time} UTC" + Reload (P8). |
| Excess warning (H51) | **When:** the claim view carries "excess not yet deducted" (remaining excess above zero while an Indemnity payment is waiting or Confirmed; DOM-91, AC-30.3, design LD-22). The UI shows the server's value and does not work it out itself. **Where:** a full-width strip in the header, directly under the Flags line and above the action bar, so it is visible on every section; shown to every role, the Manager included, and on closed claims while the condition holds. **Text:** "Excess {amount} not yet deducted. It comes off the next Indemnity payment or a retry." (amount in the claim currency, §8.4). **Treatment:** warning tone from §8.6.3 (container #FFDDB4, text #2C1600, 1.5 px #8A5100 border, 5 px #8A5100 bar on the start edge), a `warning` icon (`aria-hidden="true"`) plus a visually hidden "Warning:" before the text (*(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* confirmed as built: "Warning:" with its colon, then a space, then the sentence), so the meaning never rests on colour alone (§9.4). Plain text, no action button, no dismiss. **Not a flag:** no chip, not counted, not used for flagged-first ordering, not shown in list Flags columns or on the dashboard (DOM-36's seven flags are unchanged). **Announcements:** not a live region; when a command makes it appear (for example a payment marked Failed), the command's polite success message ends with the warning sentence. **Blocks nothing:** every action stays as in §3.2. It goes away when the excess is taken (a retry of the failed payment or the next Indemnity payment request); nothing is moved automatically. |
| Action bar | Built from the allowed actions (§3.2). Order: lifecycle actions, money actions, Close (menu of allowed outcomes), overflow ⋮ (Take over / Reopen / Back to assessment when they apply), then appends right-aligned. One-click actions: **Pick up**, **Information received**. All others open a dialog. *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* **Supersedes the ⋮ list in the previous sentence**, matching the rows "Non-assignee" and "Closed" and the D-06, D-07 and D-08 entry points in §5: **⋮ holds only Back to assessment…** (assignee, Approved). Take over… is a button in the non-assignee line only, and Reopen… a button in the closed banner only; neither appears in ⋮. When no ⋮ item is allowed, the ⋮ button is not rendered (rule 1 in §3.2). **Close claim** is a menu button (visible label "Close claim", with a ▾) that lists only the allowed outcomes; each opens D-05 with that outcome preselected. At 600–959 px other action-bar buttons may move into the same ⋮ (§9.6). **Accessible names** (confirmed as built): the action bar is `role="toolbar"` named "Claim actions"; the ⋮ icon button is named "More actions"; the Close menu button's name is its visible label "Close claim". |
| Appends | *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* The append buttons sit right-aligned on the second line of the action bar and show on every section: ~~"Add note"~~ "Add file note" *(code audit T9.18 item 4, ux-ui-designer, 2026-12-17: the label as built, `enum.claimAction.AddFileNote`; see §5 D-17)* (D-17), "New message" (D-15), "Log repairer reply" (D-16), "Attach document" (D-14), each only when its action is allowed (§3.2 rule 1); icons are `aria-hidden`, so the accessible name is the visible label. They replace the buttons and inline composers once drawn inside S-08d, S-08e and S-08f. Not shown to the Manager. |
| Non-assignee | Info line (rule 2 in §3.2) + `[Take over…]`, appends. *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* Shown when Take over is among the allowed actions and the claim has an assignee. |
| Manager | `View only` chip next to the status; no action bar; append buttons not shown (AC-04.1, AC-48.3). |
| Closed | Banner: "Closed · {Outcome} on {date}. Close reason: {text, or decline reason + explanation; omitted for Settled}. Final paid: Indemnity {amount} · Expense {amount}." Example (Settled, so no close-reason sentence): "Closed · Settled on 14 Dec 2026. Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00." Actions: `[Reopen…]` + appends (FR-22, FR-37, AC-05.4). *(H55, product-owner decision, 2026-12-16)* |
| Section tabs | `mat-tab-nav-bar` bound to the URL (`/claims/UK-MOT-000123/payments`) so Back, deep links and the history links work. Counts in labels; Messages tab shows "✉" + visually hidden "reply owed" when the flag is on. *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* The tab bar's `nav` is named "Claim sections" (§9.1; confirmed as built). |
| Back link | Returns to the list the user came from, with its filters. *(A-T9.11, ux-ui-designer, 2026-12-16)* Labels: "Back to My open claims", "Back to Unassigned (Lodged)", "Back to All open claims", "Back to Closed claims" (the list names of §2 and S-03 to S-06). When the page was not opened from one of these lists (deep link, reload, find by number), the link returns to the user's start list with that list's label. |
| Loading | Header skeleton + section skeleton; `aria-busy`. |
| Not found | S-12 "No claim has the number {n}." with a link back. |
| Error | "Couldn't load this claim. [Check again]". *(A-T9.11, ux-ui-designer, 2026-12-16)* The button label changes from "Try again" to "Check again" (the read-failure label, H54 QH54-05) *(H55, product-owner decision, 2026-12-16)*; the message is unchanged. A failure that carries a server message shows that message instead, with the same button. |

#### S-08a Summary section

```text
┌─ Claim and loss event ──────────────────┬─ Policy (reference only) ─────────────────┬─ Claimant ───────────────────────┐
│ What    Rear-end collision at junction  │ Policy  MOT-UK-778812                     │ Jane Doe                          │
│ Date of loss   3 Dec 2026               │ Line Motor · Market UK · Currency GBP     │ Phone  +44 7700 900123            │
│ Where   Leeds                           │ Cover   1 Jan 2026 – 31 Dec 2026          │ Email  jane.doe@example.test      │
│ Reported  5 Dec 2026, 09:14 UTC         │ Cancellation  1 Dec 2026                  │ Address 12 Elm Row, Leeds LS1 4XX │
│ Claim age 10 days                       │ Excess            GBP 500.00              │ Contact details can't be edited   │
│ Reopened  0 times                       │ Remaining excess  GBP 0.00                │ here.                             │
│                                         │ Sum insured       —                       ├─ Risk object (vehicle) ───────────┤
│ ┌ ⚠ Coverage alert ──────────────────┐  │ Policyholder  Jane Doe                    │ Registration  AB12 CDE            │
│ │ The date of loss, 3 Dec 2026, is   │  │ (shown as a separate role from the        │ Make and model  Ford Focus        │
│ │ outside the policy cover. Policy   │  │  claimant, even when the same person)     │                                   │
│ │ period: 1 Jan 2026 – 31 Dec 2026.  │  │                                           │                                   │
│ │ Policy cancelled on 1 Dec 2026.    │  │                                           │                                   │
│ │ Approved with override reason.     │  │                                           │                                   │
│ └────────────────────────────────────┘  │                                           │                                   │
├─ Money (GBP) ───────────────────────────┴───────────────────────────────────────────┴───────────────────────────────────┤
│              Reserve        Paid      Outstanding   Available to pay    Incurred                                         │
│ Indemnity  GBP 3,500.00  GBP 1,000.00  GBP 2,500.00   GBP 1,700.00   GBP 3,500.00                                        │
│ Expense      GBP 500.00      GBP 0.00    GBP 500.00     GBP 250.00     GBP 500.00                                        │
│ Total      GBP 4,000.00  GBP 1,000.00  GBP 3,000.00   GBP 1,950.00   GBP 4,000.00         [Open Financials ›]           │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | FR-18 in full: loss event, date of loss, reported date and time, age, reopen count; policy number, line, market, currency, cover period, cancellation date (if any), excess, remaining excess, sum insured (if any), policyholder (FR-45, AC-30.1, AC-30.2, AC-13.4); claimant with full contact details, read-only (FR-20, AC-14.1); risk object: registration, make, model (motor) or address (property) (FR-19, AC-13.2); money per cost type and total (AC-13.3). |
| Coverage alert | Shown with the relevant dates (DOM-22, AC-31.2); never blocks anything (AC-31.5). *(A-T9.11, ux-ui-designer, 2026-12-16)* Title "Coverage alert". One fixed sentence for every alert, the same whichever boundary was crossed, because the server decides that an alert applies and the page does not work out which boundary (P6): "The date of loss, {dateOfLoss}, is outside the policy cover. Policy period: {inceptionDate} – {expiryDate}." Followed by "Policy cancelled on {cancellationDate}." only when the policy has a cancellation date. Dates in the §8 date format ("3 Dec 2026"). Second line: *(H55, product-owner decision, 2026-12-16)* "Approving needs an override reason." while the alert is on and Approve is among the allowed actions, or "Approved with override reason." while the claim is Approved on a coverage override; never both. The reason itself stays in History. |
| Money block | Shared `MoneyTable` component (also used in S-08b). Paid is labelled "Paid (Confirmed)" in its tooltip and column description. "Available to pay" has a help icon: "Outstanding minus payments waiting to be sent". |
| Closed | Shows outcome, close reason and final paid per cost type at the top of the section (FR-22, AC-11.3). |
| Read-only | No edit control anywhere in this section (policy, claimant, risk object). |
| Counted text | *(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* Claim age "{days} days", singular "1 day"; Reopened "{count} times", singular "1 time" ("Reopened 0 times" uses the plural form in English) (§9.8). |

#### S-08b Financials section (per cost type)

```text
┌─ Balances (GBP) ─────────────────────────────────────────────────────────────────────────────────────────┐
│ (MoneyTable as in Summary)                                                     [Set reserve]             │
│ Policy excess GBP 500.00 · Remaining excess GBP 0.00 · Waiting to be sent: Indemnity GBP 800.00 (1) ·     │
│ Expense GBP 250.00 (1)                                                                                    │
│ Lowest reserve allowed (paid and waiting): Indemnity GBP 1,800.00 · Expense GBP 250.00                    │
├─ Reserve movements ──────────────────────────────────────────────────────────────────────────────────────┤
│ When (UTC)           │ Cost type │ Movement   │       Change │ Resulting total │ Reason                     │ By         │
│ 12 Dec 2026, 11:02   │ Indemnity │ Adjustment │ +GBP 500.00  │  GBP 3,500.00   │ Revised estimate from …    │ Adjuster A │
│ 06 Dec 2026, 15:40   │ Expense   │ Initial    │ +GBP 500.00  │    GBP 500.00   │ Surveyor instructed …      │ Adjuster A │
│ 05 Dec 2026, 10:20   │ Indemnity │ Initial    │ +GBP 3,000.00│  GBP 3,000.00   │ Repair estimate received … │ Adjuster A │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Excess not yet deducted (H51) | When the header shows the excess warning, "Remaining excess" here and in the S-08a policy panel is followed by "⚠ not yet deducted" in warning text colour #8A5100 (icon `aria-hidden`, the words carry the meaning). Example in the H51 variant (§4.0): "Policy excess GBP 500.00 · Remaining excess GBP 500.00 ⚠ not yet deducted · Waiting to be sent: …". |
| Data | Balances per cost type and total (FR-53); excess and remaining excess (FR-18); waiting payments per cost type; **reserve floor per cost type** shown up front so the adjuster sees the lowest allowed total before trying (FR-52; display of a server-derived figure, P4); reserve movements newest first, never editable (FR-49, AC-32.1, AC-32.2). Release movements show the close they belong to. *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* **Superseded: release movements carry no link to their close.** E13 does not name the close, and adding it would be scope. The Movement column reads "Release" (`enum.reserveMovementKind.Release`), which says what the movement is; the close itself, with every release it made, is the "Claim closed" entry in History (AC-56.2). *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Confirmed for the MVP by the product owner (U-2026-12-17-B): a release movement does not link to its close. Order: newest first as the server sends it (E13); the SPA adds no sort. |
| Reserve floor | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* One line under the balances, above the movements table, shown before any action and to every role (FR-52, P4): "Lowest reserve allowed (paid and waiting): Indemnity GBP 1,800.00 · Expense GBP 250.00". The words "paid and waiting" match D-09 ("Lowest allowed … (paid and waiting)") and the EC-14 refusal, so the adjuster reads the same reason in all three places; "floor" is not shown to users (it stays the spec and design term). Amounts in the §8.4 format, the server's figures (P4). Key `claim.sections.financials.floor` (changed English, see the T9.12 entry in §13). |
| Table copy | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* Confirmed as built: the section heading "Reserve movements"; the table caption (visually hidden) "Reserve movements, newest first"; column headers "When (UTC)", "Cost type", "Movement", "Change", "Resulting total", "Reason", "By"; while loading, the skeleton with the hidden text "Loading reserve movements"; on failure "Couldn't load the reserve movements. [Check again]" (the server's message instead when it sends one). |
| Actions | Set reserve (assignee, statuses per FR-51). *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* The button opens D-09 from the section (T9.16); the label is `enum.claimAction.SetReserve` "Set reserve". |
| ~~Highlight~~ Focus from History | ~~When reached from a history link, the matching movement row is highlighted and focused.~~ *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* ~~**Superseded:** history links open the Financials section only, with no row highlight; single-item deep links are not designed for the MVP (design.md, code audit T9.12, "Deep links"). Focus goes to the section heading as for any section change. The `--py-row-highlight` token (§8.6.3) is kept for a later scheme.~~ *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **"View movement" in History opens this section and moves focus to that movement's row, scrolled into view** (AC-15.2, AC-15.3, FR-21; design.md "History focus hint (AC-15.3)"). Focus moves once the movements have loaded; until then the skeleton shows as usual. The row looks focused only while it has focus (the focused-row style, §9.2). **No separate highlight** (user decision U-2026-12-17-B): no fill or mark that stays after focus moves on, no timed fade, no added text. If the movement is not in the list, or the list fails to load, no row is focused and focus stays where any section change puts it; a failure shows the usual "Couldn't load the reserve movements." alert, and no other message is added. Back, Forward and a reload never refocus the row. |
| Empty | "No reserve set yet." (+ "Set reserve" if allowed). *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* Worded: when E13 returns no movements, the movements area shows "No reserve set yet." followed, on its own line, by a **Set reserve** button (the same label and the same D-09 as the button beside the balances) only while Set reserve is among the allowed actions for this person; otherwise the sentence alone (Manager, non-assignee, Closed). Two buttons with the same name for the same action are allowed (WCAG 3.2.4 consistent identification). The balances, excess and floor lines above still show (as zeros). Key `claim.sections.financials.empty` unchanged. |

#### S-08c Payments section

```text
┌─ Payments ─────────────────────────────────────────────── [Request payment] [Open transfer page (2 waiting)]┐
│ #  │ Status        │ Cost type │ Payee                         │       Gross │   Excess │         Net │ Requested (UTC)    │ Confirmed (UTC)    │ Reference           │      │
│ 5  │ ◷ Requested   │ Expense · Surveyor │ Kestrel Surveys (Vendor) │ GBP 250.00  │ GBP 0.00 │ GBP 250.00  │ 14 Dec 2026, 16:00 │ —                  │ —                   │ ⋮    │
│    │   Retry of #2                                                                                                                              │
│ 4  │ ◷ Requested   │ Indemnity │ Northside Motors (Repairer)   │ GBP 800.00  │ GBP 0.00 │ GBP 800.00  │ 15 Dec 2026, 09:30 │ —                  │ —                   │ ⋮    │
│ 3  │ ✓ Confirmed   │ Indemnity │ Jane Doe (Claimant)           │ GBP 1,500.00│ GBP 500.00│ GBP 1,000.00│ 13 Dec 2026, 10:00 │ 13 Dec 2026, 10:05 │ SIM-UK-MOT-000123-3 │ ⋮    │
│ 2  │ ✖ Failed      │ Expense · Surveyor │ Kestrel Surveys (Vendor) │ GBP 250.00  │ GBP 0.00 │ GBP 250.00  │ 10 Dec 2026, 14:00 │ —                  │ —                   │ ⋮    │
│    │   Simulated rejection · Retried as #5                                                                                                      │
│ 1  │ ⊘ Cancelled   │ Expense · Surveyor │ Kestrel Surveys (Vendor) │ GBP 250.00  │ GBP 0.00 │ GBP 250.00  │ 09 Dec 2026, 12:00 │ —                  │ —                   │ ⋮    │
│    │   Cancel reason: Wrong invoice amount entered                                                                                               │
└────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Payment number on the claim (OQ-UI-14), status chip (§8.1), cost type (+ Expense label), payee and payee type, gross, excess applied, net (all with code), requested and confirmed date-times, reference (`SIM-…`; *(T3.08 B-4, ux-ui-designer, 2026-12-17)* format `SIM-{claimNumber}-{paymentNumber}`, up to about 21 characters, "SIM-UK-MOT-000123-3"; see "Reference" below), linked retry ("Retry of #2" / "Retried as #5") (FR-68, AC-41.1). A sub-row shows failure reason, cancel reason or (Stretch 2) "Awaiting approval", "Approved by Claims Manager on {date}", "Rejected by {Manager} on {date}: {reason}" (FR-141). |
| Reference | *(T3.08 B-4, ux-ui-designer, 2026-12-17)* The reference is shown in full and on one line wherever it appears (the Reference column, the "Reference: {reference}" line of the state history~~, and the row-menu note prefill~~ *(code audit T9.17a item 6: see the exception at the end of this row)*): it is never truncated, never ends in an ellipsis and never breaks inside, including at its hyphens (the reference sits in its own element with `white-space: nowrap`). The Reference column takes the width the longest reference needs. The column header is "Reference". When the table no longer fits its container (at 1280 px with compact density it may already be wider than the card), the table scrolls horizontally inside its labelled scroll region (§9.6); columns are never squeezed so that a reference wraps. In a line of text, such as the state-history line, the line may wrap before or after the reference, never inside it. The empty value is "—" as today. *(code audit T9.17a item 6, ux-ui-designer, 2026-12-17)* **Exception: the row-menu note prefill and the note it becomes.** The nowrap rule covers only text the SPA renders as markup. The prefill is the starting value of D-17's editable text field, and a text field cannot hold an element, so the rule does not apply there; it is the same exception as the D-19 recorded letter text. Instead: (1) the prefill puts the reference in whole, exactly as the payment has it, with no character added inside it (no space, line break, soft hyphen or zero-width space), so the field holds and copies the exact reference; (2) the field wraps its text like any text field, with no horizontal scroll, and a soft wrap after one of the reference's hyphens is accepted; (3) the saved note is user text: S-08f shows it exactly as recorded (wrapping, no markup added), and the SPA does not search notes for references to mark them up, because the user may have edited or removed the reference. Nothing is lost and the reference reads the same. |
| Payee and cost type | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* **Payee: "{name} ({payee type})"**, the payee type from `enum.payeeType` ("Jane Doe (Claimant)", "Northside Motors (Repairer)", "Kestrel Surveys (Vendor)"); key `claim.sections.payments.payeeWithType`. **No vendor-type abbreviation:** the earlier "(Vendor·Surv.)" is withdrawn, because `PaymentSummaryDto` carries no vendor type and an abbreviation would need a legend (WCAG 3.1.4). The kind of expense is in the cost type column instead: "{cost type} · {expense label}" for Expense ("Expense · Surveyor", "Expense · Legal", "Expense · Other"; key `claim.sections.payments.costTypeWithLabel`), the cost type alone for Indemnity. The vendor type (Surveyor, Assessor, Legal) is not shown on this table; if the product owner wants it, it is a `PaymentSummaryDto` field (scope, later gate). *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Confirmed for the MVP by the product owner (U-2026-12-17-B): the payee reads "{name} ({payee type})", with the Expense label in the cost type column, and no vendor-type abbreviation. |
| Table copy | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* Confirmed as built: caption (visually hidden) "Payments on this claim"; the "#" column header has the hidden full name "Payment number"; the last column's header is visually hidden and reads "Actions"; the row menu button's accessible name is "Actions for payment #{number}"; the state-history disclosure is named "State history of payment #{number}", with one line per state, oldest first: the first line "{state} · {person} · {date-time}", each later line "{from} → {to} · {person} · {date-time}", then "Reason: {reason}" and "Reference: {reference}" where the state has them; sub-rows "Retry of #{number}", "Retried as #{number}", "Cancel reason: {reason}", failure reason "Simulated rejection"; loading text (hidden) "Loading payment details"; failure "Couldn't load the payment details. [Check again]". Order: payment number, highest first, as the server sends it (E14). |
| Row menu ⋮ (assignee only) | Requested / awaiting approval / Approved (Stretch 2): **Cancel payment…** (D-12). Failed without a linked retry: **Retry…** (D-10 in retry mode). Confirmed: **Record as made in error…** (opens D-17 Add file note pre-filled "payment ~~SIM-000123~~ SIM-UK-MOT-000123-3 recorded in error; finance to recover" *(T3.08 B-4, ux-ui-designer, 2026-12-17)*, US-42; *(code audit T9.17a item 6, ux-ui-designer, 2026-12-17)* the prefill is an editable field value, so the nowrap rule does not apply inside it; see the exception under "Reference"). Every state: **View history** ~~(filters the History section to this payment)~~. No edit, no delete (AC-41.2). *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* **Superseded for the MVP: "View history" opens the History section unfiltered** (Show "All", order newest first), with focus on the History heading. A filter to one payment is not designed: E12 is keyset-paged and has no entity parameter, so a client-side filter could miss the payment's older entries, and a server filter is a new E12 parameter (scope). ~~Whether a per-payment filter is wanted is a later product-owner question (OQ-UI-21).~~ *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* The product owner accepted the unfiltered History for the MVP (U-2026-12-17-B; OQ-UI-21 resolved). "View history" carries no row focus: it opens History at the top, with focus on the History heading. The item stays in the row menu for every state. |
| Send | Not on this table: sending happens on S-09 (FR-63). The header button shows the number of waiting payments. |
| Manager | Table visible; no row menu, no buttons (AC-38.4). Stretch 2: payments awaiting approval show `[Approve]` `[Reject…]` for the Manager only. |
| Empty | "No payments on this claim." |
| Focus from History | *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **"View payment" in History opens this section and moves focus to that payment's main row, scrolled into view** (AC-15.3). The row is **not** expanded: its state history stays closed, and the sub-row ("Retry of #2", cancel reason, failure reason) is not focused. The row looks focused only while it has focus (§9.2); no highlight, no added text. From the focused row, Tab moves to the row's own controls (the state-history disclosure, then ⋮ when the person has it). Focus moves as soon as the payments list from the claim summary has loaded, even if the payment details read fails; that failure shows its usual "Couldn't load the payment details." alert, and the row is still focused. A payment not in the list focuses nothing, as in S-08b. |

#### S-08d Documents section

```text
┌─ Documents ─────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Type              │ Name                         │ Size     │ Added by    │ Added (UTC)        │            │
│ Repair Estimate   │ estimate-northside-v2.pdf    │ 2.0 MB   │ Adjuster B  │ 14 Dec 2026, 15:02 │ [Download] │
│ Repair Estimate   │ estimate-northside.pdf       │ 1.8 MB   │ Adjuster A  │ 08 Dec 2026, 11:00 │ [Download] │
│ Photo             │ rear-bumper.jpg              │ 3.4 MB   │ Adjuster B  │ 06 Dec 2026, 09:30 │ [Download] │
└─────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | Type, original name, size, who added it, when, and whether it came with a message (FR-73, AC-43.1). Replacements are listed as separate documents (AC-45.2). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* **No "Via" column** (message or upload): FR-73 and AC-43.1 list type, name, size, who and when only, and the document data carries no origin. A document that came with a message is still reachable from that message in S-08e. Newest first. |
| Columns and size | *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* Column headers "Type", "Name", "Size", "Added by", "Added (UTC)", and a last column for the button whose header is visually hidden and reads "Actions". Size: "{megabytes} MB" with one decimal at 1 MB and above, otherwise "{kilobytes} KB" rounded up (at least 1 KB); binary units (1 MB = 1,048,576 bytes), the same as the D-14 file row, so a file at the limit shows "10.0 MB". |
| Actions | Attach document (any adjuster, any status incl. Closed) → D-14. Open: opens in a new browser tab (PDF/images) or downloads (AC-45.3); the link text includes the file name for screen readers ("Open estimate-northside.pdf"). No delete or replace (AC-45.1). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* **Superseded:** documents are **downloaded only**, never opened in a new tab or shown inside the app (SEC-08, LD-20); the download meets AC-45.3. The button reads **"Download"**, with the accessible name "Download {name}" ("Download estimate-northside.pdf"), so the label says what happens (WCAG 2.4.4). If the download fails: inline alert "Couldn't download the document. [Check again]" above the table (the server's message instead when it sends one); Check again repeats the download. The same button and alert apply to attachments in S-08e. **Attach document is not in this section:** it is the "Attach document" button among the appends in the claim header (S-08 frame), which opens D-14. |
| Manager | Can open documents; no attach button (FR-78). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* Can download documents. |
| Error | *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* "Couldn't load the documents. [Check again]" (confirmed as built), with the server's message instead when it sends one, as on S-08. |
| Empty | "No documents yet." |
| Focus from History | *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **"View document" in History opens this section and moves focus to that document's row, scrolled into view** (AC-15.3). The row looks focused only while it has focus (§9.2); no highlight, no added text. From the focused row, Tab moves to its Download button. A document not in the list, or a failed load, focuses nothing, as in S-08b. A document that came with a message is still reached through "View document" (its own row here), not through the message. |

#### S-08e Repairer messages section

```text
┌─ Repairer messages ──────────────────────────────────────────────────────────────────────────────────┐
│ Threads                     │ Northside Motors (Motor repairer, UK)                    [!Reply owed] │
│ ▸ Northside Motors  ✉ owed  │ ─────────────────────────────────────────────────────────────────────  │
│ ▸ Harbour Glass             │  → Outbound · Adjuster A · 12 Dec 2026, 09:10 UTC · Sent (simulated)   │
│                             │    Please confirm the parts delivery date.                             │
│                             │  ← Inbound from Northside Motors · logged by Adjuster B ·              │
│                             │    14 Dec 2026, 15:02 UTC                                              │
│                             │    Parts arrive Friday.            📎 estimate-northside-v2.pdf         │
└──────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Layout | Thread list (one per claim × repairer) on the left; the selected thread on the right in time order (oldest at top, composer at the bottom) (FR-82, AC-47.2). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* There is no composer in the section (see Composer); the thread list is a `nav` named "Threads", with the visible heading "Threads" (confirmed as built). The thread heading is "{name} ({type}, {market})" ("Northside Motors (Motor repairer, UK)"). Threads whose latest message is inbound show "✉ reply owed" text. |
| Message | Direction (arrow + word "Outbound"/"Inbound"), author or "logged by", date-time UTC, text, attachments; outbound shows "Sent (simulated)" (FR-80, AC-46.3, AC-47.1). No edit or delete (AC-46.6). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* Line formats (confirmed as built): outbound "{direction} · {author} · {dateTime} · {status}" ("Outbound · Adjuster A · 12 Dec 2026, 09:10 UTC · Sent (simulated)"); inbound "{direction} from {repairer} · logged by {author} · {dateTime}" ("Inbound from Northside Motors · logged by Adjuster B · 14 Dec 2026, 15:02 UTC"). The arrow is `aria-hidden`; the word carries the direction. Attachments download as in S-08d. |
| Composer | *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* **Superseded: no inline composer and no section buttons.** "New message" (D-15) and "Log repairer reply" (D-16) are append buttons in the claim header (S-08 frame), available on every section; to reply in a thread, the adjuster chooses that repairer in D-15. The privacy reminder (FR-83, AC-46.2) and the "n / 4000" counter live in D-15 and D-16. Previous text, kept for reference: Inline reply composer for the selected thread; "New message" (D-15) to start a thread with another repairer of the claim's market; "Log repairer reply" (D-16). The privacy reminder is always shown above the composer (FR-83, AC-46.2). Character counter "n / 4000" (polite live region announced at 3800+). |
| Stretch 3 | "New message" offers recipient "Claimant (email, simulated)"; claimant emails appear as their own "Claimant emails" thread and never show "reply owed" (FR-142, FR-143). |
| Manager | Reads threads; no composer, no buttons. |
| Empty | "No repairer messages yet. [New message]". *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* Now "No repairer messages yet." without the button (confirmed as built); New message is in the header. |
| Error | *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* "Couldn't load the messages. [Check again]" (confirmed as built). |
| Focus from History | *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **"View message" in History opens this section, selects the thread that holds the message (exactly as choosing it in the Threads list), and moves focus to that message in the thread, scrolled into view** (AC-15.3). The thread list shows that thread as selected, as after a click. The message looks focused only while it has focus (§9.2); no highlight, no added text. From the focused message, Tab moves to its first attachment's Download button, if it has one. A message not in the list, or a failed load, focuses nothing and leaves the default thread selected, as in S-08b. A link to a message that is in no repairer thread (for example a Stretch 3 claimant email) focuses nothing. |

#### S-08f File notes section

```text
┌─ File notes (internal) ──────────────────────────────────────────────────────────┐
│ Adjuster A · 14 Dec 2026, 16:20 UTC                                              │
│ Called repairer, parts delayed.                                                  │
│ Adjuster B · 10 Dec 2026, 09:05 UTC                                              │
│ Asked Kestrel Surveys to resend their invoice after the first one was cancelled. │
└──────────────────────────────────────────────────────────────────────────────────┘
```

Newest first; author, date-time, text; no edit or delete (FR-84, AC-48.1, AC-48.2). Inline composer (1–4000 characters, AC-48.4) for any adjuster in any status; hidden for the Manager (AC-48.3). Header label "internal" reminds that notes never go to the customer (DOM-77). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* **Superseded: no inline composer.** ~~"Add note"~~ "Add file note" *(code audit T9.18 item 4)* is an append button in the claim header (S-08 frame) that opens D-17 (1–4000 characters, AC-48.4); not shown to the Manager (AC-48.3). Each note's byline is "{author} · {dateTime}" ("Adjuster A · 14 Dec 2026, 16:20 UTC"). Empty: "No file notes yet." Error: "Couldn't load the file notes. [Check again]" (both confirmed as built).

#### S-08g Letters section

```text
┌─ Letters (simulated email) ──────────────────────────────────────────────────────────────────────────────┐
│ Event              │ Recipient                     │ Subject                           │ Sent (UTC)         │ Status            │        │
│ Payment confirmed  │ Jane Doe (Claimant)           │ Payment advice UK-MOT-000123      │ 13 Dec 2026, 10:05 │ Sent (simulated)  │ [View] │
│ (The Approved letter of 11 Dec failed, so it is not listed; History shows "Letter not produced".)        │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

Lists every letter with event, recipient, channel "Email (simulated)", subject, date-time, status "Sent (simulated)"; **View** opens D-19 read-only (FR-87, AC-49.11). No resend, edit or delete. A failed letter is not listed here; it appears in History as "Letter not produced" (FR-93). Event labels are sentence case ("Payment confirmed") (E-T9.01a-2, ux-ui-designer, 2026-12-16). *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* Confirmed as built: newest first; columns "Event", "Recipient", "Subject", "Sent (UTC)", "Status" and a last column with the visually hidden header "Actions"; no channel column (the title "Letters (simulated email)" carries the channel; D-19 shows it); recipient "{name} ({recipientType})" ("Jane Doe (Claimant)"); the View button's accessible name is "View {subject}" ("View Payment advice UK-MOT-000123"). Empty: "No letters yet." Error: "Couldn't load the letters. [Check again]".

#### S-08h History section (timeline)

```text
┌─ History ──────────────────────────────────────── Show [All ▾]  Order [Newest first ▾] ────────────────┐
│ ● 15 Dec 2026, 09:30 UTC · Adjuster A                                                                  │
│   Payment requested · Payment #4 · Cost type Indemnity · Payee type Repairer ·       [View payment]    │
│   Gross GBP 800.00 · Excess GBP 0.00 · Net GBP 800.00                                                  │
│ ● 14 Dec 2026, 16:00 UTC · Adjuster A                                                                  │
│   Payment requested · Payment #5 · Cost type Expense · Payee type Vendor ·           [View payment]    │
│   Gross GBP 250.00 · Excess GBP 0.00 · Net GBP 250.00 · Retry of #2                                    │
│ ● 13 Dec 2026, 10:05 UTC · Adjuster A                                                                  │
│   Payment sent · Payment #3 · Payment status Requested → Confirmed ·  [View payment] [View letter]     │
│   Reference SIM-UK-MOT-000123-3 · Net GBP 1,000.00                                                     │
│ ● 12 Dec 2026, 11:02 UTC · Adjuster A                                                                  │
│   Reserve set · Cost type Indemnity · Movement Adjustment ·                          [View movement]   │
│   Total GBP 3,000.00 → GBP 3,500.00 · Change +GBP 500.00                                               │
│   Reason: "Revised estimate from repairer"                                                             │
│ ⚠ 11 Dec 2026, 14:22 UTC · System                                                                      │
│   Letter not produced · Linked to Claim approved · Recipient Claimant                 [View entry]     │
│ ● 11 Dec 2026, 14:22 UTC · Adjuster A                                                                  │
│   Claim approved · Status In assessment → Approved · Coverage alert Yes                                │
│   Coverage override reason: "Policyholder paid renewal on time; bank delay"                            │
│ … (14 Dec message and note, 10 Dec payment #2 failed, 09 Dec payment #1 cancelled, 05 Dec picked up …) │
│                                                                                     [Show older]       │
└────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Entry | Icon by kind (status, reserve, payment, assignment, follow-up, note, message, document, letter, letter failure, duplicate link), what happened, person, date-time UTC, before → after summary, reason where the rule requires one, and links to the item involved (FR-21, FR-108, AC-15.1…15.3). Take over shows "Assignee Adjuster A → Adjuster B" + reason (AC-29.1). Close entries show every release in the same entry (AC-56.2). Original claim shows "claim UK-MOT-000124 closed as duplicate of this claim" (AC-22.2). Stretch 2 approval entries show approver, time, threshold in force and amount (AC-66.6, AC-66.12). |
| Entry copy | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* Worded; confirmed as built (E-T9.01a-2 pattern). The wireframe above shows the formats; which parts an entry has, and their order, come from the server summary (design.md LLD-2.10), so the wireframe is illustrative. **Line 1 (meta):** "{date-time} · {person}" ("13 Dec 2026, 10:05 UTC · Adjuster A"), with **"System"** when there is no person. **Line 2:** the event name (`enum.auditEventType`, sentence case: "Payment sent", "Reserve set", "Letter not produced") followed by its parts, each separated by " · " (CSS punctuation, not wording). **Parts:** a change "{field} {before} → {after}" ("Total GBP 3,000.00 → GBP 3,500.00"); a value that was set from nothing "{field} {after}" ("Follow-up date 20 Dec 2026"); a value that was removed "{field} {before} → cleared" ("Follow-up date 20 Dec 2026 → cleared"); a fact "{field} {value}" ("Payment #3", "Cost type Indemnity", ~~"Reference SIM-000123"~~ "Reference SIM-UK-MOT-000123-3" *(T3.08 B-4, ux-ui-designer, 2026-12-17)*, "Coverage alert Yes"). *(T3.08 B-4, ux-ui-designer, 2026-12-17)* A reference value is never broken inside or truncated; the entry line may wrap before it (as S-08c "Reference"). Field names are the `claim.sections.history.field.*` labels; values use the enum labels, the §8.4 money format (the reserve change signed, "+GBP 500.00" / "−GBP 500.00"; a release on close unsigned), the §8.5 date format, "Yes"/"No", "#{number}" for payment numbers, "{megabytes} MB" for a size, and a count for attachments ("Attachments 2"). A claim number part (Duplicate of / Duplicate claim) is a link to that claim. Close entries list each release as "Release {n} cost type …" and "Release {n} amount …", n from 1. **Line 3 (reason, when the event has one):** `Reason: "{reason}"`; on Approved with a coverage override `Coverage override reason: "{reason}"` instead. Stretch 2 tokens are not in the MVP and show raw until their task adds them (LLD-2.10). |
| Links | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* Each link opens the **section** that holds the item~~, never a single item (design.md, code audit T9.12, "Deep links")~~: **"View payment"** → Payments, **"View movement"** → Financials, **"View note"** → File notes, **"View message"** → Repairer messages, **"View document"** → Documents, **"View claim"** → that claim's page, shown only when the link names another claim (DuplicateRecorded). ~~Focus goes to the opened section's heading.~~ *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **"View payment", "View movement", "View message" and "View document" move focus to that exact row in the opened section, scrolled into view** (AC-15.3, user decision U-2026-12-17-A; S-08b, S-08c, S-08d, S-08e "Focus from History"; design.md "History focus hint (AC-15.3)"). The URL stays the section's URL. If the row cannot be found or the section fails to load, focus stays where any section change puts it. **"View note"** and **"View claim"** keep their section-level and claim-level arrival, with focus as for any section change or page change (AC-15.3 and FR-21 do not name file notes). The link texts are unchanged. **"View entry"** (NotificationFailed, which names the entry it belongs to): shown only when that entry is among the loaded entries the current Show filter displays (a button that does nothing is not allowed); it moves focus to that entry and scrolls it into view, without changing the filter or the order. **"View letter"** / **"View letters"** (T9.12b, from E19 `TriggerAuditEventId`): "View letter" when exactly one letter belongs to the entry, and it opens D-19 for that letter (focus returns to the button when D-19 closes); "View letters" when two or more belong to it (one per recipient), and it opens the Letters section. No letter link when none belongs to it. The link text never names the recipient, and History adds no recipient name anywhere (FR-112); D-19 and the Letters section show it, as they already do. If the letters read (E19) fails, the letter links are left out without a second alert and History still shows. Several links on one entry sit side by side in the order item link, then letter link, then "View entry"; each is a separate tab stop. In the context of its entry each link names its purpose (WCAG 2.4.4). |
| As of | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* **Removed:** History shows no "As of" time (the wireframe no longer has it). FR-17 asks for it on the lists, E12 returns no server time, and the SPA must not make one up. The claim page's "Loaded {time} UTC" (S-08 header) still says how current the page is; History reloads after every command (§10.2). No requirement is raised. *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Confirmed for the MVP by the product owner (U-2026-12-17-B). |
| Filter | "Show": All, Status and assignment, Money (reserves and payments), Communication (messages, letters, notes, documents). Default All. *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* **Groups (confirmed as built):** *Status and assignment*: PickedUp, InformationRequested, InformationReceived, Approved, BackToAssessment, Closed, Reopened, TakenOver, FollowUpDateSet, **DuplicateRecorded**. *Money (reserves and payments)*: ReserveSet, PaymentRequested, PaymentSent, PaymentFailed, PaymentCancelled. *Communication (messages, letters, notes, documents)*: FileNoteAdded, RepairerMessageSent, RepairerReplyLogged, DocumentAttached, **NotificationFailed** (a letter that was not produced is a letter event). The filter applies to the **loaded** entries only (E12 has no type parameter). When the loaded entries hold none of the chosen kind: "No entries of this kind among those loaded." and the Show older / Show newer button stays available, so older entries of that kind can still be loaded. Changing Show keeps the order and the loaded entries; focus stays on the Show control. |
| States | *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* Confirmed as built: loading skeleton with the hidden text "Loading history" (also while the next page loads, beside the paging button); no entries at all: "No history entries."; failure: "Couldn't load the history. [Check again]" (the server's message instead when it sends one); Check again re-reads the same page. |
| Order | Default newest first with a toggle (OQ-UI-06). History is paged server-side; the paging button at the end of the list follows the order: **"Show older"** when newest first, **"Show newer"** when oldest first. Switching the order reloads the history from the start of the new order (first page, the current Show filter kept); entries already loaded are dropped and nothing from the old order is carried over (SAR-4-02). While the first page reloads, the list shows its skeleton with `aria-busy`, and focus stays on the Order control. When there is nothing more to load, the button is not shown. |
| Personal data | Summaries contain no personal data (FR-112); the UI adds none. *(T9.12 follow-up, ux-ui-designer, 2026-12-17)* This covers the letter links: no recipient name, only the recipient type the summary already holds ("Recipient Claimant"). Staff names (person, assignee) and repairer business names are not personal data of the customer and show as the summary resolves them. |
| No edit | No edit or delete on any entry (AC-56.4). |

### S-09 Simulated transfer page

**Purpose:** send waiting payments or simulate a bank rejection, honestly labelled as simulated. **Stories:** US-38, US-39, US-37, US-63, US-67 (Stretch 2).

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ ‹ Back to UK-MOT-000123 · Payments                                                                        │
│ Simulated transfer · UK-MOT-000123                                    Loaded 15 Dec 2026, 10:42 UTC [⟳]   │
│ ┌──────────────────────────────────────────────────────────────────────────────────────────────────────┐ │
│ │ ⓘ SIMULATED — no real money moves. Payee accounts are fictional and masked. No bank details are      │ │
│ │   collected.                                                                                         │ │
│ └──────────────────────────────────────────────────────────────────────────────────────────────────────┘ │
│ ┌─ Payment #4 · Indemnity · ◷ Requested ───────────┐ ┌─ Payment #5 · Expense · Surveyor · ◷ Requested ─┐ │
│ │ Payee          Northside Motors (Repairer)       │ │ Payee          Kestrel Surveys (Vendor)         │ │
│ │ Account        ****1234, synthetic               │ │ Account        ****8841, synthetic              │ │
│ │ Gross          GBP 800.00                        │ │ Gross          GBP 250.00                       │ │
│ │ Excess applied GBP 0.00                          │ │ Excess applied GBP 0.00                         │ │
│ │ Net to pay     GBP 800.00                        │ │ Net to pay     GBP 250.00                       │ │
│ │ Requested 15 Dec 2026, 09:30 UTC                 │ │ Retry of payment #2                             │ │
│ │                                 [ Send payment ] │ │                                [ Send payment ] │ │
│ │ ┄┄ DEMO CONTROL ┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄│ │ ┄┄ DEMO CONTROL ┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄│ │
│ │               [ Simulate bank rejection (demo) ] │ │              [ Simulate bank rejection (demo) ] │ │
│ └──────────────────────────────────────────────────┘ └─────────────────────────────────────────────────┘ │
│ After send:  ✓ Confirmed · SIM-UK-MOT-000123-4 · 15 Dec 2026, 10:44 UTC · payment advice recorded         │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | Every `Requested` payment (Stretch 2: also Approved/Authorised; awaiting approval shown but not sendable) with gross, excess applied, net, currency, masked fictional payee label, requested time, retry link (FR-63, AC-38.1, DOM-92). *(T9.17 pre-start ruling, ux-ui-designer, 2026-12-17)* Source: E11 `ClaimSummaryDto.Payments` (`PaymentSummaryDto`, through `ClaimStore.waitingPayments`); S-09 has no endpoint of its own. |
| Payee and cost type | *(T9.17 pre-start ruling, ux-ui-designer, 2026-12-17)* Same formats as S-08c. **Payee: "{name} ({payee type})"** from `payeeName` and `enum.payeeType` ("Northside Motors (Repairer)", "Kestrel Surveys (Vendor)"), key `claim.sections.payments.payeeWithType`. **Card title: "Payment #{n} · {cost type}"**, and for Expense "Payment #{n} · {cost type} · {expense label}" ("Payment #5 · Expense · Surveyor"), key `claim.sections.payments.costTypeWithLabel`, then the status chip. No vendor type and no abbreviation: `PaymentSummaryDto` has no vendor type. The account line is the server's `payeeMaskedLabel` as sent. The "Requested" line shows the time only: `PaymentSummaryDto` does not say who requested the payment. |
| Send payment | Opens D-11 (confirm: payee, masked label, net amount). On success the card turns into a confirmed summary with the `SIM-` reference and confirmed time, and the claim's figures refresh (AC-38.2, AC-58.1). *(T3.08 B-4, ux-ui-designer, 2026-12-17)* The summary line ("Confirmed · {reference} · {dateTime} · payment advice recorded", `transfer.card.confirmedWithAdvice`) is longer than a half-width card with the reference "SIM-UK-MOT-000123-4" (up to about 21 characters), so it wraps. It wraps only at the spaces around " · ", never inside the reference (the reference sits in its own element with `white-space: nowrap`) and never inside the date-time. Nothing is truncated and the card does not scroll horizontally. At 600–959 px the cards stack in one column (§9.6), and at 320 px the reference (about 170 px) still fits a line on its own. The Send button is not offered again for that payment. |
| Simulate bank rejection | Secondary, outlined button inside a dashed "DEMO CONTROL" strip, label ends with "(demo)" (FR-65, AC-39.1). Opens D-13. On success the card shows "✖ Failed · Simulated rejection" and a **Retry…** button (opens D-10 in retry mode). |
| In flight / unknown | While sending: button "Sending…" with spinner, both buttons disabled. If the response is lost: "Outcome not known yet. [Check status]" (repeats the same instruction; never creates a new one) (FR-62, AC-37.3). |
| Stretch 2 | Awaiting approval card: chip "⧗ Awaiting approval", text "This payment is awaiting approval by the Claims Manager. It can be sent once approved.", no Send, no bank-rejection control, Cancel available (AC-67.1). Approved card: chip "✓ Approved by Claims Manager", Send available (AC-67.2). |
| Access | Assignee only; others (incl. the Manager) never see the route's controls; a direct visit shows the payments read-only with "Only {assignee} can send payments on this claim." |
| Empty | "No payments are waiting to be sent." + back link. |
| Closed claim | Not reachable; if visited, shows "This claim is closed. Reopen it first." (FR-69). |

### S-10 Manager dashboard (Stretch 1)

Specified with alternative layouts in §7. Common rules: Manager only (not in adjuster navigation; direct visit by an adjuster shows S-12 "This page is for the Claims Manager." (AC-65.3)); no claim actions (AC-65.4); filters market, line, adjuster, period (reported date), default all + current month (AC-65.1); "As of" time.

### S-11 Payments awaiting approval (Stretch 2, Manager only)

**Purpose:** the Manager's queue of large payments. **Stories:** US-66.

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Awaiting approval (2)                                    As of 15 Dec 2026, 10:42 UTC  [⟳ Refresh]       │
│ Payments at or above the threshold for their currency, on their own or with the claim's paid and         │
│ committed total. Oldest request first.                                                                    │
├───────────────┬──────────┬───────────┬──────────────────────────┬──────────────┬───────────────┬─────────────────────┬──────────────┬──────────────┬───────────────────┤
│ Claim number  │ Assignee │ Cost type │ Payee                    │          Net │ Threshold     │ Why approval needed │ Requested    │ Requested by │                   │
├───────────────┼──────────┼───────────┼──────────────────────────┼──────────────┼───────────────┼─────────────────────┼──────────────┼──────────────┼───────────────────┤
│ UK-MOT-000188 │ Adj. A   │ Indemnity │ Northside Motors (Rep.)  │ GBP 6,000.00 │ GBP 5,000.00  │ Payment amount      │ 14 Dec 10:00 │ Adjuster A   │ [Approve][Reject…]│
│ UK-PRP-000190 │ Adj. B   │ Indemnity │ Mark Penrose (Claimant)  │ GBP 2,000.00 │ GBP 5,000.00  │ Claim total GBP     │ 15 Dec 08:12 │ Adjuster B   │ [Approve][Reject…]│
│               │          │           │                          │              │               │ 5,000.00 incl. this │              │              │                   │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | Claim, assignee, cost type, payee, gross/excess/net (net shown; gross and excess in an expandable row), threshold in force, which check triggered (payment amount or claim paid + committed total), requested time (UTC) and a **Requested by** column (the person who requested the payment; it can differ from today's assignee after a take over). Sample: UK-MOT-000188 gross GBP 6,500.00, excess applied GBP 500.00, net GBP 6,000.00. |
| Actions | Approve → D-20 (confirmation); Reject… → D-21 (reason 10–1000). The claim number opens S-08 read-only, where the same buttons appear on the payment row. |
| Refusals | In place as §3.3 (e.g. "This payment is not awaiting approval." if the assignee cancelled it meanwhile, AC-66.10). |
| Empty | "No payments are awaiting approval." |

### S-12 System pages

| Page | Text | Action |
|---|---|---|
| Claim not found | "No claim has the number {n}." | Back to the previous list |
| Page not for this role | "This page is for the Claims Manager." / "This page is for adjusters." (shown after a guard redirect) | Go to my start page |
| Page not for this role (opened directly) | "This page is not available for your role." *(code audit T9.06, ux-ui-designer, 2026-12-16)* The role-specific texts above stay for guard redirects. | Go to my start page |
| Unknown address | "There is no page at this address." Page title "Page not found". *(code audit T9.06, ux-ui-designer, 2026-12-16)* | Go to my start page |
| Session ended | "Your session has ended. Sign in again." | S-01 form |
| Unexpected error | Snackbar: "Something went wrong. Nothing was changed by this page. Reference: {traceId}" | Close (no Try again; no duration, stays until closed) |

*(R1-9, ux-ui-designer, 2026-12-16)* The "Unexpected error" snackbar appears only for a request with no in-place display. It has one action, **Close**, and no "Try again" (a global handler has no request it can safely repeat). It has no duration and stays until the user closes it, so it is not time-limited (WCAG 2.2.1); the M-06 5 s timing applies to success snackbars only. It does not take focus (focus stays where the user is); its Close button is a real button reached in the normal Tab order and operated with Enter or Space, with the 2 px focus outline of §9.2. Its text is announced once by the snackbar's live region with politeness `assertive`, because it reports a failure; the reference is part of the announced text. Inside a dialog or a section the same failure is shown **in place** instead and never also as a snackbar: the dialog's unknown-outcome state, or the refusal alert (§3.3), with "Reference: {traceId}" (the reference line is left out when the response carried no trace id). *(R1-14, ux-ui-designer, 2026-12-16)* On a read, the same failure (and a 429 or 504) is shown in place with **Check again**. On a command whose outcome is unknown, the dialog shows "Outcome not known yet." with **Check status** (§3.3) and "Reference: {traceId}" when available; the request-timeout text is not shown there.

---

## 5. Dialog specifications

All dialogs are `MatDialog`, width 560 px (720 px for D-05, D-10), `role="dialog"` with `aria-labelledby` (title) and `aria-describedby` (lead text). Focus starts on the first field (or on the primary button for pure confirmations); Escape and "Cancel" close without any change (except while a command is in flight); focus returns to the trigger, or to the claim `h1` if the trigger has gone. Every reason field: `mat-form-field` textarea, counter "n / 1000", hint "10–1000 characters", error "Give a reason of 10–1000 characters." (FR-39, EC-29). Every refusal: top-of-dialog alert (§3.3). Dialog titles use the action verb and the claim number ("Approve UK-MOT-000123"). *(T9.14 follow-up, ux-ui-designer, 2026-12-17)* The title pattern is "{Action} {claimNumber}", with the action as it reads on the trigger button, without the "…": "Ask for information {claimNumber}", "Approve {claimNumber}", "Back to assessment {claimNumber}", "Set follow-up date {claimNumber}" (confirmed as built). While a command is in flight the primary button reads "Saving…" (M-07).

| ID | Dialog | Opened from | Fields | Confirmation content | Stories |
|---|---|---|---|---|---|
| D-01 | Pick up (one click, no dialog) | S-08 action bar on unassigned Lodged | — | — (no reason, AC-27.2). Success snackbar "You picked up UK-MOT-000150. It is now In assessment and assigned to you." Header refreshes; "No reserve set" and "No follow-up date" flags appear (AC-16.2). *(T9.14 follow-up)* Pattern "You picked up {claimNumber}. It is now In assessment and assigned to you." (confirmed as built). | US-16 |
| D-02 | Ask for information | Action bar (InAssessment) | Reason (10–1000), Follow-up date (required, date picker, min = business today) | — | US-17 |
| D-03 | Information received (one click) | Action bar (AwaitingInformation) | — | — (no reason; follow-up kept, AC-17.4). *(T9.14 follow-up)* Success snackbar "Information received. UK-MOT-000150 is back In assessment." ("Information received. {claimNumber} is back In assessment.") | US-17 |
| D-04 | Approve | Action bar (InAssessment) | **Only if a coverage alert is active:** alert box explaining the alert (same sentence as S-08a, *(A-T9.11b, ux-ui-designer, 2026-12-16)*) + Coverage override reason (required, 10–1000) | "Approving records an Approved letter to the claimant stating the policy excess (GBP 500.00)." *(T9.14 follow-up)* Success snackbar "{claimNumber} is approved." | US-18, US-31, US-49 |
| D-05 | Close claim | Close menu → outcome | See D-05 detail | Step 2 shows release per cost type | US-20…US-23 |
| D-06 | Back to assessment | Overflow (Approved) | Reason | — *(T9.14 follow-up)* See D-06 detail | US-19 |
| D-07 | Reopen | Closed banner | Reason | See detail | US-24 |
| D-08 | Take over | Non-assignee line | Reason | See detail | US-29 |
| D-09 | Set reserve | Action bar, Financials | Cost type, new total, reason | Change preview | US-32 |
| D-10 | Request payment / Retry | Action bar, Payments, failed card | See detail | Step 2: gross, excess, net | US-34…US-37, US-39 |
| D-11 | Send payment (confirm) | S-09 | — | See detail | US-38 |
| D-12 | Cancel payment | Payments row menu, S-09 | Reason | Amount and excess freed | US-40, US-67 |
| D-13 | Simulate bank rejection (demo) | S-09 | — | See detail | US-39 |
| D-14 | Attach document | Header appends (*(T9.13 follow-up, ux-ui-designer, 2026-12-17)* not the Documents section) | File, type, claim-number confirmation | — | US-43, US-44 |
| D-15 | New repairer message (and Stretch 3 claimant email) | Header appends (*(T9.13 follow-up)* not the Messages section) | Recipient, text, attachments (up to 3, H49) | — | US-46, US-68 |
| D-16 | Log repairer reply | Header appends (*(T9.13 follow-up)* not the Messages section) | Repairer, text, attachments (up to 3, H49) | — | US-47 |
| D-17 | Add file note (pre-filled variant for a mistaken payment) | Payments row menu, header appends ~~"Add note"~~ "Add file note" *(code audit T9.18 item 4)* | Text (1–4000) | — | US-42, US-48 |
| D-18 | Set follow-up date | Action bar | Date (min = business today) | — *(T9.14 follow-up)* See D-18 detail | US-26 |
| D-19 | View letter | Letters, History | — (read-only) | — | US-49, US-50 |
| D-20 | Approve payment (Stretch 2) | S-11, payment row | — | See detail | US-66 |
| D-21 | Reject payment (Stretch 2) | S-11, payment row | Reason | — | US-66 |
| D-22 | Stale change (inside any dialog) | Any command | — | See §3.3 | US-57 |

### D-02 Ask for information

Opened from the action bar of an `InAssessment` claim (assignee only). Moves the claim to `AwaitingInformation` with a reason and a follow-up date (FR-25, US-17). Sample: AU-MOT-000123 (In assessment, Adjuster A, no follow-up date yet), values from AC-17.1.

```text
┌─ Ask for information AU-MOT-000123 ──────────────────────────────────────────────────┐
│ The claim moves to Awaiting information until the information arrives.               │
│ Reason *                                                                             │
│ [ Need police report for theft                                                 ]    │
│   10–1000 characters                                                     28 / 1000   │
│ Follow-up date *                                                                     │
│ [ 22 Dec 2026        📅 ]                                                             │
│   Today or later (today is 15 Dec 2026, UTC)                                         │
│ * Required                                                                           │
│                                                    [Cancel]   [Ask for information]  │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Fields | **Reason** (textarea, required, 10–1000 characters; counter "n / 1000"; error "Give a reason of 10–1000 characters.", FR-39). **Follow-up date** (`mat-datepicker`, required; minimum = business today from the server; display "22 Dec 2026"). Pre-filled with the claim's current follow-up date when it is today or later, otherwise empty (the date is kept across InAssessment ↔ AwaitingInformation, [DR] §4.13). |
| Lead | *(T9.14 follow-up, ux-ui-designer, 2026-12-17)* "The claim moves to Awaiting information until the information arrives." (confirmed as built; it is the dialog's `aria-describedby`). |
| Errors | Empty date: "A follow-up date is required." (AC-17.2). A past date: "The follow-up date must be today or later." (AC-17.3, EC-30). Both under the field and in the error summary on submit (§9.7). *(T9.14 follow-up)* Text in the field that is not a date (for example "31 Feb" or "next week"): "Enter a date such as {example}.", where {example} is the business today in the display format ("Enter a date such as 15 Dec 2026."). See §9.7 Dates for the order of the checks. |
| Primary button | "Ask for information". Cancel closes without change. |
| Success | Status chip becomes "Awaiting information", the follow-up date shows in the header, the history records the reason (AC-17.1); snackbar "Information requested. Follow-up 22 Dec 2026." |
| Refusals | At the top of the dialog (§3.3): "That step isn't allowed from {status}." + allowed steps; the stale-change message with Reload claim (D-22). |

### D-04 Approve (with coverage override)

```text
┌─ Approve UK-MOT-000150 ──────────────────────────────────────────────────────────────┐
│ ┌ ⚠ Coverage alert ──────────────────────────────────────────────────────────────┐   │
│ │ The date of loss, 1 Dec 2026, is outside the policy cover.                     │   │
│ │ Policy period: 1 Dec 2025 – 30 Nov 2026.                                       │   │
│ │ You can still approve. A coverage override reason is required.                 │   │
│ └────────────────────────────────────────────────────────────────────────────────┘   │
│ Coverage override reason *                                                           │
│ [ Policyholder paid renewal on time; bank delay                                 ]    │
│   10–1000 characters                                                     46 / 1000   │
│ Approving records an Approved letter to the claimant stating the policy excess       │
│ (GBP 500.00).                                                                         │
│                                                         [Cancel]   [Approve claim]   │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

Refusals shown at the top: "Cover alert: give an override reason to approve." (EC-05, if submitted empty by any means); "Set an Indemnity reserve above what is already paid first." (EC-06) with a **Set reserve** button that closes this dialog and opens D-09 on Indemnity. Without a coverage alert the dialog has no field: only the letter sentence and the buttons.

*(T9.14 follow-up, ux-ui-designer, 2026-12-17)* Confirmed as built: title "Approve {claimNumber}", alert line "You can still approve. A coverage override reason is required.", field label "Coverage override reason", letter sentence "Approving records an Approved letter to the claimant stating the policy excess ({excess})." and primary button "Approve claim". On success the status chip becomes "Approved" and the snackbar reads "{claimNumber} is approved." ("UK-MOT-000150 is approved.").

### D-05 Close claim (two steps)

The Close menu lists only the outcomes allowed in the current status (Settled only from Approved; FR-29…FR-32). **The outcome chosen in the menu is preselected** in step 1 and can still be changed there among the same allowed outcomes; **step 1 shows only the fields of the selected outcome** (changing the outcome swaps the fields; input typed for another outcome is kept until the dialog closes).

Sample: IE-MOT-000170 (Aoife Brennick, Motor · IE · EUR, `InAssessment`, assignee Adjuster B, follow-up 17 Dec 2026; Indemnity reserve EUR 2,000.00, nothing paid; Expense reserve EUR 300.00, Expense paid EUR 300.00), declined on 10 Dec 2026 as listed in S-06. Settled is not offered because the claim is not Approved. (UK-MOT-000123 cannot be closed today: payments #4 and #5 are Requested, FR-33.)

```text
┌─ Close IE-MOT-000170 · Step 1 of 2 ──────────────────────────────────────────────────────────────────────┐
│ Outcome   (•) Declined   ( ) Withdrawn   ( ) Duplicate        (Declined preselected from the Close menu)  │
│                                                                                                          │
│   Decline reason *  [ Excluded                     ▾ ]   (IN claims: "Information not provided" is not   │
│                                                          offered. "Outside policy period" only appears   │
│                                                          while a coverage alert is active.)              │
│   Explanation for the customer *  (shown in the Declined letter)                                        │
│   [ Wear and tear is excluded under section 4 of your policy.                                       ]   │
│   ⓘ Internal reasoning belongs in a file note, never here.                               58 / 1000      │
│                                                                    [Cancel]   [Review close ›]           │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
  Fields when another outcome is selected instead:  Withdrawn → Reason *.
                                                    Duplicate → Original claim number *, Reason *.
┌─ Close IE-MOT-000170 · Step 2 of 2: confirm ─────────────────────────────────────────────────────────────┐
│ You are closing this claim as  Declined (Excluded).                                                      │
│                                                                                                          │
│ Reserve released with the close:                                                                         │
│   Indemnity   EUR 2,000.00                                                                               │
│   (Expense has nothing left to release, so it is not listed.)                                            │
│ Outstanding after close: EUR 0.00 on both cost types.                                                    │
│ Follow-up date 17 Dec 2026 will be cleared.   Assignee stays Adjuster B.                                 │
│ A Declined letter will be recorded to Aoife Brennick, naming the complaints body Financial Services      │
│ and Pensions Ombudsman.                                                                                  │
│                                                              [‹ Back]   [Close claim]                    │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

Step 2 when the claim carries the excess warning (H51 variant of UK-MOT-000123, §4.0, later on 15 Dec):

```text
┌─ Close UK-MOT-000123 · Step 2 of 2: confirm ─────────────────────────────────────────────────────────────┐
│ You are closing this claim as  Settled.                                                                  │
│                                                                                                          │
│ Reserve released with the close:                                                                         │
│   Indemnity   GBP 2,700.00                                                                               │
│   Expense     GBP 250.00                                                                                 │
│ Outstanding after close: GBP 0.00 on both cost types.                                                    │
│ Follow-up date 20 Dec 2026 will be cleared.   Assignee stays Adjuster A.                                 │
│ No letter is produced for this close.                                                                    │
│ ┃⚠ Excess GBP 500.00 not yet deducted. It comes off the next Indemnity payment or a retry.               │
│                                                              [‹ Back]   [Close claim]                    │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Excess warning (H51) | Shown when the claim view carries "excess not yet deducted" (AC-30.3, LD-22): the same strip, text and treatment as in the S-08 header, placed after the close facts and above the buttons. Its text is part of the dialog's `aria-describedby`, so a screen reader hears it when step 2 opens. It is a warning, not a refusal: **Close claim stays enabled** and nothing extra is asked. In practice only Settled reaches it, because Declined, Withdrawn and Duplicate are refused while net Confirmed Indemnity is above zero (FR-33), and with only waiting payments the close is refused anyway. |
| Release figures | Per cost type, only those with an amount to release (FR-29, FR-33, AC-20.1, AC-20.6, EC-49). The figures come from the server-confirmed claim view (outstanding per cost type). |
| Letter line | Declined → letter to the claimant with the market's complaints body (FR-89); Settled, Withdrawn, Duplicate → "No letter is produced for this close." (AC-49.5). *(T9.15 follow-up, ux-ui-designer, 2026-12-17)* The Declined sentence is "A Declined letter will be recorded to {name}, naming the complaints body {complaintsBody}." (`claim.dialogs.closeClaim.declinedLetter`), where {name} is the claimant's name from E11 and {complaintsBody} is the claim market's `MarketDto.ComplaintsBody` from E03, shown as sent (it is server text in the request language; no quotes, no abbreviation). Example: "A Declined letter will be recorded to Aoife Brennick, naming the complaints body Financial Services and Pensions Ombudsman." Step 2 already needs E03 for the amounts, so the sentence is shown only once E03 has loaded, like the money lines; there is no variant without the complaints body. |
| Step 1 checks *(T9.15 follow-up)* | On "Review close ›", step 1 checks its own fields and does not enter step 2 while any check fails. Besides the text-length checks of the reason fields, a missing choice is a format check (§9.7): **Declined without a decline reason** shows "Choose a decline reason and write the explanation for the customer." (`mirror.DECLINE_DETAILS_REQUIRED.Detail`) under the Decline reason select; **Duplicate without an original claim number** shows "The original must be another claim on the same policy, not itself a duplicate." (`mirror.DUPLICATE_ORIGINAL_INVALID.Detail`) under the Original claim number field. Both also appear in the step 1 error summary ("{count} field needs attention" / "{count} fields need attention", §9.7), each entry linking to its field; focus moves to the summary. The texts are the server's English of record, copied verbatim from LLD-2.7, so the user sees the same words whether the browser or the server refuses. The server still checks both (configured reason, market exclusion, coverage alert; whether the original exists, its policy and its state); those refusals stay at the top of step 2 (row below). |
| Nothing to release *(T9.15 follow-up)* | When no cost type has an amount to release (`releaseOnClose` is empty), the "Reserve released with the close:" heading and list are replaced by one line: "No reserve is left to release." (confirmed). "Outstanding after close: {amount} on both cost types." still follows. |
| Success *(T9.15 follow-up)* | The dialog closes, the status chip shows "Closed" with the outcome, the closed banner appears, and the snackbar reads "{claimNumber} is closed as {outcome}." ("IE-MOT-000170 is closed as Declined."), where {outcome} is the outcome label alone (no decline reason). Confirmed. |
| Unassigned Lodged | Extra line: "You will become the assignee of this claim." (FR-33, AC-23.1). |
| Refusals (top of step 2, Back keeps step 1 input) | *(T9.15 follow-up)* An empty decline reason or an empty original claim number never reaches step 2 (row "Step 1 checks"); the two texts below still appear here when the server refuses a value that was given. "A payment is waiting. Send or cancel it first." (+ link "Open Payments"); "This outcome doesn't match the payments on the claim."; "Choose a decline reason and write the explanation for the customer."; "Outside policy period can be chosen only when a coverage alert is active."; "On India claims, decide on the facts available; 'Information not provided' can't be used."; "The original must be another claim on the same policy, not itself a duplicate."; "That step isn't allowed from {status}." + allowed steps; stale message. |
| Primary button | "Close claim" uses the standard primary colour, not red: closing is reversible by reopen and is not destructive (P5). |

### D-06 Back to assessment

*(T9.14 follow-up, ux-ui-designer, 2026-12-17)* Opened from ⋮ "Back to assessment…" on an `Approved` claim (assignee only). Moves the claim back to `InAssessment` with a reason (US-19). Sample: UK-MOT-000123 (Approved, Adjuster A).

```text
┌─ Back to assessment UK-MOT-000123 ───────────────────────────────────────────────────┐
│ The claim moves back to In assessment.                                               │
│ Reason *                                                                             │
│ [ Repairer found further damage; liability to be rechecked                     ]    │
│   10–1000 characters                                                     56 / 1000   │
│ * Required                                                                           │
│                                               [Cancel]   [Move back to assessment]   │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Title | "Back to assessment {claimNumber}" |
| Lead | "The claim moves back to In assessment." (`aria-describedby`) |
| Fields | **Reason** (textarea, required, 10–1000; counter; error "Give a reason of 10–1000 characters.") |
| Primary button | "Move back to assessment" (the verb says what happens; "Back to assessment" alone reads as a navigation link). Cancel closes without change. |
| Success | Status chip becomes "In assessment"; the history records the reason; snackbar "{claimNumber} is back In assessment." ("UK-MOT-000123 is back In assessment."). |
| Refusals | At the top of the dialog (§3.3), as D-02. |

### D-07 Reopen

```text
┌─ Reopen UK-MOT-000101 ───────────────────────────────────────────────────────────────┐
│ Closed as Settled on 14 Dec 2026 · last assignee Adjuster A.                         │
│ Reason *  [ Complaint upheld, extra repair needed                               ]    │
│ After reopening:                                                                     │
│ • the claim moves to In assessment and you become the assignee;                      │
│ • each reserve stays at the amount already paid (Indemnity GBP 1,800.00,             │
│   Expense GBP 250.00), so outstanding is GBP 0.00 until you set a new total;         │
│ • the excess is not reset (remaining excess GBP 0.00);                               │
│ • the previous outcome stays in the history.                                         │
│                                                        [Cancel]   [Reopen claim]     │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

~~After success the Financials section opens with "Set reserve" highlighted, because "No reserve set" is now active (AC-24.2).~~ *(T9.15 follow-up, ux-ui-designer, 2026-12-17; superseded)* After success the Financials section opens, and the claim's "No reserve set" flag is shown (AC-24.2). There is no highlight in the MVP (no highlight mechanism is designed; code audit T9.15 item 7). *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Confirmed by the product owner (U-2026-12-17-B): "Set reserve highlighted" is dropped. Focus after success is as for any section change; the Set reserve button gets no highlight and no focus of its own. The History row focus (S-08b) does not apply here, because no History link was used.

| Aspect | Specification *(T9.15 follow-up, confirmed as built unless marked)* |
|---|---|
| Title | "Reopen {claimNumber}" |
| Lead (`aria-describedby`) | With a last assignee: "Closed as {outcome} on {date} · last assignee {name}." Without one: "Closed as {outcome} on {date}." (confirmed; the assignee part is left out, not replaced by "nobody"). |
| Field | **Reason** (textarea, required, 10–1000), as every reason field (§5 intro). |
| After reopening | Heading "After reopening:" and the four bullets as drawn; the amounts are server figures formatted with the claim currency. |
| Primary button | "Reopen claim" |
| Success | Snackbar "{claimNumber} is reopened and assigned to you." ("UK-MOT-000101 is reopened and assigned to you.") (confirmed); then the Financials section opens. |

### D-08 Take over

```text
┌─ Take over UK-MOT-000123 ────────────────────────────────────────────────────────────┐
│ Currently assigned to Adjuster A.                                                    │
│ Reason *  [ Adjuster A on leave until 5 Jan 2027                                ]    │
│ What stays the same: follow-up date 20 Dec 2026 · reserves · 2 payments waiting      │
│ (#4 Indemnity net GBP 800.00, #5 Expense net GBP 250.00). After taking over, you can │
│ send or cancel them.                                                                 │
│ The history will show Adjuster A as former assignee.                                 │
│                                                        [Cancel]   [Take over claim]  │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

Refusals: "Only an open claim assigned to someone else can be taken over." (EC-21), stale message (AC-29.4).

| Aspect | Specification *(T9.15 follow-up, ux-ui-designer, 2026-12-17; confirmed as built unless marked)* |
|---|---|
| Title and lead | "Take over {claimNumber}"; lead "Currently assigned to {name}." (`aria-describedby`). |
| "What stays the same" | One sentence "What stays the same: {items}." built from parts in this order, each only when it applies: "follow-up date {date}" (when the claim has one); "reserves" (always); the waiting payments, "{count} payment waiting ({payments})" / "{count} payments waiting ({payments})" (plural family `staysWaiting`, `one` / `other`, §9.8). Each payment reads "#{paymentNumber} {costType} net {net}" ("#4 Indemnity net GBP 800.00"). |
| Send or cancel | Only when payments are waiting, a second sentence follows in the same paragraph: "After taking over, you can send or cancel it." / "…them." (plural family `canSendOrCancel`, `one` / `other`). |
| Separators | Parts are joined with " · " and payments with ", ". **Changed:** these two are display text and move to `en.json` (H52, as `caseload.open.summary.filter.separator`): `claim.dialogs.takeOver.partSeparator` " · " and `claim.dialogs.takeOver.listSeparator` ", ", for scheduling. |
| History line | "The history will show {name} as former assignee." |
| Primary button | "Take over claim" |
| Success | Snackbar "You took over {claimNumber}. You are now the assignee." (confirmed; the same shape as the D-01 snackbar). |

### D-09 Set reserve

```text
┌─ Set reserve · UK-MOT-000123 ────────────────────────────────────────────────────────┐
│ Cost type   (•) Indemnity   ( ) Expense                                              │
│ Current total  GBP 3,500.00    Lowest allowed  GBP 1,800.00 (paid and waiting)        │
│ New total *  [GBP] [ 4000.00            ]   Digits and one decimal point, 2 decimals │
│ Change to be recorded:  Adjustment  +GBP 500.00                                      │
│ Reason *     [ Supplementary repair estimate received                           ]    │
│                                                        [Cancel]   [Save reserve]     │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Amount input | `matInput`, `inputmode="decimal"`, a non-editable prefix showing the ISO code (`matTextPrefix` "GBP"), accepts only digits and one decimal point (AC-61.1, AC-61.2). Errors: "Amounts on this claim are in GBP with 2 decimals." (EC-13). Negative values cannot be typed (AC-32.9). |
| Preview | "Change to be recorded" shows new − current with movement kind ("Initial" when no reserve yet, otherwise "Adjustment"), purely as a hint; the server's result is authoritative. Same total → "No change; nothing will be recorded." and Save is replaced by "Close" (AC-32.3, EC-15). |
| Refusal | "The reserve can't be lower than paid and waiting payments (GBP 1,800.00)." under the field and in the alert (EC-14). |
| Preview failure *(code audit T9.16, ux-ui-designer, 2026-12-17)* | Confirmed as built. In the polite change line: the server's refusal text when the preview is refused, otherwise **"Couldn't work out the change."** (`setReserve.previewFailed`) with **Check again** when a repeat can help. The preview is only a hint, so Save stays available; a save refusal still shows at the top and under the field (EC-14). |
| Success copy *(code audit T9.16, ux-ui-designer, 2026-12-17)* | Confirmed as built. The snackbar (§3.3, 5 s, polite) reads **"{costType} reserve updated."** (`announce.reserveSet`, "Indemnity reserve updated.", "Expense reserve updated.") and names the cost type, because a claim has one reserve per cost type and the dialog can be reached for either. When the server answers that nothing changed (SQ-03, the same total saved before the preview showed "No change"), it reads **"Reserve unchanged; nothing was recorded."** (`announce.reserveUnchanged`), in the same words as the preview line "No change; nothing will be recorded.", so the user knows no movement was added to the history. Pressing **Close** on a "No change" preview sends nothing and shows no snackbar. |

### D-10 Request payment (and Retry)

```text
┌─ Request payment · UK-MOT-000123 · Step 1 of 2 ──────────────────────────────────────────────────────────┐
│ Cost type    (•) Indemnity   ( ) Expense            (Indemnity only on an approved claim)                │
│ Payee type   ( ) Repairer    (•) Claimant           (Expense: Vendor only)                               │
│ Payee *      [ Jane Doe (Claimant)                         ▾ ]   (only payees in market UK are listed)   │
│ Expense label [ Surveyor ▾ ]  (Expense only, optional)                                                   │
│ Gross amount * [GBP] [ 1500.00          ]   the invoice amount before excess                             │
│ Available to pay (Indemnity)  GBP 3,500.00     Remaining excess  GBP 500.00                               │
│                                                               [Cancel]   [Review payment ›]              │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
┌─ Request payment · Step 2 of 2: confirm ─────────────────────────────────────────────────────────────────┐
│ Indemnity to Jane Doe (Claimant)                                                                         │
│   Gross amount              GBP 1,500.00                                                                 │
│ − Excess applied              GBP 500.00   (remaining excess after this: GBP 0.00)                        │
│ = Net to pay                GBP 1,000.00                                                                 │
│ Available to pay after this request: GBP 2,500.00                                                        │
│ The payment will be Requested. Send it on the simulated transfer page.                                   │
│ (Stretch 2, when it applies:) ⧗ This payment will need Claims Manager approval before it can be sent     │
│ (threshold GBP 5,000.00).                                                                                │
│                                                               [‹ Back]   [Confirm request]               │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Sample | Payment #3 of UK-MOT-000123 as requested on 13 Dec 2026, 10:00 UTC (§4.0): before it, Indemnity reserve 3,500.00 with nothing paid or waiting, and the full policy excess remaining. |
| Options | Cost types and payee types offered follow the claim status (Indemnity only when Approved; Expense in InAssessment, AwaitingInformation, Approved) and payee lists are filtered to the claim's market (FR-56). Expense → payee type fixed to Vendor. |
| Confirmation | Gross, excess applied, net, currency, before saving (FR-58, AC-34.1, AC-35.1). Expense shows "Excess applied GBP 0.00 (no excess on Expense)". Back keeps the input and records nothing (AC-34.5). |
| Retry mode | Title "Retry payment #2", pre-filled cost type, payee type, payee and gross (editable), banner "This new payment will be linked to failed payment #2." (FR-65, AC-39.4). |
| Repeat safety | One instruction = one idempotency key, created when step 2 opens; double-click and network retries reuse it; the Confirm button is disabled while in flight (AC-37.1). |
| Refusals (top of step 2, Back returns to step 1 with input kept) | "The amount must be more than zero." (EC-48); "This amount is absorbed by the policy excess." (EC-08); "Gross GBP 1,600.00 − excess GBP 500.00 = net GBP 1,100.00. Net exceeds available to pay (GBP 1,000.00). Raise the reserve first." (EC-07) with a **Set reserve** button; "Indemnity can be paid only on an approved claim." (EC-11); "Indemnity goes to the claimant or a repairer; Expense to a vendor, in UK." (EC-12); "Amounts on this claim are in GBP with 2 decimals." (EC-13); stale message. |

*(code audit T9.16, ux-ui-designer, 2026-12-17)* Copy, confirmed as built unless marked **Changed**. The wireframe above predates the title pattern and draws the hints beside the fields; read it with the rows below. The bracketed notes in the wireframe are on-screen hint text, shown under their group or field as helper text (§9.7), not beside it. The wireframe's gross note "the invoice amount before excess" is **struck**: it is not shown.

| Aspect | Specification |
|---|---|
| Titles | As built: "Request payment {claimNumber} · Step 1 of 2" / "… · Step 2 of 2: confirm"; retry "Retry payment #{number} · Step 1 of 2" / "… · Step 2 of 2: confirm" (§5 title pattern). |
| Cost type hint | "Indemnity only on an approved claim" (`costTypeHint`). **Changed (behaviour, not text):** shown **only when Indemnity is not offered** (claim not Approved), because there it explains the missing option; on an Approved claim both options are there and the hint would only add noise. Linked to the radio group with `aria-describedby` while shown (§9.7). |
| Payee type hint | "Expense: Vendor only" (`payeeTypeHint`), always shown: on Indemnity it explains why Vendor is not offered, on Expense why Vendor is the only choice. **Changed (behaviour, not text):** linked to the radio group with `aria-describedby` (§9.7). |
| Payee hint | "Only payees in market {market} are listed" (`payeeHint`, {market} the claim's market code, "UK"), as `mat-hint`; replaced by the error when the error shows. |
| Payee error | "Choose a payee." (`payeeRequired`), on submit with no payee, under the field and in the error summary (§9.7: says what to do; same form as "Choose a document type." in D-14). |
| Payees not loaded | **Changed:** "Couldn't load the payees. Close this dialog and try again." (`payeesLoadFailed`; was "Couldn't load the payees."). The added sentence says what to do (§9.7), since the dialog has no reload control and "Choose a payee." alone would not explain the empty list. **Changed (behaviour):** the line has `role="alert"`, because it appears after the dialog has opened and would otherwise not be announced (WCAG 4.1.3). |
| Expense label | Option for no label: "None" (`expenseLabelNone`). Hint **Changed:** "Shown with the cost type, as in Expense · Surveyor" (`expenseLabelHint`; was "Expense only, optional"). The field appears only on Expense, so "Expense only" told the user nothing; optional fields are not marked (§9.7, the missing asterisk already says it); the new hint says what the label is for, in the format of the S-08c cost type column and the S-09 card title. |
| Gross amount | Label "Gross amount", the shared amount field helper "Digits and one decimal point, {minorUnits} decimals" (§9.7). No extra gross note: step 2 shows gross, excess applied and net from the server before anything is saved (FR-58), which explains "gross" better than a hint, and the shared field keeps one helper line. |
| Step 2 figures states | "Working out the figures…" (`previewLoading`) while the server works them out (Confirm disabled, FR-58); on a refusal, the refusal at the top of step 2; otherwise on failure "Couldn't work out the figures." (`requestPayment.previewFailed`) with **Check again** when a repeat can help. **Changed (behaviour):** the area holding these three states and the figures is a polite live region (`aria-live="polite"`, `aria-busy="true"` while working), as in D-09, so a screen reader hears the figures or the failure when they arrive (WCAG 4.1.3). |
| Success copy | Snackbar (§3.3, 5 s, polite) **"Payment #{paymentNumber} requested."** (`announce.paymentRequested`, "Payment #3 requested."), the same form as D-11, D-12 and D-13; **"Payment requested."** (`announce.paymentRequestedUnnumbered`) only when the new payment's number can't be found in the updated claim. Retry uses the same texts (the new payment's number). |

### D-11 Send payment (confirm)

```text
┌─ Send payment #4 (simulated) ────────────────────────────────────────────────────────┐
│ Send GBP 800.00 to Northside Motors · Account ****1234, synthetic?                   │
│ Gross GBP 800.00 · Excess applied GBP 0.00 · Net GBP 800.00                           │
│ No real money moves. A payment advice will be recorded to Northside Motors.          │
│                                                        [Cancel]   [Send payment]     │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

Vendor payee → "No letter is produced for vendor payments." (AC-49.7). Refusals: closed claim, available-to-pay re-check (Stretch 2, AC-67.8), awaiting approval (EC-56), not assignee, stale.

### D-12 Cancel payment

Reason (10–1000) + summary "Cancelling frees net GBP 1,000.00 and gives back excess GBP 500.00." (AC-40.1). Button "Cancel payment" (secondary text "Keep payment" for the dismiss button to avoid a confusing "Cancel / Cancel payment" pair).

*(code audit T9.17a item 1, ux-ui-designer, 2026-12-17)* **Success:** the dialog closes, the payment shows "⊘ Cancelled" with the sub-row "Cancel reason: {reason}" (S-08c), and the snackbar reads **"Payment #{paymentNumber} cancelled."** ("Payment #4 cancelled."), 5 s, polite (§3.3). No other announcement.

### D-13 Simulate bank rejection (demo)

"Demo control. This marks payment #4 as Failed with reason Simulated rejection. Failed is final: to pay, request a new payment with Retry. The amount (GBP 800.00) and any excess it took (GBP 0.00) are freed." Buttons "Keep payment" / "Simulate rejection".

*(code audit T9.17a item 1, ux-ui-designer, 2026-12-17)* **Success:** the dialog closes, the card shows "✖ Failed · Simulated rejection" with **Retry…** (S-09; in S-08c the row shows "✖ Failed" with the sub-row "Simulated rejection"), and the snackbar reads **"Payment #{paymentNumber} marked as Failed (simulated rejection)."** ("Payment #4 marked as Failed (simulated rejection)."), 5 s, polite (§3.3). No other announcement. The wording follows the dialog text ("marks payment #4 as Failed with reason Simulated rejection") and the status name "Failed"; "simulated" stays in the message so the demo action is never mistaken for a real bank rejection.

### D-14 Attach document

```text
┌─ Attach document · UK-MOT-000123 ────────────────────────────────────────────────────┐
│ File *   [ Choose file… ]  estimate-northside.pdf · 2.0 MB                            │
│          PDF, JPG or PNG, up to 10 MB                                                 │
│ Type *   [ Repair Estimate                         ▾ ]                                │
│ [x] I confirm this document belongs to claim  UK-MOT-000123                           │
│                                                        [Cancel]   [Attach]            │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

The browser refuses a wrong type or a file over 10,485,760 bytes before upload with "Only PDF, JPG or PNG up to 10 MB." (FR-75, AC-44.1, NFR-12j); the server check is still authoritative. "Attach" stays enabled; pressing it with no type or no confirmation shows field errors ("Choose a document type.", "Confirm the claim number to attach.") and attaches nothing (AC-43.2, AC-43.3). ~~Upload progress bar for large files~~ *(product-owner decision U-2026-12-17-C, ux-ui-designer, 2026-12-17: no progress bar in the MVP, see "In-flight feedback" below)*; ~~failure: "The document was not attached. Try again." (EC-28)~~ *(code audit T9.18 item 3, ux-ui-designer, 2026-12-17: superseded, see "Failure (EC-28)" below)*. See OQ-UI-09 on checkbox vs typed confirmation.

*(code audit T9.18 item 3, ux-ui-designer, 2026-12-17)* Copy, confirmed as built unless marked. The wireframe above predates the title pattern; read it with the title and lead below.

| Aspect | Specification |
|---|---|
| Title | "Attach document {claimNumber}" (§5 title pattern; the trigger label without "…"). |
| Lead (`aria-describedby`) | **Changed:** "The document is filed on this claim. It can't be deleted or replaced afterwards; a corrected version is attached as a new document." The first two sentences are kept as built; the added clause says what to do about a wrong document, which FR-77 allows ("a replacement is a new document"), so the user is not left thinking a mistake is final. It states the rule before the user picks a file, so the claim-number confirmation reads as the last check it is. |
| Fields | **File** (label "File"; helper "PDF, JPG or PNG, up to 10 MB"); empty on submit: "Choose a file to attach." (`fileRequired`). **Type** (label "Type"); empty on submit: "Choose a document type." (mirror). **Confirmation** checkbox "I confirm this document belongs to claim **{claimNumber}**" (number in bold, OQ-UI-09); unticked on submit: "Confirm the claim number to attach." (mirror). All three also in the error summary (§9.7). |
| Primary button | "Attach"; "Saving…" while in flight (M-07). |
| In-flight feedback *(product-owner decision U-2026-12-17-C, ux-ui-designer, 2026-12-17)* | **The busy primary button is the MVP in-flight feedback for the upload; there is no progress bar.** While the upload is in flight the primary reads "Saving…" with the `mat-progress-spinner` (diameter 18, `aria-hidden`), the dialog content carries `aria-busy="true"`, Escape does not close the dialog, and second clicks are ignored (§3.3 "Long-running command", M-07), as built in T9.18. Reason: uploads are at most 10 MB and on the demo host finish almost at once, so a bar would barely be seen; a bar needs upload-progress events in the shared command submission used by every dialog (new design and task); and a full bar means only that the bytes arrived, not that the document was filed, so a full bar followed by a refusal or "Outcome not known yet." would confuse. **Later (not MVP):** an upload progress bar for slow networks on a hosted deployment (`role="progressbar"` with its value, announced sparingly); it needs a lead-engineer design of upload progress in the command submission, `software-architect` review and its own task. |
| Success | Snackbar "Document attached." (§3.3); the document is listed in S-08d. |
| Failure (EC-28) | **No separate EC-28 message; EC-28 is covered by the two existing states.** (1) A definite refusal (the server says nothing was attached, for example a type or size the server refuses, or a confirmation it rejects) shows the server's text at the top of the dialog (§3.3), keeps the chosen file, type and confirmation, and Attach submits again. The open dialog and the missing snackbar tell the user the document was not attached. (2) A failure whose outcome the browser cannot know (status 0, 500, 504) shows "Outcome not known yet." with **Check status** (§3.3, R1-14), which repeats the same request with the same idempotency key; the result is then either "Document attached." or a definite refusal. A sentence such as "The document was not attached. Try again." must not be shown in case (2): after a 500 or 504 the document may in fact be filed, and documents can't be deleted, so a fresh attempt could leave a permanent duplicate. |

### D-15 / D-16 Repairer message and reply

Recipient select lists only partner repairers of the claim's market, never vendors (AC-46.1); privacy reminder always visible (AC-46.2); text 1–4000 with counter (AC-46.4); attachments use the same file, type and claim-number confirmation as D-14 per file, and if any attachment is invalid neither message nor attachments are saved (AC-46.5, EC-53). **Up to 3 documents per message (H49):** the attachments area shows "{n} of 3 documents"; choosing a 4th file is refused in the browser before anything is sent, with the error "Attach up to 3 documents per message." under the attachments area (linked by `aria-describedby`, announced through the dialog's polite live region, and listed in the error summary if the user submits). The three files already chosen stay; nothing is recorded. The server refuses the same case with the same text. D-16 records "Inbound from {repairer}, logged by {me}" with the current time (no back-dating). Stretch 3 adds recipient "Claimant (email, simulated)" with subject and text.

*(code audit T9.18 item 3, ux-ui-designer, 2026-12-17)* Copy, confirmed as built unless marked.

| Aspect | D-15 New message | D-16 Log repairer reply |
|---|---|---|
| Title | "New message {claimNumber}" | "Log repairer reply {claimNumber}" |
| Privacy reminder (AC-46.2, FR-83) | "Don't include claimant information the repair doesn't need." | The same sentence. |
| Repairer field | Label "Recipient"; empty on submit: "Choose a recipient." | Label "Repairer"; empty on submit: "Choose the repairer who replied." |
| Text field | Label "Message" (1–4000, counter "n / 4000") | Label "Reply" (1–4000, counter "n / 4000") |
| Attachments | Label "Attachments"; one type select per file, labelled "Type of {name}" ("Type of estimate-northside-v2.pdf"), so each select has its own accessible name; empty on submit: "Choose a document type." | Same. |
| Claim-number confirmation (only when at least one file is chosen) | **Changed: counted text (§9.8).** `one`: "I confirm this document belongs to claim **{claimNumber}**" (the D-14 sentence); `other`: "I confirm these documents belong to claim **{claimNumber}**". The category comes from the number of chosen files; the count itself is not shown. As built, one file reads "these documents", which is wrong. Unticked on submit: "Confirm the claim number to attach." | Same. |
| Repairers failed to load | "Couldn't load the repairers." in the alert, with Check again when the failure allows it (as built). | Same. |
| Primary button | "Send message"; "Saving…" while in flight | "Log reply"; "Saving…" while in flight |
| Success | Snackbar "Message sent (simulated)." (§3.3) | Snackbar "Reply logged." (§3.3) |

**Privacy reminder, placement and wording.** The reminder is the dialog's lead: the first line of the body, always visible (never behind a disclosure or a tooltip), and the dialog's `aria-describedby`, so a screen reader hears it when the dialog opens (as built). The wording is the control (FR-83: shown, not enforced), so it says what to leave out, in the adjuster's terms, as one plain instruction. D-16 keeps the same sentence: the adjuster types or pastes the repairer's reply, and should not copy into the claim claimant details the repair does not need; one sentence for both dialogs is also one thing to translate and test.

### D-17 Add file note

*(code audit T9.18 items 3 and 4, ux-ui-designer, 2026-12-17)* Opened from the header append "Add file note" or, pre-filled, from the Payments row menu "Record as made in error…" (S-08c). Any adjuster, any status, closed claims included (FR-84, FR-85); never the Manager (AC-48.3). Copy confirmed as built unless marked.

```text
┌─ Add file note UK-MOT-000123 ────────────────────────────────────────────────────────┐
│ File notes are internal. They never go to the customer.                              │
│ Note *                                                                               │
│ [ payment SIM-UK-MOT-000123-3 recorded in error; finance to recover            ]    │
│   1–4000 characters                                                      64 / 4000   │
│ * Required                                                                           │
│                                                       [Cancel]   [Add file note]     │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Title | "Add file note {claimNumber}" |
| Lead (`aria-describedby`) | "File notes are internal. They never go to the customer." (DOM-77, FR-91: notes never appear in letters.) |
| Field | Label "Note" (textarea, required, 1–4000, counter "n / 4000", AC-48.4). Prefill from the Payments row menu: "payment {reference} recorded in error; finance to recover", with the reference whole (S-08c "Reference" exception). |
| Primary button | **Changed:** "Add file note" (was "Add note"); "Saving…" while in flight. It repeats the trigger and title, so the button says which kind of note is added. |
| Success | Snackbar "File note added." (§3.3); the note is listed in S-08f. Focus returns to the trigger (the header button, or the payment row whose menu opened it). |
| Label decision (item 4) | **"Add file note" is right; the ui-spec's "Add note" was wrong and is corrected in §5, S-08 and S-08f.** "File note" is the term in the requirements (FR-84, US-48), the section heading ("File notes (internal)"), the §3.2 appends list and this title. A bare "note" could be read as a note to the customer or the repairer; "file note" is the claims term for internal working notes, and that difference is exactly what the lead warns about. |

### D-18 Set follow-up date

`mat-datepicker`, display format "15 Dec 2026", minimum = business today (not the browser's local date; AC-62.3). Typed past dates show "The follow-up date must be today or later." (EC-30). No reason field (AC-26.1).

*(T9.14 follow-up, ux-ui-designer, 2026-12-17)*

| Aspect | Specification |
|---|---|
| Title | "Set follow-up date {claimNumber}" |
| Field | Label "Follow-up date *", helper "Today or later (today is {date}, UTC)" ("Today or later (today is 15 Dec 2026, UTC)"), with "* Required" under the form. The same field component as D-02 (§9.7 Dates). |
| Prefill | **The field starts with the claim's current follow-up date when that date is today or later (business today); otherwise it is empty.** Same rule as D-02 (OQ-UI-20). A past follow-up date is never prefilled, so the user is not handed a value that fails at once. |
| Errors | Empty: "A follow-up date is required." Past: "The follow-up date must be today or later." Not a date: "Enter a date such as {example}." Under the field and in the error summary on submit (§9.7). |
| Primary button | "Set follow-up date"; "Saving…" while in flight. Cancel closes without change. |
| Success | The header shows the new date and any "No follow-up date" / "Follow-up overdue" flag clears; snackbar "Follow-up date set to {date}." ("Follow-up date set to 22 Dec 2026.", date in the display format). |

### D-19 View letter

Read-only dialog: recipient, channel "Email (simulated)", template, subject, event, date-time, status "Sent (simulated)", full text in a scrollable region, link "View history entry". No edit, resend or delete. *(T9.13 follow-up, ux-ui-designer, 2026-12-17)* Title "View letter". Field labels (confirmed as built): "Recipient" ("Jane Doe (Claimant)"), "Channel", "Template", "Subject", "Event", "Sent" (value with UTC, "13 Dec 2026, 10:05 UTC"), "Status", "Letter text" (the scrollable region, named by this label, `tabindex="0"`). **The link opens the History section** (`/claims/{n}/history`), not a single entry: History is newest first, so the letter's entry is near the top, and a link to one entry would need a route that is not designed. The link is reworded **"Open History"**, because "View history entry" promises the single entry; it closes the dialog and focus moves to the History section heading. Load failure: "Couldn't load this letter. [Check again]" (confirmed as built). *(T3.08 B-4, ux-ui-designer, 2026-12-17)* **Long codes in the letter text.** The payment advice says "…, reference SIM-UK-MOT-000123-3." (design.md letter templates, `PaymentAdviceClaimant.Body` and `PaymentAdviceRepairer.Body`). The letter text is shown exactly as recorded, wrapping inside its region (`white-space: pre-wrap`), never truncated and with no horizontal scroll. Because it is recorded text, the SPA adds no characters and no markup to it, so copying gives the exact reference. As in any text, a line may break after one of the reference's hyphens when the line is full. That is accepted: nothing is lost and the reference reads the same.

### D-20 / D-21 Approve or reject payment (Stretch 2)

D-20: "Approve payment #4 on UK-MOT-000188: net GBP 6,000.00 to Northside Motors. Threshold in force GBP 5,000.00. The assignee (Adjuster A) can then send it." Buttons "Keep waiting" / "Approve payment". D-21: reason 10–1000 with error "Give a reason of 10–1000 characters to reject this payment." (EC-55); summary "Rejecting is final. It frees net GBP 6,000.00 and excess GBP 500.00."

---

## 6. Key user flows

Participants: **User** (the person), **UI** (Angular app), **Server** (workbench API; contracts are in `design.md`).

### F-01 Triage and pick up (with a colleague racing)

```mermaid
sequenceDiagram
  actor A as Adjuster A
  actor B as Adjuster B
  participant UI as UI
  participant S as Server
  A->>UI: Open "Unassigned (Lodged)"
  UI->>S: Load unassigned list
  S-->>UI: Rows oldest first, flags, as-of time
  A->>UI: Open UK-MOT-000150 (flag: Pick-up overdue)
  B->>UI: Opens the same claim in another window
  A->>UI: Pick up
  UI->>S: Pick up (with the version A loaded)
  S-->>UI: Done: InAssessment, assignee A
  UI-->>A: Header refreshed, flags "No reserve set", "No follow-up date"; snackbar
  B->>UI: Pick up
  UI->>S: Pick up (with B's older version)
  S-->>UI: Refused STALE_VERSION
  UI-->>B: Banner "Updated by Adjuster A at 10:15 UTC. Review the changes and try again." [Reload claim]
  B->>UI: Reload claim
  UI-->>B: Claim now assigned to A; actions: Take over, appends
```

### F-02 Approve with coverage override

```mermaid
flowchart TD
  A[Assignee on InAssessment claim with Coverage alert] --> B[Click Approve]
  B --> C[D-04 shows alert explanation and override reason field]
  C -->|Submit empty| R1["Field error: Give a reason of 10–1000 characters."]
  C -->|Valid reason| D[Server checks Indemnity outstanding]
  D -->|Outstanding 0| R2["Alert: Set an Indemnity reserve above what is already paid first. [Set reserve]"]
  R2 --> RS[D-09 Set reserve, Indemnity] --> B
  D -->|OK| E[Approved; letter recorded; history shows override reason]
  E --> F[Claim refreshed: status Approved, Request payment offers Indemnity]
```

### F-03 Reserve per cost type

```mermaid
sequenceDiagram
  actor A as Assignee
  participant UI
  participant S as Server
  A->>UI: Financials > Set reserve
  UI-->>A: D-09 with current total, lowest allowed (floor), cost type Indemnity
  A->>UI: New total 1799.99, reason
  UI->>S: Set reserve Indemnity 1799.99
  S-->>UI: Refused: The reserve can't be lower than paid and waiting payments (GBP 1,800.00).
  UI-->>A: Alert in dialog, input kept
  A->>UI: New total 1800.00
  UI->>S: Set reserve Indemnity 1800.00
  S-->>UI: Done (Adjustment recorded)
  UI->>S: Reload claim view (balances, flags, allowed actions, history page 1)
  UI-->>A: Indemnity outstanding GBP 800.00, available to pay GBP 0.00; "No reserve set" cleared if it was on
  Note over A,UI: Expense reserve is a separate save with its own reason; it never clears "No reserve set"
```

### F-04 Request and send a payment with excess; failure and retry

```mermaid
sequenceDiagram
  actor A as Assignee
  participant UI
  participant S as Server
  A->>UI: Request payment: Indemnity, Northside Motors, gross 1500.00
  UI-->>A: Step 2: gross GBP 1,500.00, excess GBP 500.00, net GBP 1,000.00
  A->>UI: Confirm request (double-click)
  UI->>S: Request payment (idempotency key K1)
  UI--xS: second click ignored (button disabled); a network retry would reuse K1
  S-->>UI: Payment #3 Requested
  UI-->>A: Payments tab updated; available to pay and remaining excess refreshed
  A->>UI: Open transfer page > Send payment #3 > confirm
  UI->>S: Send #3
  alt Bank accepts (normal)
    S-->>UI: Confirmed SIM-UK-MOT-000123-3 + confirmed time
    UI-->>A: Card shows Confirmed; paid and outstanding refreshed; payment advice in Letters
  else Demo: Simulate bank rejection
    A->>UI: Simulate bank rejection (demo) > confirm
    UI->>S: Reject #3 (simulated)
    S-->>UI: #3 Failed (SimulatedRejection); amount and excess freed
    UI-->>A: Card Failed + [Retry]; flag "Payment needs action"
    A->>UI: Retry
    UI-->>A: D-10 retry mode, pre-filled, "linked to failed payment #3"
    A->>UI: Confirm request
    UI->>S: Request payment linked to #3 (new key K2)
    S-->>UI: #4 Requested, linked
    UI-->>A: Flag cleared for #3
  else Response lost
    UI-->>A: "Outcome not known yet." [Check status]
    A->>UI: Check status
    UI->>S: Same send instruction again
    S-->>UI: Original result (no second transfer)
  end
```

### F-05 Close and reopen

```mermaid
flowchart TD
  A[Assignee on Approved claim] --> B[Close claim > Settled]
  B --> C[Step 1: outcome Settled, no extra fields]
  C --> D["Step 2: release Indemnity GBP 1,200.00, Expense GBP 250.00; follow-up cleared; no letter"]
  D -->|Close claim| E{Server}
  E -->|Payment waiting| R1["Alert: A payment is waiting. Send or cancel it first. [Open Payments]"]
  E -->|No Confirmed Indemnity| R2["Alert: This outcome doesn't match the payments on the claim."]
  E -->|OK| F[Closed · Settled banner; outstanding GBP 0.00; actions Reopen + appends]
  F --> G[Later: complaint arrives; any adjuster finds claim by number]
  G --> H[Reopen > D-07 with reason]
  H --> I[InAssessment, new assignee, reopen count +1; reserves = paid; flags No reserve set, No follow-up date]
  I --> J[Set Indemnity reserve, set follow-up date, continue]
```

### F-06 Take over

```mermaid
sequenceDiagram
  actor B as Adjuster B (not assignee)
  participant UI
  participant S as Server
  B->>UI: Open claim assigned to Adjuster A
  UI-->>B: Info line "Only Adjuster A can change ..." + [Take over…]
  B->>UI: Take over, reason "Adjuster A on leave until 5 Jan 2027"
  UI-->>B: D-08 lists what stays: follow-up, reserves, 1 waiting payment
  B->>UI: Take over claim
  UI->>S: Take over (version, reason)
  S-->>UI: Assignee B
  UI-->>B: Action bar now shows assignee actions; Payments row menu active; history entry A → B
  Note over B,S: Adjuster A, in an older window, tries Send: refused "Only Adjuster B can do this. ..." (or stale message)
```

### F-07 Two windows, stale change (same adjuster)

```mermaid
sequenceDiagram
  actor A as Adjuster A
  participant W1 as Window 1
  participant W2 as Window 2
  participant S as Server
  A->>W1: Open AU-MOT-000123 (version v7, loaded 10:10 UTC)
  A->>W2: Open AU-MOT-000123 (version v7)
  A->>W2: Set Indemnity reserve (10:15)
  W2->>S: Set reserve (v7)
  S-->>W2: Done (v8)
  A->>W2: Add file note
  W2->>S: Add note (appends never conflict and do not change the version used for staleness)
  A->>W1: Ask for information
  W1->>S: Ask for information (v7)
  S-->>W1: Refused STALE_VERSION
  W1-->>A: Dialog alert "Updated by Adjuster A at 10:15 UTC. Review the changes and try again." [Reload claim]
  A->>W1: Reload claim
  W1->>S: Load claim (v8)
  W1-->>A: Dialog still open with reason and date kept; action still allowed
  A->>W1: Submit again
  W1->>S: Ask for information (v8)
  S-->>W1: Done
```

### F-08 Manager reviews "All open claims"

```mermaid
flowchart LR
  A[Manager signs in] --> B[S-05a All open claims, Claims view]
  B --> C[Reads count strip and Unassigned Lodged]
  C --> D[Filters Assignee = Adjuster B]
  D --> E[Opens a claim: read-only, View only chip, no action bar]
  E --> F[Reads History, Payments, Letters]
  F --> B
  B --> G[S-05b Exposure summary: per currency, market, line, cost type]
  G --> H[Toggle Outstanding / Incurred]
  B --> I[Closed claims or Find claim by number]
  B -.Stretch 1.-> J[Dashboard tab]
```

### F-09 Stretch 2: large payment approval

```mermaid
sequenceDiagram
  actor A as Assignee
  actor M as Claims Manager
  participant UI
  participant S as Server
  A->>UI: Request payment, net GBP 6,000.00 (step 2 shows "will need Claims Manager approval")
  UI->>S: Request
  S-->>UI: Requested, awaiting approval
  UI-->>A: Payment chip "Awaiting approval"; transfer card without Send; Cancel available
  M->>UI: Awaiting approval tab (2)
  UI->>S: Load approval queue
  M->>UI: Approve (D-20) or Reject with reason (D-21)
  alt Approve
    UI->>S: Approve
    S-->>UI: Authorised (history: approver, time, threshold GBP 5,000.00, amount GBP 6,000.00)
    A->>UI: Reload; payment shows "Approved by Claims Manager"; Send available
    A->>UI: Send > confirm
    UI->>S: Send (available to pay re-checked)
    S-->>UI: Confirmed SIM-…
  else Reject
    UI->>S: Reject, reason
    S-->>UI: Rejected (final); amount and excess freed
    UI-->>A: Payment shows "Rejected by Claims Manager on 15 Dec 2026: reason"
  end
```

---

## 7. Manager dashboard mockups (Stretch 1)

### 7.1 Content common to every option

| Group | Tiles (DOM / FR) | Uses period filter? (see OQ-UI-01) |
|---|---|---|
| Filters | Market (All / one), Line (All / Motor / Property), Adjuster (All / one), Period by reported date (default current month: "1–31 Dec 2026"); "As of" + Refresh; "Reset filters" (DOM-93, FR-133) | — |
| Workload | Open claims by status; Unassigned Lodged; count per flag (all seven, zeros shown); open claims per adjuster with flagged count (DOM-94, FR-134) | No (current open book) |
| Ageing | Open claims by age from reported date: 0–7, 8–30, 31–90, >90 days; oldest open claim (number + age, link) (DOM-95, FR-135) | No |
| Service levels | Pick-up within 48 h: "75% · 3 of 4" with the label "claims reported in 1–31 Dec 2026" (H48); Claims now past pick-up deadline; Follow-ups overdue; **"IN open claims 30+ days since report (approximate)"** with note "Counts days since report. The real 30-day clock starts at the final survey report or last necessary document, which is not recorded." (DOM-96, FR-136, H40) | Pick-up rate: yes. Others: no |
| Quality | Tile title "Quality · claims reported in {period}" (H48). Reopen rate "20% · 2 of 10 claims" and the total count of reopens ("Reopens: 2"), then **each reopen as its own entry: the claim number as a link to S-08 (read-only for the Manager; the dashboard itself stays read-only, OQ-UI-16), the reopen date, and on the next line the reason text as typed** (free text; no reason categories, H47), then the note "Every reopen counts, including late invoice and closed in error." Long lists show the 5 newest reopens and a "Show all {n} reopens" button that expands the list in place (`aria-expanded`). Outcome mix (Settled, Declined, Withdrawn, Duplicate counts); Average days from report to close "15 days · 2 claims" (DOM-97, FR-137) | Yes |
| Money | **One tile per currency**: outstanding, paid (Confirmed), incurred by market → line → cost type; payments waiting to be sent (count and amount); failed payments, labelled "Failed, claims reported in {period}" (H48). **No grand total, no conversion, no "total exposure" figure** (DOM-98, FR-138, DOM-17) | Waiting: no. Failed: yes. Outstanding/paid/incurred: open book (OQ-UI-01) |

Rules for every option: every rate shows its counts next to it; bars always carry their number as text; zero values shown as "0", not hidden; no colour-only encoding; no chart library (plain CSS bars inside Material cards; no new dependency); amounts exact with ISO code; drill-down links only where an existing list supports the filter (status, market, assignee → S-05a; oldest claim → S-08); flag tiles are not links (no flag filter is in scope).

**Period meaning (H48):** the period always means the claim's **reported date**, for every period-based tile (pick-up within 48 h, quality, failed payments). Each such tile carries the label "claims reported in {period}" (for example "claims reported in 1–31 Dec 2026") as well as the ⓟ marker, so the label, not the marker alone, explains the scope.

Sample figures below follow AC-55.1, AC-65.5…AC-65.14. The recommended option B (§7.3) uses the §4.0 open book; options A and C keep the figures they were reviewed with and are kept only as the record of the rejected alternatives.

### 7.2 Option A: single overview page (operations bands, money below)

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ (shell: All open claims · Closed claims · [Dashboard] · Awaiting approval)                               │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ Dashboard · read-only                                              As of 15 Dec 2026, 10:42 UTC [⟳]      │
│ Market [All ▾]  Line [All ▾]  Adjuster [All ▾]  Period (reported) [1–31 Dec 2026 ▾]  [Reset filters]     │
├─ WORKLOAD ──────────────────┬─ AGEING (open, days since report) ┬─ SERVICE LEVELS ──────┬─ QUALITY (period) ──────┤
│ Open claims            10   │ 0–7     ████████████       4      │ Pick-up within 48 h   │ Reopen rate       20%   │
│  Lodged 2 · In assess. 4    │ 8–30    ████████           3      │ 75%  · 3 of 4 ⓟ       │ 2 of 10 ⓟ               │
│  Awaiting info 1 · Appr. 3  │ 31–90   ████               2      │ Past pick-up deadline │ Late invoice 1 · Closed │
│ Unassigned Lodged       2   │ >90     ██                 1      │ 2                     │ in error 1              │
│                             │ Oldest: AU-PRP-000099 · 91 days › │ Follow-ups overdue 3  │ Every reason counts.    │
│                             │                                   │ IN 30+ days since     │ Outcomes ⓟ: Settled 5 · │
│                             │                                   │ report (approx.)  1 ⓘ │ Declined 2 · Withdr. 1 ·│
│                             │                                   │                       │ Duplicate 1             │
│                             │                                   │                       │ Avg report→close 15 d · │
│                             │                                   │                       │ 2 claims ⓟ              │
├─ FLAGS (open claims) ────────────────────────────────────────┬─ PER ADJUSTER ─────────────────────────────┤
│ Follow-up overdue 3 · Reply owed 1 · Pick-up overdue 2 ·     │ Adjuster    Open  Flagged                   │
│ Coverage alert 1 · No reserve set 1 · No follow-up date 2 ·  │ Adjuster A    5      3   ›                  │
│ Payment needs action 2                                       │ Adjuster B    3      2   ›                  │
├─ MONEY · one tile per currency · no total across currencies ─┴────────────────────────────────────────────┤
│ Show [ Outstanding | Paid | Incurred ]                                                                    │
│ ┌─ EUR ─────────────────────────────────────────────┐ ┌─ GBP ─────────────────────────────────────────┐   │
│ │ Outstanding EUR 14,500.00 · Paid EUR 3,300.00 ·   │ │ Outstanding GBP 7,400.00 · Paid GBP 12,050.00 │   │
│ │ Incurred EUR 17,800.00                            │ │ · Incurred GBP 19,450.00                      │   │
│ │             Indemnity      Expense        Total   │ │             Indemnity     Expense       Total │   │
│ │ ▾ IE Motor  EUR 4,000.00   EUR 500.00  EUR 4,500… │ │ ▾ UK Motor  GBP 4,200.00  GBP 300.00  …       │   │
│ │ ▾ FR Prop.  EUR 10,000.00  EUR 0.00    EUR 10,00… │ │ ▾ UK Prop.  GBP 2,900.00  GBP 0.00    …       │   │
│ │ Waiting to be sent: 0 · Failed in period: 0 ⓟ     │ │ Waiting to be sent: 2, GBP 1,800.00 ·         │   │
│ └───────────────────────────────────────────────────┘ │ Failed in period: 1 ⓟ                         │   │
│ ┌─ INR ──────────────────┐ ┌─ AUD ──────────────────┐ └───────────────────────────────────────────────┘   │
│ │ …                      │ │ …                      │ ┌─ USD ─────────────────┐                           │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
ⓟ = uses the period filter.  ⓘ = explanation available (approximation note).
```

- **Pros:** everything on one page in a stable order; screenshots and printing are easy; matches the DOM-94…98 grouping one-to-one; scanning top-down mirrors "workload → timeliness → quality → money".
- **Cons:** at 1280×720 only the operations bands are above the fold; money (the stakeholder's key question, G7) needs scrolling; the money tiles are half-width so long INR figures need truncation or wrapping inside the breakdown.

### 7.3 Option B: split view (operations left, money right)

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Dashboard · read-only                                              As of 15 Dec 2026, 10:42 UTC [⟳]      │
│ Market [All ▾]  Line [All ▾]  Adjuster [All ▾]  Period (reported) [1–31 Dec 2026 ▾]  [Reset filters]     │
├─ OPERATIONS ────────────────────────────────────────────┬─ MONEY · per currency · never added together ──┤
│ ┌ Workload ──────────────┐ ┌ Ageing (open) ────────────┐ │ Show [ Outstanding | Paid | Incurred ]         │
│ │ Open 10                │ │ 0–7   ██████████  5       │ │ ┌─ AUD ───────────────────────────────────────┐│
│ │ Lodged 3 · InAss 3 ·   │ │ 8–30  ██████      3       │ │ │ Outstanding AUD 9,250.00                    ││
│ │ AwInfo 1 · Approved 3  │ │ 31–90 ██          1       │ │ │ Paid AUD 0.00 · Incurred AUD 9,250.00       ││
│ │ Unassigned Lodged 3    │ │ >90   ██          1       │ │ │            Indemnity    Expense     Total   ││
│ └────────────────────────┘ │ Oldest AU-PRP-000099 91d› │ │ │ ▸ AU Motor     1,250.00     0.00   1,250.00 ││
│ ┌ Service levels ────────┐ └───────────────────────────┘ │ │ ▸ AU Property  8,000.00     0.00   8,000.00 ││
│ │ Pick-up ≤48 h 75%      │ ┌ Quality · reported Dec ⓟ ─┐ │ │ Waiting 0 · Failed (reported Dec) 0 ⓟ       ││
│ │ 3 of 4 ⓟ (reported Dec)│ │ Reopen 20% · 2 of 10 · 2  │ │ └─────────────────────────────────────────────┘│
│ │ Past deadline 2        │ │ UK-MOT-000101› · 12 Dec   │ │ ┌─ EUR ───────────────────────────────────────┐│
│ │ Follow-ups overdue 2   │ │ UK-MOT-000124› · 8 Dec    │ │ │ Outstanding EUR 10,000.00                   ││
│ │ IN 30+ days since      │ │ Settled 5 · Declined 2 ·  │ │ │ Paid EUR 0.00 · Incurred EUR 10,000.00      ││
│ │ report (approx.) 0 ⓘ   │ │ Withdrawn 1 · Duplicate 1 │ │ │ ▸ FR Property / ▸ IE Motor                  ││
│ └────────────────────────┘ │ Avg to close 15 d · 2     │ │ │ Waiting 0 · Failed (reported Dec) 0 ⓟ       ││
│ ┌ Flags (open) ──────────────────────────────────────┐ │ │ └─────────────────────────────────────────────┘│
│ │ F-up overdue 2 · Reply owed 1 · Pick-up overdue 2 · │ │ │ ▸ GBP  Outstanding GBP 5,400.00 …             │
│ │ Coverage 3 · No reserve 1 · No f-up date 2 ·        │ │ │ ▸ INR  Outstanding INR 1,35,000.00 …          │
│ │ Payment needs action 1                              │ │ │ ▸ USD  Outstanding USD 0.00 …                 │
│ └─────────────────────────────────────────────────────┘ │ │                                               │
│ ┌ Per adjuster ── Adjuster A 5 open · 5 flagged ›  Adjuster B 2 · 2 › ┐                                   │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
(In the real UI each amount in the breakdown carries its code; shortened here for width. "reported Dec" stands for the full label "claims reported in 1–31 Dec 2026"; each reopen entry shows the claim-number link and date, then the full reason text on its own line, and the tile ends with the note "Every reopen counts, including late invoice and closed in error." See the S-10 frame.)
```

Money column: currency tiles stacked as an accordion in **currency-code order** (AUD, EUR, GBP, INR, USD); the first two tiles are expanded, the rest show their headline outstanding in one line and expand on demand. Amounts in different currencies are never compared or ranked against each other. Expanded rows go market → line → cost type. Sample figures: the open book in §4.0; sample reopens UK-MOT-000101, 12 Dec, "Late invoice from Kestrel Surveys received after settlement" (it was then settled again on 14 Dec with Expense GBP 250.00 paid, as S-06 shows), and UK-MOT-000124, 8 Dec, "Closed in error as Withdrawn; it is a duplicate of UK-MOT-000123" (closed again as Duplicate on 9 Dec, as S-06 shows); the reason text is as typed (H47); money (GBP paid 1,000.00, incurred 6,400.00, waiting 2, GBP 1,050.00, failed in period 1; INR paid 30,000.00, incurred 1,65,000.00, failed in period 1).

- **Pros:** answers both stakeholder questions ("what is late / who holds what" and "how much do we still expect to pay, per currency") above the fold at 1280×720; money is always visible while the Manager changes filters; per-currency tiles stay visibly separate, which makes the "no grand total" rule obvious.
- **Cons:** denser; operations tiles are narrower (labels abbreviate, full labels in `aria-label` and tooltips); the money column scrolls on its own when several currencies are expanded; collapsed currencies hide their breakdown until expanded.

### 7.4 Option C: tabbed sections

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Dashboard · read-only                                              As of 15 Dec 2026, 10:42 UTC [⟳]      │
│ Market [All ▾]  Line [All ▾]  Adjuster [All ▾]  Period [1–31 Dec 2026 ▾]  [Reset]                        │
│ KPI strip: Open 10 │ Unassigned Lodged 2 │ Past pick-up deadline 2 │ Follow-ups overdue 3 │ Reopen 20% (2/10)│
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│  Workload   Ageing & service levels   Quality   Money                                                    │
│  ════════                                                                                                │
│  (full-width content of the selected section; Money shows one full-width table per currency with        │
│   Outstanding, Paid, Incurred × Indemnity, Expense, Total: 9 numeric columns)                            │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **Pros:** each section gets the full width (the money tables can show all nine columns at once); least cramped; simplest reflow.
- **Cons:** not "at a glance": the Manager must click through four tabs to see the state of the book; money is hidden by default; harder to compare workload and money during the walkthrough.

### 7.5 Recommendation

**Option B (split view).** The dashboard exists so the Manager sees the state of the book at a glance (US-65), and the two questions the business stakeholder asks in the walkthrough (G7, [DR] §8) are "who holds what / what is late" and "how much do we still expect to pay, per currency". Option B is the only layout that keeps both on screen at 1280×720, and the stacked per-currency tiles make the "no cross-currency total" rule visible by design. Option A is a sound fallback if the product owner prefers a simple scrolling report. At 400% zoom every option collapses to the same single column (operations first, then money), so accessibility does not separate them.

---

## 8. Visual system

Built on the Angular Material 3 theme. ProtectYou is a fictional brand: no real insurer's name, logo or colours are used or imitated, and the product mark is a plain diamond glyph next to the text "ProtectYou Claims Workbench". Three original brand palettes were proposed (§8.6); the product owner **chose B "Indigo Ledger"** (OQ-UI-15). Every colour pair was checked by calculation against WCAG 2.1 (§8.7). Before release the chosen palette should also go through the usual trademark and brand check, because the brief came from a real insurer.

Status and semantic colours are the same in all three palettes, so a status never changes meaning when the brand changes. **Colour is never the only carrier of meaning:** every status, flag, payment state, error and selection also has text and a glyph or icon, and selected controls also show a check mark or an indicator bar (WCAG 1.4.1).

### 8.1 Statuses

Chips are non-interactive (`mat-chip-set` with `role="list"` items, or plain styled spans), each with **icon + text + a 1 px border**; colour is a secondary cue only. Tone values are in §8.6.3 (`--py-status-{tone}-fill / -border / -ink`).

| Claim status | Chip text | Icon (Material Symbols) | Tone |
|---|---|---|---|
| `Lodged` | Lodged | `inbox` | Neutral |
| `InAssessment` | In assessment | `manage_search` | Blue |
| `AwaitingInformation` | Awaiting information | `hourglass_top` | Purple |
| `Approved` | Approved | `task_alt` | Green |
| `Closed` | Closed · {Outcome} (e.g. "Closed · Declined (Excluded)") | `lock` | Dark |

| Payment status | Chip text | Icon | Tone |
|---|---|---|---|
| Requested | Requested | `schedule` | Blue |
| Awaiting approval (S2) | Awaiting approval | `hourglass_top` | Purple |
| Authorised (S2) | Approved by Claims Manager | `verified` | Green |
| Confirmed | Confirmed | `check_circle` | Green |
| Failed | Failed | `error` | Red |
| Cancelled | Cancelled | `block` | Neutral |
| Rejected (S2) | Rejected | `cancel` | Red |

See OQ-UI-04 on "In assessment" display labels versus the code names in refusal messages. A chip changes colour only after the server has confirmed the change (§10.3, motion M-04).

### 8.2 Flags

All seven flags use **one neutral tone** (OQ-UI-08, resolved): the rules treat them as equally urgent, so no flag is redder than another. They differ only by icon and text. Tone: fill `--mat-sys-surface-container-high`, border `--mat-sys-outline`, text `--mat-sys-on-surface` (values per palette in §8.6.2; contrast in §8.7). Flag chips are pill-shaped (radius 11 px) so they are not mistaken for status chips (radius 8 px).

| Flag | Chip text | Icon |
|---|---|---|
| (c) Pick-up overdue | Pick-up overdue | `alarm` |
| (e) Coverage alert | Coverage alert | `gpp_maybe` |
| (i) Payment needs action | Payment needs action | `payments` |
| (a) Follow-up overdue | Follow-up overdue | `event_busy` |
| (g) No reserve set | No reserve set | `account_balance_wallet` |
| (h) No follow-up date | No follow-up date | `event` |
| (b) Reply owed | Reply owed | `mark_email_unread` |
| Stretch 4 advisory | Advisory: Surveyor required (IN motor) | `info`; outlined, no fill, placed after the flags |

Chip order on rows and claim headers is fixed (the table order) so the eye learns positions. The dashboard and S-05b "Flags (open claims)" tiles list the counts in rule order (a)…(i). Lists show all active flags; chips wrap within the Flags column.

### 8.3 Typography and density

- Font: Material 3 default type scale with Roboto served as a **local static asset** (no runtime CDN), fallback `"Segoe UI", Arial, sans-serif`. Body 14 px, table text 14 px, headings: page title 22 px, section 16 px medium.
- All amounts, dates in tables and counts use `font-variant-numeric: tabular-nums` and are right-aligned (dates left-aligned).
- Density: tables and filters at Material density −2 (row height about 40 px) to fit about 10 rows above the fold at 1280×720; dialogs and forms at density 0. Minimum pointer target 24×24 px.
- Icons: Material Symbols (outlined), the icon set designed for Angular Material's `mat-icon`, served as a local static asset. Icons always sit beside text or carry an `aria-label`; decorative icons have `aria-hidden="true"`. No other icon library. (Asset sourcing is for `solution-architect`, OQ-UI-07.)

### 8.4 Money formatting

| Case | Display |
|---|---|
| Any amount | ISO code + a space + amount with the currency's minor units; the code and amount never wrap apart (rendered with `white-space: nowrap`) (E-T9.03, ux-ui-designer, 2026-12-16): `AUD 1,250.00`, `GBP 0.30`, `USD 1,250,000.00` |
| INR | Indian grouping by currency, whoever is viewing: `INR 12,50,000.00`, `INR 1,20,00,000.00` |
| Change (reserve movement, before→after) | Signed: `+GBP 500.00`, `−GBP 500.00` (true minus sign U+2212, with the sign before the code) |
| Zero | `GBP 0.00` (never blank or "—" when the value is a real zero) |
| Not applicable | `—` with screen-reader text "not applicable" |
| Totals | Only per currency; several currencies are listed side by side separated by " · ", never summed |
| Input | Plain digits and one decimal point, code shown as a fixed prefix; no thousands separators accepted while typing (AC-61.2) |
| Abbreviation | Never (no "1.2k", "12.5L") |

Formatting follows the **currency**, not the browser locale (DOM-100); the lead engineer chooses the implementation (no new dependency unless approved in `design.md`).

### 8.5 Dates and times

| Case | Display |
|---|---|
| Calendar date (loss, cover, follow-up, closed date) | `15 Dec 2026` (day without leading zero is acceptable: `5 Dec 2026`); date-only values are never shifted by time zone |
| Date and time (reported, requested, confirmed, history, as-of) | `15 Dec 2026, 10:15 UTC` (24-hour clock, label "UTC" always present; in table headers "(UTC)" may replace the per-cell label) |
| Business today | `Today 15 Dec 2026 (UTC calendar date)` in the top bar |
| Claim age | `10 days` (`1 day`, `0 days`) |
| Time inside refusal messages | `Updated by Adjuster A at 10:15 UTC. Review the changes and try again.` |
| Date input | `mat-datepicker`; typed or picked; shows `15 Dec 2026`; minimum = business today supplied by the server, never the browser date |

### 8.6 Brand palettes (A, B, C)

#### 8.6.1 The three palettes

| Palette | Character | Primary · accent | Contrast (§8.7) | Notes |
|---|---|---|---|---|
| A "Harbour" | Calm sea-teal with a rust accent on teal-tinted greys; warm and approachable, reads as service-minded. | #00666E · #A6402A | 33 of 33 pairs pass; lowest text 5.91:1, lowest UI 4.25:1 | The rust accent sits near the error red, so it is used only for the brand mark, never for text near errors. |
| **B "Indigo Ledger" (chosen)** | Deep indigo with a teal accent on cool greys; precise and trustworthy. | #4338A8 · #006A60 | 33 of 33 pairs pass (dark scheme 22 of 22); lowest text 6.50:1, lowest UI 4.26:1 | Indigo is distinct from all six status hues and all four semantic hues, so "brand" and "meaning" never look alike. Highest button and link contrast of the three (8.86:1). |
| C "Spruce & Copper" | Dark spruce green with a copper accent on warm stone; solid and traditional. | #2F5D4A · #9C4A1A | 33 of 33 pairs pass; lowest text 6.16:1, lowest UI 4.25:1 | The green primary sits close to the success / Approved / Confirmed green, so a primary button and a green chip can be confused at a glance. |

**Chosen: B** (product owner, OQ-UI-15). All three pass every check; B was chosen because its brand hue does not collide with any status or semantic hue (A's accent is near error red, C's primary is near success green), and it gives the highest contrast on the most-used interactive colour. The palette comparison frame shows A, B and C on the same mini-screen (wireframes/png/palette-comparison-a-b-c.png).

The frames are drawn in B. If the product owner picks A or C, the frames are re-generated with that palette; no layout changes.

#### 8.6.2 Angular Material 3 theme tokens

Light scheme for all three palettes; a dark scheme is given for B only. **Dark mode is not in the MVP; it is "next"** (OQ-UI-18); the values are kept here so it can be added without a new design pass. The lead engineer maps these to the theme (for example with `mat.theme()` and token overrides); no new package is needed.

| `--mat-sys-*` role | A Harbour | B Indigo Ledger | C Spruce & Copper | B dark (optional) |
|---|---|---|---|---|
| `--mat-sys-primary` | #00666E | #4338A8 | #2F5D4A | #C4C0FF |
| `--mat-sys-on-primary` | #FFFFFF | #FFFFFF | #FFFFFF | #2A1A8F |
| `--mat-sys-primary-container` | #C4ECEF | #E3DFFF | #CDE8D9 | #3B2F9C |
| `--mat-sys-on-primary-container` | #002022 | #140067 | #062014 | #E3DFFF |
| `--mat-sys-secondary` | #A6402A | #006A60 | #9C4A1A | #82D5C9 |
| `--mat-sys-on-secondary` | #FFFFFF | #FFFFFF | #FFFFFF | #003731 |
| `--mat-sys-secondary-container` | #FFDBD1 | #BDEDE5 | #FFDBC9 | #005048 |
| `--mat-sys-on-secondary-container` | #3B0A00 | #00201C | #331200 | #BDEDE5 |
| `--mat-sys-tertiary` | #4D5F7C | #7C4E7E | #5B5D72 | #EDB4EC |
| `--mat-sys-on-tertiary` | #FFFFFF | #FFFFFF | #FFFFFF | #48204C |
| `--mat-sys-tertiary-container` | #D5E3FF | #FFD6FB | #E0E0F9 | #623765 |
| `--mat-sys-on-tertiary-container` | #071C36 | #310936 | #181A2C | #FFD6FB |
| `--mat-sys-error` | #B3261E | #B3261E | #B3261E | #F2B8B5 |
| `--mat-sys-on-error` | #FFFFFF | #FFFFFF | #FFFFFF | #601410 |
| `--mat-sys-error-container` | #F9DEDC | #F9DEDC | #F9DEDC | #8C1D18 |
| `--mat-sys-on-error-container` | #410E0B | #410E0B | #410E0B | #F9DEDC |
| `--mat-sys-surface` | #F5FAFA | #F8F8FC | #FAF8F5 | #121318 |
| `--mat-sys-on-surface` | #161D1D | #1A1B21 | #1D1B18 | #E3E1E9 |
| `--mat-sys-on-surface-variant` | #3F4949 | #45464F | #4A4640 | #C5C6D0 |
| `--mat-sys-surface-container-lowest` | #FFFFFF | #FFFFFF | #FFFFFF | #0D0E13 |
| `--mat-sys-surface-container-low` | #EFF5F5 | #F2F2F7 | #F4F1EC | #1A1B21 |
| `--mat-sys-surface-container` | #E9EFEF | #ECECF2 | #EEEBE6 | #1E1F25 |
| `--mat-sys-surface-container-high` | #E3EAEA | #E6E6EC | #E8E5E0 | #292A2F |
| `--mat-sys-surface-container-highest` | #DDE4E4 | #E0E0E7 | #E2DFDA | #34343A |
| `--mat-sys-outline` | #6F7979 | #75767F | #7B766F | #8F909A |
| `--mat-sys-outline-variant` | #BEC8C9 | #C5C6D0 | #CDC6BD | #45464F |
| `--mat-sys-inverse-surface` | #2B3232 | #2F3036 | #32302C | #E3E1E9 |
| `--mat-sys-inverse-on-surface` | #ECF2F2 | #F1F0F7 | #F5F0EA | #2F3036 |
| `--mat-sys-inverse-primary` | #80D4DB | #C4C0FF | #A2D1BA | #4338A8 |
| `--mat-sys-scrim` | #000000 | #000000 | #000000 | #000000 |

| App token (`--py-*`) | A | B | C | Use |
|---|---|---|---|---|
| `--py-top-bar` | #00474D | #2A2275 | #1E3D30 | Top bar background |
| `--py-on-top-bar` | #FFFFFF | #FFFFFF | #FFFFFF | Top bar text |
| `--py-on-top-bar-variant` | #D4ECEE | #DAD6FF | #D2E6DB | Top bar secondary text (Today label) |
| `--py-brand-mark` | #FFB59F | #7FE0D2 | #F0A878 | Diamond glyph in the top bar |
| `--py-chart-bar` | #00666E | #4338A8 | #2F5D4A | Ageing bars |
| `--py-row-highlight` | #E1F4F5 | #ECEAFF | #E3F1E9 | ~~Highlighted row (History → View movement)~~ *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **Reused** as the fill of a focused row: a movement, payment, document or message row reached from a History link, only while it has focus (§9.2 "Focused row"). It is a supplement; the 2 px `primary` outline is the focus indicator. |

Neutral ramp (dark → light): A #161D1D #2B3232 #3F4949 #6F7979 #BEC8C9 #DDE4E4 #E9EFEF #F5FAFA #FFFFFF
B #1A1B21 #2F3036 #45464F #75767F #C5C6D0 #E0E0E7 #ECECF2 #F8F8FC #FFFFFF
C #1D1B18 #32302C #4A4640 #7B766F #CDC6BD #E2DFDA #EEEBE6 #FAF8F5 #FFFFFF

`--py-*` are app-level CSS custom properties for the few places Material has no role. `inverse-*` colour the snackbar. The tertiary role is defined for completeness but not used by any screen.

#### 8.6.3 Shared semantic and status colours (same in A, B and C)

| Token (`--py-*`) | Main (text, icon, border) | Container (fill) | On container (text) | Used for |
|---|---|---|---|---|
| `success` | #1B6E35 | #C8F0D0 | #00391A | Success confirmations inside pages (rare; most success is a snackbar) |
| `warning` | #8A5100 | #FFDDB4 | #2C1600 | Coverage alert box, DEMO chip, demo-control strips, excess-not-yet-deducted strip (H51) |
| `error` | #B3261E | #F9DEDC | #410E0B | Field errors, refusal banners, error summary |
| `info` | #0B5CAD | #D6E3FF | #001B3E | "SIMULATED" and "DEMO ENVIRONMENT" notices, info notes |

| Status tone (`--py-status-*`) | Fill | Border | Ink | Used for |
|---|---|---|---|---|
| `neutral` | #EEF0F1 | #6B7075 | #2A2E32 | Lodged; Cancelled |
| `blue` | #DCE8FA | #2F62B0 | #0D2D5C | In assessment; Requested |
| `purple` | #EEE3FA | #7A4BB0 | #3A1666 | Awaiting information; Awaiting approval |
| `green` | #D9F0DF | #2E7D46 | #0F3D1F | Approved; Confirmed; Approved by Claims Manager |
| `dark` | #E3E5E8 | #4A4F55 | #1F2327 | Closed · {outcome} |
| `red` | #FBE1DE | #B3261E | #5C130E | Failed; Rejected |

Banners (error, warning, info) have a 1.5 px border and a 5 px left accent bar in the main colour, plus their glyph (✕, ⚠, ⓘ) and text.

#### 8.6.4 How colour is used

| Element | Colour roles |
|---|---|
| Top bar | `--py-top-bar`, text `--py-on-top-bar`, Today label `--py-on-top-bar-variant`, diamond `--py-brand-mark`; search field and user button on `surface-container-lowest` with `outline` border |
| Page / cards / dialogs | Page `surface`; cards, tables, dialogs `surface-container-lowest`; table header and total rows `surface-container`; card borders `outline-variant` (decorative only) |
| Primary (filled) button | `primary` / `on-primary`; one per dialog or card at most |
| Outlined and text buttons, links | Text `primary`; outlined border `outline` |
| Selected caseload or section tab | Label `primary` + 3 px indicator bar `primary` (the bar, not the colour, shows selection) |
| Selected toggle (Claims / Exposure summary; Outstanding / Paid / Incurred) | Fill `secondary-container`, text `on-secondary-container`, border `secondary`, **and a ✓ before the label** |
| Form fields | Border `outline` (1 px); focused 2 px `primary`; error 2 px `error`; label and hint `on-surface-variant`; error text `error` |
| Focus ring | 2 px `primary`, offset 2 px, on every focusable element (§9.7) |
| Ageing bars | `--py-chart-bar`; the number is always shown as text |
| Annotations in the frames | Yellow sticky notes in the frames are reviewer annotations only, not part of the UI |

### 8.7 Contrast results (computed)

Computed with the WCAG 2.1 relative-luminance formula for every text/background pair and every UI-component/background pair used by the frames. Targets: normal text 4.5:1 (1.4.3); large text 3:1; borders, focus rings, icons, chips and bars 3:1 (1.4.11). The script lives with the frame generator, outside the repository; it can be re-run whenever a value changes. Disabled controls are exempt by WCAG but still use `on-surface` at 38% and are never the only way to learn why an action is unavailable (the reason is in text, §3.2).

Per palette (✓ = pass):

| Use | Foreground → background (roles) | Need | A | B | C | B dark |
|---|---|---|---|---|---|---|
| Body text | `on-surface` on `surface` | 4.5:1 | 16.24 ✓ | 16.21 ✓ | 16.21 ✓ | 14.32 ✓ |
| Body text on cards/dialogs | `on-surface` on `surface-container-lowest` | 4.5:1 | 17.11 ✓ | 17.18 ✓ | 17.18 ✓ | 14.88 ✓ |
| Secondary text, hints, table headers | `on-surface-variant` on `surface-container-lowest` | 4.5:1 | 9.29 ✓ | 9.37 ✓ | 9.37 ✓ | 11.35 ✓ |
| Secondary text on page | `on-surface-variant` on `surface` | 4.5:1 | 8.82 ✓ | 8.84 ✓ | 8.84 ✓ | 10.92 ✓ |
| Table header / total row text | `on-surface-variant` on `surface-container` | 4.5:1 | 7.99 ✓ | 7.96 ✓ | 7.88 ✓ | 9.67 ✓ |
| Link and text-button text | `primary` on `surface-container-lowest` | 4.5:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | 11.32 ✓ |
| Link text on page | `primary` on `surface` | 4.5:1 | 6.38 ✓ | 8.37 ✓ | 7.11 ✓ | 10.89 ✓ |
| Filled button label | `on-primary` on `primary` | 4.5:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | 7.51 ✓ |
| Tonal container text | `on-primary-container` on `primary-container` | 4.5:1 | 13.49 ✓ | 13.27 ✓ | 13.18 ✓ | 7.85 ✓ |
| Accent text | `secondary` on `surface-container-lowest` | 4.5:1 | 6.20 ✓ | 6.50 ✓ | 6.16 ✓ | 11.30 ✓ |
| Selected toggle text | `on-secondary-container` on `secondary-container` | 4.5:1 | 13.26 ✓ | 13.41 ✓ | 13.22 ✓ | 7.32 ✓ |
| Error text under a field | `error` on `surface-container-lowest` | 4.5:1 | 6.54 ✓ | 6.54 ✓ | 6.54 ✓ | 11.29 ✓ |
| Error banner text | `on-error-container` on `error-container` | 4.5:1 | 12.77 ✓ | 12.77 ✓ | 12.77 ✓ | 7.17 ✓ |
| Snackbar text | `inverse-on-surface` on `inverse-surface` | 4.5:1 | 11.56 ✓ | 11.61 ✓ | 11.62 ✓ | 10.15 ✓ |
| Snackbar action | `inverse-primary` on `inverse-surface` | 4.5:1 | 7.70 ✓ | 7.72 ✓ | 7.75 ✓ | 6.84 ✓ |
| Field, button and chip outline | `outline` on `surface-container-lowest` | 3:1 | 4.48 ✓ | 4.51 ✓ | 4.50 ✓ | 6.08 ✓ |
| Outline on page | `outline` on `surface` | 3:1 | 4.25 ✓ | 4.26 ✓ | 4.25 ✓ | 5.85 ✓ |
| Focus ring (2 px, 2 px offset) | `primary` on `surface-container-lowest` | 3:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | 11.32 ✓ |
| Focus ring on page | `primary` on `surface` | 3:1 | 6.38 ✓ | 8.37 ✓ | 7.11 ✓ | 10.89 ✓ |
| Filled button against surface | `primary` on `surface-container-lowest` | 3:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | 11.32 ✓ |
| Radio/checkbox unselected | `on-surface-variant` on `surface-container-lowest` | 3:1 | 9.29 ✓ | 9.37 ✓ | 9.37 ✓ | 11.35 ✓ |
| Error field border | `error` on `surface-container-lowest` | 3:1 | 6.54 ✓ | 6.54 ✓ | 6.54 ✓ | 11.29 ✓ |
| Selected row text | `on-surface` on `brand highlight` | 4.5:1 | 15.04 ✓ | 14.54 ✓ | 14.75 ✓ | — |
| Link on selected row | `primary` on `brand highlight` | 4.5:1 | 5.91 ✓ | 7.50 ✓ | 6.47 ✓ | — |
| *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Focused-row outline against its fill (`brand highlight` is `--py-row-highlight`) | `primary` on `brand highlight` | 3:1 | 5.91 ✓ | 7.50 ✓ | 6.47 ✓ | — |
| *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Focused-row outline against the card | `primary` on `surface-container-lowest` | 3:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | — |
| *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Secondary text on a focused row | `on-surface-variant` on `brand highlight` | 4.5:1 | 8.17 ✓ | 7.93 ✓ | 8.04 ✓ | — |
| *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Semantic text on a focused row (lowest of success, warning, error, info) | shared main colour on `brand highlight` | 4.5:1 | 5.55 ✓ | 5.34 ✓ | 5.42 ✓ | — |
| *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Status chip border on a focused row (lowest: neutral #6B7075) | status border on `brand highlight` | 3:1 | 4.40 ✓ | 4.23 ✓ | 4.29 ✓ | — |
| *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Focused-row fill against an unfocused row (not the indicator; the outline is) | `brand highlight` on `surface-container-lowest` | — | 1.14 | 1.18 | 1.17 | — |
| Top bar text | `brand on-top-bar` on `brand top-bar` | 4.5:1 | 10.46 ✓ | 13.26 ✓ | 11.90 ✓ | — |
| Top bar secondary text | `brand on-top-bar-2` on `brand top-bar` | 4.5:1 | 8.48 ✓ | 9.50 ✓ | 9.11 ✓ | — |
| Logo glyph on top bar | `brand logo` on `brand top-bar` | 3:1 | 6.16 ✓ | 8.52 ✓ | 5.99 ✓ | — |
| Search field / user button vs top bar | `surface-container-lowest` on `brand top-bar` | 3:1 | 10.46 ✓ | 13.26 ✓ | 11.90 ✓ | — |
| Ageing bar | `brand bar` on `surface-container-lowest` | 3:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | — |
| Flag chip text | `flag ink` on `flag fill` | 4.5:1 | 14.03 ✓ | 13.82 ✓ | 13.68 ✓ | — |
| Flag chip border | `flag border` on `surface-container-lowest` | 3:1 | 4.48 ✓ | 4.51 ✓ | 4.50 ✓ | — |
| Selected tab label | `primary` on `surface-container-lowest` | 4.5:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | — |
| Selected tab indicator | `primary` on `surface-container-lowest` | 3:1 | 6.72 ✓ | 8.86 ✓ | 7.54 ✓ | — |

Shared semantic, status and DEMO colours (identical in A, B and C):

| Use (shared by A, B, C) | Foreground | Background | Need | Ratio |
|---|---|---|---|---|
| success banner text | #00391A | #C8F0D0 | 4.5:1 | 10.52 ✓ |
| success text / icon | #1B6E35 | #FFFFFF | 4.5:1 | 6.31 ✓ |
| success banner border / accent bar | #1B6E35 | #FFFFFF | 3:1 | 6.31 ✓ |
| warning banner text | #2C1600 | #FFDDB4 | 4.5:1 | 13.30 ✓ |
| warning text / icon | #8A5100 | #FFFFFF | 4.5:1 | 6.45 ✓ |
| warning banner border / accent bar | #8A5100 | #FFFFFF | 3:1 | 6.45 ✓ |
| error banner text | #410E0B | #F9DEDC | 4.5:1 | 12.77 ✓ |
| error text / icon | #B3261E | #FFFFFF | 4.5:1 | 6.54 ✓ |
| error banner border / accent bar | #B3261E | #FFFFFF | 3:1 | 6.54 ✓ |
| info banner text | #001B3E | #D6E3FF | 4.5:1 | 13.28 ✓ |
| info text / icon | #0B5CAD | #FFFFFF | 4.5:1 | 6.67 ✓ |
| info banner border / accent bar | #0B5CAD | #FFFFFF | 3:1 | 6.67 ✓ |
| status chip neutral text | #2A2E32 | #EEF0F1 | 4.5:1 | 11.96 ✓ |
| status chip neutral border | #6B7075 | #FFFFFF | 3:1 | 5.00 ✓ |
| status chip neutral border vs fill | #6B7075 | #EEF0F1 | 3:1 | 4.37 ✓ |
| status chip blue text | #0D2D5C | #DCE8FA | 4.5:1 | 10.97 ✓ |
| status chip blue border | #2F62B0 | #FFFFFF | 3:1 | 6.01 ✓ |
| status chip blue border vs fill | #2F62B0 | #DCE8FA | 3:1 | 4.85 ✓ |
| status chip purple text | #3A1666 | #EEE3FA | 4.5:1 | 11.44 ✓ |
| status chip purple border | #7A4BB0 | #FFFFFF | 3:1 | 6.07 ✓ |
| status chip purple border vs fill | #7A4BB0 | #EEE3FA | 3:1 | 4.91 ✓ |
| status chip green text | #0F3D1F | #D9F0DF | 4.5:1 | 10.24 ✓ |
| status chip green border | #2E7D46 | #FFFFFF | 3:1 | 5.07 ✓ |
| status chip green border vs fill | #2E7D46 | #D9F0DF | 3:1 | 4.22 ✓ |
| status chip dark text | #1F2327 | #E3E5E8 | 4.5:1 | 12.53 ✓ |
| status chip dark border | #4A4F55 | #FFFFFF | 3:1 | 8.27 ✓ |
| status chip dark border vs fill | #4A4F55 | #E3E5E8 | 3:1 | 6.55 ✓ |
| status chip red text | #5C130E | #FBE1DE | 4.5:1 | 10.89 ✓ |
| status chip red border | #B3261E | #FFFFFF | 3:1 | 6.54 ✓ |
| status chip red border vs fill | #B3261E | #FBE1DE | 3:1 | 5.27 ✓ |
| DEMO chip text | #2C1600 | #FFDDB4 | 4.5:1 | 13.30 ✓ |

**Rejected candidates.** These pairs were tried and failed, which is why the roles above are used instead:

| Candidate (A / B / C) | Ratio | Need | Used instead |
|---|---|---|---|
| `outline-variant` as field or button border | 1.69–1.71 | 3:1 | `outline` (4.48–4.51) |
| `primary-container` as tab indicator or focus ring | 1.27–1.30 | 3:1 | `primary` (6.72–8.86) |
| Flag fill with no border as the chip boundary | 1.22–1.26 | 3:1 | Fill plus `outline` border (4.48–4.51) |
| `secondary-container` fill alone as the selected-toggle cue | 1.28–1.29 | 3:1 | Fill plus `secondary` border plus ✓ |
| Status chip fill with no border (e.g. green #D9F0DF) | 1.20 | 3:1 | Fill plus tone border (4.22–8.27) |
| Light grey hint text #868E96 (the grey used in early wireframes) | 3.32 | 4.5:1 | `on-surface-variant` (8.82–9.37) |
| Placeholder-style grey #9AA0A6 | 2.64 | 4.5:1 | No placeholder text carries information (§9.7) |
| White text on bright amber #F59E0B | 2.15 | 4.5:1 | Dark text on `warning` container (13.30) |
| Bright amber #F59E0B as a warning border | 2.15 | 3:1 | `warning` main #8A5100 (6.45) |

### 8.8 Motion

Motion explains a change; it never decorates. Durations are short (150–250 ms), easing follows Material 3, and only `opacity` and `transform` (plus `grid-template-rows` for one accordion) are animated, so no animation blocks input or delays the next paint (INP ≤ 200 ms, NFR-12f). Built with Angular's built-in animation support (`animate.enter` / `animate.leave`) or plain CSS transitions; **no animation package is added** (the lead engineer confirms the exact API in the LLD). A runnable illustration is in wireframes/motion-demo.html (self-contained, no external links).

| Easing token | Value | Use |
|---|---|---|
| `--py-ease-standard` | `cubic-bezier(0.2, 0, 0, 1)` | Things that stay on screen (expand, colour change) |
| `--py-ease-emphasized-decelerate` | `cubic-bezier(0.05, 0.7, 0.1, 1)` | Things arriving (dialog, banner, snackbar) |
| `--py-ease-emphasized-accelerate` | `cubic-bezier(0.3, 0, 0.8, 0.15)` | Things leaving |

| ID | Animation | Purpose | What moves | Duration · easing | Reduced motion |
|---|---|---|---|---|---|
| M-01 | Dialog open / close | Show where the dialog came from and that the page behind is paused | Dialog fades in and scales 0.95 → 1; scrim fades to 32% | Open 200 ms decelerate; close 150 ms accelerate | Instant. Focus moves into the dialog at once in both cases, never after the animation |
| M-02 | Route change | Confirm the page changed | Main content only: fade 0 → 1 with a 4 px upward shift; top bar and tabs stay still | 150 ms standard | Instant |
| M-03 | Expand / collapse (dashboard money tiles, money breakdown rows, Payments sub-rows, "Show all {n} reopens") | Keep the place: the content grows from its header | Height (grid rows 0fr → 1fr) and chevron rotation 90° | 200 ms standard | Instant |
| M-04 | Status or flag change after server confirmation | Draw the eye to what the command changed | Chip colour cross-fade (fill, border, text); new flag chips fade in | 200 ms standard | Instant. Only after the server confirms; never optimistic |
| M-05 | Skeleton loader | Show that data is loading without layout jump | Grey blocks with a soft shimmer sweep | Shown only if loading takes > 300 ms; shimmer loop 1.5 s linear | Static grey blocks, no shimmer |
| M-06 | Snackbar | Confirm success without stealing focus | Rises 8 px and fades in; fades out | In 200 ms decelerate; out 150 ms accelerate; stays 5 s (or until dismissed); the unexpected-error snackbar has no duration (S-12) *(R1-14, ux-ui-designer, 2026-12-16)* | Instant appear and disappear |
| M-07 | Button busy (Send payment, Confirm request, any command in flight) | Show the click was received and prevent double submit | Spinner fades in beside the new label "Sending…" / "Saving…" | Spinner fade 100 ms; spin 0.8 s linear loop | Static ⧗ glyph and the same label; no spinning |
| M-08 | Refusal / stale banner | Make the message noticeable where the user is looking | Slides down 8 px and fades in | 200 ms decelerate | Instant. Text is announced by its live region at once, whatever the animation |

Rules:

- **Money values never animate.** No counting up, no rolling digits, no fading between old and new amounts; a new figure simply replaces the old one.
- `prefers-reduced-motion: reduce` sets every duration above to 0 ms and stops all loops (shimmer, spinner). Nothing else changes: the same states and texts are shown.
- Nothing moves on its own: no autoplay, no carousel, no parallax, no polling-driven animation (§9.5).
- Hover effects are colour-only state layers (Material default), not motion.
- *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **No smooth scrolling.** The scroll that brings a row focused from History into view is instant (`block: 'nearest'`, no `behavior: 'smooth'`), so reduced motion needs no extra rule. The focused-row style appears and disappears with focus, with no transition.

### 8.9 Colour frames

All screens and dialogs are drawn in colour in palette B, with reviewer annotations, in wireframes/ (see wireframes/README.md). The frames illustrate this document; if they differ, this document wins.

---

## 9. Accessibility (WCAG 2.1 AA)

### 9.1 Landmarks and headings

- `header` (top bar, contains `role="search"`), `nav` (caseload tabs, `aria-label="Caseload"`), `main` (page), `nav` (claim sections, `aria-label="Claim sections"`).
- One `h1` per page (list name, claim number, "Dashboard"); sections and tiles use `h2`/`h3` in order.
- Page title updates on every route change; focus moves to the `h1` after navigation (with `tabindex="-1"`), so screen readers announce the new page.

### 9.2 Keyboard paths and focus order

| Screen | Tab order |
|---|---|
| Shell | Skip link → Find claim → Search button → User menu → Caseload tabs (one tab stop; arrow keys move between links, Enter activates) → main |
| Lists | `h1` → Refresh → filters (left to right) → Clear → table (claim-number links, one per row, in row order) → paginator |
| Claim detail | Back link → Reload → `h1` → refusal banner (if any) → action bar buttons (left to right) → append buttons → section tabs → section content |
| Dialogs | First field → … → secondary button → primary button; focus trapped (`cdkTrapFocus` via MatDialog); Escape closes when not in flight |
| Transfer page | Back → Reload → banner → per card: Send payment → Simulate bank rejection (demo) |
| Dashboard | Filters → Reset → Refresh → tiles in reading order (left column then right column in option B); drill-down links inside tiles |

- All actions are reachable and operable with keyboard alone (NFR-01); no single-key shortcuts (WCAG 2.1.4).
- Visible focus: a 2 px outline in `primary` with a 2 px offset on every focusable element (6.38:1 or more against the page and cards, §8.7), on top of the Material focus indicator; never removed or hidden behind other content (§9.7).
- Row click is a mouse convenience only; the claim-number link is the keyboard and screen-reader target.
- *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* **Focused row (History links, AC-15.3).** The four focus targets (the Financials movement row, the Payments main row, the Documents row and the Repairer messages message) take focus from script only (`tabindex="-1"`), so they stay out of the Tab order, as History entries do. While one has focus it shows a **2 px `primary` outline inset by 2 px** (`outline-offset: -2px`, so a table's scroll region does not clip it) **and the `--py-row-highlight` fill**. Both go as soon as focus leaves. Nothing is timed, nothing stays marked, and no text is added. The style is on `:focus`, which also covers `:focus-visible`. Using `:focus-visible` alone is not enough: after a mouse click on the History link, browsers may not match `:focus-visible` for the focus that script then moves, and the user would not see where they landed (WCAG 2.4.7). A mouse click inside one of these rows also focuses it and shows the same style, which is accurate and harmless. Contrast is in §8.7: the outline is 5.91–7.50:1 against the fill and 6.72–8.86:1 against the card (1.4.11). The fill alone (1.14–1.18:1) is not the indicator. **Not obscured (WCAG 2.2, 2.4.11):** the claim page has no sticky header or sticky table header, so the `nearest` scroll leaves the whole row in view. A later change that adds a sticky element above the sections must give these rows a matching `scroll-margin-top`. **Forced colours:** the system recolours the outline and keeps it, and drops the fill; nothing depends on the fill. **Screen readers:** moving focus reads the row's content, so no live announcement is added. **Next key:** Tab goes to the first control inside the row, if it has one, otherwise to the next control after it; Shift+Tab goes to the control before it.

### 9.3 ARIA for tables, tabs, dialogs, live regions

| Pattern | Requirement |
|---|---|
| Data tables | Native `<table mat-table>` with `<th scope="col">`; a visually hidden `<caption>`: "My open claims, 6 claims, sorted flagged first then by follow-up date" (*(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* every list's caption is "{list name}, {count} claims, sorted {order}", the order in the same words as the page's "Sorted:" line: S-04 "Unassigned (Lodged), {count} claims, sorted oldest reported first", S-06 "Closed claims, {count} claims, sorted newest closed first"; singular forms in §9.8; the caption also names the table's scroll region); `aria-busy` while loading; flag cells list chips with an accessible name "Flags: Follow-up overdue, Reply owed" (or "No flags"); money cells' accessible text includes the currency code. |
| Caseload tabs | `mat-tab-nav-bar` + `mat-tab-link` with `aria-current="page"` on the active link and a `mat-tab-nav-panel`. |
| Claim section tabs | Same pattern (URL-bound), counts included in the accessible name ("Payments, 5"). |
| Sub-view toggle (Claims / Exposure summary; Outstanding / Paid / Incurred) | `mat-button-toggle-group` with `aria-label`; the selected state is exposed (`aria-pressed`). |
| Dialogs | `role="dialog"`, `aria-modal="true"`, `aria-labelledby` title, `aria-describedby` lead text; two-step dialogs announce "Step 2 of 2: confirm" as the new heading and move focus to it. |
| Refusals | `role="alert"`, focus moved to the alert in dialogs; the alert text is the verbatim message. |
| Success | Snackbar politeness `polite`; success never relies on the snackbar alone because the updated view also shows the change. |
| Unexpected-error snackbar | Politeness `assertive`; announced once when shown; the Close action is reachable by keyboard (S-12). *(R1-14, ux-ui-designer, 2026-12-16)* |
| Form errors | `mat-error` linked by `aria-describedby`; on submit with errors, the error summary appears at the top of the dialog and takes focus; each entry links to its field (§9.7). |
| Character counters | Announced politely only near the limit (≥ 90%). |
| Expandable rows (money breakdown, history filter) | Buttons with `aria-expanded` and `aria-controls`. |
| Bars (ageing) | Decorative bars `aria-hidden`; the number and bucket label are text; the tile is a definition list or small table. |

### 9.4 Contrast and non-colour cues

- Text ≥ 4.5:1, large text ≥ 3:1, UI component boundaries and focus ≥ 3:1 (1.4.3, 1.4.11). Every pair used by the palettes was computed; results in §8.7.
- Every status, flag, payment state and error has text and an icon; tones only reinforce (1.4.1). Direction of messages uses arrows **and** the words "Outbound"/"Inbound". Demo controls are marked by the word "demo" and a dashed border, not only by colour.

### 9.5 Error announcement and time

- No time limits on any task inside the app; the 8-hour session expiry (design notes) returns the user to sign-in with "Your session has ended. Sign in again." and keeps the URL to return to.
- Nothing moves or auto-updates on its own (no polling, no carousel). All motion is short, follows `prefers-reduced-motion`, and never animates money (§8.8).

### 9.6 Reflow and zoom (400%) and breakpoints

| Viewport width (CSS px) | Typical cause | Layout |
|---|---|---|
| ≥ 1280 | Design target at 100% | As wireframed |
| 960–1279 | 110–130% zoom | Claim summary cards 2 columns; dashboard option B stacks money below operations when < 1100 |
| 600–959 | 150–200% zoom | Single column; action bar wraps, overflow actions move into "More actions ⋮"; filters wrap |
| < 600 (320 at 400%) | 400% zoom | Top bar collapses: search behind a search icon button, user menu stays; caseload tabs become a scrollable tab bar; dialogs full-screen; tables scroll horizontally inside a labelled scroll region (`role="region"`, `aria-label`, `tabindex="0"`) with the claim-number column sticky (WCAG 1.4.10 allows two-dimensional scrolling for data tables); all other content reflows without horizontal scrolling. |

Mobile and tablet devices are not supported (NFR-18); the breakpoints exist for zoom and reflow only.

*(T3.08 B-4, ux-ui-designer, 2026-12-17)* **Codes are never broken or truncated.** Claim numbers ("UK-MOT-000123") and payment references ("SIM-UK-MOT-000123-3", up to about 21 characters) that the SPA places in a cell or a line sit in their own element with `white-space: nowrap`. They are never cut, never end in an ellipsis and never break at their hyphens. A table that no longer fits scrolls inside its labelled region; a line of text wraps before or after the code. At 320 px the longest reference (about 170 px at body size) fits on a line by itself. ~~Recorded letter text in D-19 is the one exception: the SPA does not mark it up (D-19).~~ *(code audit T9.17a item 6, ux-ui-designer, 2026-12-17)* **Exceptions: text the SPA does not mark up.** Recorded letter text in D-19, the D-17 note prefill (an editable field value) and file notes in S-08f (user text) are shown as text, with no element around a code; a code in them is kept whole (nothing is inserted inside it), and a wrap after one of its hyphens is accepted (D-19, S-08c "Reference").

### 9.7 Accessible form field pattern

Every field in every dialog and form (S-01, S-07, D-02…D-21) follows this pattern. D-09 Set reserve and D-02 Ask for information are drawn with it.

| Part | Rule |
|---|---|
| Label | A visible label above the field, always (`mat-label` in an outlined `mat-form-field`). **A placeholder is never the label** and never carries information; fields have no placeholder text except the search example "e.g. UK-MOT-000123" in S-07, which only shows the number format; that field has the visible label "Find claim" to its left. |
| Required marker | Required fields end their label with " *". Each form starts or ends with the line "* Required" so the asterisk is explained. Screen readers get `required` / `aria-required="true"`; the asterisk itself is `aria-hidden`. Optional fields are not marked. |
| Helper text | Under the field in `on-surface-variant` (for example "10–1000 characters", "Today or later (today is 15 Dec 2026, UTC)"), linked with `aria-describedby`. Counters ("28 / 1000") sit at the right of the same line and are linked too (announced only near the limit, §9.3). |
| Error text | Replaces the helper text under the field, in `error` colour with a ✕ glyph, linked with `aria-describedby`; the field gets `aria-invalid="true"` and a 2 px `error` border. The text says what to do ("A follow-up date is required."). Errors show after the user leaves the field or submits, never while typing the first characters. *(T9.08 audit, 2026-12-16)* An empty required field keeps aria-required and its error text through aria-describedby; Material omits aria-invalid in that case. |
| Error summary (dialogs) | On submit with errors: a box at the top of the dialog body (error container, left accent bar, ✕ glyph) titled with the count ("1 field needs attention", "2 fields need attention"), listing each error as a link that moves focus to its field. The summary takes focus (`tabindex="-1"`, `role="alert"`), so it is announced at once. Field errors stay under the fields. The summary disappears when the errors are fixed and the user submits again. Server refusals use the same top position (§3.3) but are not field errors. *(T9.14 follow-up, ux-ui-designer, 2026-12-17)* The title is a counted text (§9.8): "{count} field needs attention" / "{count} fields need attention" (confirmed as built). The "* Required" line is one shared text (confirmed as built). |
| Focus ring | 2 px `primary` outline with a 2 px offset; 3:1 or more against the background (§8.7). Visible on fields, buttons, links, chips that are buttons, tabs, toggles and table links. |
| Hit targets | At least 24 × 24 CSS px for every pointer target (WCAG 2.5.8), including the icon buttons (search, show password, ⋮ row menu, ✕ Dismiss, expand ▸) and table links; buttons are 32 px high; small targets get at least 24 px of spacing from their neighbours. |
| Money inputs | The ISO code is a fixed **text prefix** inside the field ("GBP"), part of the accessible name ("New total, GBP"), not typed and not an icon. `inputmode="decimal"`; only digits and one decimal point (§8.4). The amount is never formatted while the user types. |
| Dates | `mat-datepicker`, typed or picked; the minimum is the business today from the server; the helper text states the rule. *(T9.14 follow-up, ux-ui-designer, 2026-12-17)* Helper "Today or later (today is {date}, UTC)", {date} being the business today in the display format. **Checks, in this order:** (1) text typed that does not read as a date → "Enter a date such as {example}." ({example} = business today in the display format); (2) empty → "A follow-up date is required."; (3) before business today → "The follow-up date must be today or later.". The first message is browser-only (the server never receives unreadable text), so its key is a client key, `claim.dialogs.followUpDate.notADate`, not a `mirror.*` key; (2) and (3) keep their `mirror.*` keys because the server returns the same English. **Datepicker labels** (accessible names of Material's calendar controls, from `common.datepicker.*`, confirmed as built): calendar "Calendar"; toggle button "Open calendar" / "Close calendar"; header buttons "Previous month" / "Next month", "Previous year" / "Next year", "Previous 24 years" / "Next 24 years"; period button "Choose date" (in the month view, "Choose month and year"). |
| Selects and radios | A visible group label (`fieldset` / `legend` or `aria-labelledby`); options are full words; a preselected value (for example the D-05 outcome) is shown as selected and can be changed. |
| Disabled versus read-only | Fields are read-only (not disabled) when their value matters to the reader, so they stay focusable and readable. |
| Shared control wording | *(T9.08 wording, 2026-12-16)* Exact English of the shared form controls and refusal parts: reason field helper "{min}–{max} characters" and counter "{count} / {max}" ("10–1000 characters", "28 / 1000"); amount field accessible name "{label}, {currency}" ("New total, GBP") and helper "Digits and one decimal point, {minorUnits} decimals" (D-09); file field button "Choose file…", helper "PDF, JPG or PNG, up to {megabytes} MB" with the configured limit (D-14), chosen-file row "{name} · {megabytes} MB" with the size to one decimal place ("estimate-northside.pdf · 2.0 MB"); in multiple mode (D-15, D-16, up to 3 files) each chosen-file row has a remove icon button whose accessible name is "Remove {name}" ("Remove estimate-northside.pdf"); on a NOT_ASSIGNEE refusal the button "Take over…" (§3.2 rule 2); on a stale change the button "Reload claim", and after a reload that removed the action the panel text "This action is no longer available on the updated claim." (§3.3); the ✕ icon button that closes a refusal banner has the accessible name "Dismiss". |


### 9.8 Counted text (plural forms)

*(T9.09/T9.11 follow-up, ux-ui-designer, 2026-12-17)* Text that contains a count has one resource entry per plural category, so each language can supply its own forms (H52). The category is chosen from the number with the browser's plural rules for the active language (`Intl.PluralRules`); `other` is always present and is the fallback. English needs `one` (exactly 1) and `other` (0, 2, 3 …). The count is always shown as a numeral, never as a word (not "once").

| Where | `one` (English) | `other` (English) |
|---|---|---|
| S-08 header Age, S-08a Claim age | "{days} day" ("1 day") | "{days} days" |
| S-08a Reopened | "{count} time" ("1 time") | "{count} times" |
| S-03 caption | "My open claims, {count} claim, sorted flagged first then by follow-up date" | "My open claims, {count} claims, sorted flagged first then by follow-up date" |
| S-04 caption | "Unassigned (Lodged), {count} claim, sorted oldest reported first" | "Unassigned (Lodged), {count} claims, sorted oldest reported first" |
| S-06 caption | "Closed claims, {count} claim, sorted newest closed first" | "Closed claims, {count} claims, sorted newest closed first" |
| S-05a caption *(T9.10 follow-up)* | "All open claims, {count} claim, sorted flagged first then by follow-up date" | "All open claims, {count} claims, sorted flagged first then by follow-up date" |
| Dialog error summary title (§9.7) *(T9.14 follow-up)* | "{count} field needs attention" | "{count} fields need attention" |
| S-04 footer | "{count} unassigned claim. Lodged claims carry no reserve, so no outstanding is shown." | "{count} unassigned claims. Lodged claims carry no reserve, so no outstanding is shown." |

Every form keeps its placeholder (`{count}` or `{days}`), the `one` form included, so it renders "1 day", "1 claim" and so on in English; translators must keep it too, because in some languages the `one` category covers numbers other than 1 (for example 21).

---

## 10. UI state guidance for the lead engineer

This section says **what each view needs and when it must refresh**. It does not define the Signal tree, services or contracts; those are in the low-level design.

### 10.1 Data each view needs

| View | Data needed | Freshness |
|---|---|---|
| Shell | Signed-in person (name, role), business today (UTC date), counts for tab labels (optional; may come with each list) | Today and person at sign-in; counts with each list load |
| S-03 / S-04 / S-05a / S-06 lists | One page of rows with flags computed at read time, total row count, per-currency outstanding totals for the whole filtered set, "as of" time; S-05a also the status counts and unassigned-Lodged count | On entry, on filter change, on Refresh, on return from a claim after any command |
| S-05b exposure summary | Counts by status, by flag, unassigned Lodged; per currency → market → line → cost type outstanding and incurred; "as of" | Same as lists |
| S-08 claim view | Header fields, flags, **allowed actions for this person**, the claim version used for stale checks, summary data, money per cost type (reserve, paid, outstanding, available to pay, incurred), policy excess, remaining excess, reserve floor per cost type, waiting payments, "loaded at" time | On entry, on Reload, **after every command** |
| S-08 sections | Reserve movements; payments with sub-states and links; documents; message threads; notes; letters; history (paged) | Lazy on first open of the section; the affected sections refresh after a command (10.2) |
| S-09 transfer | Waiting payments with masked payee labels and amounts; the claim version | On entry, after each send / reject / cancel |
| S-10 dashboard | All tiles for the current filters, "as of" | On entry, filter change, Refresh |
| S-11 approvals | Payments awaiting approval with threshold and trigger | On entry, Refresh, after each decision |
| Dialogs | D-09 needs current total and floor per cost type; D-10 needs allowed cost and payee types, market payees, available to pay and remaining excess, and, for step 2, gross, excess applied, net and available to pay after **only from the server payment preview** (E22, LD-06); the UI does no money arithmetic of its own (HLD-6.7). D-09 likewise takes its change preview and floor from the reserve preview (E21). Previews are informational; the command recomputes everything | Taken from the claim view as loaded; refreshed after a stale refusal |

### 10.2 What refreshes after a command

| Command | Refresh |
|---|---|
| Any status, reserve, follow-up, assignment or payment command (pick up, ask, received, approve, back, close, reopen, take over, set reserve, set follow-up, request, send, reject (demo), cancel, approve/reject payment) | Whole claim view (header, flags, allowed actions, version, money), the section the user is on, the history first page, and the payments and letters sections if loaded (a letter may have been produced). Lists are marked stale and reload when next shown. |
| Append (note, message, reply, document) | The affected section and history first page; the header flags (an inbound reply turns "Reply owed" on, an outbound message may clear it). The claim version used for stale checks is **not** advanced by appends (FR-113, AC-57.4). |
| Stale refusal | Nothing changes; "Reload claim" refreshes the claim view and keeps the open dialog's input. |

### 10.3 Optimistic versus confirmed updates

| Kind | Rule |
|---|---|
| **Money** (reserves, payment request, send, simulated rejection, cancel, Stretch 2 approve/reject, close with release) | **Confirmed only.** Never change a figure, payment state or balance until the server confirms. Show in-flight state on the control. If the outcome is unknown, show "Outcome not known yet" and offer only "Check status" (same instruction, same idempotency key). |
| Status and assignment changes | Confirmed only (the stale-version refusal is common in the demo; an optimistic status would lie). |
| Appends (note, message, reply) | May render optimistically as a greyed "Saving…" item at the top of the list; it becomes normal when confirmed, or is removed with the refusal shown in place if refused. Documents are confirmed only (upload must finish first, FR-76). |
| Lists and dashboard | Read-only snapshots with "as of"; no optimistic edits. |

### 10.4 Repeat-safety and staleness (UI obligations)

- **Every state-changing request carries an idempotency key** (HLD-6.3): every versioned command (status, assignment, follow-up, reserve and payment commands, including request, send, cancel and simulated rejection) and every append (note, message, reply, document). The key is created once per instruction (for payments, when the user reaches the confirm step), reused for every repeat of that same instruction, including "Check status" and retries after a lost response, and replaced only for a new instruction (FR-62, NFR-05). Previews change nothing and take no key.
- Every versioned command sends the claim version the view was loaded with (`If-Match`). After a successful own command the view adopts the new version and the claim summary **from the command response** (`ETag` and body), not from a later reload. Appends do not change the version (§10.2).
- Disable the primary button while a command is in flight and ignore further activations (double-click safety is UI and server; the server stays authoritative).
- The UI never computes a refusal itself except for format checks (empty fields, character counts, amount format, file type/size, date before today); every business guard comes from the server so wording stays identical (NFR-03).

---

## 11. Component inventory (Angular Material, standalone)

All components are standalone, use `input()` / `output()` and native control flow (`@if`, `@for` with `track`, `@switch`). Smart (container) components own data loading; presentational components receive data through inputs and emit intents through outputs. Names are indicative; the lead engineer fixes names, folders and the Signal tree in `design.md`.

| Component | Kind | Inputs (data in) | Outputs (intents out) | Material building blocks |
|---|---|---|---|---|
| `ShellComponent` | smart | — | — | `MatToolbar`, `MatTabNav`, `MatMenu`, `MatChip` |
| `LoginPageComponent` | smart | — | — | `MatCard`, `MatFormField`, `MatInput`, `MatButton` |
| `ClaimSearchComponent` | presentational | not-found message | `search(claimNumber)` | `MatFormField`, `MatInput`, `MatIconButton` |
| `CaseloadPageComponent` (one per list or configured) | smart | — | — | — |
| `ClaimTableComponent` | presentational | rows, column set, caption, loading | `openClaim(number)` | `MatTable`, `MatPaginator` |
| `ListFiltersComponent` | presentational | available filters, current values | `filtersChange` | `MatSelect`, `MatButton` |
| `CurrencyTotalsComponent` | presentational | list of {currency, amount} | — | — |
| `AsOfComponent` | presentational | timestamp, label | `refresh` | `MatIconButton` |
| `StatusChipComponent`, `FlagChipsComponent`, `PaymentStatusChipComponent` | presentational | status / flags / payment state | — | `MatChipSet`, `MatIcon` |
| `MoneyComponent` | presentational | amount, currency, signed? | — | — |
| `MoneyTableComponent` | presentational | per-cost-type balances, currency | — | `MatTable` |
| `ExposureSummaryComponent` | presentational | per-currency tree, measure | `measureChange` | `MatButtonToggle`, `MatTable` |
| `ClaimPageComponent` | smart | claim number (route) | — | `MatTabNav` |
| `ClaimHeaderComponent` | presentational | header data, flags, allowed actions, role | `action(kind)` | `MatButton`, `MatMenu` |
| `RefusalAlertComponent` | presentational | refusal message, optional next-step action | `nextStep`, `dismiss` | `MatIcon`, `MatButton` |
| `SummarySectionComponent`, `FinancialsSectionComponent`, `PaymentsSectionComponent`, `DocumentsSectionComponent`, `MessagesSectionComponent`, `NotesSectionComponent`, `LettersSectionComponent`, `HistorySectionComponent` | presentational (fed by the claim page) | section data, allowed actions | section intents (e.g. `cancelPayment(id)`, `retry(id)`, `addNote(text)`) | `MatCard`, `MatTable`, `MatList`, `MatExpansion` |
| `TransferPageComponent` | smart | claim number | — | `MatCard`, `MatButton` |
| `TransferCardComponent` | presentational | payment, in-flight/unknown state | `send`, `simulateRejection`, `retry`, `checkStatus` | `MatCard`, `MatProgressSpinner` |
| Dialog components D-02…D-21 | presentational dialogs (data via `MAT_DIALOG_DATA`, result via close value) | claim context, figures | submit / cancel | `MatDialog`, `MatFormField`, `MatSelect`, `MatRadio`, `MatDatepicker`, `MatCheckbox` |
| `DashboardPageComponent` (Stretch 1) | smart | — | — | `MatCard`, `MatSelect`, `MatButtonToggle`, `MatExpansion` |
| `ApprovalQueuePageComponent` (Stretch 2) | smart | — | — | `MatTable`, `MatButton` |
| `SkeletonComponent` | presentational | shape, rows | — | plain CSS (no library) |

---

## 12. Traceability: user story → screen / dialog

| US | Story (short) | Screens / dialogs |
|---|---|---|
| US-01 | Sign in as myself | S-01, S-02 (name and role), redirects to S-03 / S-05 |
| US-02 | Sign out; two people side by side | S-02 user menu, S-01, per-tab session |
| US-03 | Actions under my name | S-08h history author, S-08f note author, S-08e logged-by |
| US-04 | Manager read-only | S-05, S-06, S-07, S-08 (View only, no action bar), S-09 not reachable |
| US-05 | Only my actions | §3.2 matrix, S-08 action bar, non-assignee line |
| US-06 | My open claims | S-03 |
| US-07 | Unassigned list | S-04 |
| US-08 | Filter and flagged first | S-03, S-04, S-05a filters and order |
| US-09 | Totals per currency | S-03/S-05a footers, S-05b |
| US-10 | Last refreshed | AsOf on every list, S-05b, S-10 |
| US-11 | Closed claims list | S-06, S-08 closed banner |
| US-12 | Find by number | S-07, S-12 |
| US-13 | Claim summary | S-08 header, S-08a |
| US-14 | Contact details only on claim page | S-08a claimant card; lists show claimant name only |
| US-15 | History with links | S-08h; *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* S-08b, S-08c, S-08d, S-08e ("Focus from History", AC-15.3) |
| US-16 | Pick up | S-04 → S-08, D-01, F-01 |
| US-17 | Ask for / receive information | D-02, D-03 |
| US-18 | Approve | D-04, F-02 |
| US-19 | Back to assessment | D-06 |
| US-20 | Close as Settled | D-05, F-05 |
| US-21 | Close as Declined | D-05 |
| US-22 | Close as Withdrawn / Duplicate | D-05 |
| US-23 | Close unassigned Lodged | S-08 (Lodged) + D-05 |
| US-24 | Reopen | S-08 closed banner, D-07, F-05 |
| US-25 | Closed locked, appends allowed | S-08 closed state, D-14…D-17 |
| US-26 | Follow-up date | D-18, D-02 |
| US-27 | Reason length rule | All reason fields (§5 common rules) |
| US-28 | Non-assignee helps | Non-assignee line, appends, EC-02 placement |
| US-29 | Take over | D-08, F-06 |
| US-30 | Policy as reference; excess not yet deducted (AC-30.3, H51) | S-08a policy card; S-08 header excess warning; S-08b; D-05 step 2 |
| US-31 | Coverage alert | Flag chips, S-08a alert box, D-04 |
| US-32 | Set reserves, floor | D-09, S-08b, F-03 |
| US-33 | Derived figures | MoneyTable (S-08a, S-08b) |
| US-34 | Indemnity payment with excess | D-10, F-04 |
| US-35 | Expense payment in assessment | D-10 |
| US-36 | Payment refusals | D-10 refusals |
| US-37 | Repeated / simultaneous requests | D-10 repeat safety, S-09 unknown outcome, §10.4 |
| US-38 | Send on transfer page | S-09, D-11 |
| US-39 | Simulated rejection and retry | S-09, D-13, D-10 retry mode, F-04 |
| US-40 | Cancel payment | D-12, S-08c row menu |
| US-41 | Permanent payment record | S-08c |
| US-42 | Mistaken Confirmed payment | S-08c "Record as made in error…" → D-17 pre-filled |
| US-43 | Attach typed document | D-14, S-08d |
| US-44 | File rules | D-14 browser and server refusal |
| US-45 | Documents kept, viewable | S-08d |
| US-46 | Message a repairer | S-08e, D-15 |
| US-47 | Log a reply | S-08e, D-16 |
| US-48 | File notes | S-08f, D-17 |
| US-49 | Claimant letters | S-08g, D-19, D-04 / D-05 / D-11 letter lines |
| US-50 | Repairer payment advice | S-08g, D-19 |
| US-51 | Letter failure visible | S-08h "Letter not produced" entry |
| US-52 | Needs-attention flags | Flag chips (§8.2) on lists and S-08 header |
| US-53 | All open claims for the Manager | S-05a, S-01 redirect |
| US-54 | Exposure per currency | S-05b |
| US-55 | Counts and unassigned Lodged | S-05a count strip, S-05b counts |
| US-56 | Audit record | S-08h |
| US-57 | Stale change refused | §3.3, D-22, F-07 |
| US-58 | Updated claim after every action | §10.2, F-03, F-04 |
| US-59 | ISO code, no cross-currency totals | §8.4 everywhere |
| US-60 | INR grouping | §8.4 |
| US-61 | Amount entry | D-09, D-10 amount input |
| US-62 | Dates and Today | §8.5, S-02 Today label, D-18 min date |
| US-63 | Fictional data, no bank details | S-01 demo banner, S-09 masked labels |
| US-64 | Demo scenarios | (data; every scenario is visible through S-03…S-09) |
| US-65 | Manager dashboard (Stretch 1) | S-10, §7 |
| US-66 | Manager approves / rejects (Stretch 2) | S-11, D-20, D-21, F-09 |
| US-67 | Working with approval states (Stretch 2) | S-08c sub-rows, S-09 cards, D-10 notice, D-12 |
| US-68 | Manual claimant email (Stretch 3) | D-15 claimant recipient, S-08e claimant thread |
| US-69 | IN motor surveyor advisory (Stretch 4) | S-08 header advisory chip (§8.2) |

---

## 13. Open Questions

For product owner sign-off unless marked otherwise. Each has a recommendation so the build is not blocked.

**Code audit T9.16 follow-up (2026-12-17).** *(code audit T9.16, ux-ui-designer, 2026-12-17)* Ruled by ux-ui-designer, from the lead-engineer code audit of T9.16 (design.md "code audit T9.16", item 3). No open question for the product owner.

- **Snackbars confirmed:** D-09 "{costType} reserve updated." and "Reserve unchanged; nothing was recorded."; D-10 "Payment #{paymentNumber} requested." and "Payment requested." (§3.3, D-09 "Success copy", D-10 "Success copy"). The §3.3 example "Reserve updated" now reads "Indemnity reserve updated.". Why: a claim has a reserve per cost type, so the message names which one; the unchanged text matches the D-09 preview wording; the payment texts follow D-11, D-12 and D-13.
- **"Choose a payee." confirmed** (D-10 "Payee error"): it says what to do, like "Choose a document type.".
- **Hints:** the wireframe's bracketed notes are on-screen hint text, under the group or field (§9.7). "Indemnity only on an approved claim" shows only when Indemnity is not offered. "Expense: Vendor only" and "Only payees in market {market} are listed" are confirmed. "Expense only, optional" changes to "Shown with the cost type, as in Expense · Surveyor". Both radio-group hints are linked with `aria-describedby`. The gross note "the invoice amount before excess" is struck, not built: the step 2 figures explain it before saving.
- **Texts with no earlier wording:** "None", "Working out the figures…", "Couldn't work out the figures." and "Couldn't work out the change." are confirmed. "Couldn't load the payees." changes to "Couldn't load the payees. Close this dialog and try again.".
- **Accessibility changes (no text):** the payees-failed line gets `role="alert"`; the D-10 step 2 figures area becomes a polite live region with `aria-busy` while working, as in D-09.
- **`en.json`:** two changed values, `claim.dialogs.requestPayment.expenseLabelHint` and `claim.dialogs.requestPayment.payeesLoadFailed`; no new keys. The other changes affect only the template: the cost-type hint condition, the two `aria-describedby` links, `role="alert"` and the live region.

**D-14 upload feedback (2026-12-17).** *(product-owner decision U-2026-12-17-C, ux-ui-designer, 2026-12-17)* From the code audit T9.18 item 5 question; the product owner chose "Busy button only".

- **Decision: no upload progress bar in the MVP.** "Upload progress bar for large files" is struck from D-14. The busy primary ("Saving…" with the spinner, `aria-busy`, Escape blocked, second clicks ignored) is the in-flight feedback (D-14 "In-flight feedback").
- **Later item (not MVP):** a progress bar for slow networks on a hosted deployment; needs a lead-engineer design (upload progress in the command submission), `software-architect` review and a task.
- **`en.json`:** no new keys and no changed keys; nothing to build (T9.18 already shows the busy primary).

**Code audit T9.17a follow-up (2026-12-17).** Ruled by ux-ui-designer, from the lead-engineer code audit of T9.17a (design.md "code audit T9.17a", items 1 and 6). No open question for the product owner.

- **Decision: payment-step success uses the §3.3 snackbar; no exception** (audit item 1). D-11, D-12 and D-13 confirm success with the base snackbar (5 s, polite) and with nothing else, so a screen reader hears the message once. Why: §3.3 already said "any command" and gave a D-11 example; one pattern for every command; the changed row or card, where focus returns, stays the lasting evidence. Built in T9.17b (lead-engineer's follow-up).
- **Copy added:** D-12 "Payment #{paymentNumber} cancelled."; D-13 "Payment #{paymentNumber} marked as Failed (simulated rejection)."; D-11 unchanged, "Payment #{paymentNumber} sent." (§3.3, D-12, D-13). The D-13 text names the status "Failed" as on the chip and keeps "simulated", as the S-08c sub-row "Simulated rejection" does. English only, in `en.json` with the payment number as a parameter (H52).
- **Decision: the D-17 prefill and file notes are an exception to the reference nowrap rule** (audit item 6). The prefill is the value of an editable text field, which cannot hold an element; the saved note is user text. Both are treated like the D-19 recorded letter text: the reference is put in whole with nothing inserted inside it, the text wraps normally, a wrap after a hyphen is accepted, and the SPA adds no markup to notes. Why not "apply the rule once the note is displayed": the user may edit or remove the reference, so finding it again would mean parsing user text, and D-19 already set the rule for recorded text (S-08c "Reference" and "Row menu", §9.6). Built in T9.18 (D-17).
- **`en.json`:** two new keys for the D-12 and D-13 snackbar texts (names are the lead-engineer's); no changed keys.

**Payment reference length (T3.08 B-4, 2026-12-17).** *(T3.08 B-4, ux-ui-designer, 2026-12-17)* The simulated reference is now `SIM-{claimNumber}-{paymentNumber}` (design.md "Port signatures of T3.08", B-4), up to about 21 characters, for example "SIM-UK-MOT-000123-3". `SIM-000123` in this spec and in AC-42.1 was only an example.

- **Examples updated:** §3.3, §4.0, the S-08c wireframe (the Reference column is wider) and row-menu prefill, the S-08h wireframe and entry copy, the S-09 wireframe and the F-04 flow.
- **New rules:**
  - S-08c "Reference": shown in full, on one line, never truncated; the table scrolls inside its region rather than wrap the reference.
  - S-09 "Send payment": the confirmed line wraps only at " · ", never inside the reference.
  - D-19: the letter text is shown as recorded; a break after a hyphen in the reference is accepted.
  - §9.6: codes are never broken or truncated.
- **D-11:** the success message as built is "Payment #{paymentNumber} sent." and has no reference, so it needs no change; the §3.3 example now matches it.
- **`en.json`:** no new keys and no changed keys.

**History focus and MVP reductions (2026-12-17).** *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)* Changed by ux-ui-designer, from the product-owner decisions U-2026-12-17-A and U-2026-12-17-B (logged as H57 in `00-system-design-notes.md`) and the lead-engineer LLD in design.md "History focus hint (AC-15.3)" and "code audit T9.12", "For the `ux-ui-designer`", item (5a).

- **Row focus from History (U-2026-12-17-A, AC-15.3):** "View payment", "View movement", "View message" and "View document" open the section and move focus to that exact row, scrolled into view. Payments rows are not expanded. Messages first select the thread that holds the message. "View note" and "View claim" keep their section-level and claim-level arrival. Letters keep D-19 ("View letter" opens D-19, "View letters" opens the Letters section). Changed: S-08b, S-08c, S-08d, S-08e and S-08h (Links).
- **Focus style (decision):** while a row reached this way has focus (`:focus`, which also covers `:focus-visible`), it shows a 2 px `primary` outline inset by 2 px and the `--py-row-highlight` fill. Both go when focus leaves. There is no separate highlight and no added text. **`--py-row-highlight` is reused, not retired**, and the outline is the indicator. Contrast rows were added to §8.7. The rule is in §9.2 ("Focused row"), and §8.8 has a no-smooth-scroll rule.
- **MVP reductions confirmed (U-2026-12-17-B):**
  - no separate movement-row highlight from History (S-08b);
  - no link from a release movement to its close (S-08b);
  - "View history" opens History unfiltered (S-08c; OQ-UI-21 resolved);
  - the payee reads "{name} ({payee type})" with the Expense label, and no vendor-type abbreviation (S-08c);
  - no "As of" line in History (S-08h);
  - no "Set reserve" highlight after D-07 (D-07).
  Most of these were already in the T9.12 and T9.15 follow-ups below; they are now marked as product-owner decisions.
- **Traceability:** US-15 now also maps to S-08b to S-08e (§12).
- **`en.json`:** no new keys and no changed keys. The link texts are unchanged, and the focus adds no text.

**T9.15 follow-up (2026-12-17).** Changed by ux-ui-designer, from the lead-engineer code audit of T9.15 (D-05, D-07, D-08).

- **D-05 Declined letter line** (audit item 3): "A Declined letter will be recorded to {name}, naming the complaints body {complaintsBody}.", {complaintsBody} = E03 `MarketDto.ComplaintsBody` as sent; replaces "…, ending with: …" in the step 2 wireframe (D-05 Letter line).
- **D-05 step 1 checks** (audit item 4): a missing decline reason or original claim number is shown in step 1, under the field and in the error summary, with `mirror.DECLINE_DETAILS_REQUIRED.Detail` and `mirror.DUPLICATE_ORIGINAL_INVALID.Detail` (verbatim LLD-2.7); step 2 is not entered. The step 2 refusal list keeps both for server refusals (D-05 Step 1 checks, Refusals).
- **D-07 after success** (audit item 7): the Financials section opens; "Set reserve highlighted" is withdrawn (no highlight in the MVP) (D-07).
- **Copy confirmed as built** (audit item 9): the three snackbars "{claimNumber} is closed as {outcome}.", "{claimNumber} is reopened and assigned to you.", "You took over {claimNumber}. You are now the assignee."; "No reserve is left to release."; the D-07 lead without an assignee "Closed as {outcome} on {date}."; the D-05 hint "Shown in the Declined letter. Internal reasoning belongs in a file note, never here."; the D-08 "What stays the same" parts and the `staysWaiting` / `canSendOrCancel` plural families (D-05, D-07, D-08 tables).
- **D-08 separators:** " · " and ", " move from the component into `en.json` (H52).
- **`en.json` edits for scheduling:** changed `claim.dialogs.closeClaim.declinedLetter` "A Declined letter will be recorded to {name}, naming the complaints body {complaintsBody}."; new `mirror.DECLINE_DETAILS_REQUIRED.Detail` "Choose a decline reason and write the explanation for the customer."; new `mirror.DUPLICATE_ORIGINAL_INVALID.Detail` "The original must be another claim on the same policy, not itself a duplicate."; new `claim.dialogs.takeOver.partSeparator` " · "; new `claim.dialogs.takeOver.listSeparator` ", ". All other T9.15 keys are kept.

**T9.14 follow-up (2026-12-17).** Changed by ux-ui-designer, wording the status dialogs built in T9.14 (D-01, D-02, D-03, D-04, D-06, D-18).

- **D-18 prefill:** the field starts with the claim's current follow-up date when that date is today or later, otherwise empty; the same rule as D-02 (OQ-UI-20) (D-18 detail).
- **D-06 detail added:** wireframe, lead "The claim moves back to In assessment.", primary button "Move back to assessment", snackbar "{claimNumber} is back In assessment." (D-06 detail).
- **D-18 detail added:** title, field, helper, prefill, errors, button and snackbar "Follow-up date set to {date}." (D-18 detail).
- **Snackbars worded:** D-04 "{claimNumber} is approved."; D-03 "Information received. {claimNumber} is back In assessment."; D-01 "You picked up {claimNumber}. It is now In assessment and assigned to you." confirmed as built (§5 table, D-04).
- **D-02 lead** "The claim moves to Awaiting information until the information arrives." confirmed as built (D-02 Lead).
- **Dialog titles:** pattern "{Action} {claimNumber}", confirmed as built for the four T9.14 dialogs (§5 intro).
- **Shared texts confirmed as built:** "Saving…" (M-07), "* Required", the error-summary title as a counted text "{count} field needs attention" / "{count} fields need attention" (§9.7, §9.8), the date helper "Today or later (today is {date}, UTC)", and the eleven datepicker labels (§9.7 Dates).
- **Decision: unreadable date text gets its own message.** Today text that is not a date shows "A follow-up date is required.", which is wrong for a user who did type something and does not say what to type (WCAG 3.3.1, 3.3.3). New message "Enter a date such as {example}." ({example} = business today in the display format), checked before "required". It is browser-only, so it is a client key, `claim.dialogs.followUpDate.notADate`, not a `mirror.*` key (D-02 Errors, D-18 Errors, §9.7 Dates).
- **`en.json` edits for scheduling:** new `claim.dialogs.followUpDate.notADate` "Enter a date such as {example}."; no other key changes.

**T9.17 pre-start ruling (2026-12-17).** Ruled by ux-ui-designer before T9.17 (S-09, D-11 to D-13).

- **S-09 payee:** "{name} ({payee type})", the same as S-08c ("Kestrel Surveys (Vendor)"; was "Kestrel Surveys (Vendor·Surveyor)"). Contract basis: S-09 reads E11 `ClaimSummaryDto.Payments` through `ClaimStore.waitingPayments` (design.md `TransferPageComponent` row); there is no transfer read endpoint, and `PaymentSummaryDto` has `PayeeType`, `PayeeName`, `PayeeMaskedLabel` and `ExpenseLabel` but no vendor type. The vendor type is only on `VendorDto.Type` (reference data), which S-09 does not load. S-08c and S-09 therefore use one format. Showing the vendor type stays a product-owner scope question (a new `PaymentSummaryDto` field), as recorded for S-08c.
- **S-09 card title:** the Expense label goes in the card title, "Payment #5 · Expense · Surveyor", matching the S-08c cost type column.
- **"Requested … by Adjuster A" removed:** the card shows the requested time only, because `PaymentSummaryDto` does not say who requested the payment.
- **Wireframe redrawn:** the cards now fit the frame; the demo control strip is on its own line, with the full button label "Simulate bank rejection (demo)" on both cards (the abbreviation "Simulate bank rej." is withdrawn); the label column is aligned on both cards.
- **`en.json`:** no new keys and no changed keys for this ruling. S-09 uses the existing `claim.sections.payments.payeeWithType` and `claim.sections.payments.costTypeWithLabel`, with `enum.payeeType.*`, `enum.costType.*` and `enum.expenseLabel.*`. T9.17 adds its own page and dialog texts as usual.

**T9.10 follow-up (2026-12-17).** Changed by ux-ui-designer, from the lead-engineer code audit of T9.10.

- **S-05b follows the list filters** (OQ-UI-11 as answered; audit B-2): filter bar on both sub-views; new "Filtered: {filters}" line on S-05b, parts "status {status}", "market {market}", "assignee {name}" joined with ", ", only when a filter is active (S-05b wireframe, Filtered label).
- **S-05b totals** (audit B-1): new "Total ({currency})" column per line; the currency total row shows Indemnity, Expense and Total, all server figures (S-05b Columns and totals).
- **S-05b empty:** "No open claims match these filters." kept (now accurate); "No open claims." when no filter is active.
- **S-05a:** "Open {count}" is the server's `OpenCount`; counts cover the filtered set; the "Sorted:" line is drawn in the wireframe.
- **Plural forms:** S-05a caption gets `one` / `other` forms (§9.8).
- **Copy confirmed as built:** "Sorted: flagged first, then follow-up date", "Loading all open claims", "No open claims.", "All open claims view", "{label} {count}", "{measure} per market and line, {currency}", "Market and line", "{market} {line}", "By status:", "Show", "{currency} total".
- **`en.json` edits for scheduling:** `caseload.open.caption` becomes `caseload.open.caption.one` / `.other`; new `caseload.open.summary.total` "Total ({currency})", `caseload.open.summary.filtered` "Filtered: {filters}", `caseload.open.summary.filter.status` "status {value}", `caseload.open.summary.filter.market` "market {value}", `caseload.open.summary.filter.assignee` "assignee {value}", `caseload.open.summary.filter.separator` ", ".

**Changed 2026-12-17 (T9.12 follow-up, ux-ui-designer, from the lead-engineer code audit of T9.12).**

- **S-08c "View history"** opens the History section unfiltered (was "filters the History section to this payment"); a per-payment filter is OQ-UI-21.
- **S-08h "As of" removed** (FR-17 covers the lists; E12 has no server time). No requirement raised.
- **S-08b:** release movements have no link to their close (E13 does not name it; History's "Claim closed" entry lists the releases). The floor line reads "Lowest reserve allowed (paid and waiting): Indemnity {amount} · Expense {amount}", matching D-09 and EC-14. The empty state is "No reserve set yet." plus a Set reserve button when the action is allowed. No row highlight from History (section links only).
- **S-08c payee:** "{name} ({payee type})"; no vendor-type abbreviation (not in `PaymentSummaryDto`); the Expense label stays in the cost type column ("Expense · Surveyor").
- **S-08h copy worded:** the Show groups (DuplicateRecorded and FollowUpDateSet under Status and assignment, NotificationFailed under Communication), the entry formats, and the rules for "View entry", "View letter" (one letter → D-19) and "View letters" (two or more → Letters section); no recipient names (FR-112).
- **Copy confirmed as built:** the Financials, Payments and History captions, hidden headings, loading and failure texts, the payment row-menu and state-history names and lines, "No history entries.", "No entries of this kind among those loaded.", "Yes"/"No".
- **`en.json` edits for scheduling:** `claim.sections.financials.floor` changes to "Lowest reserve allowed (paid and waiting): Indemnity {indemnity} · Expense {expense}"; new `claim.sections.history.viewLetter` "View letter" and `claim.sections.history.viewLetters` "View letters" (T9.12b).

| ID | Question | Recommendation | For |
|---|---|---|---|
| ~~OQ-UI-21~~ (resolved: unfiltered for the MVP, U-2026-12-17-B; *(U-2026-12-17-A/B, ux-ui-designer, 2026-12-17)*) | **Per-payment History filter.** S-08c "View history" was drawn as filtering History to one payment. A client-side filter can miss entries not yet loaded (E12 is keyset-paged), so an exact filter needs a new E12 parameter (scope). | Not in the MVP: "View history" opens History unfiltered. Raise as an E12 scope change at a later gate only if adjusters ask for it. | Product owner |

**Changed 2026-12-17 (T9.13 follow-up, ux-ui-designer, from the lead-engineer code audit of T9.13).**

- **Documents download only** (SEC-08, LD-20): the button reads "Download" ("Download {name}"); the failure text is "Couldn't download the document." (S-08d, S-08e).
- **No "Via" column** in S-08d (not in FR-73 or AC-43.1; no requirement gap raised).
- **Appends from the claim header only:** ~~"Add note"~~ "Add file note" *(code audit T9.18 item 4)*, "New message", "Log repairer reply", "Attach document" open D-17, D-15, D-16, D-14; no section buttons or inline composers (S-08 frame, S-08d…S-08f, §5 table).
- **D-19 link** opens the History section and reads "Open History" (was "View history entry").
- **Copy confirmed as built:** empty texts, load-failure texts, the hidden "Actions" column header, "Threads", the D-19 labels, the message, note and recipient line formats, "View {subject}", and the size text.

**Changed 2026-12-17 (T9.09/T9.11 follow-up, ux-ui-designer, from the lead-engineer code audit of T9.09 and T9.11).**

- **Rows per page:** removed. Every list pages by a fixed 25 rows (T9.07 ruling (2)); the paginator shows the range and page buttons only (S-03 Paging; S-03 and S-05a wireframes).
- **⋮ menu:** holds only Back to assessment…; Take over… stays in the non-assignee line and Reopen… in the closed banner; Close claim is a menu of the allowed outcomes; no ⋮ when it would be empty (S-08 Action bar, Non-assignee).
- **Copy confirmed as built:** "Loading unassigned claims", "Loading closed claims", the S-04 and S-06 captions, "Claim actions", "More actions", "Close claim", "Claim sections", "Warning:" (S-04, S-06, S-08, §9.3).
- **Copy changed:** "— Unassigned" becomes "Unassigned" (header and S-05a); no follow-up date shows "—" hidden from screen readers plus the hidden text "None" (S-08 Header); S-04's load error is "Couldn't load the claims." (S-04).
- **Plural forms:** new §9.8 with `one` and `other` English forms for claim age, reopen count, the three list captions and the S-04 footer.

**Resolved 2026-12-15.**

**Resolved 2026-12-15 (visual design, product owner):**
- OQ-UI-15: palette **B "Indigo Ledger"**.
- OQ-UI-18: no dark mode in the MVP. The palette B dark scheme stays specified as "next" in the README.
- OQ-UI-16: each reopen line in the Quality tile shows its claim number as a link to the claim. The dashboard stays read-only.
- OQ-UI-17: money tiles in currency-code order. This is not a preference: DOM-17 and FR-104 forbid ranking or comparing amounts across currencies, so "largest outstanding first" is not allowed.
- OQ-UI-20 (UI default, orchestrator): the D-02 snackbar reads "Information requested. Follow-up {date}."; the follow-up date is prefilled with the claim's current follow-up date when that is today or later, otherwise empty.


- **Product owner:**
  - OQ-UI-01: period applies to activity tiles only (decision H46; DOM-93, FR-133, AC-65.15).
  - OQ-UI-02: Option B, split view.
  - OQ-UI-05: show the demo account names on sign-in, never the password.
- **Orchestrator, recommendations adopted as UI defaults:**
  - OQ-UI-03 as recommended.
  - OQ-UI-04: readable chip labels, approved refusal text unchanged.
  - OQ-UI-06: newest first, with a toggle.
  - OQ-UI-08: one neutral tone for all seven flags, because the rules treat the flags as equally urgent; the icon and text still differ.
  - OQ-UI-09: checkbox.
  - OQ-UI-10: not in the MVP.
  - OQ-UI-11: follows the filters, with the label.
  - OQ-UI-12: "Not applicable for market {X}".
  - OQ-UI-13: "10:15 UTC".
- **Routed to the design owners:**
  - OQ-UI-07 to `solution-architect` (HLD).
  - OQ-UI-14 to `lead-engineer` (LLD).


**Changed 2026-12-15 (wireframe review, decisions H47–H49, visual design).**

- **Wireframe review fixes** (orchestrator decisions):
  - One sample book for the whole spec (§4.0): claim UK-MOT-000123 and the 10-claim open book. Every screen, dialog, flow and the dashboard now use the same figures, and they hold under the reserve floor, excess and "waiting" rules (DOM-08, DOM-68, DOM-88, DOM-91).
  - S-05b and the S-10 dashboard flag counts agree.
  - §8.2: one neutral tone for all seven flags.
  - The Manager's display name is "Manager · Claims Manager" (§3.1).
  - New D-02 Ask for information.
  - D-05: the outcome chosen in the Close menu is preselected and can be changed; only that outcome's fields show.
  - S-07: the not-found message is a strip under the top bar, announced through a polite live region. Superseded by H55 (2026-12-16): the claim page shows S-12 instead of a strip.
  - S-11: "Requested by" column.
- **Contradictions found and fixed on the way:**
  - The sample claim is Approved, because Indemnity payments need Approved (DOM-09).
  - D-05 uses IE-MOT-000170, because UK-MOT-000123 cannot be closed while payments are waiting (FR-33).
  - D-02 and D-22 use AU-MOT-000123 (In assessment).
  - Tab and list counts now match the book.
- **Dashboard money tiles:** they are now ordered by currency code. The old rule ordered them by outstanding amount, which compared amounts in different currencies (FR-104).
- **H47, H48:** the Quality tile lists each reopen with its reason text and the total. Period-based tiles say "claims reported in {period}" (§7.1, §7.3, S-10).
- **H49:** up to 3 documents per repairer message (D-15, D-16).
- **Visual system:**
  - Palettes A, B and C with Material 3 tokens (§8.6).
  - Computed contrast results (§8.7).
  - Motion (§8.8).
  - The accessible field pattern (§9.7). The search field now has a visible "Find claim" label.
  - The frames in wireframes/ are now in colour (palette B) and replace the grey set.
- **SAR-4-02 (History paging):** the S-08h paging button follows the order ("Show older" when newest first, "Show newer" when oldest first; it was "Load older entries"), and switching the order reloads the history from the start.
- **H51 (excess not yet deducted, AC-30.3):** a warning strip in the S-08 header under the flags, on every section and for every role (warning tone, icon and text, not a flag, blocks nothing); "⚠ not yet deducted" next to Remaining excess in S-08a and S-08b; the same warning in D-05 step 2 above the buttons, with Close claim enabled. A variant of UK-MOT-000123 in §4.0 illustrates it, with two new frames.

| ID | Question | Recommendation | For |
|---|---|---|---|
| ~~OQ-UI-15~~ (resolved: B) | **Palette:** A "Harbour", B "Indigo Ledger" or C "Spruce & Copper" (§8.6)? | **B**: its brand hue never resembles a status or semantic colour, and it has the highest contrast on buttons and links. All three pass every contrast check. | Product owner |
| ~~OQ-UI-16~~ (resolved: link) | **Claim number in the reopen list** (H47 asks for reason text and count). | Add the claim number as a link to S-08, read-only for the Manager, so a reopen can be checked. Drawn in S-10. | Product owner |
| ~~OQ-UI-17~~ (resolved: DOM-17, FR-104) | **Order of the dashboard money tiles:** currency-code order, first two expanded (this spec), instead of "largest outstanding first" (compares currencies). | Currency-code order. | Product owner |
| ~~OQ-UI-18~~ (resolved: next) | **Dark scheme.** Defined for B only (§8.6.2). | Not in the MVP; light only. | Product owner |
| OQ-UI-19 | **What the claim section counts count:** "Messages (3)" counts messages, not threads; "Documents (3)" counts files, including message attachments. | As written. | `lead-engineer` |
| ~~OQ-UI-20~~ (resolved: UI default) | **D-02 copy and prefill:** snackbar "Information requested. Follow-up {date}."; follow-up date prefilled when today or later. | As written. | Product owner |


**Questions raised before 2026-12-15.**

| ID | Question | Recommendation | For |
|---|---|---|---|
| OQ-UI-01 | **Dashboard period filter on "stock" tiles.** FR-133 filters the dashboard by period (reported date, default current month). Applied literally to open-claim tiles, the default view would hide every open claim reported before this month, so the 31–90 and >90 ageing buckets would always be empty and outstanding would be understated. | Apply the period only to flow measures (pick-up within 48 h, reopen rate and reasons, outcome mix, average days to close, failed payments in period) and mark them "ⓟ"; workload, ageing, flags, past-deadline, follow-ups overdue, IN 30+ days, outstanding/paid/incurred and waiting payments describe the current open book and ignore the period. | Product owner (+ SME if wanted) |
| OQ-UI-02 | **Dashboard layout:** A (single overview), B (split: operations / money) or C (tabs)? | **B** (§7.5). | Product owner |
| OQ-UI-03 | **Currency code in dense per-currency tables** (S-05b, dashboard money tiles). Every cell with its code is safest but noisy. | Keep the code in every cell on claim pages and lists (as specified). In per-currency summary tables, allow the code in the tile title, every column header and every total row, with the code in each cell's screen-reader text (AC-54.1 is written this way). Confirm which. | Product owner |
| OQ-UI-04 | **Status labels.** Chips read "In assessment", "Awaiting information", but the approved refusal text says "That step isn't allowed from InAssessment." | Keep the readable chip labels and the approved refusal text unchanged; or, if the PO prefers one form, use the code form in both. | Product owner |
| OQ-UI-05 | **Demo account hint on the sign-in page** ("Demo accounts: adjuster.a · adjuster.b · manager"; password not shown). | Show the account names only; password in the README. | Product owner |
| OQ-UI-06 | **History default order.** FR-21 says "in time order". | Newest first by default with an "Oldest first" toggle (long histories, recent events matter most). | Product owner |
| OQ-UI-07 | **Static assets:** Roboto and Material Symbols must be served locally (no runtime CDN) for an offline local run. Is a font/icon package an approved dependency? | Decide in the HLD; this spec assumes local static assets and no other icon library. | `solution-architect` |
| OQ-UI-08 | **Flag tone groups** (critical / warning / info) imply urgency differences the rules do not state (sorting treats all flags alike). | Keep the groups as a visual aid only, or use one neutral tone for all seven flags if the PO or SME prefers. | Product owner / `insurance-domain-expert` |
| OQ-UI-09 | **Claim-number confirmation before attaching** (FR-74): checkbox showing the number, or typing the number? | Checkbox with the claim number in bold (faster; typing adds friction on every upload). | Product owner |
| OQ-UI-10 | **Row-level "Pick up" in Unassigned (Lodged).** Faster triage, but the adjuster picks up without seeing the claim. | Not in the MVP; pick up from the claim page. | Product owner |
| OQ-UI-11 | **Exposure summary and list filters.** Should the S-05b summary follow the active status/market/assignee filters? | Yes, with a visible "Filtered: …" label; unfiltered by default. | Product owner |
| OQ-UI-12 | **IN 30+ days tile when the market filter excludes IN.** | Keep the tile and show "Not applicable for market {X}". | Product owner |
| OQ-UI-13 | **Time label in the stale message.** FR-122 requires a time label; the approved message shows "at 10:15". | Render `{time}` as "10:15 UTC" (label added by the UI formatter; message text unchanged). | Product owner |
| OQ-UI-14 | **Payment identifier.** Users need to refer to a payment before it has a `SIM-` reference (e.g. "Retry of #2"). | A per-claim payment number (#1, #2…) shown in the UI; the data source is decided in the LLD. | `lead-engineer` |
