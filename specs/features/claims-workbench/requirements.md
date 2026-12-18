# Claims Workbench: Software Requirements Specification

> **Status:** Revision 2.2, **APPROVED by the product owner (2026-12-16, H52 rewording of FR-125, NFR-15, VN-01)**. Previous baseline: revision 2.1, **APPROVED by the product owner at the Phase 1 gate (2026-12-15)**; 2.1 applies product owner decisions taken in Phase 2: H46 (dashboard period scope, FR-133, AC-65.1, AC-65.15); H47 (reopen reasons listed with total), H48 (period = reported date) H49 (up to 3 documents per repairer message) H51 (warning when excess is due but not deducted; AC-30.3) and H50 (re-approval of a reopened claim with Indemnity paid needs nothing outstanding; FR-27, FR-100, AC-18.5, EC-06) refine DOM-93/DOM-97 and the document limits; the domain rules govern where this text is silent. 2.2 (2026-12-16) applies product owner decision H52 ([SDN] §2, no hard-coded user-displayed text) and its ruling on business-default labels: FR-125, NFR-15 and VN-01 now say that business-default codes and values are held in one settings place and their display text in one set of resource files per language (English now); no other meaning, refusal wording or scope changed. Author: `business-analyst`. Revised after the insurance SME's Phase 1 review: corrections C1–C9 applied, coverage gaps closed, every open question resolved (OQ-03 by H44, OQ-11 by H45), stories merged and renumbered (old-to-new map at the end of the Traceability Matrix).
> **Binding business input:** `specs/00-domain-rules.md` (DOM-01…DOM-107, H1–H52; H52 is a technical decision recorded in `specs/00-system-design-notes.md` §2). If this document and the domain rules disagree, the domain rules win and this document is corrected.
> **Phase:** This document says **what** the workbench must do. It does not design it: no screens, endpoints, tables or components. That is Phase 2 (`design.md`, `ui-spec.md`).

---

## Introduction

### Purpose

This Software Requirements Specification (SRS) turns the business rules for the ProtectYou Claims Workbench into testable requirements and independent user stories. It is the input to Phase 2 design and to QA verification.

### Scope

ProtectYou is a fictional insurer handling **motor** and **property** claims in six markets: UK (GBP), IE (EUR), FR (EUR), IN (INR), AU (AUD), US (USD). The Claims Workbench is one place where an adjuster manages their caseload, reviews claim details, moves a claim through its lifecycle, keeps reserves, requests and sends (simulated) payments, attaches documents, writes file notes and talks to partner repairers. A read-only Claims Manager oversees the book and plays the business stakeholder.

The scope is the **MVP** plus four optional **Stretch** items delivered only after the MVP, in this order: Stretch 1 Manager dashboard; Stretch 2 Manager approval of large payments; Stretch 3 manual email to the claimant; Stretch 4 India motor surveyor flag. Items labelled README next, Later or Gap are out of scope (see Out of Scope).

### Audience

| Reader | Uses this document to |
|---|---|
| Product owner | Approve scope and business behaviour (Phase 1 gate). |
| Solution architect, UX/UI designer | Design the system and screens that meet every requirement. |
| Project manager | Split the design into tasks traced to stories. |
| Full-stack engineer | Know the expected behaviour of each slice. |
| QA automation tester | Turn each acceptance criterion and verification note into a test. |
| The hiring panel | See how the business problem was decomposed. |

### Definitions

All business terms (claim, reserve, reserve floor, outstanding, available to pay, incurred, exposure, excess, gross/net, Indemnity, Expense, coverage alert, follow-up date, take over, "today" and others) have the meaning given in **`specs/00-domain-rules.md` §2 Glossary**. They are not repeated here. Additional terms used only in this document:

| Term | Meaning here |
|---|---|
| Open claim | A claim in any status other than `Closed`. |
| Assigned claim | A claim with an assignee (every claim past `Lodged`, and every closed claim). |
| Append | Adding a file note, repairer message or document (and, in Stretch 3, a manual claimant email). Appends never change status or money. |
| Waiting payment | A payment that is `Requested` (including one awaiting approval) or, once Stretch 2 is built, `Authorised`: committed but not yet sent. |
| Awaiting approval | Stretch 2: a `Requested` payment that reached the large-payment threshold and needs the Claims Manager's decision before it can be sent. |
| Refusal | An action the system declines. Nothing changes and the user is told why (see Edge Cases & Error States). |
| Business default | A value set by the business, listed in domain rules §5, that can change without changing a rule. |
| 10 MB | 10 × 1,048,576 = 10,485,760 bytes. |

### References

| Ref | Document | Role |
|---|---|---|
| [DR] | `specs/00-domain-rules.md` | Only source of business rules, decisions, scope labels, defaults, refusals and demo scenarios. |
| [SDN] | `specs/00-system-design-notes.md` | Technical and process constraints; used here for non-functional requirements, constraints, and technical decisions that requirements cite (H52). |
| [BRIEF] | Customer brief from the hiring panel (extract in [DR] Appendix A and [SDN] §3) | Origin of the problem. |
| [SDD] | `.claude/rules/sdd-workflow.md` | Spec-driven development guardrails. |

### How to read IDs

| ID | Meaning |
|---|---|
| `E01`…`E22` | Epic (a group of related capabilities). |
| `FR-nn` | Functional requirement: "The system shall…". |
| `US-nn` | User story. |
| `AC-nn.m` | Acceptance criterion *m* of story *nn*. |
| `VN-nn` | Verification note: a test-mechanics check of a system constraint, not a business acceptance criterion. |
| `NFR-nn` | Non-functional requirement. |
| `EC-nn` | Edge case or error state. |
| `OQ-nn` | Open question for the product owner (resolved ones are kept under their original ID in "Resolved questions"). |
| `DOM-nn`, `Hnn`, `Snn`, `Bnn` | Domain rule, product owner decision, known gap, brief statement, all in [DR]. |
| Scope | **MVP** or **Stretch 1–4**, as defined in [DR] §0. |
| Priority (MoSCoW) | **Must**, **Should**, **Could**, **Won't** (this release). |

---

## Problem Statement

### Business problem

ProtectYou's adjusters manage motor and property claims across six markets with legacy screens, spreadsheets and email threads [BRIEF B3]. As a result:

- an adjuster cannot see in one place which claims need action today, so follow-ups, repairer replies and new claims slip;
- the claim's story (decisions, reserve changes, payments, letters, evidence, repairer conversations) is scattered, so nobody can answer "who did what, when and why";
- the business cannot state reliably how much it still expects to pay (**outstanding liability**) [BRIEF B10], because reserves and payments are kept apart from the claim and are sometimes added across currencies;
- money controls are weak: a payment can exceed the reserve, be made twice, or be made before the claim is approved; the excess is worked out by hand;
- two adjusters can overwrite each other's work without knowing.

### Goals

| # | Goal | Measured in the demo by |
|---|---|---|
| G1 | One workbench for the adjuster's whole working day ([DR] §1.3). | An adjuster completes triage → pick up → reserve → approve → pay → close on one claim without leaving the workbench. |
| G2 | Claims needing action surface first. | Every seeded flag scenario appears flagged at the top of the right list. |
| G3 | Trustworthy outstanding liability. | Outstanding, available to pay and incurred are always derived, per cost type and per currency; no screen ever adds two currencies. |
| G4 | Money cannot leak. | Every payment guard in Edge Cases & Error States refuses with the stated message; a repeated payment instruction results in one payment. |
| G5 | Complete, permanent claim history. | Every change in the walkthrough appears in the history with person, time and, where the rule requires one, the reason; nothing can be edited or deleted. |
| G6 | Safe collaboration. | Two adjusters in two windows: the second, stale change is refused and names who changed the claim and when. |
| G7 | Stakeholder view. | The Claims Manager answers "how much do we still expect to pay, per currency, market, line and cost type, and who holds which claims" from "All open claims", without being able to change anything. |

### Success measures for the demo

- All MVP acceptance criteria and verification notes pass.
- Every scenario in [DR] §4.19 (DOM-59) is present in the demo data and can be shown in the walkthrough.
- Every question in [DR] §8 (role-play) can be answered by showing the workbench or a stated gap.

---

## Users and Roles

| Role | App user? | Description | May do |
|---|---|---|---|
| **Adjuster** (Adjuster A, Adjuster B; at least two) | Yes | Investigates, reserves, decides, pays and closes claims. | See every claim. Pick up or close an unassigned `Lodged` claim. On claims assigned to them: change status, reserves, follow-up date; request, send and cancel payments. Take over an open claim assigned to someone else (with a reason). Reopen any closed claim. Add notes, messages and documents to any claim. |
| **Claims Manager** (one) | Yes | Oversees the book; plays the business stakeholder in the walkthrough. Read-only. | View "All open claims" (starting page), "Closed claims", search by claim number, claim detail and history; Manager dashboard (Stretch 1, Manager only). Approve or reject payments awaiting approval (Stretch 2 only; the one action open to the Manager). Nothing else: cannot be assigned, cannot take over, cannot request, send or cancel a payment. |
| Claimant | No | Person making the claim; receives simulated letters. | — |
| Policyholder | No | Owner of the policy; the excess belongs to their contract. Kept as a separate role from the claimant even when the same person; shown with the policy on the claim summary. | — |
| Partner repairer | No | Approved garage or contractor; messages are logged by adjusters. | — |
| Vendor / surveyor | No | Supplier paid as Expense; receives no messages or letters. | — |

Permissions in full: [DR] §4.3.

---

## Product Overview

### Capabilities

1. Sign in as a named adjuster or as the read-only Claims Manager (demo login).
2. Caseload lists: "My open claims", "Unassigned (Lodged)", "All open claims", "Closed claims"; search by claim number.
3. Claim summary with policy and policyholder, cover, risk object, money per cost type, flags and full history.
4. Claim lifecycle: pick up, ask for information, approve, back to assessment, close (Settled, Declined, Withdrawn, Duplicate), reopen.
5. Ownership: one assignee per claim; take over with a reason.
6. Reserves per cost type (Indemnity, Expense) as a history of movements.
7. Simulated payments with automatic excess: request, send, simulated bank rejection, retry, cancel.
8. Documents (evidence), repairer message threads, file notes.
9. Automatic simulated letters on three events: Approved, Declined, payment Confirmed.
10. Seven needs-attention flags, always derived.
11. Business stakeholder summary: outstanding and incurred per currency, market, line and cost type; counts by status, flag and adjuster.
12. Audit trail behind every change.
13. Demo data covering every walkthrough scenario, resettable.
14. Stretch: Manager dashboard; Manager approval of large payments; manual claimant email; India motor surveyor flag.

### The adjuster's workflow end to end

```mermaid
flowchart LR
  A[Sign in] --> B[Unassigned list: pick up]
  B --> C[Chase flagged claims]
  C --> D[Answer repairers]
  D --> E[Set or adjust reserves<br/>Indemnity and Expense]
  E --> F{Decide}
  F -->|Approve| G[Request payment<br/>gross entered, excess auto]
  F -->|Decline / Withdrawn / Duplicate| J[Close]
  G --> H[Send on simulated transfer page]
  H --> I[Close as Settled]
```

The Claims Manager watches the whole book read-only ("All open claims", "Closed claims", claim detail and history).

### Assumptions

| # | Assumption | Source |
|---|---|---|
| A1 | All claims already exist (seeded). There is no new-claim intake. | H4, S3 |
| A2 | Payments are simulated; no real money moves and no bank details are collected. | H26, DOM-70, DOM-44 |
| A3 | Letters and repairer messages are simulated; no real email or portal. | DOM-32, DOM-75, S20 |
| A4 | Policies, repairers, vendors and people are seeded reference data. Policies are never changed here. | S2, DOM-19 |
| A5 | First-party claims only, one claimant per claim. Indian claims are own-damage only. | S11, DOM-105 |
| A6 | Resolved: confirmed by the SME and now a requirement (FR-08, FR-33). See Resolved questions. | DOM-35, DOM-37 |
| A7 | Resolved: confirmed by the SME and now a requirement (FR-123, NFR-13). See Resolved questions. | DOM-101 |
| A8 | All demo data is fictional. | DOM-43 |

### Constraints

| # | Constraint | Source |
|---|---|---|
| C1 | Stack is fixed: .NET 11 backend and Angular frontend; no AI SDKs in the application. | CLAUDE.md, [SDD] |
| C2 | Runs locally on one machine with documented steps; no deployment pipeline. | B7, B22 |
| C3 | Demo login with seeded per-person accounts and a shared dummy password; labelled as not real security. | H24, DOM-66, S1 |
| C4 | Six markets, five currencies, all with 2 decimal places. | H30, DOM-16 |
| C5 | MVP first, then Stretch 1–4 in order. | H31 |
| C6 | Time budget deliberately exceeds the brief's target and hard cap; the README declares actual build time, total elapsed time and why. | H31, [SDN] §2 |
| C7 | English only (UI and letters). | [DR] §6 regulatory notes (France) |
| C8 | No production code before an approved `tasks.md`. | [SDD] |

---

## Functional Requirements

Each requirement starts "The system shall". Trace gives the domain source.

### E01 Access and identity

| ID | Requirement | Trace |
|---|---|---|
| FR-01 | require every user to sign in as an individually identified person before any claim data is shown; at least two adjusters and one Claims Manager exist. | DOM-62, H24 |
| FR-02 | give each person exactly one role: Adjuster or Claims Manager. | DOM-63 |
| FR-03 | record every action under the signed-in person and never allow an action to be recorded in another person's name. | DOM-40, DOM-62 |
| FR-04 | label the sign-in as a demo environment that is not real security, and answer every failed sign-in with one generic message. | DOM-66, S1 |
| FR-05 | let a person sign out, and let two different people be signed in at the same time on one computer in separate browser windows. | DOM-65 ([SDN]) |
| FR-06 | let the Claims Manager view "All open claims", "Closed claims", search by claim number, claim detail and history (and the dashboard, Stretch 1), and refuse every action by the Claims Manager on a claim. | DOM-63, DOM-52 |
| FR-07 | show each person only the actions open to them on the claim in its current status. | DOM-52, DOM-01 |

### E02 Caseload and finding claims

| ID | Requirement | Trace |
|---|---|---|
| FR-08 | provide "My open claims" as each adjuster's default list: open claims assigned to them, plus closed claims assigned to them that have a reply owed (a closed claim keeps its last assignee). | DOM-35, DOM-37, A6 (resolved) |
| FR-09 | provide "Unassigned (Lodged)" listing every unassigned `Lodged` claim to every adjuster, sorted oldest reported first. | DOM-35, DOM-37, OQ-04 (resolved) |
| FR-10 | provide "Closed claims" to adjusters and the Claims Manager, showing each closed claim with its outcome and final paid per cost type, sorted newest closed first by default. | DOM-107, H34, SME review §2.8 |
| FR-11 | let any adjuster and the Claims Manager find any claim, open or closed, by its claim number: an exact match on the whole number, ignoring letter case and surrounding spaces; partial search is not offered. | DOM-107, H34, OQ-05 (resolved) |
| FR-12 | let lists be filtered by status and by market. | DOM-37 |
| FR-13 | sort lists (other than "Unassigned (Lodged)" and "Closed claims") flagged claims first, then by oldest follow-up date; within the flagged group and within the unflagged group, claims with no follow-up date come after claims with one; ties are broken by oldest reported first. | DOM-37, OQ-04 (resolved) |
| FR-14 | show in lists only what triage needs: claim number and claimant name as the only personal data (not the policyholder), plus status, market, line, active flags, claim age, follow-up date and outstanding with its currency code. | DOM-46, DOM-37, DOM-55 |
| FR-15 | show claim age as whole days since the reported date. | DOM-38 |
| FR-16 | show outstanding totals on any list per currency only. | DOM-37, DOM-17 |
| FR-17 | show on every list when it was last refreshed. | DOM-37, DOM-58 |

### E03 Claim summary and history

| ID | Requirement | Trace |
|---|---|---|
| FR-18 | show a claim summary with: status and the actions open to this person; active flags; policy (number, line, market, currency, period, cancellation date if any, excess, sum insured if any) with the policyholder; claimant (shown as a separate role from the policyholder even when the same person); risk object; loss event (what, date of loss, where) and reported date and time; claim age; per cost type and in total: reserve, paid (Confirmed), outstanding, available to pay and incurred, with currency; policy excess and remaining excess; assignee; follow-up date; reopen count; history. | DOM-55, DOM-12, DOM-23, B8, OQ-09 (resolved), SME C6 |
| FR-19 | show the risk object: registration, make and model for a motor claim; address for a property claim. | DOM-54 |
| FR-20 | show the claimant's full contact details only on the claim page and offer no way to edit them. | DOM-46, DOM-45 |
| FR-21 | show the claim history: the claim's audit records in time order, each linking to the message, document, reserve movement, payment step or letter involved. | DOM-42 |
| FR-22 | show on a closed claim its outcome, its close reason, and final paid per cost type; earlier outcomes stay visible in the history. | DOM-85, DOM-107, [DR] §4.2 |

### E04 Claim lifecycle

| ID | Requirement | Trace |
|---|---|---|
| FR-23 | hold each claim in one of five statuses (`Lodged`, `InAssessment`, `AwaitingInformation`, `Approved`, `Closed`), with a closing outcome (`Settled`, `Declined`, `Withdrawn`, `Duplicate`) on closed claims; allow only the transitions in [DR] §4.2; and on a refused step show the steps allowed next. | DOM-01, H9 |
| FR-24 | let any adjuster **pick up** an unassigned `Lodged` claim, moving it to `InAssessment` and making them the assignee at the same moment. | DOM-35, [DR] §4.2 |
| FR-25 | let the assignee **ask for information** (`InAssessment` → `AwaitingInformation`) with a reason and a follow-up date. | [DR] §4.2 |
| FR-26 | let the assignee record **information received** (`AwaitingInformation` → `InAssessment`) with no further condition and no reason, keeping the follow-up date. | [DR] §4.2, §4.13 |
| FR-27 | let the assignee **approve** (`InAssessment` → `Approved`) only when Indemnity outstanding is above zero (or, on a reopened claim, Indemnity net Confirmed paid is above zero, H50), and require a coverage-override reason on every approval while a coverage alert is active; approval asks for no reason otherwise. | DOM-81, DOM-22, H11, OQ-01 (resolved) |
| FR-28 | let the assignee move a claim **back to assessment** (`Approved` → `InAssessment`) with a reason, refused while any Indemnity payment is `Requested`. | [DR] §4.2, DOM-73 |
| FR-29 | let the assignee **close as Settled** only from `Approved`, only when net Confirmed Indemnity paid is above zero; the confirmation shows the amount of reserve being released per cost type. | DOM-02 |
| FR-30 | let a claim **close as Declined** from `Lodged`, `InAssessment`, `AwaitingInformation` or `Approved` only with one decline reason from the business list and a customer-facing explanation; `OutsidePolicyPeriod` only while a coverage alert is active; `InformationNotProvided` never on an India (IN) claim. | DOM-02, DOM-22, DOM-105, H37, H38, H42 |
| FR-31 | let a claim **close as Withdrawn** from the same statuses with a text reason. | DOM-02, H37 |
| FR-32 | let a claim **close as Duplicate** from the same statuses with the original claim number and a text reason; the original must exist, be on the same policy, be a different claim and not itself be closed as Duplicate; the original's history gains the entry "claim {number} closed as duplicate of this claim". | DOM-02, [DR] §4.2, H37 |
| FR-33 | on any close: refuse while any payment is `Requested`; refuse `Declined`/`Withdrawn`/`Duplicate` when net Confirmed Indemnity paid is above zero (Expense paid does not count); release the remaining reserve of each cost type that has an amount left to release (one release per such cost type; no zero-value release is recorded) together with the close, or do nothing; clear the follow-up date; if the claim was unassigned, make the closing adjuster the assignee; and keep the last assignee on the closed claim. | DOM-02, DOM-73, DOM-83, [DR] §4.2, A6 (resolved), SME review §2.3 |
| FR-34 | never close a claim automatically, including when the claimant never replies. | DOM-02, H38 |
| FR-35 | let any adjuster **reopen** a closed claim of any outcome (including `Duplicate`) with a reason, moving it to `InAssessment`, making them the assignee, increasing the reopen count, keeping the previous outcome and any duplicate link in the history, leaving each cost type's reserve at the amount already paid, and not resetting the excess. | [DR] §4.2, DOM-85, DOM-91, H33 |
| FR-36 | allow a reopened claim that has Confirmed Indemnity payments to close only as `Settled`. | DOM-02 |
| FR-37 | on a closed claim accept notes, messages and documents, and refuse status changes (other than reopen), reserve changes, follow-up changes and payments. | DOM-03 |
| FR-38 | let the assignee set the follow-up date in `InAssessment`, `AwaitingInformation` or `Approved`, to today or later, without a reason; record it in the history; keep it on take over and between `InAssessment` and `AwaitingInformation`; clear it on close; not use it on `Lodged`. | [DR] §4.13 |
| FR-39 | require every reason the rules ask for (coverage override, transition reason, reserve change, close text, customer explanation, cancel, take over, reopen) to be 10–1000 characters, and ask for no reason where the rules require none (pick up, information received, follow-up date change, approval without a coverage alert). | [DR] §5, §4.13, DOM-39 |

### E05 Ownership and take over

| ID | Requirement | Trace |
|---|---|---|
| FR-40 | allow a `Lodged` claim to be unassigned and give every claim past `Lodged` exactly one assignee. | DOM-35 |
| FR-41 | on an assigned claim, allow only the assignee to change status, reserve, follow-up date or payments. | DOM-52 |
| FR-42 | let any adjuster **take over** an open claim assigned to someone else, with a reason, becoming the assignee; leave the follow-up date, reserves and `Requested` payments unchanged; let the new assignee send or cancel those payments; record the former and new assignee in the history. | DOM-106, H32 |
| FR-43 | refuse take over of a closed claim, an unassigned claim, or one already assigned to the acting adjuster, and refuse it for the Claims Manager. | DOM-106 |
| FR-44 | let any adjuster, assignee or not, add notes, messages and documents to any claim. | DOM-52 |

### E06 Policy and cover

| ID | Requirement | Trace |
|---|---|---|
| FR-45 | show the policy as reference only (number, line, market, currency, inception and expiry dates, optional cancellation date, excess, optional sum insured, policyholder) and offer no way to change it. | DOM-19, DOM-23, DOM-55 |
| FR-46 | raise a coverage alert when the date of loss is before inception, after expiry, or on or after the cancellation date, comparing calendar dates inclusively (a loss on the expiry date is covered). | DOM-18, DOM-22 |
| FR-47 | show the coverage alert in the caseload and on the claim, and never block the claim because of it. | DOM-22 |
| FR-48 | hold every claim to: date of loss ≤ reported date ≤ today; claim line equals policy line; risk object matches the line. (Checks on the demo data; there is no intake.) | DOM-20, DOM-21, DOM-54, H4 |

### E07 Reserves and cost types

| ID | Requirement | Trace |
|---|---|---|
| FR-49 | keep reserves per cost type (Indemnity, Expense) as a permanent history of movements (`Initial`, `Adjustment`, `Release`), each recording the change, the resulting total, the reason, the person and the time. | DOM-05, DOM-12 |
| FR-50 | let the adjuster enter the **new total** for a cost type and work out the movement; entering the current total changes nothing. | DOM-05 |
| FR-51 | allow reserve changes only in `InAssessment`, `AwaitingInformation` and `Approved`, by the assignee; release happens only by closing. | DOM-61 |
| FR-52 | refuse a reserve total below that cost type's reserve floor, which is net Confirmed paid plus the net of waiting payments on that cost type, with "The reserve can't be lower than paid and waiting payments ({amount})."; never let a reserve, outstanding or available to pay go below zero. | DOM-08, DOM-07, DOM-68, DOM-85, SME C2 |
| FR-53 | derive, never accept as input: outstanding = reserve − net Confirmed paid; available to pay = outstanding − net of `Requested` payments; incurred = net Confirmed paid + outstanding; each per cost type and as a claim total. | DOM-06, DOM-68, DOM-80, DOM-90 |
| FR-54 | never move reserve between cost types by itself, and run every overpayment, below-zero, reserve-floor and available-to-pay check per cost type. | DOM-84, DOM-08 |
| FR-55 | hold reserves net of excess. | DOM-61, DOM-90 |

### E08 Payments and excess

| ID | Requirement | Trace |
|---|---|---|
| FR-56 | let the assignee request a payment by choosing cost type, payee type, payee and gross amount (Expense: optional label `Surveyor`, `Legal` or `Other`): Indemnity only on an `Approved` claim, to the claimant or a partner repairer in the claim's market; Expense in `InAssessment`, `AwaitingInformation` or `Approved`, to a vendor in the claim's market. A new payment starts as `Requested`. | DOM-67, DOM-82, DOM-09 |
| FR-57 | on an Indemnity request apply excess = the smaller of remaining excess and gross, and net = gross − excess; on an Expense request apply no excess. | DOM-87, DOM-88 |
| FR-58 | show a confirmation step with gross, excess applied, net and currency before a payment request is saved. | DOM-67, DOM-92 |
| FR-59 | refuse a request whose gross is zero or less with "The amount must be more than zero." (whatever the remaining excess, and for either cost type); otherwise refuse an Indemnity request whose gross is no more than the remaining excess with "This amount is absorbed by the policy excess."; in both cases record nothing and leave remaining excess unchanged. | DOM-89 |
| FR-60 | refuse a request whose net exceeds available to pay for its cost type, showing gross, excess, net and available to pay together. | DOM-07, DOM-67 |
| FR-61 | ensure that requests made at the same moment can never together exceed available to pay. | DOM-50 |
| FR-62 | treat the same payment instruction submitted twice as one payment and return the original result; never report a repeat as a colleague's conflicting change; not offer "pay again" while the outcome of an instruction is unknown. | DOM-11, DOM-58, R19 |
| FR-63 | provide a simulated transfer page listing the claim's `Requested` payments with gross, excess applied, net, currency and a fictional masked payee label (for example `Account ****1234, synthetic`). | DOM-70, DOM-92 |
| FR-64 | on **Send payment**, mark the payment `Confirmed` with a generated reference beginning `SIM-` and a confirmed date and time; sending an already Confirmed payment returns the original result and makes no second transfer. | DOM-70, DOM-72 |
| FR-65 | provide a clearly labelled demo control **Simulate bank rejection** that marks a `Requested` payment `Failed` with reason `SimulatedRejection`; `Failed` is final; a new attempt is a new payment; the request offered on a `Failed` payment as **Retry** links the new payment to the failed one, and a new payment requested any other way is not linked. | DOM-70, DOM-71, SME C3 |
| FR-66 | let the assignee cancel a `Requested` payment with a reason; `Cancelled` is final; cancelling twice has the effect of cancelling once. | DOM-71, DOM-72 |
| FR-67 | free the committed amount and give back the excess taken by a `Failed` or `Cancelled` payment; derive remaining excess as policy excess − excess applied on `Requested` or `Confirmed` payments; not reset the excess on reopen. | DOM-71, DOM-88, DOM-91 |
| FR-68 | record for each payment: cost type, payee type, payee, gross, excess applied, net, currency, requested date and time, confirmed date and time, reference; never edit or delete a payment; add each state change to its history and the claim history; use the confirmed date as value date; allow no back- or forward-dating. | DOM-10, DOM-74 |
| FR-69 | refuse sending a payment on a closed claim. (Close and back-to-assessment guards: FR-28, FR-33.) | DOM-73 |
| FR-70 | let only the assignee send or cancel a `Requested` payment (after a take over, the new assignee); refuse payment actions by the Claims Manager. | DOM-69, DOM-106 |
| FR-71 | count only `Confirmed` payments as paid. | DOM-68 |
| FR-72 | support the mistaken-payment procedure: a `Requested` payment is cancelled with a reason; a `Confirmed` payment stays as recorded and the adjuster adds a file note ("payment {ref} recorded in error; finance to recover"). | [DR] §4.7, H23 |

### E09 Documents

| ID | Requirement | Trace |
|---|---|---|
| FR-73 | let any adjuster attach a document with a required type (Photo, Repair Estimate, Invoice, Police/Incident Report, Proof of Ownership, Correspondence, Other), recording who added it, when, its original name and its size. | DOM-25 |
| FR-74 | ask the adjuster to confirm the claim number before a document is attached. | DOM-26 |
| FR-75 | accept only PDF, JPG and PNG files up to 10 MB each (10 × 1,048,576 = 10,485,760 bytes), refusing anything else with a clear reason (HEIC is refused). | DOM-27, SME review §2.6 |
| FR-76 | attach a document fully with all its details, or not at all. | DOM-28 |
| FR-77 | never delete or overwrite a document; a replacement is a new document. | DOM-26 |
| FR-78 | let adjusters and the Claims Manager see the claim's documents with their details and open them. | DOM-25, B4 |

### E10 Repairer messages and file notes

| ID | Requirement | Trace |
|---|---|---|
| FR-79 | hold partner repairers (name, type, market) as reference data in every market, offer only repairers in the claim's market as message recipients, and never offer vendors as recipients. | DOM-30, DOM-31 |
| FR-80 | let any adjuster send an outbound message (1–4000 characters, optional documents) in the thread for one claim and one repairer, shown as sent at once; every attached document obeys FR-73…FR-76 (type required, claim-number confirmation, file rules). | DOM-31, DOM-32, DOM-25, DOM-26, SME C7 |
| FR-81 | let any adjuster log an inbound repairer reply, recording the sending repairer and who logged it. | DOM-31, DOM-32 |
| FR-82 | show messages as a thread per claim and repairer with direction, author, date and time; never edit or delete a message. | DOM-31 |
| FR-83 | show an on-screen reminder, when writing to a repairer, not to include claimant information the repair does not need (not enforced). | DOM-33 |
| FR-84 | let any adjuster add an internal file note (author, date and time, text of 1–4000 characters) in any status; never edit or delete it. | DOM-53, [DR] §5, OQ-06 (resolved) |
| FR-85 | accept notes, messages and documents on closed claims. | DOM-03 |

### E11 Notifications (simulated letters)

| ID | Requirement | Trace |
|---|---|---|
| FR-86 | produce a letter automatically on: (a) claim **Approved** → claimant; (b) claim closed **Declined** → claimant; (c) payment **Confirmed** → payee if claimant or repairer (a vendor gets none). | DOM-76, H28 |
| FR-87 | keep each letter on the claim, never changed: recipient, channel "Email (simulated)", template, subject, text, causing business event, date and time, status "Sent (simulated)"; the letter exists only if the business action happened. | DOM-75 |
| FR-88 | state the policy excess in the Approved letter. | DOM-77, H36 |
| FR-89 | show in the Declined letter only the decline reason label and the customer-facing explanation, ending with one line naming the complaints body of the claim's market. | DOM-76, DOM-77, H37, H39 |
| FR-90 | show in a claimant payment advice gross, excess applied and net; in a repairer payment advice the invoice amount (gross), the amount paid (net) and the balance to collect from the policyholder (excess applied). | DOM-77, DOM-92, H36 |
| FR-91 | include in letters only the claim number and the facts of that event; never reserves, other payees or internal notes. | DOM-77 |
| FR-92 | produce one letter per business event and recipient; each approval, decline or payment (including after back-to-assessment or a reopen) is a new event; a repeat of the same action produces no new letter. | DOM-76 |
| FR-93 | never let a letter failure stop or undo the business action; add a separate `NotificationFailed` history entry linked to the action. | DOM-78 |
| FR-94 | send no real email. | DOM-75, S20 |

### E12 Needs-attention flags

| ID | Requirement | Trace |
|---|---|---|
| FR-95 | work out every flag from the claim's facts each time it is shown, using the business "today" and clock hours; never let a flag be set or cleared by hand; show active flags in the caseload and on the claim. | DOM-36, DOM-101 |
| FR-96 | flag **follow-up overdue** on any open claim whose follow-up date is before today. | DOM-36(a) |
| FR-97 | flag **reply owed** on any claim, including closed, while the most recent message in any of its repairer threads is inbound; an outbound message clears only its own thread, so with two or more threads the flag stays on while any thread's latest message is inbound. | DOM-36(b), SME review §2.4 |
| FR-98 | flag **pick-up overdue** on a `Lodged` claim more than 48 clock hours (weekends included) after its reported date and time. | DOM-36(c), DOM-101, SME C6 |
| FR-99 | flag **coverage alert** while FR-46 applies. | DOM-36(e), DOM-22 |
| FR-100 | flag **no reserve set** on an open claim past `Lodged` with no Indemnity reserve movement since it was picked up or last reopened, except a reopened claim with Indemnity paid above zero (H50); only an Indemnity reserve movement since then clears it (an Expense reserve alone does not). | DOM-36(g), DOM-05, DOM-81, H35, SME C4 |
| FR-101 | flag **no follow-up date** on an open claim past `Lodged` with no follow-up date. | DOM-36(h), H35 |
| FR-102 | flag **payment needs action** on an open claim when a payment is `Failed` with no retry linked to it, or `Requested` for more than 48 clock hours (2 days, weekends included); closing the claim resolves it. | DOM-36(i), H35, SME C3, OQ-02 (resolved) |

### E13 Business stakeholder summary ("All open claims")

| ID | Requirement | Trace |
|---|---|---|
| FR-103 | provide "All open claims" to adjusters and the Claims Manager, with assignee, Indemnity outstanding and Expense outstanding columns and a filter by assignee (in addition to status and market). | DOM-37, H22, H34 |
| FR-104 | summarise outstanding on open claims per currency, then market, line and cost type, with Indemnity and Expense in separate columns and a total per currency; incurred with the same split; no total across currencies; IBNR excluded. | DOM-86, DOM-17 |
| FR-105 | show counts of open claims by status and by flag. | H22 |
| FR-106 | show the number of unassigned `Lodged` claims separately from the outstanding figures. | DOM-37, H35 |
| FR-107 | show "All open claims" to the Claims Manager after sign-in, also once the Stretch 1 dashboard exists. | DOM-63, product owner decision (OQ-07 resolved) |

### E14 Audit trail

| ID | Requirement | Trace |
|---|---|---|
| FR-108 | record every change to a claim with what happened, who, when, a before-and-after summary and the reason where the rule requires one, together with the change or not at all. | DOM-39, [DR] §4.13, SME C5 |
| FR-109 | give one action one record covering everything it did (for example status plus reserve release); the only linked extra entries are `NotificationFailed` and the duplicate entry on the original claim. | DOM-39, DOM-78 |
| FR-110 | record the adding of a note, message or document; link each letter to the record of the event that caused it. | DOM-39 |
| FR-111 | never allow an audit record to be edited or deleted. | DOM-41 |
| FR-112 | never put personal data in audit before-and-after summaries. | DOM-45 |

### E15 Working together and reliability

| ID | Requirement | Trace |
|---|---|---|
| FR-113 | refuse a status, reserve, follow-up date, payment or assignment change if any such change was made to the claim since the person opened it, doing nothing and telling them who changed it and when; appends (note, message, document) neither conflict nor make an older view stale. | DOM-49, DOM-51, SME C8 |
| FR-114 | never refuse a note, message or document because of a colleague's change. | DOM-51 |
| FR-115 | show the updated claim after every action. | DOM-58 |
| FR-116 | make every action all-or-nothing: status, reserve release and audit record (and, for a payment step, the payment's new state) happen together or not at all. A letter is recorded only if its action happened; a letter failure does not undo the action (FR-93) and adds a linked `NotificationFailed` entry. | DOM-02, DOM-28, DOM-39, DOM-75, DOM-78, B11, SME C1 |

### E16 Markets, money and dates

| ID | Requirement | Trace |
|---|---|---|
| FR-117 | support the six markets and their currencies (UK GBP, IE EUR, FR EUR, IN INR, AU AUD, US USD); take each claim's currency from its policy and never change it; use it for every reserve and payment on the claim. | DOM-15, DOM-99, H30 |
| FR-118 | keep every amount exact and always show it with its ISO currency code (for example `AUD 1,250.00`), never a bare symbol. | DOM-14 |
| FR-119 | show INR amounts with Indian grouping (for example `INR 12,50,000.00`) and every other currency with its usual grouping, by currency, not by viewer. | DOM-100 |
| FR-120 | accept typed amounts as plain digits with an optional decimal point, in the claim's currency, with no more decimals than the currency's ISO 4217 minor unit. | DOM-16, DOM-100, DOM-15 |
| FR-121 | never add amounts of different currencies on any screen, list, summary or letter. | DOM-17 |
| FR-122 | show dates unambiguously (for example `14 Dec 2026`), never shift calendar dates (loss, cover) by time of day or user location, and show times of day the same way for every market with their label. | DOM-14, DOM-101 |
| FR-123 | show "today" as one labelled reference date for the whole business, the UTC calendar date, with a label saying so; count the 48-hour and 2-day thresholds in clock hours, weekends included. | DOM-101, [SDN] DOM-101, A7 (resolved) |
| FR-124 | give each claim a unique number `{market}-{MOT|PRP}-{6-digit sequence}` (for example `IN-MOT-000123`). | [DR] §4.13, DOM-99 |
| FR-125 | hold the business defaults of [DR] §5 (including India regulatory settlement days = 30, held as a value only and not enforced) so they can change without changing a rule: their codes and values in one settings place, and their display text (such as decline reason labels, document type labels and each market's complaints body line) in one set of resource files per language (English now). | [DR] §5, H20, DOM-103, [SDN] H52 |

### E17 Personal data

| ID | Requirement | Trace |
|---|---|---|
| FR-126 | contain only fictional people and data. | DOM-43 |
| FR-127 | collect no bank details; payee labels on the transfer page are fictional and masked. | DOM-44, DOM-70 |
| FR-128 | keep personal data out of operational records (such as application logs); letter text is kept only with its claim. | DOM-45 |

### E18 Demo data and scenarios

| ID | Requirement | Trace |
|---|---|---|
| FR-129 | provide demo data containing every scenario listed in [DR] §4.19 (DOM-59), including a closed claim with a reply owed, an Approved claim carrying a coverage-override reason, an `AwaitingInformation` claim with an overdue follow-up, and a Declined claim to reopen; "close to using up its reserve" means Indemnity available to pay above zero and at most 10% of the Indemnity reserve. | DOM-59, [DR] §5, OQ-10 (resolved), SME review §2.5 |
| FR-130 | set all demo dates and times relative to now so that flags stay true whenever the demo runs; every demo claim holds a reported date and time. | DOM-59, SME C6 |
| FR-131 | allow the demo data to be reset to its starting state. | DOM-59 |
| FR-132 | keep every demo claim consistent with FR-48 and give every demo claim past `Lodged` an `Initial` Indemnity reserve, except the one showing "no reserve set". | DOM-05, DOM-20, DOM-21, DOM-54, DOM-59 |

### E19 Manager dashboard (Stretch 1)

| ID | Requirement | Trace |
|---|---|---|
| FR-133 | provide a read-only dashboard for the Claims Manager only (not offered to adjusters), with filters market, line, adjuster and period (reported date), default all and the current month, showing when figures were last refreshed; the period applies only to measures of activity in the period (pick-up within 48 hours, reopen rate and reasons, outcome mix, average days to close, failed payments), and figures about the current open claims ignore it, each period-based figure being marked. | H46, DOM-93, DOM-63, [DR] §4.14, OQ-07 (resolved) |
| FR-134 | show workload: open claims by status; unassigned `Lodged`; count per flag (the seven); open claims per adjuster with flagged count. | DOM-94 |
| FR-135 | show ageing of open claims from reported date in buckets 0–7, 8–30, 31–90, >90 days, plus the oldest open claim. | DOM-95 |
| FR-136 | show service levels: pick-up within 48 h rate (picked up within 48 h ÷ picked up in period); claims now past the pick-up deadline; follow-ups overdue; and a tile "IN open claims 30+ days since report (approximate)" counting open IN claims whose days since report exceed the IN regulatory settlement days. | DOM-96, DOM-103, H40 |
| FR-137 | show quality: reopen rate (claims reopened at least once ÷ claims closed or reopened in the period) with counts per reopen reason and a note that every reason counts; outcome mix; average days from report to close; counts next to every rate. | DOM-97 |
| FR-138 | show money per currency → market → line → cost type: outstanding, paid (Confirmed), incurred; payments waiting to be sent (count and amount); failed payments in the period; one tile per currency and no grand total. | DOM-98, DOM-17 |

### E20 Manager approval of large payments (Stretch 2)

| ID | Requirement | Trace |
|---|---|---|
| FR-139 | hold one large-payment approval threshold per currency as a business default (illustrative demo values: GBP 5,000.00; EUR 6,000.00; INR 5,00,000.00; AUD 10,000.00; USD 7,500.00) and mark a new payment request **"Awaiting approval"** when **either** its net amount **or** the claim's paid plus committed total across both cost types (net Confirmed, plus net of payments `Requested` or `Authorised`, including this payment) is at or above the threshold of the claim's currency; below the threshold nothing changes and the payment can be sent at once. | DOM-69, [DR] §5, H44 |
| FR-140 | let the Claims Manager, and only the Claims Manager, **approve** a payment awaiting approval (`Requested` → `Authorised`) or **reject** it with a reason of 10–1000 characters (`Requested` → `Rejected`, final, freeing the committed amount and any excess it took); this is the only action open to the Claims Manager, who still cannot request, send or cancel a payment, be assigned or take over a claim; the person who requested a payment can never approve it; refuse an approval or rejection by anyone else, without a valid reason (reject), or on a payment not awaiting approval; record for each approval and rejection the approver, the time, the threshold in force and the payment's net amount at that moment. | DOM-63, DOM-69, DOM-71, §4.7, §4.18, H44 |
| FR-141 | for a payment awaiting approval: show it as "Awaiting approval" with Send and Simulate bank rejection not available, refuse sending it, and let the assignee cancel it with a reason; for an `Authorised` payment: show it as "Approved", let the assignee send it (`Authorised` → `Confirmed`), simulate a bank rejection (`Authorised` → `Failed`) or cancel it with a reason (`Authorised` → `Cancelled`); for a `Rejected` payment: show "Rejected" with the Manager's name, the date and the reason. Count `Authorised` payments as committed in available to pay and in the reserve floor; block close and back-to-assessment while a payment is awaiting approval or `Authorised` (as for `Requested`, FR-28, FR-33); keep payments awaiting approval or approved, and their approval, unchanged on take over (the new assignee sends or cancels them); re-check available to pay when sending (approval never overrides FR-60); never revive a `Rejected`, `Failed` or `Cancelled` payment on reopen; let approvals not expire; add no new flag (flag rules unchanged). | DOM-08, DOM-68, DOM-69, DOM-70, DOM-71, DOM-73, DOM-106, §4.7, H44, SME C9 |

### E21 Manual claimant email (Stretch 3)

| ID | Requirement | Trace |
|---|---|---|
| FR-142 | let an adjuster write a manual email to the claimant from the message composer on any claim, open or closed (it is an append, for example a reply to a complaint on a closed claim), recorded as sent (simulated) and shown in the claim history. | DOM-79, DOM-03, SME review §2.7 |
| FR-143 | never create a "reply owed" flag from claimant emails; claimant replies are not simulated. | DOM-79 |

### E22 India motor surveyor flag (Stretch 4)

| ID | Requirement | Trace |
|---|---|---|
| FR-144 | show the advisory "Surveyor required (IN motor)" on an open IN motor claim whose estimated loss before excess (Indemnity reserve + policy excess) is above INR 50,000.00; the advisory is not one of the seven needs-attention flags and does not affect list order, flag counts, the summary or the dashboard; it is not shown on closed claims. | DOM-102, H41, OQ-08 (resolved) |
| FR-145 | treat the advisory as information only: it never blocks an action and records no "surveyor assigned" fact. | DOM-102 |

---

## User Stories

INVEST stories. Priority uses MoSCoW. MVP stories are Must unless marked; Stretch stories are Should (Stretch 1) or Could (Stretch 2–4). Rules that no user asks for directly are listed as **System constraints** after the stories.

### E01 Access and identity

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-01 | As an adjuster or Claims Manager, I want to sign in as myself, so that the workbench knows who I am and what I may do. | Must | MVP | FR-01, FR-02, FR-04, FR-107; DOM-62, DOM-63, DOM-66, H24 |
| US-02 | As an adjuster, I want to sign out and to work side by side with a colleague signed in on the same computer, so that the demo can show two people at once. | Must | MVP | FR-05; DOM-65 |
| US-03 | As an adjuster, I want every action recorded under my own name and never under a colleague's, so that I answer only for what I did. | Must | MVP | FR-03; DOM-40, DOM-62 |
| US-04 | As a Claims Manager, I want read-only access to every claim, so that I can oversee the book without being able to change it or move money. | Must | MVP | FR-06; DOM-63, DOM-52 |
| US-05 | As an adjuster, I want to see only the actions open to me on a claim, so that I never try something I am not allowed to do. | Must | MVP | FR-07; DOM-01, DOM-52 |

### E02 Caseload and finding claims

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-06 | As an adjuster, I want "My open claims" as my starting list, so that I see my own workload first. | Must | MVP | FR-08, FR-14, FR-15; DOM-35, DOM-37, DOM-38, DOM-46 |
| US-07 | As an adjuster, I want an "Unassigned (Lodged)" list, oldest first, so that I can triage and pick up new claims in turn. | Must | MVP | FR-09; DOM-35, DOM-37 |
| US-08 | As an adjuster, I want to filter by status and market and see flagged claims first, so that I act on the most urgent claims. | Must | MVP | FR-12, FR-13; DOM-37 |
| US-09 | As an adjuster, I want list totals of outstanding per currency, so that I never read a meaningless cross-currency figure. | Must | MVP | FR-16; DOM-17, DOM-37 |
| US-10 | As an adjuster, I want each list to show when it was last refreshed, so that I know how current it is. | Must | MVP | FR-17; DOM-37, DOM-58 |
| US-11 | As an adjuster or Claims Manager, I want a "Closed claims" list with outcome and final paid per cost type, newest first, so that I can review finished files. | Must | MVP | FR-10, FR-22; DOM-107, H34 |
| US-12 | As an adjuster or Claims Manager, I want to find any claim by its claim number, so that I can answer a call or complaint about it. | Must | MVP | FR-11; DOM-107, H34 |

### E03 Claim summary and history

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-13 | As an adjuster, I want one claim summary with policy and policyholder, cover, risk object, money and flags, so that I can review the claim without other systems. | Must | MVP | FR-18, FR-19, FR-22; DOM-12, DOM-54, DOM-55 |
| US-14 | As an adjuster, I want the claimant's full contact details only on the claim page, so that personal data is shown only where needed. | Must | MVP | FR-14, FR-20; DOM-45, DOM-46 |
| US-15 | As an adjuster or Claims Manager, I want the claim history in time order with links to the items involved, so that I can see everything that happened. | Must | MVP | FR-21; DOM-42 |

### E04 Claim lifecycle

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-16 | As an adjuster, I want to pick up an unassigned Lodged claim, so that it becomes mine and moves into assessment. | Must | MVP | FR-23, FR-24, FR-40; DOM-01, DOM-35, DOM-49 |
| US-17 | As the assignee, I want to ask for information with a reason and a follow-up date, and to record when it arrives, so that the claim waits with a clear next step and assessment resumes when the answer comes. | Must | MVP | FR-25, FR-26, FR-34, FR-38; [DR] §4.2, DOM-02, H38 |
| US-18 | As the assignee, I want to approve a claim, so that Indemnity can be paid. | Must | MVP | FR-27; DOM-01, DOM-22, DOM-81, H11 |
| US-19 | As the assignee, I want to move an approved claim back to assessment with a reason, so that I can reconsider a decision. | Must | MVP | FR-28; DOM-73 |
| US-20 | As the assignee, I want to close an approved claim as Settled, so that the file is complete and no reserve stays booked. | Must | MVP | FR-29, FR-33, FR-69; DOM-01, DOM-02, DOM-73, DOM-83 |
| US-21 | As the assignee, I want to close a claim as Declined with a reason and a customer explanation, so that the claimant gets a clear written decision. | Must | MVP | FR-30, FR-33, FR-116; DOM-02, DOM-22, DOM-83, DOM-89, DOM-105, H37, H38, H42 |
| US-22 | As the assignee, I want to close a claim the claimant drops as Withdrawn, or a repeat report as a Duplicate of the original claim, so that each loss is handled once and every file is closed properly. | Must | MVP | FR-31, FR-32, FR-33; DOM-02, [DR] §4.2 |
| US-23 | As an adjuster, I want to close an unassigned Lodged claim without picking it up first, so that obvious withdrawals, duplicates or declines are cleared fast. | Must | MVP | FR-33, FR-40; DOM-35, DOM-52 |
| US-24 | As an adjuster, I want to reopen any closed claim with a reason, so that complaints, late invoices or mistakes can be handled. | Must | MVP | FR-35, FR-36; DOM-02, DOM-85, DOM-91, H33 |
| US-25 | As an adjuster, I want a closed claim to keep accepting notes, messages and documents while refusing status, reserve, follow-up and payment changes until it is reopened, so that I can still file correspondence without the closed figures changing. | Must | MVP | FR-37; DOM-03 |
| US-26 | As the assignee, I want to set a follow-up date, so that I am reminded when to act next. | Must | MVP | FR-38; [DR] §4.13 |
| US-27 | As an adjuster, I want one clear length rule for every reason the workbench asks me for, and no reason asked where none is needed, so that the history explains decisions without slowing routine steps. | Must | MVP | FR-39; [DR] §5, §4.13, DOM-39 |

### E05 Ownership and take over

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-28 | As an adjuster who is not the assignee, I want to add notes, messages and documents to a colleague's claim while only the assignee changes its status, reserves, follow-up date or payments, so that I can help without blurring who owns the decisions and the money. | Must | MVP | FR-40, FR-41, FR-44; DOM-35, DOM-52 |
| US-29 | As an adjuster, I want to take over a colleague's open claim with a reason, and be stopped when a take over makes no sense, so that an absent colleague does not freeze a claim or a customer's payment and handovers stay meaningful. | Must | MVP | FR-42, FR-43, FR-70; DOM-69, DOM-106, H32 |

### E06 Policy and cover

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-30 | As an adjuster, I want the policy shown as reference with excess, sum insured and policyholder, so that I can decide and settle within its terms. | Must | MVP | FR-45; DOM-19, DOM-23, DOM-55 |
| US-31 | As an adjuster, I want a coverage alert when the date of loss is outside cover, so that I decide consciously instead of the claim being silently rejected. | Must | MVP | FR-46, FR-47, FR-99; DOM-18, DOM-22, DOM-36(e) |

### E07 Reserves and cost types

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-32 | As the assignee, I want to set the Indemnity and Expense reserves by entering a new total with a reason, and be stopped from going below what is paid or waiting to be paid, so that the expected cost stays current, its history is kept and no payment can overrun the reserve. | Must | MVP | FR-49, FR-50, FR-51, FR-52, FR-55; DOM-05, DOM-07, DOM-08, DOM-61, DOM-85 |
| US-33 | As an adjuster, I want outstanding, available to pay and incurred worked out per cost type, so that I can trust the figures. | Must | MVP | FR-53, FR-54, FR-71; DOM-06, DOM-12, DOM-68, DOM-80, DOM-84, DOM-90 |

### E08 Payments and excess

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-34 | As the assignee, I want to request an Indemnity payment by entering the gross invoice with the excess taken off automatically, so that the policyholder's share is applied correctly. | Must | MVP | FR-56, FR-57, FR-58; DOM-67, DOM-82, DOM-87, DOM-88, DOM-90, DOM-92 |
| US-35 | As the assignee, I want to request an Expense payment to a vendor during assessment, so that a surveyor can be paid before a decision. | Must | MVP | FR-56, FR-57; DOM-09, DOM-82, DOM-87 |
| US-36 | As the assignee, I want a payment request refused when its amount is not above zero, is fully absorbed by the excess, or exceeds available to pay (with the figures shown), so that no zero-value payment or overpayment is ever made. | Must | MVP | FR-59, FR-60; DOM-07, DOM-67, DOM-89 |
| US-37 | As the assignee, I want a repeated payment instruction to give one payment, and simultaneous requests never to exceed available to pay together, so that a double-click, slow response or second window never pays twice or beyond the reserve. | Must | MVP | FR-61, FR-62; DOM-11, DOM-50, DOM-58 |
| US-38 | As the assignee, I want to send a requested payment on the simulated transfer page, so that it is Confirmed and counts as paid. | Must | MVP | FR-63, FR-64, FR-70, FR-116; DOM-11, DOM-69, DOM-70, DOM-72, DOM-92 |
| US-39 | As the assignee, I want to simulate a bank rejection and retry with a new, linked payment, so that the demo shows a failed transfer handled honestly. | Must | MVP | FR-65, FR-67; DOM-70, DOM-71, DOM-91 |
| US-40 | As the assignee, I want to cancel a requested payment with a reason, so that a wrong request is stopped before it is sent. | Must | MVP | FR-66, FR-67; DOM-71, DOM-72, DOM-91 |
| US-41 | As an adjuster, I want each payment kept unchanged with its full details and history, so that I can answer what was paid, to whom, when and why. | Must | MVP | FR-68; DOM-10, DOM-74 |
| US-42 | As the assignee, I want a clear way to record a mistaken Confirmed payment, so that finance can recover it without the records being falsified. | Should | MVP | FR-72; H23, [DR] §4.7 |

### E09 Documents

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-43 | As an adjuster, I want to attach a typed document after confirming the claim number, so that evidence is filed on the right claim. | Must | MVP | FR-73, FR-74, FR-76; DOM-25, DOM-26, DOM-28 |
| US-44 | As an adjuster, I want unsupported or oversized files refused with a clear reason, so that only usable evidence enters the file. | Must | MVP | FR-75; DOM-27 |
| US-45 | As an adjuster or Claims Manager, I want documents kept forever and viewable, so that the original evidence is always available. | Must | MVP | FR-77, FR-78; DOM-25, DOM-26 |

### E10 Repairer messages and file notes

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-46 | As an adjuster, I want to message a partner repairer in the claim's market, so that repair conversations live on the claim instead of in email. | Must | MVP | FR-79, FR-80, FR-82, FR-83; DOM-25, DOM-26, DOM-30, DOM-31, DOM-32, DOM-33 |
| US-47 | As an adjuster, I want to log a repairer's reply, so that the thread is complete and I see that a reply is owed. | Must | MVP | FR-81, FR-82; DOM-31, DOM-32 |
| US-48 | As an adjuster, I want to add internal file notes in any status, so that my working reasoning is on the file. | Must | MVP | FR-84, FR-85; DOM-03, DOM-53 |

### E11 Notifications (simulated letters)

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-49 | As a claimant (served by the adjuster), I want exactly one short letter when my claim is approved (stating my excess), declined (with the reason, an explanation and where to complain) or paid to me (gross, excess and net), so that I understand each decision and payment without duplicate or over-informative letters. | Must | MVP | FR-86, FR-87, FR-88, FR-89, FR-90, FR-91, FR-92, FR-94; DOM-75, DOM-76, DOM-77, DOM-92, H36, H37, H39 |
| US-50 | As a partner repairer (served by the adjuster), I want a payment advice showing the invoice amount, the amount paid and the balance to collect from the policyholder, so that I know why the payment is short. | Must | MVP | FR-86, FR-90, FR-91; DOM-76, DOM-77, DOM-92, H36 |
| US-51 | As an adjuster, I want my action to succeed even if its letter fails, with the failure visible in the history, so that the business action is never blocked by a letter. | Must | MVP | FR-93, FR-116; DOM-75, DOM-78 |

### E12 Needs-attention flags

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-52 | As an adjuster, I want the needs-attention flags (follow-up overdue, reply owed, pick-up overdue, no reserve set, no follow-up date, payment needs action; coverage alert is in US-31) worked out automatically, so that claims needing action surface first and no claim, exposure or customer payment goes silent. | Must | MVP | FR-95, FR-96, FR-97, FR-98, FR-100, FR-101, FR-102; DOM-36(a,b,c,g,h,i), DOM-71, DOM-101, H35 |

### E13 Business stakeholder summary

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-53 | As a Claims Manager, I want "All open claims" as my starting page, with assignee and outstanding per cost type, filterable by assignee, so that I see who holds which claims. | Must | MVP | FR-103, FR-107; DOM-37, DOM-63, H22, H34 |
| US-54 | As a Claims Manager, I want outstanding and incurred summarised per currency, market, line and cost type, so that I know what we still expect to pay. | Must | MVP | FR-104, FR-121; DOM-17, DOM-86 |
| US-55 | As a Claims Manager, I want counts by status and by flag, and unassigned Lodged claims counted separately, so that I see workload and risk at a glance. | Must | MVP | FR-105, FR-106; DOM-37, H22, H35 |

### E14 Audit trail

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-56 | As an adjuster, I want every change recorded permanently with who, when, what and, where the rule requires it, why, with no personal data in the summaries or operational records, so that I can answer a complaint or a regulator from the history without creating a privacy leak. | Must | MVP | FR-108, FR-109, FR-110, FR-111, FR-112, FR-128; DOM-39, DOM-41, DOM-45 |

### E15 Working together and reliability

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-57 | As an adjuster, I want my change refused if a colleague changed the claim since I opened it, but never because someone only added a note, message or document, so that I never overwrite a decision unknowingly and evidence never blocks work. | Must | MVP | FR-113, FR-114; DOM-49, DOM-51 |
| US-58 | As an adjuster, I want to see the updated claim after every action, so that I always work from current facts. | Must | MVP | FR-115; DOM-58 |

### E16 Markets, money and dates

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-59 | As an adjuster, I want every amount shown exactly with its ISO currency code and never added across currencies, so that money is never misread. | Must | MVP | FR-117, FR-118, FR-121; DOM-14, DOM-15, DOM-17, DOM-99 |
| US-60 | As an adjuster handling India claims, I want INR shown with lakh and crore grouping, so that amounts read naturally and unambiguously. | Must | MVP | FR-119; DOM-100 |
| US-61 | As the assignee, I want amounts typed as plain numbers and checked against the claim's currency decimals, so that no invalid amount is saved. | Must | MVP | FR-120; DOM-15, DOM-16, DOM-100 |
| US-62 | As an adjuster, I want dates unambiguous and "today" shown as one labelled business date, so that cover and deadlines mean the same everywhere. | Must | MVP | FR-122, FR-123; DOM-14, DOM-18, DOM-101 |

### E17 Personal data

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-63 | As the product owner, I want only fictional data and no bank details in the workbench, so that the demo carries no real personal or financial data. | Must | MVP | FR-126, FR-127; DOM-43, DOM-44, DOM-70 |

### E18 Demo data and scenarios

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-64 | As the product owner, I want demo data covering every walkthrough scenario, so that every path can be shown to the hiring panel. | Must | MVP | FR-48, FR-124, FR-129, FR-130, FR-132; DOM-05, DOM-20, DOM-21, DOM-54, DOM-59, DOM-99 |

### E19 Manager dashboard (Stretch 1)

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-65 | As a Claims Manager, I want a read-only dashboard, filterable by market, line, adjuster and period, with workload, ageing, service-level, quality and money tiles, so that I can see the state of the book at a glance without a meaningless cross-currency total. | Should | Stretch 1 | FR-133, FR-134, FR-135, FR-136, FR-137, FR-138; DOM-63, DOM-93…DOM-98, DOM-103, H40 |

### E20 Manager approval of large payments (Stretch 2)

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-66 | As a Claims Manager, I want every payment that reaches the threshold for its currency, on its own or with the claim's other paid and committed payments, to wait for my approval or my reasoned rejection, so that large payments get a second pair of eyes and cannot be split to avoid it. | Could | Stretch 2 | FR-139, FR-140; DOM-63, DOM-69, DOM-71, H44 |
| US-67 | As the assignee, I want to see whether a large payment is awaiting approval, approved or rejected, and to send only approved ones, so that the four-eyes check cannot be skipped and I know what to do next. | Could | Stretch 2 | FR-141; DOM-08, DOM-68, DOM-69, DOM-70, DOM-71, DOM-73, DOM-106, H44 |

### E21 Manual claimant email (Stretch 3)

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-68 | As an adjuster, I want to write a manual email to the claimant on an open or closed claim, so that I can contact them outside the three automatic letters, for example to answer a complaint. | Could | Stretch 3 | FR-142, FR-143; DOM-03, DOM-79 |

### E22 India motor surveyor flag (Stretch 4)

| ID | Story | Priority | Scope | Trace |
|---|---|---|---|---|
| US-69 | As an adjuster handling India motor claims, I want a "Surveyor required (IN motor)" advisory above INR 50,000 estimated loss, so that I remember a surveyor is expected. | Could | Stretch 4 | FR-144, FR-145; DOM-102, H41 |

### System constraints

Invariants that no user asks for directly but the system must always hold. Each is stated as a functional or non-functional requirement and verified by the criteria named.

| Constraint | Stated in | Trace | Verified by |
|---|---|---|---|
| A claim is never closed automatically, even when the claimant never replies. | FR-34 | DOM-02, H38 | AC-17.5 |
| Every action is all-or-nothing (status, reserve release, audit record, payment state). A letter is recorded only if its action happened, and a letter failure never undoes the action. | FR-116, NFR-07 | DOM-02, DOM-28, DOM-39, DOM-75, DOM-78, B11 | AC-21.10, AC-38.5, AC-43.4, AC-51.1, AC-56.5 |
| Personal data never appears in audit summaries or operational records. | FR-112, FR-128, NFR-10 | DOM-45 | AC-56.6, AC-56.7 |
| Payment requests made at the same moment never together exceed available to pay. | FR-61, NFR-05 | DOM-50 | AC-37.4 |
| Every claim past `Lodged` has exactly one assignee; a closed claim keeps its last assignee. | FR-40, FR-33 | DOM-35, DOM-37 | AC-28.3, AC-06.2 |
| Business defaults are held as values that change without changing a rule; India settlement days are held, not enforced. | FR-125, NFR-15 | [DR] §5, H20, DOM-103, [SDN] H52 | VN-01, VN-02, VN-03 |
| Demo dates are relative to now and the demo can be reset. | FR-130, FR-131, NFR-19 | DOM-59 | VN-04, VN-05 |

---

## Acceptance Criteria

**Background used by every criterion unless it says otherwise.** Today (the business reference date) is **15 Dec 2026**. Adjuster A is signed in and is the assignee. The claim is `UK-MOT-000123`, motor, market UK, currency GBP, policy excess **GBP 500.00**, cover 1 Jan 2026 – 31 Dec 2026, no cancellation date, no coverage alert. "Refused" means nothing changes on the claim and the person is shown the quoted message. Messages in quotes come from [DR] §4.18 and the domain rules they cite.

### US-01 Sign in as myself
- **AC-01.1** **Given** the seeded account of Adjuster A **When** Adjuster A signs in with the demo password **Then** the workbench shows Adjuster A's name and role "Adjuster" and opens "My open claims".
- **AC-01.2** **Given** the seeded Claims Manager account **When** the Manager signs in **Then** the workbench shows the role "Claims Manager" and opens "All open claims" (also once the Stretch 1 dashboard exists).
- **AC-01.3** **Given** a wrong user name or wrong password **When** someone tries to sign in **Then** one generic failure message is shown that does not say which part was wrong, and no claim data is shown.
- **AC-01.4** **Given** the sign-in page **When** it is displayed **Then** it is labelled as a demo environment that is not real security.
- **AC-01.5** **Given** nobody is signed in **When** someone opens any workbench page **Then** they are asked to sign in and no claim data is shown.

### US-02 Sign out and work side by side
- **AC-02.1** **Given** Adjuster A is signed in **When** Adjuster A signs out **Then** the sign-in page is shown and no claim data is visible until someone signs in again.
- **AC-02.2** **Given** Adjuster A is signed in in one browser window **When** Adjuster B signs in in a second window on the same computer **Then** each window acts as its own person, and an action in each window is recorded under that window's person.

### US-03 Actions recorded under my own name
- **AC-03.1** **Given** Adjuster A is signed in **When** Adjuster A adds a file note **Then** the note and its history entry show Adjuster A as the author.
- **AC-03.2** **Given** Adjuster A is signed in **When** an action is submitted that claims to be made by Adjuster B **Then** the action is recorded under Adjuster A, never Adjuster B.

### US-04 Claims Manager read-only
- **AC-04.1** **Given** the Manager is signed in **When** the Manager opens any claim **Then** the summary, documents, messages, notes, letters and history are visible and no action is offered (no pick up, take over, status change, reserve, follow-up, payment, note, message or document).
- **AC-04.2** **Given** the Manager is signed in **When** an action on a claim is attempted in the Manager's name by any means **Then** it is refused with "Claims Managers have view-only access."
- **AC-04.3** **Given** the Manager is signed in **When** the Manager uses "All open claims", "Closed claims" or search by claim number **Then** each works as it does for an adjuster.

### US-05 Only the actions open to me
- **AC-05.1** **Given** Adjuster A is the assignee of a claim in `InAssessment` **When** Adjuster A opens it **Then** the actions offered are: ask for information, approve, close as Declined, Withdrawn or Duplicate, set reserves, set follow-up date, request an Expense payment, add note, message or document.
- **AC-05.2** **Given** the same claim **When** Adjuster B opens it **Then** the actions offered are only: take over, add note, message or document.
- **AC-05.3** **Given** an unassigned `Lodged` claim **When** any adjuster opens it **Then** the actions offered are: pick up, close as Declined, Withdrawn or Duplicate, add note, message or document.
- **AC-05.4** **Given** a `Closed` claim **When** any adjuster opens it **Then** the actions offered are: reopen, add note, message or document.

### US-06 My open claims
- **AC-06.1** **Given** Adjuster A has three open claims and Adjuster B has two **When** Adjuster A signs in **Then** "My open claims" opens by default and lists exactly Adjuster A's three open claims.
- **AC-06.2** **Given** a closed claim whose last assignee is Adjuster A and whose latest repairer message is inbound **When** Adjuster A views "My open claims" **Then** that closed claim is listed with the "reply owed" flag.
- **AC-06.3** **Given** a claim reported on 5 Dec 2026 **When** it appears in a list **Then** its claim age is shown as 10 days.
- **AC-06.4** **Given** any list **When** it is displayed **Then** each row shows claim number, claimant name, status, market, line, active flags, claim age, follow-up date and outstanding with its currency code, and shows no claimant phone, email or address and no policyholder.

### US-07 Unassigned list
- **AC-07.1** **Given** claim `AU-PRP-000140` is `Lodged` and unassigned **When** Adjuster A or Adjuster B opens "Unassigned (Lodged)" **Then** the claim is listed for both.
- **AC-07.2** **Given** Adjuster A has picked up `AU-PRP-000140` **When** Adjuster B refreshes "Unassigned (Lodged)" **Then** the claim is no longer listed.
- **AC-07.3** **Given** unassigned `Lodged` claims reported at 12 Dec 2026 14:00, 10 Dec 2026 09:00 and 11 Dec 2026 08:00 **When** "Unassigned (Lodged)" is shown **Then** they are listed 10 Dec, 11 Dec, 12 Dec (oldest reported first).

### US-08 Filter and sort
- **AC-08.1** **Given** "All open claims" contains claims in several statuses **When** the adjuster filters by status `AwaitingInformation` **Then** only `AwaitingInformation` claims are listed.
- **AC-08.2** **Given** claims in all six markets **When** the adjuster filters by market IN **Then** only claims with numbers starting `IN-` are listed.
- **AC-08.3** **Given** claim X (flagged, follow-up 20 Dec 2026), claim Y (not flagged, follow-up 16 Dec 2026) and claim Z (flagged, follow-up 10 Dec 2026) **When** the list is shown **Then** the order is Z, X, Y.
- **AC-08.4** **Given** claim P (flagged, no follow-up date), claim Q (flagged, follow-up 20 Dec 2026), claim R (`Lodged`, not flagged, no follow-up date) and claim S (not flagged, follow-up 18 Dec 2026) **When** "All open claims" is shown **Then** the order is Q, P, S, R (within each group, dated claims before undated ones).
- **AC-08.5** **Given** two flagged claims with the same follow-up date 18 Dec 2026, one reported on 1 Dec 2026 and one on 5 Dec 2026 **When** the list is shown **Then** the claim reported on 1 Dec 2026 comes first.

### US-09 Totals per currency
- **AC-09.1** **Given** a list containing an IE claim with outstanding EUR 1,000.00, an FR claim with outstanding EUR 2,000.00 and an IN claim with outstanding INR 12,50,000.00 **When** totals are shown **Then** they read EUR 3,000.00 and INR 12,50,000.00 and no combined total appears.

### US-10 Last refreshed
- **AC-10.1** **Given** any list **When** it is loaded or refreshed **Then** it shows the date and time it was last refreshed, with its time label.

### US-11 Closed claims list
- **AC-11.1** **Given** a claim closed `Settled` with Indemnity paid GBP 1,800.00 and Expense paid GBP 250.00 **When** an adjuster opens "Closed claims" **Then** the claim is listed with outcome Settled, Indemnity paid GBP 1,800.00 and Expense paid GBP 250.00.
- **AC-11.2** **Given** closed claims of each outcome exist **When** the Manager opens "Closed claims" **Then** claims with outcomes Settled, Declined, Withdrawn and Duplicate are all listed.
- **AC-11.3** **Given** a closed claim **When** it is opened **Then** it shows its outcome, its close reason and final paid per cost type, and earlier outcomes (if reopened before) are in the history.
- **AC-11.4** **Given** claims closed on 10 Dec 2026, 14 Dec 2026 and 12 Dec 2026 **When** "Closed claims" opens **Then** they are listed 14 Dec, 12 Dec, 10 Dec (newest closed first).

### US-12 Find a claim by number
- **AC-12.1** **Given** open claim `FR-PRP-000210` exists **When** Adjuster B searches `FR-PRP-000210` **Then** that claim opens.
- **AC-12.2** **Given** claim `UK-MOT-000101` is closed **When** the Manager searches `UK-MOT-000101` **Then** that closed claim opens read-only.
- **AC-12.3** **Given** no claim `US-PRP-999999` exists **When** someone searches for it, or searches the partial number `UK-MOT-0001` **Then** they are told no claim has that number.
- **AC-12.4** **Given** open claim `UK-MOT-000123` exists **When** an adjuster searches ` uk-mot-000123 ` (lower case, with surrounding spaces) **Then** that claim opens.

### US-13 Claim summary
- **AC-13.1** **Given** an open motor claim **When** the adjuster opens it **Then** the summary shows: status and the actions open to this person; active flags; policy number, line, market, currency, cover period, excess and policyholder; claimant; vehicle registration, make and model; loss event and date of loss; reported date and time; claim age; assignee; follow-up date; reopen count; and the history.
- **AC-13.2** **Given** a property claim whose policy has sum insured GBP 250,000.00 **When** it is opened **Then** the risk object shows the property address and the policy shows sum insured GBP 250,000.00.
- **AC-13.3** **Given** Indemnity reserve GBP 3,000.00, Indemnity Confirmed net paid GBP 1,800.00, Expense reserve GBP 500.00, Expense paid GBP 250.00, no Requested payments **When** the summary is shown **Then** it shows per cost type and total: reserve 3,000.00 / 500.00 / 3,500.00; paid 1,800.00 / 250.00 / 2,050.00; outstanding 1,200.00 / 250.00 / 1,450.00; available to pay 1,200.00 / 250.00 / 1,450.00; incurred 3,000.00 / 500.00 / 3,500.00, all in GBP.
- **AC-13.4** **Given** a policy with a cancellation date **When** the claim is opened **Then** the cancellation date is shown with the policy.

### US-14 Contact details only on the claim page
- **AC-14.1** **Given** a claimant with phone, email and address **When** an adjuster opens the claim **Then** those details are shown on the claim page and no control to edit them is offered.
- **AC-14.2** **Given** the same claimant **When** the claim appears in any list **Then** only the claimant name appears (not the policyholder).

### US-15 Claim history
- **AC-15.1** **Given** a claim that was picked up, reserved and approved **When** the history is opened **Then** the entries appear in time order with person, date and time, what happened and the reason where the rule requires one (the reserve change has one; the pick up has none).
- **AC-15.2** **Given** a history entry for a reserve adjustment from GBP 3,000.00 to GBP 3,500.00 **When** it is viewed **Then** it shows the before and after totals and the reason and links to the reserve movement.
- **AC-15.3** **Given** history entries for a message, a document, a payment step and a letter **When** each is selected **Then** it leads to that message, document, payment or letter.

### US-16 Pick up
- **AC-16.1** **Given** `UK-MOT-000150` is `Lodged` and unassigned **When** Adjuster A picks it up **Then** its status is `InAssessment`, Adjuster A is the assignee, it leaves "Unassigned (Lodged)", it appears in Adjuster A's "My open claims", and one history entry records the pick up.
- **AC-16.2** **Given** Adjuster A has just picked up a claim **When** the claim is shown **Then** the flags "no reserve set" and "no follow-up date" are active.
- **AC-16.3** **Given** Adjuster A and Adjuster B both opened unassigned `UK-MOT-000150` **When** Adjuster A picks it up and Adjuster B then tries to pick it up **Then** Adjuster B is refused with "Updated by Adjuster A at {time}. Review the changes and try again." and Adjuster A stays the assignee.
- **AC-16.4** **Given** a claim in `InAssessment` **When** anyone tries to pick it up **Then** it is refused with "That step isn't allowed from InAssessment." and the allowed next steps.

### US-17 Ask for information and record it received
- **AC-17.1** **Given** a claim in `InAssessment` **When** the assignee asks for information with reason "Need police report for theft" and follow-up date 22 Dec 2026 **Then** the status is `AwaitingInformation`, the follow-up date is 22 Dec 2026 and the history records the reason.
- **AC-17.2** **Given** a claim in `InAssessment` **When** the assignee asks for information without a follow-up date **Then** it is refused and the assignee is told a follow-up date is required.
- **AC-17.3** **Given** a claim in `InAssessment` **When** the assignee asks for information with follow-up date 14 Dec 2026 **Then** it is refused with "The follow-up date must be today or later."
- **AC-17.4** **Given** a claim in `AwaitingInformation` with follow-up date 22 Dec 2026 **When** the assignee records information received **Then** no reason is asked for, the status is `InAssessment`, the follow-up date is still 22 Dec 2026 and the history records the step.
- **AC-17.5** **Given** a claim in `AwaitingInformation` whose follow-up date was 15 Nov 2026 and where the claimant never replied **When** today is 15 Dec 2026 **Then** the claim is still `AwaitingInformation` (it is never closed automatically) and shows "follow-up overdue".

### US-18 Approve
- **AC-18.1** **Given** a claim in `InAssessment` with Indemnity reserve GBP 3,000.00, nothing paid and no coverage alert **When** the assignee approves **Then** no reason is asked for, the status is `Approved`, the history records the approval and an Approved letter to the claimant is recorded.
- **AC-18.2** **Given** a claim in `InAssessment` with no Indemnity reserve **When** the assignee approves **Then** it is refused with "Set an Indemnity reserve above what is already paid first."
- **AC-18.3** **Given** a claim with a coverage alert active and Indemnity reserve GBP 3,000.00 **When** the assignee approves without an override reason **Then** it is refused with "Cover alert: give an override reason to approve."
- **AC-18.4** **Given** the same claim **When** the assignee approves with override reason "Policyholder paid renewal on time; bank delay" **Then** the status is `Approved` and the history shows the override reason.
- **AC-18.5** **Given** a Settled claim reopened for a late invoice, with Indemnity reserve GBP 1,800.00 and Indemnity paid GBP 1,800.00 (Confirmed), and a new Expense reserve **When** the assignee approves **Then** the status is `Approved` with no Indemnity reserve movement and no "no reserve set" flag, and after the Expense payment is Confirmed the claim can be closed as Settled (H50).
- **AC-18.6** **Given** a claim in `AwaitingInformation` **When** the assignee tries to approve **Then** it is refused with "That step isn't allowed from AwaitingInformation." and the allowed next steps.

### US-19 Back to assessment
- **AC-19.1** **Given** an `Approved` claim with no Requested payment **When** the assignee moves it back to assessment with reason "New evidence on cause of loss" **Then** the status is `InAssessment` and the history records the reason.
- **AC-19.2** **Given** an `Approved` claim with a Requested Indemnity payment **When** the assignee moves it back to assessment **Then** it is refused with "A payment is waiting. Send or cancel it first."
- **AC-19.3** **Given** an `Approved` claim whose only Requested payment is Expense **When** the assignee moves it back to assessment with a valid reason **Then** the status is `InAssessment`.

### US-20 Close as Settled
- **AC-20.1** **Given** an `Approved` claim with Indemnity reserve GBP 3,000.00, Indemnity paid GBP 1,800.00, Expense reserve GBP 500.00, Expense paid GBP 250.00 and no Requested payment **When** the assignee chooses close as Settled **Then** the confirmation shows release of Indemnity GBP 1,200.00 and Expense GBP 250.00.
- **AC-20.2** **Given** the assignee confirms that close **Then** the claim is `Closed` with outcome Settled, outstanding is GBP 0.00 on both cost types, the reserve history shows one release for each cost type, the follow-up date is cleared, Adjuster A stays the assignee, and one history entry records the close and both releases.
- **AC-20.3** **Given** an `Approved` claim with no Confirmed Indemnity payment **When** the assignee closes as Settled **Then** it is refused with "This outcome doesn't match the payments on the claim."
- **AC-20.4** **Given** an `Approved` claim with a Requested payment of either cost type **When** the assignee closes it with any outcome **Then** it is refused with "A payment is waiting. Send or cancel it first."
- **AC-20.5** **Given** a claim in `InAssessment` **When** the assignee closes as Settled **Then** it is refused with "That step isn't allowed from InAssessment." and the allowed next steps.
- **AC-20.6** **Given** an `Approved` claim with Indemnity reserve GBP 3,000.00 and Indemnity paid GBP 1,800.00, and either no Expense reserve ever set or Expense reserve equal to Expense paid **When** the assignee closes as Settled **Then** the confirmation shows a release of Indemnity GBP 1,200.00 only, and the reserve history gains one Indemnity release and no Expense movement (no zero-value release is recorded).

### US-21 Close as Declined
- **AC-21.1** **Given** a UK claim in `InAssessment` with no Indemnity paid **When** the assignee closes as Declined with reason `Excluded` and customer explanation "Wear and tear is excluded under section 4 of your policy." **Then** the claim is `Closed` with outcome Declined, remaining reserve is released and a Declined letter to the claimant is recorded.
- **AC-21.2** **Given** a claim in `InAssessment` **When** the assignee closes as Declined without a decline reason or without a customer explanation **Then** it is refused with "Choose a decline reason and write the explanation for the customer."
- **AC-21.3** **Given** a claim with no coverage alert **When** the assignee closes as Declined with reason `OutsidePolicyPeriod` **Then** it is refused with "Outside policy period can be chosen only when a coverage alert is active."
- **AC-21.4** **Given** a claim with a coverage alert active **When** the assignee closes as Declined with reason `OutsidePolicyPeriod` and a customer explanation, with no override reason **Then** the claim is `Closed` with outcome Declined.
- **AC-21.5** **Given** an IN claim `IN-PRP-000301` **When** the assignee chooses a decline reason **Then** `InformationNotProvided` is not offered; **and when** it is submitted by any means **Then** it is refused with "On India claims, decide on the facts available; 'Information not provided' can't be used."
- **AC-21.6** **Given** a UK claim **When** the assignee chooses a decline reason **Then** `NotCovered`, `Excluded`, `BelowExcess`, `InformationNotProvided` and `Other` are offered, and `OutsidePolicyPeriod` is offered only while a coverage alert is active.
- **AC-21.7** **Given** a claim with Confirmed Indemnity paid GBP 1,000.00 **When** the assignee closes as Declined **Then** it is refused with "This outcome doesn't match the payments on the claim."
- **AC-21.8** **Given** a claim in `InAssessment` with Expense paid GBP 250.00 to a surveyor and no Indemnity paid **When** the assignee closes as Declined with a valid reason and explanation **Then** the claim is `Closed` with outcome Declined and its Expense paid stays GBP 250.00.
- **AC-21.9** **Given** an `Approved` claim whose Approved letter was recorded, with remaining excess GBP 500.00, no Indemnity paid, and whose only invoice (gross GBP 400.00) was refused with "This amount is absorbed by the policy excess." **When** the assignee closes as Declined with reason `BelowExcess` and explanation "The repair cost is within your policy excess." **Then** the claim is `Closed` with outcome Declined, and its letters are the Approved letter followed by a Declined letter: two letters, in that order.
- **AC-21.10** **Given** a close as Declined **When** any part of it (status change, reserve release, history entry) cannot be completed **Then** none of them happens, the claim is unchanged and no Declined letter is recorded (a letter exists only for an action that happened); a failure of the letter alone does not stop the close (US-51).

### US-22 Close as Withdrawn or Duplicate
- **AC-22.1** **Given** a claim in `AwaitingInformation` with no Indemnity paid **When** the assignee closes as Withdrawn with text "Claimant phoned to withdraw the claim" **Then** the claim is `Closed` with outcome Withdrawn, remaining reserve is released and no letter is recorded.
- **AC-22.2** **Given** `UK-MOT-000124` and `UK-MOT-000123` are on the same policy and `UK-MOT-000123` is not closed as Duplicate **When** the assignee closes `UK-MOT-000124` as Duplicate of `UK-MOT-000123` with text "Same collision reported twice" **Then** `UK-MOT-000124` is `Closed` with outcome Duplicate and the history of `UK-MOT-000123` gains the entry "claim UK-MOT-000124 closed as duplicate of this claim".
- **AC-22.3** **Given** an original claim on a different policy, the same claim, a claim already closed as Duplicate, or a number that does not exist **When** the assignee closes as Duplicate of it **Then** it is refused with "The original must be another claim on the same policy, not itself a duplicate."
- **AC-22.4** **Given** an `Approved` claim with no Indemnity paid **When** the assignee closes it as Duplicate of a valid original **Then** the claim is `Closed` with outcome Duplicate.

### US-23 Close an unassigned Lodged claim
- **AC-23.1** **Given** `US-PRP-000160` is `Lodged` and unassigned **When** Adjuster B closes it as Withdrawn with a valid reason **Then** it is `Closed` with outcome Withdrawn and Adjuster B is its assignee.
- **AC-23.2** **Given** an unassigned `Lodged` claim **When** an adjuster tries to close it as Settled **Then** it is refused with "That step isn't allowed from Lodged." and the allowed next steps.

### US-24 Reopen
- **AC-24.1** **Given** `UK-MOT-000101` closed Settled with Adjuster A as last assignee, Indemnity paid GBP 1,800.00 and Expense paid GBP 250.00 **When** Adjuster B reopens it with reason "Complaint upheld, extra repair needed" **Then** the status is `InAssessment`, Adjuster B is the assignee, the reopen count goes up by 1, the history keeps the earlier Settled outcome, the reserves are Indemnity GBP 1,800.00 and Expense GBP 250.00, and outstanding is GBP 0.00 on both.
- **AC-24.2** **Given** a reopened claim **When** it is shown **Then** the flags "no reserve set" and "no follow-up date" are active until an Indemnity reserve movement and a follow-up date have been recorded since the reopen.
- **AC-24.3** **Given** a claim closed as Duplicate in error **When** an adjuster reopens it with reason "Closed in error, separate incident" **Then** it is `InAssessment` and the duplicate link remains in the history.
- **AC-24.4** **Given** a reopened claim with Confirmed Indemnity payments **When** the assignee tries to close it as Declined, Withdrawn or Duplicate **Then** it is refused with "This outcome doesn't match the payments on the claim."; closing as Settled from `Approved` remains possible.
- **AC-24.5** **Given** a claim whose policy excess GBP 500.00 was fully used before closing **When** it is reopened **Then** remaining excess is still GBP 0.00.

### US-25 Closed claims locked, appends allowed
- **AC-25.1** **Given** a `Closed` claim **When** an adjuster tries to change a reserve, set a follow-up date, request a payment or change status other than reopen **Then** it is refused with "This claim is closed. Reopen it first."
- **AC-25.2** **Given** a `Closed` claim **When** an adjuster adds a note, a repairer message or a document **Then** it is added and recorded in the history.
- **AC-25.3** **Given** a late surveyor invoice arrives on a `Closed` claim **When** the adjuster wants to pay it **Then** the invoice can be filed as a document, and payment is only possible after reopening (for example with reason "Late invoice") and setting a new Expense reserve total.

### US-26 Follow-up date
- **AC-26.1** **Given** a claim in `Approved` **When** the assignee sets follow-up date 15 Dec 2026 (today) without a reason **Then** it is saved and recorded in the history.
- **AC-26.2** **Given** a claim in `InAssessment` **When** the assignee sets follow-up date 14 Dec 2026 **Then** it is refused with "The follow-up date must be today or later."
- **AC-26.3** **Given** a `Lodged` claim **When** any adjuster opens it **Then** no follow-up date can be set.
- **AC-26.4** **Given** a claim with follow-up date 20 Dec 2026 **When** it is closed **Then** the follow-up date is cleared.

### US-27 Reasons
- **AC-27.1** **Given** any action whose rule requires a reason (coverage override, ask for information, back to assessment, reserve change, Withdrawn or Duplicate close text, decline customer explanation, payment cancel, take over, reopen) **When** the reason is missing, or has 9 or 1001 characters **Then** it is refused with "Give a reason of 10–1000 characters." (a missing decline explanation gets the message in AC-21.2); **and when** it has exactly 10 or exactly 1000 characters **Then** it is accepted.
- **AC-27.2** **Given** pick up, information received, a follow-up date change, or an approval with no coverage alert **When** the adjuster performs it **Then** no reason is asked for.

### US-28 Non-assignee helps; assignee owns decisions and money
- **AC-28.1** **Given** a claim assigned to Adjuster A **When** Adjuster B tries to change its status, reserve, follow-up date or payments **Then** it is refused with "Only Adjuster A can do this. You can take over the claim with a reason, or add notes, messages and documents."
- **AC-28.2** **Given** the same claim **When** Adjuster B adds a note, a message or a document **Then** it is added and recorded under Adjuster B.
- **AC-28.3** **Given** any claim past `Lodged` **When** it is shown **Then** exactly one assignee is shown.

### US-29 Take over
- **AC-29.1** **Given** an `Approved` claim assigned to Adjuster A with follow-up date 20 Dec 2026, Indemnity reserve GBP 3,000.00 and a Requested Indemnity payment of net GBP 1,000.00 **When** Adjuster B takes over with reason "Adjuster A on leave until 5 Jan 2027" **Then** Adjuster B is the assignee, the follow-up date, reserves and the Requested payment are unchanged, and the history shows the take over with former assignee Adjuster A, new assignee Adjuster B and the reason.
- **AC-29.2** **Given** Adjuster B has taken over that claim **When** Adjuster B sends the Requested payment **Then** it becomes `Confirmed`.
- **AC-29.3** **Given** Adjuster B has taken over that claim **When** Adjuster A tries to send or cancel the payment **Then** it is refused with "Only Adjuster B can do this. You can take over the claim with a reason, or add notes, messages and documents."
- **AC-29.4** **Given** Adjuster A changed the claim after Adjuster B opened it **When** Adjuster B takes over **Then** it is refused with "Updated by Adjuster A at {time}. Review the changes and try again."
- **AC-29.5** **Given** a `Closed` claim, an unassigned `Lodged` claim, or a claim already assigned to Adjuster B **When** Adjuster B tries to take it over **Then** it is refused with "Only an open claim assigned to someone else can be taken over."
- **AC-29.6** **Given** any open assigned claim **When** the Manager tries to take it over **Then** it is refused with "Claims Managers have view-only access."

### US-30 Policy as reference
- **AC-30.1** **Given** any claim **When** it is opened **Then** the policy shows number, line, market, currency, inception and expiry dates, cancellation date if any, excess, sum insured if any and the policyholder, and no control to change the policy is offered.
- **AC-30.2** **Given** policy excess GBP 500.00 and a Confirmed Indemnity payment that took GBP 500.00 of excess **When** the claim is opened **Then** it shows policy excess GBP 500.00 and remaining excess GBP 0.00.
- **AC-30.3** **Given** policy excess GBP 500.00, payment A (gross GBP 1,500.00) Requested with GBP 500.00 excess, then payment B (gross GBP 800.00) Requested with GBP 0.00 excess **When** A fails **Then** remaining excess is GBP 500.00, B is unchanged, and the claim and the close confirmation show "Excess GBP 500.00 not yet deducted. It comes off the next Indemnity payment or a retry."; **and when** B is sent and Confirmed **Then** the warning still shows and the claim can be closed as Settled: the warning never blocks closing, while the normal close rules still apply (H51).

### US-31 Coverage alert
- **AC-31.1** **Given** a policy with cover 1 Dec 2025 – 30 Nov 2026 **When** the date of loss is 30 Nov 2026 **Then** no coverage alert is shown.
- **AC-31.2** **Given** the same policy **When** the date of loss is 1 Dec 2026 **Then** a coverage alert is shown in the caseload and on the claim.
- **AC-31.3** **Given** the same policy **When** the date of loss is 30 Nov 2025 **Then** a coverage alert is shown.
- **AC-31.4** **Given** a policy with a cancellation date of 15 Jun 2026 **When** the date of loss is 15 Jun 2026 **Then** a coverage alert is shown; **and when** the date of loss is 14 Jun 2026 **Then** no alert is shown.
- **AC-31.5** **Given** a claim with a coverage alert **When** an adjuster picks it up, sets reserves, adds notes or asks for information **Then** each action works as on any other claim (the alert does not block).

### US-32 Set reserves and the reserve floor
- **AC-32.1** **Given** a claim in `InAssessment` with no Indemnity reserve **When** the assignee enters Indemnity total GBP 3,000.00 with reason "Repair estimate received from garage" **Then** an `Initial` Indemnity movement of +GBP 3,000.00 with resulting total GBP 3,000.00 is recorded with the reason, person and time.
- **AC-32.2** **Given** Indemnity reserve GBP 3,000.00 **When** the assignee enters total GBP 3,500.00 with a valid reason **Then** an `Adjustment` of +GBP 500.00 with resulting total GBP 3,500.00 is recorded and the earlier movement is unchanged.
- **AC-32.3** **Given** Indemnity reserve GBP 3,500.00 **When** the assignee enters total GBP 3,500.00 again **Then** no movement is recorded and nothing changes.
- **AC-32.4** **Given** a claim in `InAssessment` **When** the assignee enters Expense total GBP 400.00 with a valid reason **Then** an Expense movement is recorded and the Indemnity reserve is unchanged.
- **AC-32.5** **Given** a `Lodged` claim **When** an adjuster opens it **Then** no reserve can be set.
- **AC-32.6** **Given** Indemnity net Confirmed paid GBP 1,800.00 and no waiting payment **When** the assignee enters Indemnity total GBP 1,799.99 **Then** it is refused with "The reserve can't be lower than paid and waiting payments (GBP 1,800.00)."
- **AC-32.7** **Given** the same claim **When** the assignee enters Indemnity total GBP 1,800.00 with a valid reason **Then** it is accepted and Indemnity outstanding is GBP 0.00.
- **AC-32.8** **Given** Indemnity reserve GBP 3,000.00, Indemnity net Confirmed paid GBP 1,800.00, a `Requested` Indemnity payment of net GBP 500.00 and a `Requested` Expense payment of net GBP 200.00 **When** the assignee enters Indemnity total GBP 2,299.99 (or GBP 1,900.00) **Then** it is refused with "The reserve can't be lower than paid and waiting payments (GBP 2,300.00)."; **and when** the assignee enters Indemnity total GBP 2,300.00 with a valid reason **Then** it is accepted, Indemnity outstanding is GBP 500.00 and Indemnity available to pay is GBP 0.00 (the Expense payment does not count towards the Indemnity floor).
- **AC-32.9** **Given** any claim **When** a negative reserve total is entered **Then** it is refused.

### US-33 Derived figures
- **AC-33.1** **Given** Indemnity reserve GBP 3,000.00, a Confirmed Indemnity payment net GBP 1,800.00 and a Requested Indemnity payment net GBP 500.00 **When** the claim is shown **Then** Indemnity paid is GBP 1,800.00, outstanding GBP 1,200.00, available to pay GBP 700.00 and incurred GBP 3,000.00.
- **AC-33.2** **Given** that Requested payment is then sent **When** the claim is shown **Then** Indemnity paid is GBP 2,300.00, outstanding GBP 700.00 and available to pay GBP 700.00.
- **AC-33.3** **Given** Indemnity available to pay GBP 0.00 and Expense available to pay GBP 400.00 **When** the assignee requests an Indemnity payment of net GBP 100.00 **Then** it is refused; the Expense amount is never used for Indemnity.
- **AC-33.4** **Given** any claim **When** it is shown **Then** outstanding, available to pay and incurred cannot be typed in by anyone.

### US-34 Indemnity payment with automatic excess (worked example)
- **AC-34.1** **Given** an `Approved` claim with policy excess GBP 500.00, nothing paid and Indemnity reserve GBP 3,000.00 **When** the assignee requests Indemnity to repairer "Northside Motors" (UK) with gross GBP 1,500.00 **Then** the confirmation step shows gross GBP 1,500.00, excess GBP 500.00, net GBP 1,000.00 before saving.
- **AC-34.2** **Given** the assignee confirms **Then** a `Requested` payment is recorded with those amounts and remaining excess becomes GBP 0.00.
- **AC-34.3** **Given** Invoice A is Requested **When** the assignee requests Invoice B with gross GBP 800.00 **Then** the confirmation shows excess GBP 0.00 and net GBP 800.00.
- **AC-34.4** **Given** Invoices A and B are both sent **When** the claim is shown **Then** Indemnity outstanding is GBP 1,200.00.
- **AC-34.5** **Given** the confirmation step is shown **When** the assignee goes back instead of confirming **Then** no payment is recorded and remaining excess is unchanged.
- **AC-34.6** **Given** an `Approved` claim **When** the assignee chooses an Indemnity payee that is a vendor, or a repairer outside the UK **Then** it is refused with "Indemnity goes to the claimant or a repairer; Expense to a vendor, in UK."

### US-35 Expense payment during assessment
- **AC-35.1** **Given** `AU-MOT-000123` in `InAssessment` with Expense reserve AUD 1,250.00 and policy excess AUD 600.00 **When** the assignee requests Expense, label `Surveyor`, to an AU surveyor vendor with gross AUD 1,250.00 **Then** the confirmation shows excess AUD 0.00 and net AUD 1,250.00, and remaining excess stays AUD 600.00.
- **AC-35.2** **Given** a claim in `InAssessment` **When** the assignee requests an Indemnity payment **Then** it is refused with "Indemnity can be paid only on an approved claim."
- **AC-35.3** **Given** an AU claim **When** the assignee requests Expense to a repairer, the claimant, or a vendor in another market **Then** it is refused with "Indemnity goes to the claimant or a repairer; Expense to a vendor, in AU."
- **AC-35.4** **Given** a `Lodged` claim **When** an adjuster opens it **Then** no payment can be requested.

### US-36 Payment refusals: zero, within the excess, above available to pay
- **AC-36.1** **Given** an `Approved` claim with remaining excess GBP 500.00 **When** the assignee requests Indemnity with gross GBP 500.00 **Then** it is refused with "This amount is absorbed by the policy excess.", nothing is recorded and remaining excess stays GBP 500.00.
- **AC-36.2** **Given** the same claim **When** the assignee requests Indemnity with gross GBP 500.01 and confirms **Then** a payment with excess GBP 500.00 and net GBP 0.01 is recorded.
- **AC-36.3** **Given** an `Approved` claim (with any remaining excess, including GBP 0.00), or an Expense request on a claim in `InAssessment` **When** the assignee requests a payment with gross GBP 0.00, or a negative gross is submitted by any means **Then** it is refused with "The amount must be more than zero." (not the excess message), nothing is recorded and remaining excess is unchanged.
- **AC-36.4** **Given** an `Approved` claim with Indemnity reserve GBP 1,000.00, nothing paid or requested and remaining excess GBP 500.00 **When** the assignee requests Indemnity with gross GBP 1,600.00 **Then** it is refused with "Gross GBP 1,600.00 − excess GBP 500.00 = net GBP 1,100.00. Net exceeds available to pay (GBP 1,000.00). Raise the reserve first."
- **AC-36.5** **Given** the same claim **When** the assignee raises the Indemnity reserve to GBP 1,100.00 with a reason and requests gross GBP 1,600.00 again **Then** the payment is recorded with net GBP 1,100.00 and available to pay is GBP 0.00.
- **AC-36.6** **Given** available to pay GBP 700.00 **When** a request has net exactly GBP 700.00 **Then** it is accepted.

### US-37 Repeated and simultaneous requests
- **AC-37.1** **Given** the assignee confirms a payment request **When** the same instruction arrives twice (double-click or retry after no response) **Then** exactly one payment exists and both attempts show the same result.
- **AC-37.2** **Given** a repeated instruction **When** it is processed **Then** it is never reported as "Updated by {name} at {time}".
- **AC-37.3** **Given** the outcome of a request or send is not yet known **When** the assignee looks at the claim **Then** no "pay again" option is offered for it until the outcome is known.
- **AC-37.4** **Given** Indemnity available to pay GBP 1,000.00 and the assignee has the claim open in two windows **When** two requests of net GBP 600.00 each are confirmed at the same moment **Then** only one is recorded, the other is refused, and available to pay is GBP 400.00.

### US-38 Send on the simulated transfer page
- **AC-38.1** **Given** a claim with two `Requested` payments **When** the assignee opens the transfer page **Then** both are listed with gross, excess applied, net, currency and a fictional masked payee label such as "Account ****1234, synthetic", and no bank details are asked for.
- **AC-38.2** **Given** a `Requested` Indemnity payment net GBP 1,000.00 to the claimant **When** the assignee chooses "Send payment" **Then** it becomes `Confirmed` with a reference beginning `SIM-` and a confirmed date and time, paid rises by GBP 1,000.00, outstanding falls by GBP 1,000.00, a payment advice to the claimant is recorded and the history records the step.
- **AC-38.3** **Given** a payment already `Confirmed` **When** "Send payment" is repeated **Then** the original result with the same `SIM-` reference is returned and no second transfer or letter is recorded.
- **AC-38.4** **Given** the Manager views a claim with Requested payments **When** the payments are shown **Then** no send, reject or cancel control is offered.
- **AC-38.5** **Given** a payment send **When** its history entry cannot be recorded **Then** the payment stays `Requested`, paid is unchanged and no payment advice is recorded.

### US-39 Simulated bank rejection and retry
- **AC-39.1** **Given** the transfer page **When** it is shown **Then** the "Simulate bank rejection" control is clearly labelled as a demo control.
- **AC-39.2** **Given** a `Requested` Indemnity payment gross GBP 1,500.00, excess GBP 500.00, net GBP 1,000.00 **When** the assignee simulates a bank rejection **Then** it becomes `Failed` with reason `SimulatedRejection`, available to pay rises by GBP 1,000.00, remaining excess rises by GBP 500.00, no payment advice is recorded, and the flag "payment needs action" shows.
- **AC-39.3** **Given** a `Failed` payment **When** anyone tries to send it **Then** it is refused; it stays `Failed`.
- **AC-39.4** **Given** a `Failed` payment **When** the assignee chooses "Retry" on it and confirms a new request **Then** a new `Requested` payment is recorded with its own amounts and linked to the failed one, the failed one is unchanged, and "payment needs action" no longer applies to the failed payment.
- **AC-39.5** **Given** a `Failed` payment **When** the assignee requests a new payment without choosing "Retry" on it **Then** the new payment is not linked and "payment needs action" stays active for the failed payment.

### US-40 Cancel a requested payment
- **AC-40.1** **Given** a `Requested` Indemnity payment net GBP 1,000.00 with excess GBP 500.00 **When** the assignee cancels it with reason "Wrong invoice amount entered" **Then** it becomes `Cancelled`, available to pay rises by GBP 1,000.00 and remaining excess rises by GBP 500.00.
- **AC-40.2** **Given** a `Confirmed` or `Failed` payment **When** the assignee tries to cancel it **Then** it is refused.
- **AC-40.3** **Given** a payment just cancelled **When** the same cancel is repeated **Then** the original result is returned and nothing else changes.

### US-41 Permanent payment record
- **AC-41.1** **Given** a `Confirmed` payment **When** it is viewed **Then** it shows cost type, payee type, payee, gross, excess applied, net, currency, requested date and time, confirmed date and time (its value date) and reference.
- **AC-41.2** **Given** any payment **When** anyone looks for a way to edit or delete it **Then** none is offered, and every state change appears in its history and in the claim history.
- **AC-41.3** **Given** a payment request **When** it is saved **Then** its requested date and time is when it was saved and cannot be entered by the user.

### US-42 Mistaken Confirmed payment
- **AC-42.1** **Given** a `Confirmed` payment `SIM-000045` made in error **When** the assignee records it **Then** the assignee adds a file note "payment SIM-000045 recorded in error; finance to recover", and paid, excess taken and the payment advice stay as recorded.
- **AC-42.2** **Given** a mistaken Confirmed Indemnity payment on a claim **When** the claim is closed **Then** only outcome Settled is possible.

### US-43 Attach a document
- **AC-43.1** **Given** a 2 MB PDF repair estimate **When** an adjuster chooses type "Repair Estimate", confirms claim number `UK-MOT-000123` and attaches **Then** the document is listed with type, who added it, date and time, original name and size, and the history records it.
- **AC-43.2** **Given** a file chosen without a type **When** the adjuster tries to attach it **Then** it is refused and the adjuster is told the type is required.
- **AC-43.3** **Given** the claim-number confirmation is not given **When** the adjuster tries to attach **Then** nothing is attached.
- **AC-43.4** **Given** attaching fails part-way **When** the adjuster looks at the claim **Then** no document and no history entry for it exist.

### US-44 File rules
- **AC-44.1** **Given** a DOCX, a HEIC photo or a ZIP file **When** an adjuster tries to attach it **Then** it is refused with "Only PDF, JPG or PNG up to 10 MB."
- **AC-44.2** **Given** a PNG of exactly 10,485,760 bytes (10 × 1,048,576) **When** it is attached with a type **Then** it is accepted.
- **AC-44.3** **Given** a JPG of 10,485,761 bytes **When** it is attached **Then** it is refused with "Only PDF, JPG or PNG up to 10 MB."

### US-45 Documents kept forever and viewable
- **AC-45.1** **Given** an attached document **When** any user looks for a way to delete or overwrite it **Then** none is offered.
- **AC-45.2** **Given** a corrected estimate is attached to replace an earlier one **When** the documents are listed **Then** both are listed as separate documents.
- **AC-45.3** **Given** an attached document **When** an adjuster or the Manager opens it **Then** its content is displayed or downloaded.

### US-46 Message a repairer
- **AC-46.1** **Given** a UK claim **When** the adjuster chooses a message recipient **Then** only UK partner repairers are offered and no vendors.
- **AC-46.2** **Given** the composer is open **When** it is shown **Then** it shows a reminder not to include claimant information the repair does not need.
- **AC-46.3** **Given** a message "Please confirm the parts delivery date" **When** it is sent to "Northside Motors" **Then** it appears at once in that repairer's thread as outbound, sent, with author and date and time.
- **AC-46.4** **Given** an empty message, or one over 4000 characters **When** the adjuster sends it **Then** it is refused and the adjuster is told the allowed length (1–4000 characters).
- **AC-46.5** **Given** a message with an attached PDF of type "Repair Estimate" and the claim number confirmed **When** it is sent **Then** the document is attached to the claim and linked to the message; **and given** an attachment with no type, without the claim-number confirmation, or not a PDF, JPG or PNG up to 10 MB **When** the message is sent **Then** the attachment is refused as for any document (US-43, US-44) and neither the message nor the attachment is recorded.
- **AC-46.6** **Given** any message **When** anyone looks for a way to edit or delete it **Then** none is offered.

### US-47 Log a repairer reply
- **AC-47.1** **Given** a thread with "Northside Motors" **When** Adjuster B logs an inbound reply "Parts arrive Friday" from Northside Motors **Then** it appears in that thread as inbound from Northside Motors, logged by Adjuster B, with date and time, and "reply owed" shows on the claim.
- **AC-47.2** **Given** a claim with threads for two repairers **When** the threads are shown **Then** each repairer's messages appear in their own thread in time order.

### US-48 File notes
- **AC-48.1** **Given** a claim in any status, including `Closed` **When** any adjuster adds a note "Called repairer, parts delayed" **Then** the note shows author, date and time and text, and the history records it.
- **AC-48.2** **Given** any note **When** anyone looks for a way to edit or delete it **Then** none is offered.
- **AC-48.3** **Given** the Manager opens a claim **When** notes are shown **Then** the Manager can read them but cannot add one.
- **AC-48.4** **Given** an empty note, or one over 4000 characters **When** an adjuster adds it **Then** it is refused and the adjuster is told the allowed length (1–4000 characters).

### US-49 Claimant letters
**Approved letter**
- **AC-49.1** **Given** policy excess GBP 500.00 **When** the assignee approves the claim **Then** one letter to the claimant is recorded with channel "Email (simulated)", status "Sent (simulated)", the claim number, the event "Approved", date and time, and text stating the policy excess GBP 500.00.
- **AC-49.2** **Given** that letter **When** it is viewed **Then** it contains no reserve amount, no other payee and no file note.

**Declined letter**
- **AC-49.3** **Given** a claim closed Declined with reason `Excluded` and explanation "Wear and tear is excluded under section 4 of your policy." and a file note "Suspect misrepresentation" **When** the Declined letter is viewed **Then** it shows the reason label and the explanation, and does not contain the file note.
- **AC-49.4** **Given** claims declined in each market **When** each Declined letter is viewed **Then** its last line names the complaints body for its market: UK Financial Ombudsman Service; IE Financial Services and Pensions Ombudsman; FR Médiateur de l'Assurance; IN Insurance Ombudsman; AU AFCA; US state insurance department.
- **AC-49.5** **Given** a claim closed Withdrawn or Duplicate **When** its letters are listed **Then** no letter was produced for that close.

**Claimant payment advice**
- **AC-49.6** **Given** an Indemnity payment to the claimant of gross GBP 1,500.00, excess GBP 500.00, net GBP 1,000.00 **When** it is sent **Then** a payment advice to the claimant is recorded showing gross GBP 1,500.00, excess applied GBP 500.00 and net GBP 1,000.00.
- **AC-49.7** **Given** an Expense payment to a vendor **When** it is sent **Then** no letter is recorded.

**One minimal letter per event and recipient**
- **AC-49.8** **Given** a claim was approved, moved back to assessment and approved again **When** its letters are listed **Then** there are two Approved letters, one per approval (each approval is its own business event).
- **AC-49.9** **Given** a claim was closed Declined, reopened and closed Declined again **When** its letters are listed **Then** there are two Declined letters.
- **AC-49.10** **Given** a repeated Send of an already Confirmed payment **When** letters are listed **Then** there is still one payment advice for it.
- **AC-49.11** **Given** any letter **When** it is viewed **Then** it is linked to the history entry of the event that caused it, cannot be edited, and no real email was sent.
- **AC-49.12** **Given** an approval that was refused **When** letters are listed **Then** no Approved letter exists for it.

### US-50 Repairer payment advice
- **AC-50.1** **Given** an Indemnity payment to "Northside Motors" of gross GBP 1,500.00, excess GBP 500.00, net GBP 1,000.00 **When** it is sent **Then** a payment advice to the repairer is recorded showing invoice amount GBP 1,500.00, amount paid GBP 1,000.00 and balance to collect from the policyholder GBP 500.00.
- **AC-50.2** **Given** that advice **When** it is viewed **Then** it contains no reserve amount, no other payee and no policy financials other than those amounts.

### US-51 Letter failure does not block the action
- **AC-51.1** **Given** producing the Approved letter fails **When** the assignee approves a valid claim **Then** the claim is `Approved`, no Approved letter is recorded, and the history shows the approval plus a separate `NotificationFailed` entry linked to it.

### US-52 Needs-attention flags
**All flags**
- **AC-52.1** **Given** any flag **When** anyone looks for a way to set or clear it by hand **Then** none is offered; active flags show in the caseload and on the claim.

**(a) Follow-up overdue**
- **AC-52.2** **Given** an open claim with follow-up date 14 Dec 2026 **When** it is shown on 15 Dec 2026 **Then** "follow-up overdue" is active in the caseload and on the claim.
- **AC-52.3** **Given** an open claim with follow-up date 15 Dec 2026 **When** it is shown on 15 Dec 2026 **Then** "follow-up overdue" is not active.
- **AC-52.4** **Given** an overdue claim **When** the assignee sets the follow-up date to 18 Dec 2026 **Then** the flag clears.

**(b) Reply owed**
- **AC-52.5** **Given** the latest message in the "Northside Motors" thread is inbound **When** the claim is shown **Then** "reply owed" is active.
- **AC-52.6** **Given** that claim has only that thread **When** any adjuster sends an outbound message to Northside Motors **Then** "reply owed" clears.
- **AC-52.7** **Given** a `Closed` claim whose latest repairer message is inbound **When** it is shown **Then** "reply owed" is active.
- **AC-52.8** **Given** a claim whose threads with "Northside Motors" and "Harbour Glass" both end with an inbound message **When** an adjuster replies to Northside Motors only **Then** "reply owed" stays active; **and when** the adjuster also replies to Harbour Glass **Then** it clears.

**(c) Pick-up overdue**
- **AC-52.9** **Given** a `Lodged` claim reported at 13 Dec 2026 09:00 **When** it is shown at 15 Dec 2026 09:00 (exactly 48 hours) **Then** "pick-up overdue" is not active.
- **AC-52.10** **Given** the same claim **When** it is shown at 15 Dec 2026 09:01 **Then** "pick-up overdue" is active.
- **AC-52.11** **Given** a `Lodged` claim reported on a Friday at 10:00 **When** it is shown the following Sunday at 10:01 **Then** "pick-up overdue" is active (weekends count).
- **AC-52.12** **Given** an overdue `Lodged` claim **When** it is picked up **Then** "pick-up overdue" clears.

**(g) No reserve set**
- **AC-52.13** **Given** a claim just picked up with no reserve movement since pick-up **When** it is shown **Then** "no reserve set" is active.
- **AC-52.14** **Given** that claim **When** the assignee sets only an Expense reserve **Then** "no reserve set" stays active; **and when** the assignee sets an Indemnity reserve **Then** it clears.
- **AC-52.15** **Given** a `Lodged` or `Closed` claim with no reserve **When** it is shown **Then** "no reserve set" is not active.

**(h) No follow-up date**
- **AC-52.16** **Given** an open claim past `Lodged` with no follow-up date **When** it is shown **Then** "no follow-up date" is active.
- **AC-52.17** **Given** that claim **When** the assignee sets a follow-up date **Then** "no follow-up date" clears.
- **AC-52.18** **Given** a `Lodged` claim **When** it is shown **Then** "no follow-up date" is not active.

**(i) Payment needs action**
- **AC-52.19** **Given** an open claim with a payment `Requested` at 12 Dec 2026 10:00 **When** the claim is shown at 15 Dec 2026 10:00 **Then** "payment needs action" is active.
- **AC-52.20** **Given** a payment `Requested` at 13 Dec 2026 10:00 **When** the claim is shown at 15 Dec 2026 10:00 (exactly 48 hours) **Then** "payment needs action" is not active for it.
- **AC-52.21** **Given** an open claim with a `Failed` payment with no retry linked to it **When** the claim is shown **Then** "payment needs action" is active until a retry is requested through "Retry" on that payment (US-39).
- **AC-52.22** **Given** a stale `Requested` payment **When** it is sent or cancelled **Then** "payment needs action" no longer applies to it.
- **AC-52.23** **Given** a `Closed` claim with a `Failed` payment that was never retried **When** it is shown **Then** "payment needs action" is not active (closing resolves it).

### US-53 All open claims
- **AC-53.1** **Given** open claims held by Adjuster A and Adjuster B **When** the Manager opens "All open claims" **Then** each row shows assignee, Indemnity outstanding and Expense outstanding with currency code.
- **AC-53.2** **Given** that list **When** the Manager filters by assignee Adjuster B **Then** only Adjuster B's open claims are listed.
- **AC-53.3** **Given** that list **When** an adjuster filters by status or market **Then** the filter works as in US-08.
- **AC-53.4** **Given** closed claims exist **When** "All open claims" is shown **Then** no `Closed` claim appears in it.

### US-54 Exposure summary per currency
- **AC-54.1** **Given** open claims: IE motor Indemnity outstanding EUR 4,000.00 and Expense EUR 500.00; FR property Indemnity EUR 10,000.00 and Expense EUR 0.00; IN motor Indemnity INR 1,20,000.00 and Expense INR 15,000.00 **When** the summary is shown **Then** it shows a EUR section (IE motor 4,000.00 / 500.00; FR property 10,000.00 / 0.00; EUR total Indemnity 14,000.00, Expense 500.00, total 14,500.00) and an INR section (IN motor 1,20,000.00 / 15,000.00; INR total 1,35,000.00), and no figure combines EUR and INR.
- **AC-54.2** **Given** the same claims **When** incurred is shown **Then** it uses the same currency → market → line → cost type split.
- **AC-54.3** **Given** closed claims with paid amounts **When** the summary is shown **Then** they are not included in outstanding.

### US-55 Counts and unassigned Lodged
- **AC-55.1** **Given** open claims: 2 `Lodged` unassigned, 4 `InAssessment`, 1 `AwaitingInformation`, 3 `Approved` **When** "All open claims" summary is shown **Then** it shows those counts by status and shows "Unassigned Lodged: 2" separately from the outstanding figures.
- **AC-55.2** **Given** 3 open claims with "follow-up overdue" and 1 with "reply owed" **When** the summary is shown **Then** it shows a count per flag (3 and 1 respectively, and the other flags' counts).

### US-56 Audit record for every change
- **AC-56.1** **Given** any status, reserve, follow-up, assignment or payment change **When** it succeeds **Then** exactly one history entry records what happened, who, when, a before-and-after summary and the reason where the rule requires one.
- **AC-56.2** **Given** a close as Settled that releases both reserves **When** it succeeds **Then** one history entry covers the status change and both releases.
- **AC-56.3** **Given** a note, message or document is added **When** it succeeds **Then** a history entry records it.
- **AC-56.4** **Given** any history entry **When** any user looks for a way to edit or delete it **Then** none is offered.
- **AC-56.5** **Given** a change is refused, or fails part-way **When** the history is viewed **Then** no entry exists for it and the claim is unchanged.
- **AC-56.6** **Given** any history entry's before-and-after summary **When** it is viewed **Then** it contains no claimant name, phone, email, address, vehicle registration or bank details.
- **AC-56.7** **Given** the workbench has been used through the whole walkthrough **When** its operational records (such as application logs) are reviewed **Then** they contain no claimant personal data, no letter text and no password.

### US-57 Stale change refused; appends never conflict
- **AC-57.1** **Given** Adjuster A (assignee) has the claim open in window 1, and in window 2 Adjuster A changes the Indemnity reserve at 10:15 **When** window 1 then submits a status change **Then** it is refused with "Updated by Adjuster A at 10:15. Review the changes and try again." and nothing changes.
- **AC-57.2** **Given** Adjuster A has the claim open in window 1, and in window 2 Adjuster A changes the follow-up date at 10:20 **When** window 1 then submits a reserve change **Then** it is refused with "Updated by Adjuster A at 10:20. Review the changes and try again."
- **AC-57.3** **Given** Adjuster B opened a claim before Adjuster A changed its status **When** Adjuster B adds a note **Then** the note is added (appends never conflict).
- **AC-57.4** **Given** Adjuster B is the assignee and has the claim open, and Adjuster A then adds a note to it **When** Adjuster B changes the status **Then** the change is accepted (an append does not make an older view stale).
- **AC-57.5** **Given** a stale change was refused **When** the person reloads the claim and repeats the change **Then** it is accepted if still allowed.

### US-58 Updated claim after every action
- **AC-58.1** **Given** the assignee sends a payment **When** the action completes **Then** the claim shown has the new paid, outstanding and available to pay figures, status and history without a manual refresh.

### US-59 Exact amounts with ISO code; never across currencies
- **AC-59.1** **Given** an AU claim with Expense reserve 1250.00 **When** the amount is shown anywhere **Then** it reads `AUD 1,250.00`, never with a bare "$".
- **AC-59.2** **Given** amounts GBP 0.10 and GBP 0.20 **When** they are totalled **Then** the total is exactly GBP 0.30.
- **AC-59.3** **Given** a claim on a EUR policy **When** reserves and payments are shown **Then** every one is in EUR and no other currency can be chosen.
- **AC-59.4** **Given** any screen, list, summary or letter **When** amounts in different currencies appear together **Then** no total adds them.

### US-60 INR grouping
- **AC-60.1** **Given** an IN claim with Indemnity reserve 1250000.00 **When** it is shown to any user **Then** it reads `INR 12,50,000.00`, whoever is viewing.
- **AC-60.2** **Given** a US claim with reserve 1250000.00 **When** it is shown **Then** it reads `USD 1,250,000.00`.

### US-61 Amount entry
- **AC-61.1** **Given** a GBP payment amount entry **When** the assignee types `1500.50` **Then** it is accepted as GBP 1,500.50.
- **AC-61.2** **Given** the same entry **When** the assignee types `1,500.50`, `£1500` or `1500.5a` **Then** it is not accepted; only digits and one decimal point are allowed.
- **AC-61.3** **Given** the same entry **When** the assignee types `1500.555` **Then** it is refused with "Amounts on this claim are in GBP with 2 decimals."

### US-62 Dates and "today"
- **AC-62.1** **Given** any date shown **When** it is displayed **Then** it uses the form `14 Dec 2026` in every market.
- **AC-62.2** **Given** any screen that uses "today" **When** it is shown **Then** the reference date is shown with its label, which says it is the UTC calendar date.
- **AC-62.3** **Given** an IN claim and a user whose local time in India is already 16 Dec 2026 00:30 (15 Dec 2026 19:00 UTC) **When** follow-up dates and overdue flags are evaluated **Then** they use the business date 15 Dec 2026.
- **AC-62.4** **Given** a date of loss of 30 Nov 2026 **When** it is shown to any user anywhere **Then** it is shown as 30 Nov 2026, never shifted to another day.
- **AC-62.5** **Given** any time of day shown **When** it is displayed **Then** it is shown the same way for every market with its label.

### US-63 Fictional data and no bank details
- **AC-63.1** **Given** the demo data **When** it is reviewed **Then** every person, company, address, vehicle and contact detail is fictional.
- **AC-63.2** **Given** any payment flow **When** it is used **Then** no bank account details are requested or stored, and the payee label is the fictional masked label.

### US-64 Demo scenarios
- **AC-64.1** **Given** a fresh demo **When** the data is reviewed **Then** it contains at least: one claim in each status and with each of the seven flags; one `Failed` payment with no retry and one payment `Requested` more than 2 days; both lines; every market; two markets sharing EUR (IE, FR); two adjusters and one Manager; one claim already taken over with the former assignee in its history; closed claims of each outcome, with the Duplicate's original showing the duplicate entry; one claim close to using up its reserve (Indemnity available to pay above zero and at most 10% of the Indemnity reserve); one closed claim with a reply owed, listed in its last assignee's "My open claims"; one `Approved` claim carrying a coverage-override reason; one `AwaitingInformation` claim with an overdue follow-up; one Declined claim suitable for reopening; payments `Requested`, `Failed` and `Cancelled`; Expense paid on an open claim and on a declined claim; excess fully used on one claim and untouched on another; one claim closed `Declined (BelowExcess)`; each letter type in a history, including a repairer payment advice with balance to collect; repairers and vendors in every market including IN; at least three INR own-damage claims (IN motor with Indemnity reserve + excess above INR 50,000.00; IN motor below INR 50,000.00; one IN property).
- **AC-64.2** **Given** every demo claim **When** it is checked **Then** it has a reported date and time, date of loss ≤ reported date ≤ today, claim line equals policy line, the risk object matches the line, the claim number follows `{market}-{MOT|PRP}-{6 digits}` and is unique, and every claim past `Lodged` has an `Initial` Indemnity reserve except the one showing "no reserve set".

### US-65 Manager dashboard (Stretch 1)
**Filters and access**
- **AC-65.1** **Given** the Manager opens the dashboard **When** no filter is chosen **Then** it shows all markets, lines and adjusters for the current month by reported date, with when figures were last refreshed.
- **AC-65.15** **Given** an open claim reported 95 days ago and the default period (current month) **When** the dashboard is shown **Then** the claim is counted in workload, in the >90 ageing group and in outstanding, and only the period-based figures (marked) are limited to claims reported in the current month (H46).
- **AC-65.2** **Given** the dashboard **When** the Manager filters by market IN and line Motor **Then** every tile reflects only IN motor claims.
- **AC-65.3** **Given** an adjuster is signed in **When** they look for the dashboard **Then** it is not offered (the dashboard is for the Manager only).
- **AC-65.4** **Given** the dashboard **When** it is shown **Then** it offers no action on any claim.

**Workload**
- **AC-65.5** **Given** the open claims of AC-55.1 **When** the workload tiles are shown **Then** they show open claims by status, unassigned Lodged 2, a count for each of the seven flags, and open claims per adjuster with each adjuster's flagged count.

**Ageing**
- **AC-65.6** **Given** open claims aged 7, 8, 30, 31, 90 and 91 days since report **When** the ageing tile is shown **Then** they fall in 0–7 (7), 8–30 (8, 30), 31–90 (31, 90) and >90 (91), and the oldest open claim (91 days) is named.

**Service levels**
- **AC-65.7** **Given** 4 claims picked up in the period, 3 of them within 48 hours of report **When** the tile is shown **Then** it reads 75% with "3 of 4".
- **AC-65.8** **Given** 2 `Lodged` claims past 48 hours and 3 follow-ups overdue **When** the tiles are shown **Then** they show 2 past the pick-up deadline and 3 follow-ups overdue.
- **AC-65.9** **Given** open IN claims reported 30 and 31 days before today and IN settlement days = 30 **When** the tile "IN open claims 30+ days since report (approximate)" is shown **Then** it counts 1 (the 31-day claim) and states it is an approximation.

**Quality**
- **AC-65.10** **Given** in the period 10 claims were closed or reopened and 2 were reopened at least once, one for "late invoice" and one for "closed in error" **When** the reopen tile is shown **Then** it reads 20% with "2 of 10", shows a count per reopen reason, and says every reopen reason is counted.
- **AC-65.11** **Given** closed claims in the period: 5 Settled, 2 Declined, 1 Withdrawn, 1 Duplicate **When** the outcome tile is shown **Then** it shows those counts.
- **AC-65.12** **Given** two claims closed 10 and 20 days after report **When** the tile is shown **Then** average days from report to close is 15 with "2 claims".

**Money**
- **AC-65.13** **Given** open claims in GBP, EUR and INR **When** the money tiles are shown **Then** there is one tile per currency with outstanding, paid (Confirmed) and incurred split by market, line and cost type, and no grand total across currencies.
- **AC-65.14** **Given** 2 Requested payments in GBP totalling net GBP 1,800.00 and 1 Failed payment in the period **When** the tiles are shown **Then** they show "waiting to be sent: 2, GBP 1,800.00" and "failed: 1".

### US-66 Manager approves or rejects large payments (Stretch 2)
Background for US-66 and US-67: the GBP threshold is GBP 5,000.00, and reserves are large enough for every request unless stated.

**When approval is needed**
- **AC-66.1** **Given** an `Approved` UK claim with nothing paid or committed **When** the assignee confirms an Indemnity request of net GBP 5,000.00 **Then** it is recorded as `Requested`, marked "Awaiting approval", and listed for the Manager as awaiting approval.
- **AC-66.2** **Given** the same claim **When** the assignee confirms an Indemnity request of net GBP 4,999.99 **Then** no approval is needed and Send is available at once.
- **AC-66.3** **Given** a UK claim with a `Requested` Expense payment of net GBP 3,000.00 that needed no approval, and nothing else paid or committed **When** the assignee requests an Indemnity payment of net GBP 2,000.00 **Then** the second payment is "Awaiting approval" (paid plus committed reaches GBP 5,000.00) and the first payment stays as it was; **and given** instead an Expense payment of net GBP 2,999.99 **When** the same GBP 2,000.00 request is made **Then** no approval is needed (total GBP 4,999.99).
- **AC-66.4** **Given** a UK claim with net Confirmed paid GBP 4,000.00 **When** the assignee requests a payment of net GBP 1,000.00 **Then** it is "Awaiting approval" (paid plus committed GBP 5,000.00).
- **AC-66.5** **Given** claims in each other currency with nothing paid or committed **When** a request is made at exactly EUR 6,000.00, INR 5,00,000.00, AUD 10,000.00 or USD 7,500.00 **Then** it is "Awaiting approval"; **and when** it is one minor unit lower (EUR 5,999.99, INR 4,99,999.99, AUD 9,999.99, USD 7,499.99) **Then** no approval is needed.

**Approve and reject**
- **AC-66.6** **Given** a payment awaiting approval with net GBP 6,000.00 **When** the Manager approves it **Then** it becomes `Authorised`, the adjuster sees it as "Approved" with Send available, and the history records the Manager as approver, the time, the threshold in force GBP 5,000.00 and the amount GBP 6,000.00.
- **AC-66.7** **Given** a payment awaiting approval with gross GBP 6,500.00, excess GBP 500.00 and net GBP 6,000.00 **When** the Manager rejects it with reason "Invoice not itemised; resubmit with a breakdown" **Then** it becomes `Rejected` (final), available to pay rises by GBP 6,000.00, remaining excess rises by GBP 500.00, the adjuster sees "Rejected" with the Manager's name, the date and the reason, and the history records approver, time, threshold in force and amount.
- **AC-66.8** **Given** a payment awaiting approval **When** the Manager rejects it with no reason, or with 9 or 1001 characters **Then** it is refused with "Give a reason of 10–1000 characters to reject this payment."; **and when** the reason has exactly 10 or 1000 characters **Then** the rejection is accepted.
- **AC-66.9** **Given** a payment awaiting approval that Adjuster A requested **When** Adjuster A, or any other adjuster, tries to approve or reject it by any means **Then** it is refused with "Only the Claims Manager can approve or reject a payment."
- **AC-66.10** **Given** a payment that is not awaiting approval (below the threshold, already `Authorised`, `Rejected`, `Confirmed` or `Cancelled`) **When** the Manager tries to approve or reject it **Then** it is refused with "This payment is not awaiting approval."
- **AC-66.11** **Given** the Manager **When** the Manager tries to request, send or cancel a payment, take over a claim or take any other action **Then** it is refused with "Claims Managers have view-only access."
- **AC-66.12** **Given** a payment approved while the GBP threshold was GBP 5,000.00 **When** the business later changes the threshold to GBP 8,000.00 and the history is viewed **Then** the approval still shows threshold in force GBP 5,000.00 and the amount at the moment of decision.

### US-67 Working with payments that need approval (Stretch 2)
- **AC-67.1** **Given** a payment awaiting approval **When** the assignee opens the transfer page **Then** it is shown as "Awaiting approval" with Send and Simulate bank rejection not available; **and when** a send is attempted by any means **Then** it is refused with "This payment is awaiting approval by the Claims Manager. It can be sent once approved."
- **AC-67.2** **Given** an `Authorised` payment of net GBP 6,000.00 to the claimant **When** the assignee sends it **Then** it becomes `Confirmed` with a `SIM-` reference, paid rises by GBP 6,000.00 and a payment advice is recorded.
- **AC-67.3** **Given** an `Authorised` payment **When** the assignee simulates a bank rejection **Then** it becomes `Failed` with reason `SimulatedRejection`, and its amount and excess are freed.
- **AC-67.4** **Given** a payment awaiting approval, or an `Authorised` payment **When** the assignee cancels it with reason "Duplicate invoice from repairer" **Then** it becomes `Cancelled`, and its amount and any excess it took are freed.
- **AC-67.5** **Given** Indemnity reserve GBP 8,000.00, nothing paid and an `Authorised` Indemnity payment of net GBP 6,000.00 **When** the claim is shown **Then** Indemnity available to pay is GBP 2,000.00; **and when** the assignee enters Indemnity total GBP 5,999.99 **Then** it is refused with "The reserve can't be lower than paid and waiting payments (GBP 6,000.00)."
- **AC-67.6** **Given** a claim with an Indemnity payment awaiting approval or `Authorised` **When** the assignee tries to close it with any outcome, or to move it back to assessment **Then** it is refused with "A payment is waiting. Send or cancel it first."
- **AC-67.7** **Given** an `Authorised` payment and a payment awaiting approval on a claim assigned to Adjuster A **When** Adjuster B takes over the claim **Then** the first stays `Authorised` (its approval still valid) and the second stays awaiting approval; Adjuster B can send the approved one, and Adjuster A can no longer send or cancel either.
- **AC-67.8** **Given** an `Authorised` payment **When** the assignee sends it **Then** available to pay is checked again at that moment, and a send whose net exceeds it would be refused with the available-to-pay message (EC-07); approval never overrides that check.
- **AC-67.9** **Given** a claim with a `Rejected` payment is closed and reopened **When** the claim is shown **Then** the `Rejected` payment stays `Rejected` as history; paying again needs a new request, which is checked against the threshold like any other.
- **AC-67.10** **Given** a payment awaiting approval for several days **When** the claim is shown **Then** the approval request is still open (approvals and requests do not expire) and no flag other than those defined in US-52 applies.

### US-68 Manual claimant email (Stretch 3)
- **AC-68.1** **Given** an open claim **When** the adjuster writes an email to the claimant in the message composer and sends it **Then** it is recorded as sent (simulated) and appears in the claim history next to the automatic letters.
- **AC-68.2** **Given** a `Closed` claim **When** the adjuster sends a manual email to the claimant (for example a reply to a complaint) **Then** it is recorded as sent (simulated) without reopening the claim, and the status and money are unchanged.
- **AC-68.3** **Given** a manual claimant email was sent **When** the claim is shown **Then** no "reply owed" flag arises from it.

### US-69 India motor surveyor advisory (Stretch 4)
- **AC-69.1** **Given** open claim `IN-MOT-000201` with Indemnity reserve INR 46,000.00 and policy excess INR 5,000.00 (estimated loss INR 51,000.00) **When** it is shown **Then** the advisory "Surveyor required (IN motor)" is shown.
- **AC-69.2** **Given** an open IN motor claim with Indemnity reserve INR 45,000.00 and excess INR 5,000.00 (exactly INR 50,000.00) **When** it is shown **Then** no advisory is shown.
- **AC-69.3** **Given** the same claim with Indemnity reserve raised to INR 45,000.01 **When** it is shown **Then** the advisory is shown.
- **AC-69.4** **Given** an IN property claim, or a UK motor claim, with estimated loss above 50,000 **When** it is shown **Then** no advisory is shown.
- **AC-69.5** **Given** a claim showing the advisory **When** the assignee approves, pays or closes it **Then** each action works as without the advisory, and no "surveyor assigned" fact is asked for.
- **AC-69.6** **Given** an IN motor claim showing the advisory **When** lists, flag counts, the summary and the dashboard are shown **Then** the advisory does not move the claim up the list and is not counted as a flag; **and when** the claim is closed **Then** the advisory is no longer shown.

### Verification notes

Test mechanics for system constraints. They are checked by QA but are not business acceptance criteria.

- **VN-01** (FR-125, NFR-15) **Given** the business defaults of [DR] §5 **When** they are reviewed **Then** each value (pick-up 48 h, payment-needs-action 48 h, reason 10–1000, message and note 1–4000, decline reasons with the IN exclusion, complaints body per market, document limits, notification triggers, IN settlement days 30, IN surveyor threshold INR 50,000) is held in one settings place, labelled as a business default, and the display text of these defaults (decline reason labels, document type labels, the complaints body line per market) is held in one set of resource files per language (English now).
- **VN-02** (FR-125, NFR-15) **Given** the pick-up threshold is changed from 48 to 24 hours in a test setup **When** a `Lodged` claim reported 25 hours ago is shown **Then** "pick-up overdue" is active, with no other change to the workbench.
- **VN-03** (FR-125, DOM-103) **Given** IN settlement days = 30 **When** any IN claim is handled in the MVP **Then** no action is blocked or flagged because of it.
- **VN-04** (FR-130, NFR-19) **Given** the demo is started on any date **When** the seeded flag claims are shown **Then** each still shows its intended flag (for example the stale Requested payment was requested 3 days before now).
- **VN-05** (FR-131, NFR-19) **Given** the walkthrough changed the demo data **When** the demo is reset **Then** the data returns to its starting state.

---

## Edge Cases & Error States

"Identifier" is the domain error code from [SDN] §1.10 where one exists; others are named in `design.md`. In every refusal nothing changes.

| ID | Trigger | Expected business outcome | User is told | Identifier | Trace |
|---|---|---|---|---|---|
| EC-01 | A status step not in the lifecycle | Refused | "That step isn't allowed from {status}." plus the allowed next steps | `INVALID_TRANSITION` | DOM-01 |
| EC-02 | A change on a claim assigned to someone else | Refused | "Only {assignee} can do this. You can take over the claim with a reason, or add notes, messages and documents." | `NOT_ASSIGNEE` | DOM-52 |
| EC-03 | Any action by the Claims Manager | Refused | "Claims Managers have view-only access." | `ROLE_NOT_PERMITTED` | DOM-63 |
| EC-04 | Status (except reopen), reserve, follow-up or payment change on a closed claim | Refused | "This claim is closed. Reopen it first." | `CLAIM_CLOSED` | DOM-03 |
| EC-05 | Approve with an active coverage alert and no override reason | Refused | "Cover alert: give an override reason to approve." | `COVERAGE_OVERRIDE_REQUIRED` | DOM-22 |
| EC-06 | Approve with Indemnity outstanding at zero on a claim with no Indemnity paid (a reopened claim with Indemnity paid is allowed, H50) | Refused | "Set an Indemnity reserve above what is already paid first." | design | DOM-81, DOM-85 |
| EC-07 | Payment net above available to pay | Refused | "Gross {gross} − excess {excess} = net {net}. Net exceeds available to pay ({amount}). Raise the reserve first." | `PAYMENT_EXCEEDS_OUTSTANDING` | DOM-07, DOM-67 |
| EC-08 | Indemnity payment gross above zero but no more than remaining excess | Refused; remaining excess unchanged | "This amount is absorbed by the policy excess." | `PAYMENT_WITHIN_EXCESS` | DOM-89 |
| EC-09 | Instalments of one invoice each within the excess | Each refused until combined into one request above the excess (README note) | As EC-08 | `PAYMENT_WITHIN_EXCESS` | DOM-89 |
| EC-10 | Approved claim where every invoice stays within the excess | No Indemnity can be paid; claim closes `Declined (BelowExcess)`; claimant receives an Approved letter then a Declined letter (AC-21.9) | As EC-08, then normal decline | — | DOM-89 |
| EC-11 | Indemnity payment before approval | Refused | "Indemnity can be paid only on an approved claim." | design | DOM-09 |
| EC-12 | Wrong payee type or payee outside the claim's market | Refused | "Indemnity goes to the claimant or a repairer; Expense to a vendor, in {market}." | design | DOM-82 |
| EC-13 | Amount in another currency or with too many decimals | Refused | "Amounts on this claim are in {currency} with {n} decimals." | design | DOM-15, DOM-16 |
| EC-14 | Reserve total below the reserve floor: net Confirmed paid plus net waiting payments on that cost type | Refused | "The reserve can't be lower than paid and waiting payments ({amount})." | design | DOM-08 |
| EC-15 | Same reserve total entered again | Accepted as no change; no movement recorded | Nothing to change | — | DOM-05 |
| EC-16 | Close with any `Requested` payment | Refused | "A payment is waiting. Send or cancel it first." | `PAYMENT_PENDING` | DOM-73 |
| EC-17 | Back to assessment with a `Requested` Indemnity payment | Refused (an Expense-only Requested payment does not block) | "A payment is waiting. Send or cancel it first." | `PAYMENT_PENDING` | DOM-73 |
| EC-18 | Decline as `OutsidePolicyPeriod` without an active coverage alert | Refused | "Outside policy period can be chosen only when a coverage alert is active." | design | DOM-22 |
| EC-19 | Decline as `InformationNotProvided` on an IN claim | Not offered; refused if submitted | "On India claims, decide on the facts available; 'Information not provided' can't be used." | design | DOM-02, DOM-105, H42 |
| EC-20 | Decline without a reason or customer explanation | Refused | "Choose a decline reason and write the explanation for the customer." | design | DOM-02 |
| EC-21 | Take over a closed, unassigned or own claim | Refused | "Only an open claim assigned to someone else can be taken over." | design | DOM-106 |
| EC-22 | Settled with nothing paid; Declined/Withdrawn/Duplicate with Indemnity paid (including a reopened claim with Indemnity paid) | Refused | "This outcome doesn't match the payments on the claim." | design | DOM-02 |
| EC-23 | Duplicate with an original that is missing, on another policy, the same claim, or itself a Duplicate | Refused | "The original must be another claim on the same policy, not itself a duplicate." | design | [DR] §4.2 |
| EC-24 | Save over a colleague's newer change (status, reserve, follow-up date, payment, assignment) | Refused, nothing done. Appends (note, message, document) neither conflict nor make an older view stale | "Updated by {name} at {time}. Review the changes and try again." | `STALE_VERSION` | DOM-49, DOM-51 |
| EC-25 | Two adjusters pick up the same unassigned claim at once | First succeeds; second refused as EC-24 | As EC-24 | `STALE_VERSION` | DOM-49, DOM-35 |
| EC-26 | Note, message or document added while a colleague changed the claim | Accepted | — | — | DOM-51 |
| EC-27 | File not PDF/JPG/PNG (including HEIC) or over 10 MB (10,485,760 bytes) | Refused | "Only PDF, JPG or PNG up to 10 MB." | design | DOM-27 |
| EC-28 | Document attach fails part-way | Nothing attached, no history entry | Told the document was not attached | — | DOM-28 |
| EC-29 | A required reason missing, under 10 or over 1000 characters | Refused | "Give a reason of 10–1000 characters." | design | [DR] §5 |
| EC-30 | Follow-up date before today | Refused | "The follow-up date must be today or later." | design | [DR] §4.13 |
| EC-31 | Message or file note empty or over 4000 characters | Refused | Told the allowed length (1–4000 characters) | design | DOM-31, DOM-53, [DR] §5 |
| EC-32 | Same payment instruction submitted twice (double-click, retry after timeout) | One payment; original result returned; never reported as a colleague's conflict; "pay again" not offered until outcome known | The original result | — | DOM-11, DOM-58, R19 |
| EC-33 | Send or cancel repeated on the same payment | Same effect as once; original result; no second transfer or letter | The original result | — | DOM-72 |
| EC-34 | Two payment requests at the same moment that together exceed available to pay | One recorded, the other refused | As EC-07 or EC-24 | `PAYMENT_EXCEEDS_OUTSTANDING` / `STALE_VERSION` | DOM-50 |
| EC-35 | Simulated bank rejection | Payment `Failed` (final); amount and excess freed; "payment needs action" until a retry linked through "Retry" or until the claim is closed; no payment advice | Payment shown as Failed, reason `SimulatedRejection` | `SimulatedRejection` (reason) | DOM-70, DOM-71 |
| EC-36 | Letter cannot be produced | Business action succeeds; separate `NotificationFailed` history entry linked to it | History shows the failure | `NotificationFailed` (event) | DOM-78 |
| EC-37 | Mistaken `Confirmed` payment | Stays as recorded; file note for finance; paid, excess and advice unchanged; an Indemnity case can close only Settled | — | — | [DR] §4.7, H23 |
| EC-38 | Late vendor invoice on a closed claim | Filed as a document; to pay, reopen (e.g. "late invoice") and set a new Expense reserve; counted in reopen figures | — | — | DOM-03 |
| EC-39 | Claimant never replies | No automatic closure; follow-up overdue flag; adjuster decides (not `InformationNotProvided` on IN) | — | — | DOM-02, H38, H42 |
| EC-40 | Duplicate closed in error | Reopen with reason; duplicate link stays in history | — | — | H33 |
| EC-41 | Reply owed on a closed claim | Flag shows; claim appears in its last assignee's "My open claims" | — | — | DOM-36(b), DOM-37 |
| EC-42 | Near midnight in India the user's local date differs from the business date | All "today" checks use the labelled business date (UTC calendar date) | The labelled reference date | — | DOM-101 |
| EC-43 | Date of loss on the expiry date / day after; on or after cancellation | Covered / coverage alert; alert never blocks | Coverage alert shown | — | DOM-18, DOM-22 |
| EC-44 | Claim number not found (including a partial number) | Nothing opened | Told no claim has that number | design | DOM-107 |
| EC-45 | Failed sign-in | No access | One generic failure message | design | DOM-66 |
| EC-46 | Not signed in | No claim data shown | Asked to sign in | design | DOM-64 |
| EC-47 | Back to assessment after an Approved letter was sent | Allowed (subject to EC-17); no "approval withdrawn" letter (gap S23) | — | — | S23 |
| EC-48 | Payment gross zero or less (either cost type, whatever the remaining excess) | Refused; nothing recorded; remaining excess unchanged | "The amount must be more than zero." | design | DOM-89 |
| EC-49 | Close when a cost type has nothing to release (never reserved, or reserve equal to paid) | Close proceeds; no zero-value Release movement is recorded for that cost type | Confirmation shows only the releases that happen | — | DOM-83, DOM-05 |
| EC-50 | Two or more repairer threads, one answered and one still ending inbound | "Reply owed" stays on until every thread's latest message is outbound | Flag shown | — | DOM-36(b) |
| EC-51 | Failed payment followed by a new payment requested without "Retry" | New payment is not linked; "payment needs action" stays on for the Failed payment until a linked retry or the claim is closed | Flag shown | — | DOM-36(i), DOM-71 |
| EC-52 | Claim-number search typed in lower case or with surrounding spaces | Treated as an exact match on the whole number | The claim opens | — | DOM-107 |
| EC-53 | Message sent with an attachment that has no type, no claim-number confirmation, or breaks the file rules | Neither the message nor the attachment is recorded | As EC-27, or told the type or confirmation is required | design | DOM-25, DOM-26, DOM-27 |
| EC-54 | Stretch 2: an adjuster (including the requester) tries to approve or reject a payment | Refused | "Only the Claims Manager can approve or reject a payment." | design | DOM-63, DOM-69 |
| EC-55 | Stretch 2: reject without a reason, or with one under 10 or over 1000 characters | Refused | "Give a reason of 10–1000 characters to reject this payment." | design | DOM-69 |
| EC-56 | Stretch 2: send a payment awaiting approval | Refused | "This payment is awaiting approval by the Claims Manager. It can be sent once approved." | design | DOM-69 |
| EC-57 | Stretch 2: approve or reject a payment that is not awaiting approval | Refused | "This payment is not awaiting approval." | design | DOM-69, [DR] §4.7 |
| EC-58 | Stretch 2: payments split so that each is below the threshold but together with the claim's paid and committed total reach it | The payment that reaches the total is "Awaiting approval" | Shown as "Awaiting approval" | — | DOM-69 |
| EC-59 | Stretch 2: close or back to assessment with a payment awaiting approval or `Authorised` | Refused (as EC-16, EC-17) | "A payment is waiting. Send or cancel it first." | `PAYMENT_PENDING` | DOM-73 |

---

## Non-Functional Requirements

| ID | Category | Requirement | Trace |
|---|---|---|---|
| NFR-01 | Accessibility | The workbench shall meet WCAG 2.1 level AA: every action keyboard-operable with visible focus; every control labelled; text contrast at least 4.5:1; flags, statuses and errors never shown by colour alone; refusals and confirmations announced to assistive technology. | Brief rubric B23 |
| NFR-02 | Usability | Every refusal shall say plainly why and, where useful, what to do next, using the wording of Edge Cases & Error States; money-moving and closing actions shall have a confirmation step (payment: gross, excess, net; Settled close: release per cost type); terms shall match the [DR] glossary. | DOM-57, DOM-67, DOM-02 |
| NFR-03 | Error consistency | Each business refusal shall have a stable identifier and message, the same wherever it occurs. | DOM-57, [SDN] §1.10 |
| NFR-04 | Data freshness | Lists (and the dashboard) shall show their "as of" time; flags shall be worked out at the moment of display; the claim shall be shown updated after every action. | DOM-36, DOM-37, DOM-58, DOM-93 |
| NFR-05 | Reliability: no double payment | A repeated payment, send or cancel instruction shall never produce more than one effect, and shall never be reported as a colleague's conflict; simultaneous requests shall never together exceed available to pay. | DOM-11, DOM-50, DOM-72, R19 |
| NFR-06 | Reliability: no lost update | A stale status, reserve, follow-up date, payment or assignment change shall always be refused with who changed the claim and when; appends never cause or suffer a refusal. | DOM-49, DOM-51 |
| NFR-07 | Reliability: all-or-nothing | Every action shall complete fully (status, reserve release, audit record, payment state) or leave no trace; a refused action changes nothing. A letter is recorded only if its action happened; a letter failure does not undo the action and adds a linked `NotificationFailed` entry. | DOM-02, DOM-28, DOM-39, DOM-75, DOM-78, B11 |
| NFR-08 | Money integrity | Amounts shall be exact decimal values with no rounding drift; minor units follow ISO 4217; no cross-currency arithmetic. | DOM-14, DOM-16, DOM-17 |
| NFR-09 | Auditability | The claim history shall allow the full story of any claim to be rebuilt (who, what, when, why where required, before and after); it can never be edited or deleted. | DOM-39, DOM-41, DOM-42 |
| NFR-10 | Privacy | Only fictional data; personal data limited to the list in DOM-44; bank details never collected; no personal data, request contents, letter text or passwords in application logs or audit summaries; full contact details only on the claim page. | DOM-43…46, [SDN] DOM-45 |
| NFR-11 | Access (demo) | Every page and every piece of claim data shall require sign-in; roles and assignee rules shall be enforced by the system, not only by hiding controls; the acting person comes only from the sign-in; demo passwords are not stored readable; the sign-in and README say this is a demo, not real security. | DOM-40, DOM-62…66, S1 |
| NFR-12 | Performance conditions | The NFR-12a…NFR-12l targets apply under these conditions: one developer laptop (4+ cores, 16 GB RAM, SSD) running API, database and browser, Release and production builds; baseline data **D1** = the demo seed, up to 500 claims with their audit history (targets asserted on D1 only); optional stress data **D2** = 5,000 claims with about 50 audit events each (report only, not pass/fail); "warm" = after one warm-up call per endpoint, and every target is warm unless it says cold; one user at a time plus the two-window concurrency scenario, no load test. Measurement method: [SDN] §6.3. | H45, [SDN] §6.1 |
| NFR-12a | Performance: reads | API reads (caseload list page with flags and "as of" time, claim summary with derived balances, claim history page): p95 ≤ 200 ms, p99 ≤ 400 ms; D1, warm. | H45, [SDN] §6.2 |
| NFR-12b | Performance: search | Search by claim number, first page of results: p95 ≤ 300 ms; D1, warm. | H45, [SDN] §6.2 |
| NFR-12c | Performance: summary | "All open claims" summary (totals per currency): p95 ≤ 300 ms; D1, warm. | H45, [SDN] §6.2 |
| NFR-12d | Performance: commands | Status, reserve, payment request, send, cancel and assignment commands, each including the stale-change check, the repeated-instruction check, the all-or-nothing change and the audit record: p95 ≤ 300 ms, p99 ≤ 500 ms; refusals meet the same budget; D1, warm. | H45, [SDN] §6.2 |
| NFR-12e | Performance: stress (report only) | On D2: reads and commands p95 ≤ 500 ms; dashboard p95 ≤ 1 s; results reported in the README, not pass/fail. | H45, [SDN] §6.2 |
| NFR-12f | Responsiveness: click feedback | Any click or keypress shows visible feedback (Interaction to Next Paint) ≤ 200 ms at p75; warm. | H45, [SDN] §6.2 |
| NFR-12g | Responsiveness: navigation | Moving between screens (caseload to claim page and back) until data is shown ≤ 500 ms; D1, warm, app already loaded. | H45, [SDN] §6.2 |
| NFR-12h | Responsiveness: action to updated view | From submitting an action until it is confirmed and the updated claim is shown (NFR-04) ≤ 500 ms; D1, warm. | H45, [SDN] §6.2 |
| NFR-12i | First load | First app load (Largest Contentful Paint) ≤ 1.5 s warm, ≤ 2.5 s cold (new browser profile, nothing cached); production build served locally. | H45, [SDN] §6.2 |
| NFR-12j | Documents: upload | A 10 MB document is stored and listed ≤ 3 s after submit; a file over 10 MB is refused ≤ 300 ms after the server receives its headers, and the browser refuses it before sending. | H45, [SDN] §6.2, DOM-27 |
| NFR-12k | Documents: download | Document download: first byte ≤ 300 ms; whole 10 MB file ≤ 2 s. | H45, [SDN] §6.2 |
| NFR-12l | Cold start (report only) | First answered API request ≤ 5 s after the process starts, including database connection and startup checks; recorded in the README. | H45, [SDN] §6.2 |
| NFR-13 | Time | Calendar dates (loss, cover, follow-up) are date-only and never shifted; times of day are shown with their label; the business "today" is the labelled UTC calendar date; reported date and time is held for every claim; hour thresholds count elapsed clock hours, weekends included. | DOM-18, DOM-101, [SDN] DOM-101, A7 (resolved) |
| NFR-14 | Testability | Flags, deadlines and "today" shall be verifiable against a fixed reference date and time. | [SDN] DOM-36 |
| NFR-15 | Configurability | Business defaults ([DR] §5) shall have their codes and values held in one settings place, labelled as SME defaults, changeable without changing rules, and their display text held in one set of resource files per language (English now); adding a market or a currency with 0 or 3 decimals shall need no rule change. | H20, DOM-16, [DR] §4.9, [SDN] H52 |
| NFR-16 | Local run | The workbench shall start on one machine from documented steps with no cloud services and no deployment pipeline; the README covers how to run, key design decisions, known gaps and next steps, and declares actual build time, total elapsed time and why the time budget was exceeded. | B7, B13, B22, H31 |
| NFR-17 | Technology | .NET 11 backend and Angular frontend; no AI SDKs (LangChain, Semantic Kernel, Microsoft.Extensions.AI, OpenAI) in the application. | CLAUDE.md, [SDD] |
| NFR-18 | Language, browsers and screen | English only for UI and letters (declared limitation). Current and previous major versions of desktop Chrome and Edge supported and tested; current Firefox best effort (smoke-tested only if time allows); Safari, mobile and tablet not supported (declared limitation). Designed for 1280×720 or larger at 100% zoom; content still reflows at 400% zoom (NFR-01), and wide data tables may scroll sideways. | [DR] §6, H45, [SDN] §6.2 |
| NFR-19 | Demo integrity | The demo data shall be resettable and dated relative to now so that every walkthrough scenario holds on any run date. | DOM-59 |

---

## Out of Scope

Not delivered in this release. Items marked README next are named as "what we would do next".

| Item | Label | Source |
|---|---|---|
| Void payment (full reversing entry) | README next | H23, H31, [DR] §4.7 |
| `Sent` (in flight) payment state | README next | DOM-58, H26 |
| Reporting-currency view / FX conversion / single cross-currency total | README next | DOM-98, S12 |
| Any Stretch item not delivered joins README next | README next | [DR] §6 |
| Real authentication: SSO, MFA, password policy, lockout | Gap | S1, DOM-66 |
| Market-scoped access | Later | DOM-48 |
| Real payments, bank links, sanctions screening, KYC, tax withholding | Gap | S5, DOM-74 |
| Real email, repairer portal, delivery receipts | Gap | S8, S20 |
| New claim intake (FNOL) | Later | H4, S3 |
| Reassignment by a team lead, workload balancing | Later | DOM-35, S16 |
| Authority limits on reserves; repair authorisation; multi-tier payment authority matrix (Stretch 2 builds one tier only); approval expiry | Later | DOM-13, DOM-34, DOM-69, S7, H44 |
| Interim or emergency Indemnity payments before approval | Later | DOM-09 |
| Late-notification flag; inactivity and high-value flags; days in current status | Later | DOM-24, DOM-36(d,f), DOM-38 |
| Sum-insured warning; average clause; per-peril or percentage excess | Later / Gap | DOM-23, S6 |
| Line, claim-age and outstanding filters on lists; partial claim-number search | Later | DOM-37, OQ-05 (resolved) |
| Assigning a repairer to a claim; matching repairer type | Later | DOM-30 |
| Enforced filtering of claimant data in repairer messages | Later | DOM-33 |
| Virus scanning, automatic document classification, HEIC support, withdrawing a document filed on the wrong claim | Later / Gap | DOM-29, S9, S18, S19 |
| Letters other than the three (acknowledgement, information request, approval withdrawn, Withdrawn/Duplicate confirmation, reopen notice, failed payment notice) | Gap | S23 |
| Editing claimant contact details | Gap | DOM-45 |
| Recoveries, subrogation, salvage, total loss, cover-level reserves, IBNR | Later | S4, S15, [DR] §4.6 |
| Third-party claims, multiple claimants, injury, liability; separate insured | Gap | S11 |
| Catastrophe events | Later | S17 |
| Fraud scoring and referral | Later | S14 |
| Repair-route and invoice matching before payment | Gap | S24 |
| Tax (GST, VAT) calculation | Gap | DOM-104, S21 |
| Market privacy rules, retention, subject access, erasure | Later | DOM-47, S13 |
| Dashboard extras: reserve adequacy, trends, fraud rates, broker views, exports; dashboard for adjusters | Out of scope | [DR] §4.14, OQ-07 (resolved) |
| Languages other than English (including French letters) | Gap | [DR] §6 |
| Enforcing the India 30-day settlement clock, interest on late payment, survey-report or last-document dates | Later | DOM-103, H40 |
| **Deliberately unverified regulatory items** (not claimed as compliance): INR 50,000 surveyor threshold (as reported); proposed INR 75,000 and 2025-26 surveyor reform; India 30-day settlement basis; India "7 days" meanings; 2024 IN circular on documents; DPDP Rules and IRDAI record-keeping; IE, AU, FR, US timelines and denial wording; complaints body line as a legal requirement; reopen time limits | Not verified | [DR] §6 regulatory notes, DOM-102, DOM-103, DOM-105 |

---

## Traceability Matrix

Every MVP and Stretch domain rule maps to at least one story or system constraint. FR numbers refer to Functional Requirements; "SC" names a row of the System constraints table.

| DOM | Scope | FR | US / constraint |
|---|---|---|---|
| DOM-01 | MVP | FR-07, FR-23 | US-05, US-16, US-18, US-20 |
| DOM-02 | MVP | FR-29…FR-34, FR-36, FR-116 | US-17, US-20…US-24; SC no automatic closure; SC all-or-nothing |
| DOM-03 | MVP | FR-37, FR-85, FR-142 | US-25, US-48, US-68 |
| DOM-04 | — | merged into DOM-39 | n/a |
| DOM-05 | MVP | FR-49, FR-50, FR-100, FR-132 | US-32, US-52, US-64 |
| DOM-06 | MVP | FR-53 | US-33 |
| DOM-07 | MVP | FR-52, FR-60 | US-32, US-36 |
| DOM-08 | MVP; Stretch 2 (Authorised in floor) | FR-52, FR-54; FR-141 | US-32; US-67 |
| DOM-09 | MVP | FR-56 | US-35 |
| DOM-10 | MVP | FR-68 | US-41 |
| DOM-11 | MVP | FR-62, FR-64 | US-37, US-38 |
| DOM-12 | MVP | FR-18, FR-49, FR-53 | US-13, US-33 |
| DOM-13 | Later | — | out of scope (minimal form is Stretch 2, US-66) |
| DOM-14 | MVP | FR-118, FR-122 | US-59, US-62 |
| DOM-15 | MVP | FR-117, FR-120 | US-59, US-61 |
| DOM-16 | MVP | FR-120 | US-61 |
| DOM-17 | MVP | FR-16, FR-104, FR-121 | US-09, US-54, US-59 |
| DOM-18 | MVP | FR-46, FR-122 | US-31, US-62 |
| DOM-19 | MVP | FR-45 | US-30 |
| DOM-20 | MVP | FR-48 | US-64 |
| DOM-21 | MVP | FR-48 | US-64 |
| DOM-22 | MVP | FR-27, FR-30, FR-46, FR-47, FR-99 | US-18, US-21, US-31 |
| DOM-23 | MVP (excess); Later (warning) | FR-18, FR-45 | US-30 |
| DOM-24 | Later | — | out of scope |
| DOM-25 | MVP | FR-73, FR-78, FR-80 | US-43, US-45, US-46 |
| DOM-26 | MVP | FR-74, FR-77, FR-80 | US-43, US-45, US-46 |
| DOM-27 | MVP | FR-75 | US-44 |
| DOM-28 | MVP | FR-76, FR-116 | US-43; SC all-or-nothing |
| DOM-29 | Later | — | out of scope |
| DOM-30 | MVP | FR-79 | US-46 |
| DOM-31 | MVP | FR-79…FR-82 | US-46, US-47 |
| DOM-32 | MVP | FR-80, FR-81 | US-46, US-47 |
| DOM-33 | MVP (reminder) | FR-83 | US-46 |
| DOM-34 | Later | — | out of scope |
| DOM-35 | MVP | FR-08, FR-09, FR-24, FR-33, FR-40 | US-06, US-07, US-16, US-23, US-28; SC one assignee |
| DOM-36 | MVP (a,b,c,e,g,h,i) | FR-95…FR-102 | US-31 (e), US-52 (a,b,c,g,h,i) |
| DOM-37 | MVP | FR-08, FR-09, FR-12, FR-13, FR-16, FR-17, FR-103, FR-106 | US-06…US-10, US-53, US-55 |
| DOM-38 | MVP | FR-15 | US-06 |
| DOM-39 | MVP | FR-39, FR-108…FR-110, FR-116 | US-27, US-56; SC all-or-nothing |
| DOM-40 | MVP | FR-03 | US-03 |
| DOM-41 | MVP | FR-111 | US-56 |
| DOM-42 | MVP | FR-21 | US-15 |
| DOM-43 | MVP | FR-126 | US-63 |
| DOM-44 | MVP | FR-127 | US-63 |
| DOM-45 | MVP | FR-20, FR-112, FR-128 | US-14, US-56; SC personal data |
| DOM-46 | MVP | FR-14, FR-20 | US-06, US-14 |
| DOM-47 | Later | — | out of scope |
| DOM-48 | Later | — | out of scope |
| DOM-49 | MVP | FR-113 | US-16, US-57 |
| DOM-50 | MVP | FR-61 | US-37; SC simultaneous requests |
| DOM-51 | MVP | FR-113, FR-114 | US-57 |
| DOM-52 | MVP | FR-06, FR-07, FR-41, FR-44 | US-04, US-05, US-23, US-28 |
| DOM-53 | MVP | FR-84 | US-48 |
| DOM-54 | MVP | FR-19, FR-48 | US-13, US-64 |
| DOM-55 | MVP | FR-14, FR-18, FR-45 | US-13, US-30 |
| DOM-56 | Technical | — | n/a — design (sync/async; NFR-07) |
| DOM-57 | MVP (cross-cutting) | Edge Cases & Error States, NFR-02, NFR-03 | every refusal criterion |
| DOM-58 | MVP | FR-17, FR-62, FR-115 | US-10, US-37, US-58 |
| DOM-59 | MVP | FR-129…FR-132 | US-64; SC demo dates and reset |
| DOM-60 | Technical | — | n/a — design (module boundaries) |
| DOM-61 | MVP | FR-51, FR-55 | US-32 |
| DOM-62 | MVP | FR-01, FR-03 | US-01, US-03 |
| DOM-63 | MVP; Stretch 2 (approval exception) | FR-02, FR-06, FR-107, FR-133; FR-140 | US-01, US-04, US-53, US-65; US-66 |
| DOM-64 | Technical | NFR-11 | n/a — design (access checks; covered by AC-01.5, AC-04.2) |
| DOM-65 | Technical | FR-05 | US-02 |
| DOM-66 | Technical | FR-04, NFR-11 | US-01 |
| DOM-67 | MVP | FR-56, FR-58, FR-60 | US-34, US-36 |
| DOM-68 | MVP; Stretch 2 (Authorised committed) | FR-52, FR-53, FR-71; FR-141 | US-32, US-33; US-67 |
| DOM-69 | MVP; Stretch 2 | FR-70; FR-139…FR-141 | US-29, US-38; US-66, US-67 |
| DOM-70 | MVP; Stretch 2 (awaiting approval shown) | FR-63…FR-65, FR-127; FR-141 | US-38, US-39, US-63; US-67 |
| DOM-71 | MVP; Stretch 2 (Rejected, cancel Authorised) | FR-65…FR-67; FR-140, FR-141 | US-39, US-40, US-52; US-66, US-67 |
| DOM-72 | MVP | FR-64, FR-66 | US-38, US-40 |
| DOM-73 | MVP; Stretch 2 (awaiting/Authorised block) | FR-28, FR-33, FR-69; FR-141 | US-19, US-20; US-67 |
| DOM-74 | MVP | FR-68 | US-41 |
| DOM-75 | MVP | FR-87, FR-94, FR-116 | US-49, US-51; SC all-or-nothing |
| DOM-76 | MVP | FR-86, FR-89, FR-92 | US-49, US-50 |
| DOM-77 | MVP | FR-88…FR-91 | US-49, US-50 |
| DOM-78 | MVP | FR-93, FR-116 | US-51; SC all-or-nothing |
| DOM-79 | Stretch 3 | FR-142, FR-143 | US-68 |
| DOM-80 | MVP | FR-53 | US-33 |
| DOM-81 | MVP | FR-27, FR-100 | US-18, US-52 |
| DOM-82 | MVP | FR-56 | US-34, US-35 |
| DOM-83 | MVP | FR-33 | US-20, US-21 |
| DOM-84 | MVP | FR-54 | US-33 |
| DOM-85 | MVP | FR-22, FR-35, FR-52 | US-24, US-32 |
| DOM-86 | MVP | FR-104 | US-54 |
| DOM-87 | MVP | FR-57 | US-34, US-35 |
| DOM-88 | MVP | FR-57, FR-67 | US-34, US-39, US-40 |
| DOM-89 | MVP | FR-59 | US-36, US-21 |
| DOM-90 | MVP | FR-53, FR-55 | US-33, US-34 |
| DOM-91 | MVP | FR-35, FR-67 | US-24, US-39, US-40 |
| DOM-92 | MVP | FR-58, FR-63, FR-90 | US-34, US-38, US-49, US-50 |
| DOM-93 | Stretch 1 | FR-133 | US-65 |
| DOM-94 | Stretch 1 | FR-134 | US-65 |
| DOM-95 | Stretch 1 | FR-135 | US-65 |
| DOM-96 | Stretch 1 | FR-136 | US-65 |
| DOM-97 | Stretch 1 | FR-137 | US-65 |
| DOM-98 | Stretch 1 | FR-138 | US-65 |
| DOM-99 | MVP | FR-117, FR-124 | US-59, US-64 |
| DOM-100 | MVP | FR-119, FR-120 | US-60, US-61 |
| DOM-101 | MVP | FR-95, FR-122, FR-123 | US-52, US-62 |
| DOM-102 | Stretch 4 | FR-144, FR-145 | US-69 |
| DOM-103 | MVP (value); Stretch 1 (tile) | FR-125; FR-136 | SC business defaults (VN-03); US-65 |
| DOM-104 | Gap | — | out of scope |
| DOM-105 | Gap (H42 rule: MVP) | FR-30 | US-21 (rest out of scope) |
| DOM-106 | MVP; Stretch 2 (approval kept on take over) | FR-42, FR-43, FR-70; FR-141 | US-29; US-67 |
| DOM-107 | MVP | FR-10, FR-11 | US-11, US-12 |

### Functional requirements to stories or constraints

Every FR is covered by at least one story or system constraint.

| FR | Covered by |
|---|---|
| FR-01, FR-02, FR-04 | US-01 |
| FR-03 | US-03 |
| FR-05 | US-02 |
| FR-06 | US-04 |
| FR-07 | US-05 |
| FR-08, FR-14, FR-15 | US-06 (FR-14 also US-14) |
| FR-09 | US-07 |
| FR-10 | US-11 |
| FR-11 | US-12 |
| FR-12, FR-13 | US-08 |
| FR-16 | US-09 |
| FR-17 | US-10 |
| FR-18, FR-19 | US-13 |
| FR-20 | US-14 |
| FR-21 | US-15 |
| FR-22 | US-11, US-13 |
| FR-23, FR-24 | US-16 |
| FR-25, FR-26 | US-17 |
| FR-27 | US-18 |
| FR-28 | US-19 |
| FR-29 | US-20 |
| FR-30 | US-21 |
| FR-31, FR-32 | US-22 |
| FR-33 | US-20, US-21, US-22, US-23; SC one assignee |
| FR-34 | US-17; SC no automatic closure |
| FR-35, FR-36 | US-24 |
| FR-37 | US-25 |
| FR-38 | US-17, US-26 |
| FR-39 | US-27 |
| FR-40 | US-16, US-23, US-28; SC one assignee |
| FR-41, FR-44 | US-28 |
| FR-42, FR-43 | US-29 |
| FR-45 | US-30 |
| FR-46, FR-47 | US-31 |
| FR-48 | US-64 |
| FR-49, FR-50, FR-51, FR-52, FR-55 | US-32 |
| FR-53, FR-54 | US-33 |
| FR-56 | US-34, US-35 |
| FR-57 | US-34, US-35 |
| FR-58 | US-34 |
| FR-59, FR-60 | US-36 |
| FR-61 | US-37; SC simultaneous requests |
| FR-62 | US-37 |
| FR-63, FR-64 | US-38 |
| FR-65 | US-39 |
| FR-66 | US-40 |
| FR-67 | US-39, US-40 |
| FR-68 | US-41 |
| FR-69 | US-20 |
| FR-70 | US-29, US-38 |
| FR-71 | US-33 |
| FR-72 | US-42 |
| FR-73, FR-74, FR-76 | US-43 |
| FR-75 | US-44 |
| FR-77, FR-78 | US-45 |
| FR-79, FR-80, FR-83 | US-46 |
| FR-81 | US-47 |
| FR-82 | US-46, US-47 |
| FR-84, FR-85 | US-48 |
| FR-86, FR-90, FR-91 | US-49, US-50 |
| FR-87, FR-88, FR-89, FR-92, FR-94 | US-49 |
| FR-93 | US-51 |
| FR-95, FR-96, FR-97, FR-98, FR-100, FR-101, FR-102 | US-52 |
| FR-99 | US-31 |
| FR-103, FR-107 | US-53 (FR-107 also US-01) |
| FR-104 | US-54 |
| FR-105, FR-106 | US-55 |
| FR-108, FR-109, FR-110, FR-111 | US-56 |
| FR-112 | US-56; SC personal data |
| FR-113, FR-114 | US-57 |
| FR-115 | US-58 |
| FR-116 | US-21, US-38, US-51; SC all-or-nothing |
| FR-117, FR-118 | US-59 |
| FR-119 | US-60 |
| FR-120 | US-61 |
| FR-121 | US-54, US-59 |
| FR-122, FR-123 | US-62 |
| FR-124 | US-64 |
| FR-125 | SC business defaults (VN-01…VN-03) |
| FR-126, FR-127 | US-63 |
| FR-128 | US-56; SC personal data |
| FR-129, FR-130, FR-132 | US-64 (FR-130 also SC demo dates and reset) |
| FR-131 | SC demo dates and reset (VN-05) |
| FR-133…FR-138 | US-65 |
| FR-139, FR-140 | US-66 |
| FR-141 | US-67 |
| FR-142, FR-143 | US-68 |
| FR-144, FR-145 | US-69 |

### Story renumbering (revision 2)

| New | Old | New | Old | New | Old |
|---|---|---|---|---|---|
| US-01…US-16 | US-01…US-16 (unchanged) | US-17 | US-17 + US-18 (+ AC-26.1) | US-18 | US-19 |
| US-19 | US-20 | US-20 | US-21 | US-21 | US-22 (+ AC-75.1) |
| US-22 | US-23 + US-24 | US-23 | US-25 | US-24 | US-27 |
| US-25 | US-28 | US-26 | US-29 | US-27 | US-30 |
| US-28 | US-31 | US-29 | US-32 + US-33 | US-30 | US-34 |
| US-31 | US-35 | US-32 | US-36 + US-37 | US-33 | US-38 |
| US-34 | US-39 | US-35 | US-40 | US-36 | US-41 + US-42 |
| US-37 | US-43 + US-44 | US-38 | US-45 (+ AC-75.2) | US-39 | US-46 |
| US-40 | US-47 | US-41 | US-48 | US-42 | US-49 |
| US-43 | US-50 | US-44 | US-51 | US-45 | US-52 |
| US-46 | US-53 | US-47 | US-54 | US-48 | US-55 |
| US-49 | US-56 + US-57 + US-58 + US-60 | US-50 | US-59 | US-51 | US-61 |
| US-52 | US-62…US-67 | US-53 | US-68 | US-54 | US-69 |
| US-55 | US-70 | US-56 | US-71 + US-72 | US-57 | US-73 |
| US-58 | US-74 | US-59 | US-76 | US-60 | US-77 |
| US-61 | US-78 | US-62 | US-79 | US-63 | US-81 |
| US-64 | US-82 | US-65 | US-84…US-89 | US-66 | US-90 |
| US-67 | US-91 | US-68 | US-92 | US-69 | US-93 |
| SC no automatic closure | US-26 | SC all-or-nothing | US-75 | VN-01…VN-03 | US-80 |
| VN-04, VN-05 | US-83 | | | | |

---

## Open Questions

None. Every question raised while writing this SRS has been answered by the SME or decided by the product owner; see Resolved questions.

### Resolved questions

| ID | Question | Resolution | Decided by | Now in |
|---|---|---|---|---|
| OQ-01 | Does approval always need a reason (DOM-81 "a reason is always required")? | No. The sentence means reserve changes (DOM-05). Approval needs a reason only as the coverage-override reason. | SME | FR-27, FR-39, AC-18.1, AC-27.2 |
| OQ-02 | Does flag (i) show on closed claims, and how is a Failed payment that will not be retried resolved? | Open claims only. Closing resolves it (only `Requested` blocks close). A new payment requested through "Retry" on the Failed payment is linked and clears the flag; an unlinked payment does not. | SME | FR-65, FR-102, AC-39.4, AC-39.5, AC-52.21, AC-52.23, EC-51 |
| OQ-04 | Where do claims with no follow-up date sort? | After dated claims, within the flagged and within the unflagged group; ties broken by oldest reported first; "Unassigned (Lodged)" sorted oldest reported first. | SME | FR-09, FR-13, AC-07.3, AC-08.4, AC-08.5 |
| OQ-05 | Is claim-number search exact and case-sensitive? | Exact match on the whole number, ignoring letter case and surrounding spaces; partial search is Later. | SME | FR-11, AC-12.3, AC-12.4, EC-44, EC-52 |
| OQ-06 | What length may a file note be? | 1–4000 characters, as messages. | SME | FR-84, AC-48.4, EC-31, VN-01 |
| OQ-07 | Where does the Claims Manager land after sign-in, and may adjusters see the dashboard? | The Manager's starting page is "All open claims", also once the dashboard exists. The dashboard is for the Manager only. | Product owner (landing); SME (adjusters excluded) | FR-107, FR-133, AC-01.2, AC-65.3 |
| OQ-08 | Is the Stretch 4 surveyor advisory a flag, and does it show on closed claims? | An advisory, not one of the seven flags: no effect on sorting, counts, summary or dashboard. Shown on open IN motor claims only. | SME | FR-144, AC-69.6 |
| OQ-09 | Should the claim summary show the policyholder? | Yes, with the policy, as a separate role from the claimant (R18). Lists still show only the claimant name. | SME (DOM-55 amended) | FR-14, FR-18, FR-45, AC-06.4, AC-13.1, AC-14.2, AC-30.1 |
| OQ-10 | What is "close to using up its reserve"? | Indemnity available to pay above zero and at most 10% of the Indemnity reserve. Zero means used up, not close. | SME | FR-129, AC-64.1 |
| A6 | Does a closed claim keep its last assignee? | Yes. DOM-37 needs it: a closed claim with a reply owed appears in its last assignee's "My open claims". | SME | FR-08, FR-33, AC-06.2, AC-20.2 |
| OQ-03 | Stretch 2: what are the large-payment thresholds per currency, what is checked, and may the Manager reject? | Approval is needed when either the payment's net amount or the claim's paid plus committed total (Requested and Authorised, including this payment) is at or above the market threshold: GBP 5,000; EUR 6,000; INR 5,00,000; AUD 10,000; USD 7,500 (illustrative, adjustable per market). The Manager approves or rejects; rejecting needs a reason of 10–1000 characters; the requester never approves. `Rejected` is final. `Authorised` counts as committed and in the reserve floor, blocks close and back-to-assessment, can be sent, fail or be cancelled by the assignee. Approval survives take over and does not expire; sending re-checks available to pay; history records approver, time, threshold in force and amount. Includes the SME's C9 points. | Product owner (H44); SME (C9) | FR-139, FR-140, FR-141, US-66, US-67, AC-66.1…AC-66.12, AC-67.1…AC-67.10, EC-54…EC-59 |
| OQ-11 | What are the performance targets and supported browsers? | The solution architect's targets in [SDN] §6 were accepted: reads, search, summary, commands, stress (report only), click feedback, navigation, action-to-updated-view, first load, upload, download and cold start; current and previous Chrome and Edge, Firefox best effort, no Safari or mobile; 1280×720 at 100% zoom, reflow at 400%. | Product owner (H45) | NFR-12, NFR-12a…NFR-12l, NFR-18 |
| A7 | Is the business "today" the labelled UTC calendar date? | Yes. DOM-101 needs one date for all markets; UTC is the technical choice and the label must say so. | SME | FR-123, NFR-13, AC-62.2, AC-62.3 |
