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

Each tab label carries a count where it helps triage: "My open claims (6)", "Unassigned (Lodged) (3)", "Awaiting approval (2)". Counts come from the same load as the list and show their "as of" time on the page.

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
- **User menu** (mat-menu): name, role, "Sign out". The button reads "{name} · {role}": "Adjuster A · Adjuster", "Adjuster B · Adjuster", and for the Manager "Manager · Claims Manager" (display name "Manager"; wherever this spec writes `{Manager}`, the text is "Manager"). The browser tab title is "{Person} · {Page} · ProtectYou Claims Workbench" so the two side-by-side windows of the concurrency demo are easy to tell apart (FR-05, AC-02.2).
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
4. Closed claims show a banner "Closed — {Outcome} on {date}. Reason: {reason}." and only Reopen and Appends (FR-22, FR-37).
5. If a request is refused anyway (stale view, figure-dependent guard, or any hand-crafted request), the refusal is shown in place (§3.3).

### 3.3 Where refusals, confirmations and feedback appear

| Situation | Placement | Component | Announced as |
|---|---|---|---|
| Refusal of an action submitted from a dialog | Top of the dialog body, above the fields, with an error icon and the verbatim message; the user's input is kept; focus moves to the message | Inline alert block inside `mat-dialog-content` | `role="alert"` (assertive) |
| Refusal of a one-click action (Pick up, Information received, Send payment, Simulate bank rejection) | Banner directly under the claim action bar (or on the transfer card that was acted on); stays until dismissed or the claim is reloaded | Inline alert banner | `role="alert"` |
| Field validation before submit (empty reason, too many decimals, date before today) | Under the field | `mat-error` inside `mat-form-field` | Field `aria-describedby`; summary alert on submit |
| **Stale change** (`Updated by {name} at {time}. Review the changes and try again.`) | Same place as other refusals, plus a **Reload claim** button. After reloading, the dialog (if any) stays open with the user's input kept; if the action is still allowed the user can submit again (AC-57.5); if not, the dialog says "This action is no longer available on the updated claim." and offers Close | Alert + button | `role="alert"` |
| Success of any command | The updated claim is shown (FR-115) and a short snackbar confirms ("Reserve updated", "Payment sent: SIM-000123") | `MatSnackBar`, 5 s, with no action needed | polite live region |
| Long-running command | Submit button shows a spinner and the label changes ("Sending…"); the dialog cannot be closed by Escape while in flight; second clicks are ignored | `mat-progress-spinner` (diameter 18) in button | `aria-busy="true"` on the dialog |
| Network failure / outcome unknown (payment instruction) | Card or dialog shows "Outcome not known yet. Checking…" and a **Check status** button that repeats the same instruction (same idempotency key). No "Request again" or "Send again" control appears until the outcome is known | Inline status block | `role="status"` |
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
| Payment #3 | Indemnity · Jane Doe (Claimant) · gross 1,500.00, excess 500.00, net 1,000.00 · requested 13 Dec 2026, 10:00 · **Confirmed** 13 Dec 2026, 10:05 · SIM-000123 · claimant payment advice recorded |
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
| Failure | One generic message, identical for wrong name and wrong password: "Sign-in failed. Check your details and try again." (FR-04, AC-01.3, EC-45). Focus moves to the alert; the password field is cleared, the user name is kept. |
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
│ UK-PRP-000144  │ Tom Halvery     │ Closed·Settl.│ UK   │ Property │ [✉Reply owed]          │  63 │ —          │       GBP 0.00   │
│ AU-MOT-000123  │ Kylie Barrowmin │ In assessment│ AU   │ Motor    │ [!No follow-up date]   │   3 │ —          │     AUD 1,250.00 │
│ IE-MOT-000177  │ Ciarán Dowley   │ In assessment│ IE   │ Motor    │ [!No reserve set]      │   2 │ —          │       EUR 0.00   │
│                │                 │              │      │          │ [!No follow-up date]   │     │            │                  │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ Outstanding on this list (all pages):  AUD 1,250.00  ·  EUR 0.00  ·  GBP 5,400.00  ·  INR 1,35,000.00     │
│                                                               Rows per page [25 ▾]   1–6 of 6  ‹ ›        │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Exactly FR-14: claim number (link), claimant name, status (chip), market, line, active flags (chips), claim age in whole days (FR-15), follow-up date, outstanding with currency code. **No** phone, email, address or policyholder (AC-06.4). A closed claim with a reply owed is included with status "Closed · {Outcome}" (FR-08, AC-06.2). |
| Order | Business order only (FR-13, AC-08.3…08.5); column headers are not sortable in the MVP, and a caption line states the order. |
| Filters | Status (`mat-select`, multi-select off: "All" or one status), Market (All, UK, IE, FR, IN, AU, US) (FR-12). Filters are kept in the URL query so Back and Refresh keep them. |
| Totals | Footer shows outstanding **per currency** across all rows matching the filters (not just the page), never a combined figure (FR-16, AC-09.1). |
| Row interaction | Whole row is clickable; the claim number is the real link (keyboard target). Opens S-08 on the Summary section. |
| Paging | `mat-paginator`, 25 rows default (D1 has up to 500 claims). |
| Loading | Indeterminate `mat-progress-bar` under the header + 8 skeleton rows (grey bars, `aria-hidden`), table `aria-busy="true"`; announcement "Loading my open claims". |
| Empty | "You have no open claims. Pick up a new claim from Unassigned (Lodged)." with a link to S-04. With filters: "No claims match these filters. [Clear filters]". |
| Error | Inline alert "Couldn't load your claims. [Try again]". Keeps the last good data greyed with its old "as of" if one exists. |
| Stale | Data are as of the shown time; flags are worked out at load time. No auto refresh. |
| Role | Adjusters only. A Manager navigating here is redirected to S-05. |

### S-04 Unassigned (Lodged)

**Purpose:** triage queue shared by all adjusters, oldest reported first. **Stories:** US-07, US-16 (entry point), US-23 (entry point), US-52 (pick-up overdue).

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Unassigned (Lodged)                                      As of 15 Dec 2026, 10:42 UTC  [⟳ Refresh]       │
│ Market [All ▾]   [Clear filters]                           Sorted: oldest reported first                 │
├────────────────┬─────────────────┬──────┬──────────┬────────────────────────┬──────────────────────┬─────┤
│ Claim number   │ Claimant        │ Mkt  │ Line     │ Flags                  │ Reported (UTC)       │ Age │
├────────────────┼─────────────────┼──────┼──────────┼────────────────────────┼──────────────────────┼─────┤
│ AU-PRP-000140  │ Liam Corrowee   │ AU   │ Property │ [!Pick-up overdue]     │ 10 Dec 2026, 09:00   │   5 │
│ UK-MOT-000150  │ Sara Quillon    │ UK   │ Motor    │ [!Pick-up overdue]     │ 11 Dec 2026, 08:00   │   4 │
│                │                 │      │          │ [!Coverage alert]      │                      │     │
│ US-PRP-000160  │ Dana Whitlock   │ US   │ Property │                        │ 14 Dec 2026, 14:00   │   1 │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ 3 unassigned claims. Lodged claims carry no reserve, so no outstanding is shown.        1–3 of 3  ‹ ›     │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Claim number, claimant, market, line, flags, reported date and time (UTC label in the header), age. Status column omitted (always `Lodged`); outstanding omitted (no reserve on Lodged). |
| Order | Oldest reported first (FR-09, AC-07.3). |
| Actions | Open claim. **Pick up and close happen on the claim page** (S-08), after the adjuster has seen the claim; see OQ-UI-10 for a row-level "Pick up" option. |
| After pick-up | The claim leaves this list on the next load (AC-07.2). When the adjuster returns from the claim, the list reloads. |
| Empty | "No unassigned claims. New claims will appear here." |
| Loading / error | As S-03. |

### S-05 All open claims (Manager start page; also adjusters)

**Purpose:** the stakeholder view of the open book: who holds what, and what we still expect to pay per currency. **Stories:** US-53, US-54, US-55, US-08, US-09, US-10, US-04 (Manager read-only), G7.

Two sub-views as a `mat-button-toggle-group` under the page title: **Claims** (default) and **Exposure summary**. Both use the same filters (status, market, assignee) and the same "as of" time.

#### S-05a Claims

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ All open claims          [ Claims | Exposure summary ]           As of 15 Dec 2026, 10:42 UTC [⟳ Refresh]│
│ Status [All ▾]  Market [All ▾]  Assignee [All ▾]  [Clear]                                                │
│ Open 10 · Lodged 3 · In assessment 3 · Awaiting information 1 · Approved 3   │  Unassigned Lodged: 3      │
├───────────────┬───────────────┬──────────────┬─────┬──────────┬──────────────┬──────────────────┬─────┬───────────┬────────────────┬────────────────┤
│ Claim number  │ Claimant      │ Status       │ Mkt │ Line     │ Assignee     │ Flags            │ Age │ Follow-up │ Indemnity out. │  Expense out.  │
├───────────────┼───────────────┼──────────────┼─────┼──────────┼──────────────┼──────────────────┼─────┼───────────┼────────────────┼────────────────┤
│ FR-PRP-000210 │ Élise Marvant │ Approved     │ FR  │ Property │ Adjuster B   │ [!Coverage alert]│  18 │ 16 Dec 26 │ EUR 10,000.00  │      EUR 0.00  │
│ IE-MOT-000177 │ Ciarán Dowley │ In assessment│ IE  │ Motor    │ Adjuster A   │ [!No reserve set]│   2 │ —         │      EUR 0.00  │      EUR 0.00  │
│               │               │              │     │          │              │ [!No f-up date]  │     │           │                │                │
│ AU-PRP-000140 │ Liam Corrowee │ Lodged       │ AU  │ Property │ — Unassigned │ [!Pick-up overd.]│   5 │ —         │      AUD 0.00  │      AUD 0.00  │
│ …                                                                                                        │
├──────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│ Outstanding on this list: AUD 9,250.00 · EUR 10,000.00 · GBP 5,400.00 · INR 1,35,000.00 · USD 0.00        │
│                                                                    Rows [25 ▾]  1–10 of 10  ‹ ›          │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | S-03 columns plus **Assignee** ("— Unassigned" for Lodged), and outstanding split into **Indemnity outstanding** and **Expense outstanding**, each with currency code (FR-103, AC-53.1). No closed claims (AC-53.4). |
| Filters | Status, market, **assignee** (adjusters list + "Unassigned") (FR-103, AC-53.2). |
| Count strip | Counts by status and "Unassigned Lodged: N" separated by a divider from everything money-related (FR-105, FR-106, AC-55.1). Each count is a link that applies the status filter. |
| Order | Business order (FR-13, AC-08.4). |
| Manager | Same list, read-only; rows open S-08 read-only. |
| Wide table | 11 columns fit 1280 px with compact density; at narrower widths the table scrolls horizontally inside its region with the claim-number column sticky (§9.6). |

#### S-05b Exposure summary

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ All open claims          [ Claims | Exposure summary ]           As of 15 Dec 2026, 10:42 UTC [⟳ Refresh]│
│ Status [All ▾]  Market [All ▾]  Assignee [All ▾]  [Clear]     Totals are per currency. Currencies are     │
│                                                                never added together. IBNR not included.  │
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
| Data | Outstanding (or incurred, via the radio toggle) per **currency → market → line → cost type**, Indemnity and Expense in separate columns, a total per currency, no cross-currency total (FR-104, AC-54.1, AC-54.2). Counts by status and by flag; unassigned Lodged shown separately (FR-105, FR-106, AC-55.2). Closed claims excluded (AC-54.3). |
| Currency display | Every amount cell carries its ISO code (see OQ-UI-03 for a lighter alternative). Currency sections are ordered by currency code; markets inside a currency by market code (FR, IE under EUR). At 1280 px the sections sit in two columns (AUD │ EUR, GBP │ INR, then USD); narrower widths stack them in one column. |
| Filters | Same as S-05a; the page shows "Filtered: market IN" when a filter is active (OQ-UI-11). |
| Empty | "No open claims match these filters." |

### S-06 Closed claims

**Purpose:** review finished files; reach a closed claim to answer a complaint or reopen. **Stories:** US-11, US-12 (alternative path), US-24 (entry point), US-25.

```text
┌──────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ Closed claims                                            As of 15 Dec 2026, 10:42 UTC  [⟳ Refresh]       │
│ Market [All ▾]  [Clear]                                    Sorted: newest closed first                    │
├───────────────┬───────────────┬─────┬──────────┬────────────────────┬─────────────┬──────────────┬────────────────┬──────────────┬──────────────┤
│ Claim number  │ Claimant      │ Mkt │ Line     │ Outcome            │ Closed      │ Last assignee│ Indemnity paid │ Expense paid │ Flags        │
├───────────────┼───────────────┼─────┼──────────┼────────────────────┼─────────────┼──────────────┼────────────────┼──────────────┼──────────────┤
│ UK-MOT-000101 │ Ben Ashcombe  │ UK  │ Motor    │ Settled            │ 14 Dec 2026 │ Adjuster A   │  GBP 1,800.00  │  GBP 250.00  │              │
│ UK-PRP-000144 │ Tom Halvery   │ UK  │ Property │ Settled            │ 12 Dec 2026 │ Adjuster A   │  GBP 9,200.00  │    GBP 0.00  │ [✉Reply owed]│
│ IE-MOT-000170 │ Aoife Brennick│ IE  │ Motor    │ Declined (Excluded)│ 10 Dec 2026 │ Adjuster B   │      EUR 0.00  │  EUR 300.00  │              │
│ UK-MOT-000124 │ Jane Doe      │ UK  │ Motor    │ Duplicate          │ 09 Dec 2026 │ Adjuster B   │      GBP 0.00  │    GBP 0.00  │              │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Claim number, claimant, market, line, **outcome** (Declined shows the decline reason label in brackets), closed date, last assignee, **final Indemnity paid** and **Expense paid** (FR-10, AC-11.1). Flags column shows only "Reply owed" (the only flag that applies to closed claims). |
| Order | Newest closed first (AC-11.4). |
| Filters | Market. (Status is always Closed; an outcome filter is not in scope.) |
| Empty | "No closed claims yet." |

### S-07 Find claim by number (top bar)

**Purpose:** answer a call or complaint about any claim, open or closed. **Stories:** US-12.

```text
 top bar:   Find claim [ US-PRP-999999          🔍 ]
 ┌ not-found strip: full width, directly under the top bar, above the caseload tabs ───────────────────────┐
 │ ✖ No claim has the number US-PRP-999999.                                                    [✕ Dismiss] │
 └─────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Behaviour | Enter or the search button submits. Exact match on the whole number, ignoring case and surrounding spaces (FR-11, AC-12.4). Found → navigate to S-08 (read-only for the Manager, AC-12.2). Not found or partial → message "No claim has the number {typed value, trimmed}." (AC-12.3, EC-44). No suggestions, no partial results, no autocomplete list (partial search is Later). |
| Placement | The message is a full-width strip **in the page flow** directly under the 56 px top bar and above the caseload tabs; it pushes the page down (it never overlays the tabs or the page content) and stays until the field is edited, a search succeeds, or the user dismisses it. The page underneath stays as it was. |
| Accessibility | `role="search"` landmark; visible label "Find claim" to the left of the input in the top bar (§9.7), and the input's accessible name "Find claim by number" (it starts with the visible words); the placeholder "e.g. UK-MOT-000123" only shows the format. The strip's text is written into a **persistent polite live region** (`role="status"`, present in the DOM from page load and empty until needed) so screen readers announce it without moving focus; focus stays in the search field so the user can correct the number. The input has `aria-describedby` pointing to the strip and `aria-invalid="true"` while it shows. The strip has an error icon and the text, never colour alone; the Dismiss button has `aria-label="Dismiss message"`. |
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
│                                                         [+ Note] [✉ Message] [📎 Attach document]         │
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
| Header | `h1` = claim number. Status chip (§8.1); for closed claims "Closed · Settled" and a closed banner. Line · market · currency. Assignee ("— Unassigned" on Lodged), follow-up date ("—" if none), claim age, reopen count, claimant name. Active flags as chips (FR-95, FR-47). Stretch 4 advisory "Surveyor required (IN motor)" appears as an **outlined info chip labelled "Advisory"**, visually distinct from the seven flags and after them (FR-144, AC-69.6). "Loaded {time} UTC" + Reload (P8). |
| Excess warning (H51) | **When:** the claim view carries "excess not yet deducted" (remaining excess above zero while an Indemnity payment is waiting or Confirmed; DOM-91, AC-30.3, design LD-22). The UI shows the server's value and does not work it out itself. **Where:** a full-width strip in the header, directly under the Flags line and above the action bar, so it is visible on every section; shown to every role, the Manager included, and on closed claims while the condition holds. **Text:** "Excess {amount} not yet deducted. It comes off the next Indemnity payment or a retry." (amount in the claim currency, §8.4). **Treatment:** warning tone from §8.6.3 (container #FFDDB4, text #2C1600, 1.5 px #8A5100 border, 5 px #8A5100 bar on the start edge), a `warning` icon (`aria-hidden="true"`) plus a visually hidden "Warning:" before the text, so the meaning never rests on colour alone (§9.4). Plain text, no action button, no dismiss. **Not a flag:** no chip, not counted, not used for flagged-first ordering, not shown in list Flags columns or on the dashboard (DOM-36's seven flags are unchanged). **Announcements:** not a live region; when a command makes it appear (for example a payment marked Failed), the command's polite success message ends with the warning sentence. **Blocks nothing:** every action stays as in §3.2. It goes away when the excess is taken (a retry of the failed payment or the next Indemnity payment request); nothing is moved automatically. |
| Action bar | Built from the allowed actions (§3.2). Order: lifecycle actions, money actions, Close (menu of allowed outcomes), overflow ⋮ (Take over / Reopen / Back to assessment when they apply), then appends right-aligned. One-click actions: **Pick up**, **Information received**. All others open a dialog. |
| Non-assignee | Info line (rule 2 in §3.2) + `[Take over…]`, appends. |
| Manager | `View only` chip next to the status; no action bar; append buttons not shown (AC-04.1, AC-48.3). |
| Closed | Banner: "Closed · Settled on 14 Dec 2026. Close reason: {text or decline reason + explanation}. Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00." Actions: `[Reopen…]` + appends (FR-22, FR-37, AC-05.4). |
| Section tabs | `mat-tab-nav-bar` bound to the URL (`/claims/UK-MOT-000123/payments`) so Back, deep links and the history links work. Counts in labels; Messages tab shows "✉" + visually hidden "reply owed" when the flag is on. |
| Back link | Returns to the list the user came from, with its filters. |
| Loading | Header skeleton + section skeleton; `aria-busy`. |
| Not found | S-12 "No claim has the number {n}." with a link back. |
| Error | "Couldn't load this claim. [Try again]". |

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
│ │ Date of loss 3 Dec 2026 is after   │  │ (shown as a separate role from the        │ Make and model  Ford Focus        │
│ │ the cancellation date 1 Dec 2026.  │  │  claimant, even when the same person)     │                                   │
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
| Coverage alert | Explained in words with the relevant dates (DOM-22, AC-31.2); never blocks anything (AC-31.5). Second line: before approval "Approving needs an override reason."; after approval with an override "Approved with override reason." (the reason itself is in History). |
| Money block | Shared `MoneyTable` component (also used in S-08b). Paid is labelled "Paid (Confirmed)" in its tooltip and column description. "Available to pay" has a help icon: "Outstanding minus payments waiting to be sent". |
| Closed | Shows outcome, close reason and final paid per cost type at the top of the section (FR-22, AC-11.3). |
| Read-only | No edit control anywhere in this section (policy, claimant, risk object). |

#### S-08b Financials section (per cost type)

```text
┌─ Balances (GBP) ─────────────────────────────────────────────────────────────────────────────────────────┐
│ (MoneyTable as in Summary)                                                     [Set reserve]             │
│ Policy excess GBP 500.00 · Remaining excess GBP 0.00 · Waiting to be sent: Indemnity GBP 800.00 (1) ·     │
│ Expense GBP 250.00 (1)                                                                                    │
│ Reserve floor (lowest allowed reserve): Indemnity GBP 1,800.00 · Expense GBP 250.00                       │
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
| Data | Balances per cost type and total (FR-53); excess and remaining excess (FR-18); waiting payments per cost type; **reserve floor per cost type** shown up front so the adjuster sees the lowest allowed total before trying (FR-52; display of a server-derived figure, P4); reserve movements newest first, never editable (FR-49, AC-32.1, AC-32.2). Release movements show the close they belong to. |
| Actions | Set reserve (assignee, statuses per FR-51). |
| Highlight | When reached from a history link, the matching movement row is highlighted and focused. |
| Empty | "No reserve set yet." (+ "Set reserve" if allowed). |

#### S-08c Payments section

```text
┌─ Payments ─────────────────────────────────────────────── [Request payment] [Open transfer page (2 waiting)]┐
│ #  │ Status        │ Cost type │ Payee                         │       Gross │   Excess │         Net │ Requested (UTC)    │ Confirmed (UTC)    │ Reference  │      │
│ 5  │ ◷ Requested   │ Expense   │ Kestrel Surveys (Vendor·Surv.)│ GBP 250.00  │ GBP 0.00 │ GBP 250.00  │ 14 Dec 2026, 16:00 │ —                  │ —          │ ⋮    │
│    │   Retry of #2                                                                                                                              │
│ 4  │ ◷ Requested   │ Indemnity │ Northside Motors (Repairer)   │ GBP 800.00  │ GBP 0.00 │ GBP 800.00  │ 15 Dec 2026, 09:30 │ —                  │ —          │ ⋮    │
│ 3  │ ✓ Confirmed   │ Indemnity │ Jane Doe (Claimant)           │ GBP 1,500.00│ GBP 500.00│ GBP 1,000.00│ 13 Dec 2026, 10:00 │ 13 Dec 2026, 10:05 │ SIM-000123 │ ⋮    │
│ 2  │ ✖ Failed      │ Expense   │ Kestrel Surveys (Vendor·Surv.)│ GBP 250.00  │ GBP 0.00 │ GBP 250.00  │ 10 Dec 2026, 14:00 │ —                  │ —          │ ⋮    │
│    │   Simulated rejection · Retried as #5                                                                                                      │
│ 1  │ ⊘ Cancelled   │ Expense   │ Kestrel Surveys (Vendor·Surv.)│ GBP 250.00  │ GBP 0.00 │ GBP 250.00  │ 09 Dec 2026, 12:00 │ —                  │ —          │ ⋮    │
│    │   Cancel reason: Wrong invoice amount entered                                                                                               │
└────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Columns | Payment number on the claim (OQ-UI-14), status chip (§8.1), cost type (+ Expense label), payee and payee type, gross, excess applied, net (all with code), requested and confirmed date-times, reference (`SIM-…`), linked retry ("Retry of #2" / "Retried as #5") (FR-68, AC-41.1). A sub-row shows failure reason, cancel reason or (Stretch 2) "Awaiting approval", "Approved by Claims Manager on {date}", "Rejected by {Manager} on {date}: {reason}" (FR-141). |
| Row menu ⋮ (assignee only) | Requested / awaiting approval / Approved (Stretch 2): **Cancel payment…** (D-12). Failed without a linked retry: **Retry…** (D-10 in retry mode). Confirmed: **Record as made in error…** (opens D-17 Add file note pre-filled "payment SIM-000123 recorded in error; finance to recover", US-42). Every state: **View history** (filters the History section to this payment). No edit, no delete (AC-41.2). |
| Send | Not on this table: sending happens on S-09 (FR-63). The header button shows the number of waiting payments. |
| Manager | Table visible; no row menu, no buttons (AC-38.4). Stretch 2: payments awaiting approval show `[Approve]` `[Reject…]` for the Manager only. |
| Empty | "No payments on this claim." |

#### S-08d Documents section

```text
┌─ Documents ─────────────────────────────────────────────────────────────────────── [📎 Attach document] ┐
│ Type              │ Name                         │ Size     │ Added by    │ Added (UTC)        │ Via        │        │
│ Repair Estimate   │ estimate-northside-v2.pdf    │ 2.0 MB   │ Adjuster B  │ 14 Dec 2026, 15:02 │ Message    │ [Open] │
│ Repair Estimate   │ estimate-northside.pdf       │ 1.8 MB   │ Adjuster A  │ 08 Dec 2026, 11:00 │ Upload     │ [Open] │
│ Photo             │ rear-bumper.jpg              │ 3.4 MB   │ Adjuster B  │ 06 Dec 2026, 09:30 │ Upload     │ [Open] │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | Type, original name, size, who added it, when, and whether it came with a message (FR-73, AC-43.1). Replacements are listed as separate documents (AC-45.2). |
| Actions | Attach document (any adjuster, any status incl. Closed) → D-14. Open: opens in a new browser tab (PDF/images) or downloads (AC-45.3); the link text includes the file name for screen readers ("Open estimate-northside.pdf"). No delete or replace (AC-45.1). |
| Manager | Can open documents; no attach button (FR-78). |
| Empty | "No documents yet." |

#### S-08e Repairer messages section

```text
┌─ Repairer messages ─────────────────────────────────────────── [✉ New message] [Log repairer reply] ─────┐
│ Threads                     │ Northside Motors (Motor repairer, UK)                    [!Reply owed]      │
│ ▸ Northside Motors  ✉ owed  │ ──────────────────────────────────────────────────────────────────────────│
│ ▸ Harbour Glass             │  → Outbound · Adjuster A · 12 Dec 2026, 09:10 UTC · Sent (simulated)       │
│                             │    Please confirm the parts delivery date.                                 │
│                             │  ← Inbound from Northside Motors · logged by Adjuster B · 14 Dec, 15:02 UTC │
│                             │    Parts arrive Friday.            📎 estimate-northside-v2.pdf            │
│                             │ ──────────────────────────────────────────────────────────────────────────│
│                             │ Reply to Northside Motors                                                  │
│                             │ ⓘ Only include what the repair needs. Don't share policy financials or     │
│                             │   other claims.                                                            │
│                             │ [________________________________________________________] 0 / 4000       │
│                             │ [📎 Add attachment]                                   [Send to Northside]  │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Layout | Thread list (one per claim × repairer) on the left; the selected thread on the right in time order (oldest at top, composer at the bottom) (FR-82, AC-47.2). Threads whose latest message is inbound show "✉ reply owed" text. |
| Message | Direction (arrow + word "Outbound"/"Inbound"), author or "logged by", date-time UTC, text, attachments; outbound shows "Sent (simulated)" (FR-80, AC-46.3, AC-47.1). No edit or delete (AC-46.6). |
| Composer | Inline reply composer for the selected thread; "New message" (D-15) to start a thread with another repairer of the claim's market; "Log repairer reply" (D-16). The privacy reminder is always shown above the composer (FR-83, AC-46.2). Character counter "n / 4000" (polite live region announced at 3800+). |
| Stretch 3 | "New message" offers recipient "Claimant (email, simulated)"; claimant emails appear as their own "Claimant emails" thread and never show "reply owed" (FR-142, FR-143). |
| Manager | Reads threads; no composer, no buttons. |
| Empty | "No repairer messages yet. [New message]". |

#### S-08f File notes section

```text
┌─ File notes (internal) ──────────────────────────────────────────────────────────────────────────────────┐
│ Add a note  [____________________________________________________________________]  0 / 4000  [Add note] │
│ ──────────────────────────────────────────────────────────────────────────────────────────────────────── │
│ Adjuster A · 14 Dec 2026, 16:20 UTC                                                                      │
│ Called repairer, parts delayed.                                                                          │
│ Adjuster B · 10 Dec 2026, 09:05 UTC                                                                      │
│ Asked Kestrel Surveys to resend their invoice after the first one was cancelled.                         │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

Newest first; author, date-time, text; no edit or delete (FR-84, AC-48.1, AC-48.2). Inline composer (1–4000 characters, AC-48.4) for any adjuster in any status; hidden for the Manager (AC-48.3). Header label "internal" reminds that notes never go to the customer (DOM-77).

#### S-08g Letters section

```text
┌─ Letters (simulated email) ──────────────────────────────────────────────────────────────────────────────┐
│ Event              │ Recipient                     │ Subject                           │ Sent (UTC)         │ Status            │        │
│ Payment Confirmed  │ Jane Doe (Claimant)           │ Payment advice UK-MOT-000123      │ 13 Dec 2026, 10:05 │ Sent (simulated)  │ [View] │
│ (The Approved letter of 11 Dec failed, so it is not listed; History shows "Letter not produced".)        │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

Lists every letter with event, recipient, channel "Email (simulated)", subject, date-time, status "Sent (simulated)"; **View** opens D-19 read-only (FR-87, AC-49.11). No resend, edit or delete. A failed letter is not listed here; it appears in History as "Letter not produced" (FR-93).

#### S-08h History section (timeline)

```text
┌─ History ──────────────────────────────── Show [All ▾]  Order [Newest first ▾]   As of 10:42 UTC ────────┐
│ ● 15 Dec 2026, 09:30 UTC · Adjuster A                                                                    │
│   Payment #4 requested · Indemnity · net GBP 800.00 · Northside Motors                     [View payment] │
│ ● 14 Dec 2026, 16:00 UTC · Adjuster A                                                                    │
│   Payment #5 requested · Expense · net GBP 250.00 · retry of #2                            [View payment] │
│ ● 13 Dec 2026, 10:05 UTC · Adjuster A                                                                    │
│   Payment #3 sent · Indemnity · net GBP 1,000.00 · SIM-000123              [View payment] [View letter]  │
│ ● 12 Dec 2026, 11:02 UTC · Adjuster A                                                                    │
│   Reserve adjusted · Indemnity · GBP 3,000.00 → GBP 3,500.00                         [View movement]     │
│   Reason: "Revised estimate from repairer"                                                               │
│ ⚠ 11 Dec 2026, 14:22 UTC · System                                                                        │
│   Letter not produced (NotificationFailed) · linked to: Claim approved                     [View entry]   │
│ ● 11 Dec 2026, 14:22 UTC · Adjuster A                                                                    │
│   Claim approved · In assessment → Approved                                                              │
│   Coverage override reason: "Policyholder paid renewal on time; bank delay"                               │
│ … (14 Dec message and note, 10 Dec payment #2 failed, 09 Dec payment #1 cancelled, 05 Dec picked up …)    │
│                                                                                        [Show older]      │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Entry | Icon by kind (status, reserve, payment, assignment, follow-up, note, message, document, letter, letter failure, duplicate link), what happened, person, date-time UTC, before → after summary, reason where the rule requires one, and links to the item involved (FR-21, FR-108, AC-15.1…15.3). Take over shows "Assignee Adjuster A → Adjuster B" + reason (AC-29.1). Close entries show every release in the same entry (AC-56.2). Original claim shows "claim UK-MOT-000124 closed as duplicate of this claim" (AC-22.2). Stretch 2 approval entries show approver, time, threshold in force and amount (AC-66.6, AC-66.12). |
| Filter | "Show": All, Status and assignment, Money (reserves and payments), Communication (messages, letters, notes, documents). Default All. |
| Order | Default newest first with a toggle (OQ-UI-06). History is paged server-side; the paging button at the end of the list follows the order: **"Show older"** when newest first, **"Show newer"** when oldest first. Switching the order reloads the history from the start of the new order (first page, the current Show filter kept); entries already loaded are dropped and nothing from the old order is carried over (SAR-4-02). While the first page reloads, the list shows its skeleton with `aria-busy`, and focus stays on the Order control. When there is nothing more to load, the button is not shown. |
| Personal data | Summaries contain no personal data (FR-112); the UI adds none. |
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
│ ┌─ Payment #4 · Indemnity · ◷ Requested ─────────────────────┐ ┌─ Payment #5 · Expense · ◷ Requested ──────┐│
│ │ Payee   Northside Motors (Repairer)                        │ │ Payee  Kestrel Surveys (Vendor·Surveyor) ││
│ │ Account ****1234, synthetic                                │ │ Account ****8841, synthetic              ││
│ │ Gross          GBP 800.00                                  │ │ Gross          GBP 250.00                ││
│ │ Excess applied GBP 0.00                                    │ │ Excess applied GBP 0.00                  ││
│ │ Net to pay     GBP 800.00                                  │ │ Net to pay     GBP 250.00                ││
│ │ Requested 15 Dec 2026, 09:30 UTC by Adjuster A             │ │ Retry of payment #2                      ││
│ │                                     [ Send payment ]       │ │                          [ Send payment ] ││
│ │ ┄┄ DEMO CONTROL ┄┄  [ Simulate bank rejection (demo) ]     │ │ ┄┄ DEMO CONTROL ┄┄ [ Simulate bank rej. ]││
│ └────────────────────────────────────────────────────────────┘ └──────────────────────────────────────────┘│
│ After send:  ✓ Confirmed · SIM-000124 · 15 Dec 2026, 10:44 UTC · payment advice recorded                  │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

| Aspect | Specification |
|---|---|
| Data | Every `Requested` payment (Stretch 2: also Approved/Authorised; awaiting approval shown but not sendable) with gross, excess applied, net, currency, masked fictional payee label, requested time, retry link (FR-63, AC-38.1, DOM-92). |
| Send payment | Opens D-11 (confirm: payee, masked label, net amount). On success the card turns into a confirmed summary with the `SIM-` reference and confirmed time, and the claim's figures refresh (AC-38.2, AC-58.1). The Send button is not offered again for that payment. |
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
| Page not for this role | "This page is for the Claims Manager." / "This page is for adjusters." | Go to my start page |
| Session ended | "Your session has ended. Sign in again." | S-01 form |
| Unexpected error | "Something went wrong. Nothing was changed by this page. [Try again]" | Retry |

---

## 5. Dialog specifications

All dialogs are `MatDialog`, width 560 px (720 px for D-05, D-10), `role="dialog"` with `aria-labelledby` (title) and `aria-describedby` (lead text). Focus starts on the first field (or on the primary button for pure confirmations); Escape and "Cancel" close without any change (except while a command is in flight); focus returns to the trigger, or to the claim `h1` if the trigger has gone. Every reason field: `mat-form-field` textarea, counter "n / 1000", hint "10–1000 characters", error "Give a reason of 10–1000 characters." (FR-39, EC-29). Every refusal: top-of-dialog alert (§3.3). Dialog titles use the action verb and the claim number ("Approve UK-MOT-000123").

| ID | Dialog | Opened from | Fields | Confirmation content | Stories |
|---|---|---|---|---|---|
| D-01 | Pick up (one click, no dialog) | S-08 action bar on unassigned Lodged | — | — (no reason, AC-27.2). Success snackbar "You picked up UK-MOT-000150. It is now In assessment and assigned to you." Header refreshes; "No reserve set" and "No follow-up date" flags appear (AC-16.2). | US-16 |
| D-02 | Ask for information | Action bar (InAssessment) | Reason (10–1000), Follow-up date (required, date picker, min = business today) | — | US-17 |
| D-03 | Information received (one click) | Action bar (AwaitingInformation) | — | — (no reason; follow-up kept, AC-17.4) | US-17 |
| D-04 | Approve | Action bar (InAssessment) | **Only if a coverage alert is active:** alert box explaining the alert + Coverage override reason (required, 10–1000) | "Approving records an Approved letter to the claimant stating the policy excess (GBP 500.00)." | US-18, US-31, US-49 |
| D-05 | Close claim | Close menu → outcome | See D-05 detail | Step 2 shows release per cost type | US-20…US-23 |
| D-06 | Back to assessment | Overflow (Approved) | Reason | — | US-19 |
| D-07 | Reopen | Closed banner | Reason | See detail | US-24 |
| D-08 | Take over | Non-assignee line | Reason | See detail | US-29 |
| D-09 | Set reserve | Action bar, Financials | Cost type, new total, reason | Change preview | US-32 |
| D-10 | Request payment / Retry | Action bar, Payments, failed card | See detail | Step 2: gross, excess, net | US-34…US-37, US-39 |
| D-11 | Send payment (confirm) | S-09 | — | See detail | US-38 |
| D-12 | Cancel payment | Payments row menu, S-09 | Reason | Amount and excess freed | US-40, US-67 |
| D-13 | Simulate bank rejection (demo) | S-09 | — | See detail | US-39 |
| D-14 | Attach document | Documents, action bar | File, type, claim-number confirmation | — | US-43, US-44 |
| D-15 | New repairer message (and Stretch 3 claimant email) | Messages | Recipient, text, attachments (up to 3, H49) | — | US-46, US-68 |
| D-16 | Log repairer reply | Messages | Repairer, text, attachments (up to 3, H49) | — | US-47 |
| D-17 | Add file note (pre-filled variant for a mistaken payment) | Payments row menu, action bar "+ Note" | Text (1–4000) | — | US-42, US-48 |
| D-18 | Set follow-up date | Action bar | Date (min = business today) | — | US-26 |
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
| Errors | Empty date: "A follow-up date is required." (AC-17.2). A past date: "The follow-up date must be today or later." (AC-17.3, EC-30). Both under the field and in the error summary on submit (§9.7). |
| Primary button | "Ask for information". Cancel closes without change. |
| Success | Status chip becomes "Awaiting information", the follow-up date shows in the header, the history records the reason (AC-17.1); snackbar "Information requested. Follow-up 22 Dec 2026." |
| Refusals | At the top of the dialog (§3.3): "That step isn't allowed from {status}." + allowed steps; the stale-change message with Reload claim (D-22). |

### D-04 Approve (with coverage override)

```text
┌─ Approve UK-MOT-000150 ──────────────────────────────────────────────────────────────┐
│ ┌ ⚠ Coverage alert ──────────────────────────────────────────────────────────────┐   │
│ │ Date of loss 1 Dec 2026 is after the cover end date 30 Nov 2026.               │   │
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
│ A Declined letter will be recorded to Aoife Brennick, ending with: Financial Services and Pensions       │
│ Ombudsman.                                                                                               │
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
| Letter line | Declined → letter to the claimant with the market's complaints body (FR-89); Settled, Withdrawn, Duplicate → "No letter is produced for this close." (AC-49.5). |
| Unassigned Lodged | Extra line: "You will become the assignee of this claim." (FR-33, AC-23.1). |
| Refusals (top of step 2, Back keeps step 1 input) | "A payment is waiting. Send or cancel it first." (+ link "Open Payments"); "This outcome doesn't match the payments on the claim."; "Choose a decline reason and write the explanation for the customer."; "Outside policy period can be chosen only when a coverage alert is active."; "On India claims, decide on the facts available; 'Information not provided' can't be used."; "The original must be another claim on the same policy, not itself a duplicate."; "That step isn't allowed from {status}." + allowed steps; stale message. |
| Primary button | "Close claim" uses the standard primary colour, not red: closing is reversible by reopen and is not destructive (P5). |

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

After success the Financials section opens with "Set reserve" highlighted, because "No reserve set" is now active (AC-24.2).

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

### D-09 Set reserve

```text
┌─ Set reserve · UK-MOT-000123 ────────────────────────────────────────────────────────┐
│ Cost type   (•) Indemnity   ( ) Expense                                              │
│ Current total  GBP 3,500.00    Lowest allowed  GBP 1,800.00 (paid and waiting)        │
│ New total *  [GBP] [ 4000.00            ]   digits and one decimal point, 2 decimals │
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

### D-13 Simulate bank rejection (demo)

"Demo control. This marks payment #4 as Failed with reason Simulated rejection. Failed is final: to pay, request a new payment with Retry. The amount (GBP 800.00) and any excess it took (GBP 0.00) are freed." Buttons "Keep payment" / "Simulate rejection".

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

The browser refuses a wrong type or a file over 10,485,760 bytes before upload with "Only PDF, JPG or PNG up to 10 MB." (FR-75, AC-44.1, NFR-12j); the server check is still authoritative. "Attach" stays enabled; pressing it with no type or no confirmation shows field errors ("Choose a document type.", "Confirm the claim number to attach.") and attaches nothing (AC-43.2, AC-43.3). Upload progress bar for large files; failure: "The document was not attached. Try again." (EC-28). See OQ-UI-09 on checkbox vs typed confirmation.

### D-15 / D-16 Repairer message and reply

Recipient select lists only partner repairers of the claim's market, never vendors (AC-46.1); privacy reminder always visible (AC-46.2); text 1–4000 with counter (AC-46.4); attachments use the same file, type and claim-number confirmation as D-14 per file, and if any attachment is invalid neither message nor attachments are saved (AC-46.5, EC-53). **Up to 3 documents per message (H49):** the attachments area shows "{n} of 3 documents"; choosing a 4th file is refused in the browser before anything is sent, with the error "Attach up to 3 documents per message." under the attachments area (linked by `aria-describedby`, announced through the dialog's polite live region, and listed in the error summary if the user submits). The three files already chosen stay; nothing is recorded. The server refuses the same case with the same text. D-16 records "Inbound from {repairer}, logged by {me}" with the current time (no back-dating). Stretch 3 adds recipient "Claimant (email, simulated)" with subject and text.

### D-18 Set follow-up date

`mat-datepicker`, display format "15 Dec 2026", minimum = business today (not the browser's local date; AC-62.3). Typed past dates show "The follow-up date must be today or later." (EC-30). No reason field (AC-26.1).

### D-19 View letter

Read-only dialog: recipient, channel "Email (simulated)", template, subject, event, date-time, status "Sent (simulated)", full text in a scrollable region, link "View history entry". No edit, resend or delete.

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
    S-->>UI: Confirmed SIM-000123 + confirmed time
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
| Any amount | ISO code + non-breaking space + amount with the currency's minor units: `AUD 1,250.00`, `GBP 0.30`, `USD 1,250,000.00` |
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
| `--py-row-highlight` | #E1F4F5 | #ECEAFF | #E3F1E9 | Highlighted row (History → View movement) |

Neutral ramp (dark → light): A #161D1D #2B3232 #3F4949 #6F7979 #BEC8C9 #DDE4E4 #E9EFEF #F5FAFA #FFFFFF
B #1A1B21 #2F3036 #45464F #75767F #C5C6D0 #E0E0E7 #ECECF2 #F8F8FC #FFFFFF
C #1D1B18 #32302C #4A4640 #7B766F #CDC6BD #E2DFDA #EEEBE6 #FAF8F5 #FFFFFF

`--py-*` are app-level CSS custom properties for the few places Material has no role. `inverse-*` colour the snackbar. The tertiary role is defined for completeness but not used by any screen.

#### 8.6.3 Shared semantic and status colours (same in A, B and C)

| Token (`--py-*`) | Main (text, icon, border) | Container (fill) | On container (text) | Used for |
|---|---|---|---|---|
| `success` | #1B6E35 | #C8F0D0 | #00391A | Success confirmations inside pages (rare; most success is a snackbar) |
| `warning` | #8A5100 | #FFDDB4 | #2C1600 | Coverage alert box, DEMO chip, demo-control strips, excess-not-yet-deducted strip (H51) |
| `error` | #B3261E | #F9DEDC | #410E0B | Field errors, refusal banners, S-07 not-found strip, error summary |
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
| M-06 | Snackbar | Confirm success without stealing focus | Rises 8 px and fades in; fades out | In 200 ms decelerate; out 150 ms accelerate; stays 4 s (or until dismissed) | Instant appear and disappear |
| M-07 | Button busy (Send payment, Confirm request, any command in flight) | Show the click was received and prevent double submit | Spinner fades in beside the new label "Sending…" / "Saving…" | Spinner fade 100 ms; spin 0.8 s linear loop | Static ⧗ glyph and the same label; no spinning |
| M-08 | Refusal / stale banner and S-07 not-found strip | Make the message noticeable where the user is looking | Slides down 8 px and fades in | 200 ms decelerate | Instant. Text is announced by its live region at once, whatever the animation |

Rules:

- **Money values never animate.** No counting up, no rolling digits, no fading between old and new amounts; a new figure simply replaces the old one.
- `prefers-reduced-motion: reduce` sets every duration above to 0 ms and stops all loops (shimmer, spinner). Nothing else changes: the same states and texts are shown.
- Nothing moves on its own: no autoplay, no carousel, no parallax, no polling-driven animation (§9.5).
- Hover effects are colour-only state layers (Material default), not motion.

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

### 9.3 ARIA for tables, tabs, dialogs, live regions

| Pattern | Requirement |
|---|---|
| Data tables | Native `<table mat-table>` with `<th scope="col">`; a visually hidden `<caption>`: "My open claims, 6 claims, sorted flagged first then by follow-up date"; `aria-busy` while loading; flag cells list chips with an accessible name "Flags: Follow-up overdue, Reply owed" (or "No flags"); money cells' accessible text includes the currency code. |
| Caseload tabs | `mat-tab-nav-bar` + `mat-tab-link` with `aria-current="page"` on the active link and a `mat-tab-nav-panel`. |
| Claim section tabs | Same pattern (URL-bound), counts included in the accessible name ("Payments, 5"). |
| Sub-view toggle (Claims / Exposure summary; Outstanding / Paid / Incurred) | `mat-button-toggle-group` with `aria-label`; the selected state is exposed (`aria-pressed`). |
| Dialogs | `role="dialog"`, `aria-modal="true"`, `aria-labelledby` title, `aria-describedby` lead text; two-step dialogs announce "Step 2 of 2: confirm" as the new heading and move focus to it. |
| Refusals | `role="alert"`, focus moved to the alert in dialogs; the alert text is the verbatim message. |
| Success | Snackbar politeness `polite`; success never relies on the snackbar alone because the updated view also shows the change. |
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

### 9.7 Accessible form field pattern

Every field in every dialog and form (S-01, S-07, D-02…D-21) follows this pattern. D-09 Set reserve and D-02 Ask for information are drawn with it.

| Part | Rule |
|---|---|
| Label | A visible label above the field, always (`mat-label` in an outlined `mat-form-field`). **A placeholder is never the label** and never carries information; fields have no placeholder text except the search example "e.g. UK-MOT-000123" in S-07, which only shows the number format; that field has the visible label "Find claim" to its left. |
| Required marker | Required fields end their label with " *". Each form starts or ends with the line "* Required" so the asterisk is explained. Screen readers get `required` / `aria-required="true"`; the asterisk itself is `aria-hidden`. Optional fields are not marked. |
| Helper text | Under the field in `on-surface-variant` (for example "10–1000 characters", "Today or later (today is 15 Dec 2026, UTC)"), linked with `aria-describedby`. Counters ("28 / 1000") sit at the right of the same line and are linked too (announced only near the limit, §9.3). |
| Error text | Replaces the helper text under the field, in `error` colour with a ✕ glyph, linked with `aria-describedby`; the field gets `aria-invalid="true"` and a 2 px `error` border. The text says what to do ("A follow-up date is required."). Errors show after the user leaves the field or submits, never while typing the first characters. |
| Error summary (dialogs) | On submit with errors: a box at the top of the dialog body (error container, left accent bar, ✕ glyph) titled with the count ("1 field needs attention", "2 fields need attention"), listing each error as a link that moves focus to its field. The summary takes focus (`tabindex="-1"`, `role="alert"`), so it is announced at once. Field errors stay under the fields. The summary disappears when the errors are fixed and the user submits again. Server refusals use the same top position (§3.3) but are not field errors. |
| Focus ring | 2 px `primary` outline with a 2 px offset; 3:1 or more against the background (§8.7). Visible on fields, buttons, links, chips that are buttons, tabs, toggles and table links. |
| Hit targets | At least 24 × 24 CSS px for every pointer target (WCAG 2.5.8), including the icon buttons (search, show password, ⋮ row menu, ✕ Dismiss, expand ▸) and table links; buttons are 32 px high; small targets get at least 24 px of spacing from their neighbours. |
| Money inputs | The ISO code is a fixed **text prefix** inside the field ("GBP"), part of the accessible name ("New total, GBP"), not typed and not an icon. `inputmode="decimal"`; only digits and one decimal point (§8.4). The amount is never formatted while the user types. |
| Dates | `mat-datepicker`, typed or picked; the minimum is the business today from the server; the helper text states the rule. |
| Selects and radios | A visible group label (`fieldset` / `legend` or `aria-labelledby`); options are full words; a preselected value (for example the D-05 outcome) is shown as selected and can be changed. |
| Disabled versus read-only | Fields are read-only (not disabled) when their value matters to the reader, so they stay focusable and readable. |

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
| US-02 | Sign out; two people side by side | S-02 user menu, S-01, per-tab session, tab titles |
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
| US-15 | History with links | S-08h |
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
  - S-07: the not-found message is a strip under the top bar, announced through a polite live region.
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
