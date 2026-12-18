# ProtectYou Claims Workbench: Domain Rules

## 0. Purpose

This is the binding list of **insurance business rules** for the Claims Workbench. It says what the business does, which words we use, and which rules the workbench must follow. Every line should make sense to a claims professional or a business stakeholder.

- Every rule is written in its current, final form.
- How the rules are built is not covered here. That lives in `00-system-design-notes.md`, which must follow this document if the two disagree.
- **Status:** All questions answered (H1–H51). SME verdict: ready for Phase 1 requirements.
- **Source:** the customer brief (5 pages, all read), supplied by the hiring panel.

### How to read this document

| Item | Meaning |
|---|---|
| `DOM-nn` | A business rule (DOM-01…DOM-107). IDs are stable and never renumbered. |
| `Hnn` | A product owner decision (H1–H52). Business decisions are listed in §9; technical ones (such as H52, no hard-coded user-displayed text) are in 00-system-design-notes.md §2. |
| `Bnn` | A statement in the brief (B1–B25), quoted in Appendix A. |
| `Snn` / `Rnn` | A known gap (§6) / a business risk (§7). |
| **[BRIEF]** | Stated in the brief. |
| **[SME]** | Recommendation of the insurance subject-matter expert, accepted unless §9 says otherwise. Untagged rules are [SME]. |
| **[FACT]** | Verified (for example from the ISO 4217 currency standard). |
| **[UNVERIFIED]** | Plausible but not checked. Confirm before relying on it. Never present it as compliance. |
| "Based on <source>, simplified for demo" | Researched from the named source (often secondary), then simplified. Not legal advice and not a compliance claim. |
| Scope **MVP** | Committed scope. |
| Scope **Stretch n** | Delivered only after the MVP, in this order: 1 Manager dashboard; 2 Manager approval of large payments; 3 manual claimant email; 4 India motor surveyor flag. |
| Scope **README next** | Not delivered; named as "what we would do next". |
| Scope **Later** / **Gap** | Not delivered; listed as a known gap. |
| "Business default" | A value the business sets per market (§5). It is an SME default, not a regulatory value. |

### Revision table

| Revision | Date | Review applied | What it changed | Full review text (commit) |
|---|---|---|---|---|
| 1 | 2026-12-14 | SME first draft | DOM-01…52, gaps, questions, risks | Phase 0 |
| 2 | 2026-12-14 | SME self-review and line-by-line check against the brief | Fixed two meanings of "reserve", contradictory close rules, the `Approved` dead end, payment-retry ordering, seven opinions mis-tagged as brief facts; added B17–B25, DOM-53…60 (E1–E50) | Phase 0 (review file since merged here) |
| 2.1 | 2026-12-14 | SME review of the human's answers H1–H21 | Pick-up and reopen exemptions, mistaken-payment default, demo dates relative to today, cancellation date for cover, reserve entered as new total, ISO-code display; H22–H23, field-level defaults (E51–E83) | Phase 0 (review file since merged here) |
| 3 | 2026-12-15 | SME review of the scope change | Named users and roles, simulated payments, notifications, cost types, automatic excess, dashboard, India; DOM-62…105, H24–H31 (E84–E131) | Phase 0 (review file since merged here) |
| 4 | 2026-12-15 | Rewrite for readability; business rules only; technical content moved to 00-system-design-notes.md | — | (this commit) |
| 5 | 2026-12-15 | SME workflow completeness review | W1–W18 fixes; decisions H32–H38 | (this commit) |
| 6 | 2026-12-15 | SME research of unconfirmed assumptions | India surveyor threshold, settlement clock, decline-letter complaints line; H39–H42 | (this commit) |
| 7 | 2026-12-15 | Primary-source check of regulatory items | Confidence labels toned down; India 7-day meanings; IE/AU comparisons | (this commit) |
| 8 | 2026-12-15 | SME check of the requirements | Reserve floor includes waiting payments; flag (g)/(i) clarifications; defaults for search, sort, note length; policyholder on summary | (this commit) |
| 9 | 2026-12-15 | Payment approval research | Stretch 2 rules: both checks, approve/reject, thresholds | (this commit) |
| 10 | 2026-12-15 | Screen design questions | Dashboard period applies only to what happened in the period (H46) | (this commit) |
| 11 | 2026-12-15 | Detailed design questions | Reopen reasons listed with a total; period means the claim's reported date; up to 3 documents per repairer message (H47–H49) | (this commit) |
| 12 | 2026-12-15 | Design review | Re-approving a reopened claim that already has damage paid needs no new reserve (H50) | (this commit) |
| 13 | 2026-12-15 | Design review | Warning when excess is due but not deducted (H51); demo-data wording: excess is either fully used or untouched | (this commit) |

---

## 1. The business in one page

### 1.1 What the client asks for

- ProtectYou is a fictional insurer. It handles **motor** (vehicle) and **property** (home, building) claims in **six markets** (countries). [BRIEF B1, B2]
- Today its adjusters juggle old screens, spreadsheets and email threads. [BRIEF B3]
- It wants one place, the **Claims Workbench**, where an adjuster can manage their caseload, review claim details, update claim status, attach documents and talk to partner repairers. [BRIEF B4]
- It also asks what the business needs to know about **outstanding liability**: how much it still expects to pay. [BRIEF B10]
- The brief names no markets. The product owner chose six (H30). The brief does not say "reserve"; that is the SME's word for the expected cost.

### 1.2 People

| Who | Role |
|---|---|
| **Adjuster** (claims handler) | Main user. Investigates, sets reserves, decides, pays and closes claims. [BRIEF B4] |
| **Claims Manager** | Oversees claims. Read-only: cannot be given claims and cannot move money. One exception, Stretch 2: approves or rejects large payments (DOM-69). Plays the "business stakeholder" in the walkthrough. [BRIEF B14] |
| **Claimant** | The person making the claim, usually the policyholder. Receives letters (simulated emails). Kept as a separate role from the policyholder even when they are the same person. |
| **Partner repairer** | An approved garage (motor) or contractor (property) that repairs the damage. Talks to the adjuster through a message thread. [BRIEF B4] |
| **Vendor / surveyor** | A supplier paid for claim-handling work: surveyor, assessor or legal. |

### 1.3 The adjuster's working day

1. **Triage:** open the "Unassigned" list and **pick up** a new claim. It becomes theirs and moves to `InAssessment`.
2. **Chase overdue follow-ups** shown by the needs-attention flags.
3. **Answer repairers** who are waiting for a reply.
4. **Set or adjust the reserve** (expected cost), separately for Indemnity and Expense.
5. **Decide:** approve the claim, or close it as declined.
6. **Request a payment:** enter the gross invoice amount; the excess is taken off automatically.
7. **Send the payment** on the (simulated) transfer page.
8. **Close** the claim, usually as `Settled`.

The Claims Manager watches the whole book read-only.

---

## 2. Glossary

| Term | Meaning | Example |
|---|---|---|
| **Claim** | A request for payment under a policy for one loss event. [BRIEF B8] | `UK-MOT-000123` |
| **Loss event / incident** | What happened, when and where. Recorded on the claim. | Rear-end collision, 3 Dec 2026, Leeds |
| **Date of loss** | The calendar date the event happened. It decides whether the policy covered it. | 3 Dec 2026 |
| **FNOL** (First Notice of Loss) | The first report of the loss to the insurer; the claim's start ("reported date"). | Reported 5 Dec 2026 |
| **Policy** | The insurance contract: number, line, cover period, sum insured, excess. Reference only; never changed here. | Motor policy, 1 Jan–31 Dec 2026 |
| **Line of business** | Motor or Property. | Property |
| **Policyholder** | The person or company that owns the policy. The excess belongs to their contract. Kept as its own role, apart from the claimant, even when they are the same person. | Jane Doe (fictional) |
| **Insured** | The person or property covered; often the policyholder. Not tracked separately (S11). | — |
| **Claimant** | The person making the claim; usually the policyholder. Letters go to the claimant. Kept as its own role, apart from the policyholder, even when they are the same person. [BRIEF B8] | Jane Doe |
| **Risk object** | What was insured: a vehicle (registration, make and model) or a property address. | AB12 CDE, Ford Focus |
| **Adjuster** | Insurer employee who investigates, reserves, decides and settles. | Adjuster A |
| **Assignee** | The one adjuster responsible for a claim. | Adjuster B |
| **Take over** | Another adjuster becomes the assignee of an open claim, with a reason (DOM-106). | Adjuster A takes over while Adjuster B is on leave |
| **Claims Manager** | Internal overseer; read-only. | Manager |
| **Partner repairer** | Approved garage or contractor. | Northside Motors (fictional) |
| **Repair estimate** | The repairer's quoted cost of repair. | GBP 2,300.00 |
| **Reserve** | The insurer's current best estimate of the claim's **total** cost, including what is already paid. Held separately for Indemnity and Expense. Net of excess. | Indemnity reserve GBP 3,000.00 |
| **Indemnity** | The cost of the loss itself, paid to the claimant or a repairer. | Repair invoice |
| **Expense** | The cost of handling the claim: surveyor, assessor, legal or other vendor fees. | Surveyor fee |
| **Surveyor / assessor** | Independent expert who inspects the damage and reports on cause and cost. Paid as Expense. | — |
| **Vendor** | A supplier paid for claim-handling services. | A surveying firm |
| **Payment** | Money paid out on the claim, of one cost type, to a claimant, repairer or vendor. Counts as paid only once **Confirmed**. | GBP 1,000.00 to repairer |
| **Paid** | Total of **Confirmed** payments, net of excess. | — |
| **Outstanding** | Reserve not yet paid: what the insurer still expects to pay. | Reserve 3,000 − paid 1,800 = 1,200 |
| **Available to pay** | Outstanding minus payments still waiting to be sent. | — |
| **Incurred** | Paid plus outstanding. With no recoveries this equals the reserve. | — |
| **Exposure** | Outstanding added up across open claims, always per currency. | AUD 84,000.00 |
| **Excess** (UK) / **Deductible** (US) | The part of each loss the policyholder bears; taken off the settlement. | GBP 500.00 |
| **Gross / net** | Gross is the invoice amount entered; net is what the insurer pays after excess. | Gross 1,500, net 1,000 |
| **Sum insured / limit** | The most the policy pays. Usually property only. | GBP 250,000.00 |
| **Approved** | Cover and the loss are accepted. Indemnity payments may be made up to the Indemnity reserve. It is not a promise of a specific amount. | — |
| **Settlement** | The agreed final amount that resolves the claim; outcome `Settled`. | — |
| **Settled** | Final payments are confirmed and the claim is complete. A closure outcome. | — |
| **Declined (repudiated)** | The claim is rejected, for example not covered. A closure outcome, with a decline reason and a customer-facing explanation. | Reason `Excluded` |
| **Coverage alert** | A warning that the date of loss falls outside cover. The adjuster still decides. | — |
| **Follow-up date (diary)** | The date by which the adjuster must next act on the claim. | 20 Dec 2026 |
| **Today** | One reference calendar date for the whole business, the same in every market and shown with its label (DOM-101). | 15 Dec 2026 |
| **Notification** | A simulated letter or email to the claimant or payee, produced automatically on a business event. | Payment advice |
| **File note** | An internal note on the claim. | "Called repairer, parts delayed" |
| **Market** | A country where ProtectYou operates. Sets currency and local rules. [BRIEF B2] | IN (India) |
| **Total loss** | Repair costs more than the item is worth, so the insurer pays its value. Later. | — |
| **Subrogation / recovery** | Getting money back from a liable third party after paying. Later. | — |
| **IBNR** | "Incurred but not reported": an actuarial estimate for claims not yet notified. Out of scope. | — |

---

## 3. Scope at a glance

| Capability | Scope |
|---|---|
| Named people: adjusters and one read-only Claims Manager | MVP |
| Claim lifecycle with outcomes and reopen (including a duplicate closed in error) | MVP |
| Take over an open claim from another adjuster, with a reason | MVP |
| Caseload lists, needs-attention flags (seven), claim summary | MVP |
| Closed claims list and search by claim number; assignee column and filter on "All open claims" | MVP |
| Reserves per cost type (Indemnity, Expense), paid, outstanding, available to pay | MVP |
| Simulated payments: request, send, fail, cancel | MVP |
| Automatic excess on Indemnity payments | MVP |
| Six markets, five currencies, Indian number grouping for INR | MVP |
| Documents (evidence), repairer messages, file notes | MVP |
| Automatic claimant and payee letters on three events (excess shown on the Approved letter and on payment advice; the Declined letter names the market's external complaints body) | MVP |
| Other letters (acknowledgement, information request, approval withdrawn, Withdrawn or Duplicate confirmation, reopen notice, failed payment notice) | Gap (S23) |
| Audit trail and claim history | MVP |
| India regulatory settlement days (a business default only) | MVP |
| Manager dashboard | Stretch 1 |
| Manager approval of large payments | Stretch 2 |
| Manual email to the claimant | Stretch 3 |
| India motor surveyor flag | Stretch 4 |
| Void payment, `Sent` payment state, reporting-currency view | README next |
| New claim intake (FNOL), reassignment by a team lead, authority limits, repair authorisation, late-notification flag, sum-insured warning, interim payments, catastrophe events, market-scoped access | Later |
| Tax (GST, VAT) and other India regulatory items | Gap |

---

## 4. Rules by topic

### 4.1 People and authority

Every action belongs to a named person. Adjusters handle claims; the Claims Manager only watches. Each claim past intake has exactly one responsible adjuster.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-62 | Every person using the workbench is individually identified: at least two adjusters and one Claims Manager. Every action is recorded under the person who did it. | Attribution is the basis of the audit trail. | MVP |
| DOM-63 | Two roles. **Adjuster:** handles claims (see §4.3). **Claims Manager:** read-only. Sees "All open claims", claim detail and history, and the dashboard when built. Cannot be assigned a claim, cannot take any action on a claim, cannot move money. The Claims Manager's starting page is "All open claims" (H43). **Stretch 2 exception:** the Claims Manager, and only the Claims Manager, approves or rejects a payment awaiting approval (DOM-69). This is the one action the Manager may take. The Manager still cannot request, send or cancel a payment, and cannot be assigned or take over a claim. | A stakeholder view that cannot move money. The approval step keeps the person who approves apart from the person who requests and sends (segregation of duties). | MVP; Stretch 2 (approval exception) |
| DOM-40 | Nobody can record an action in someone else's name. The person is always the one actually doing it. | Attribution cannot be forged. | MVP |
| DOM-35 | A new (`Lodged`) claim may be unassigned. Every claim past `Lodged` has exactly one assignee, set when an adjuster picks it up. Another adjuster may take over an open claim with a reason (DOM-106). Reassignment by a team lead is Later. A closed claim keeps its last assignee, so a closed claim with a reply owed still appears in that adjuster's "My open claims" (DOM-37). The adjuster's default list is "my open claims". | Single ownership is standard practice. | MVP |
| DOM-106 | **Take over.** Any adjuster may take over an open claim assigned to someone else and becomes the assignee. A reason is required. The change is recorded and the former assignee is shown in the history. The follow-up date, reserves and any payments waiting to be sent stay as they are; the new assignee can now send or cancel those payments. The Claims Manager cannot take over or assign claims. | An absent adjuster must not freeze a claim or a customer's payment. | MVP |
| DOM-48 | Market-scoped access: an adjuster sees only their own market's claims. | Common under cross-border data rules. | Later |

### 4.2 Claim lifecycle

A claim moves through five statuses. A decline is a closing **outcome**, not a status. Any closed claim can be reopened with a reason, including one closed as Duplicate in error.

**What the key words mean.** **Approved:** cover and the loss are accepted; Indemnity payments may be made up to the Indemnity reserve; it is not a promise of a specific amount. **Settled:** final payments are confirmed and the claim is complete.

```mermaid
stateDiagram-v2
    [*] --> Lodged
    Lodged --> InAssessment: Pick up
    InAssessment --> AwaitingInformation: Ask for information
    AwaitingInformation --> InAssessment: Information received
    InAssessment --> Approved: Approve
    Approved --> InAssessment: Back to assessment
    Approved --> Closed: Settled / Declined / Withdrawn / Duplicate
    Lodged --> Closed: Declined / Withdrawn / Duplicate
    InAssessment --> Closed: Declined / Withdrawn / Duplicate
    AwaitingInformation --> Closed: Declined / Withdrawn / Duplicate
    Closed --> InAssessment: Reopen
```

| From → To | Condition |
|---|---|
| Lodged → InAssessment | **Pick up**: the adjuster becomes the assignee at the same moment. |
| InAssessment → AwaitingInformation | Reason and follow-up date required. |
| AwaitingInformation → InAssessment | None. |
| InAssessment → Approved | Indemnity **outstanding** above zero. If a coverage alert is active, a coverage-override reason is required on every approval. |
| Approved → InAssessment | Reason required. Refused while any Indemnity payment is waiting to be sent: send or cancel it first. |
| Approved → Closed, `Settled` | Net Confirmed Indemnity paid above zero. No payment waiting to be sent. Remaining reserve of both cost types released; the confirmation step shows the amount being released per cost type. |
| Approved → Closed, `Declined` / `Withdrawn` / `Duplicate` | Net Confirmed Indemnity paid is zero. No payment waiting. Close reason as below. |
| Lodged / InAssessment / AwaitingInformation → Closed, `Declined` / `Withdrawn` / `Duplicate` | Net Confirmed Indemnity paid is zero (Expense paid does not count). No payment waiting. Close reason as below. Remaining reserve released. If unassigned, the closing adjuster becomes the assignee. |
| Close reason (any non-Settled close) | **Declined** needs one decline reason from the list plus a customer-facing explanation; internal reasoning goes in a file note. **Withdrawn** needs text only. **Duplicate** needs the original claim number plus text. |
| Closed → InAssessment (reopen) | Reason required. Any adjuster, who becomes the assignee. Allowed for every outcome, including `Duplicate`. Reopen count goes up. Each cost type's reserve stays at the amount already paid, so outstanding is zero until the adjuster sets a new total. |
| Anything else | Refused; the adjuster is shown the steps allowed next. |

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-01 | Status changes only along the table above. Nobody can set a status directly. The adjuster always sees which next steps are allowed. | Consistent financial and regulatory reporting. | MVP |
| DOM-02 | Closing records an outcome. **Settled** needs net Confirmed Indemnity paid above zero. **Declined**, **Withdrawn** and **Duplicate** need net Confirmed Indemnity paid of zero; Expense paid does not affect the outcome. Declined needs one decline reason from the list plus a customer-facing explanation: `NotCovered`, `OutsidePolicyPeriod` (only while a coverage alert is active), `Excluded`, `BelowExcess`, `InformationNotProvided` (not on India (IN) claims, H42), `Other`. On an IN claim the adjuster decides on the facts available instead (DOM-105). Leaving `InformationNotProvided` out on IN claims is a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect. Internal reasoning (for example suspected fraud or misrepresentation, under `Other`) goes in a file note, never in the customer explanation. Withdrawn needs text only. Duplicate needs the original claim number plus text. There is no automatic closure, including when the claimant never replies. A claim with a payment waiting to be sent cannot be closed. Closing releases all remaining reserve (one release per cost type that has an amount left), so outstanding is zero. When a cost type has nothing left to release (for example Expense never reserved), no zero-value release is recorded. Closing and the reserve release happen together or not at all. A reopened claim that has Indemnity payments can close only as Settled. | You cannot close a file with liability still booked. A declined claim with indemnity paid is a contradiction. | MVP |
| DOM-03 | On a closed claim, documents, messages and notes can still be added. Status changes (except reopen), reserve changes and payments are refused until it is reopened. A late vendor invoice is filed as a document. To pay it, reopen the claim with the reason "late invoice" and set a new Expense reserve. Reopen reasons are counted in the reopen rate, and the dashboard notes this (DOM-97). | Late invoices arrive after closure; reopening just to file them distorts reopen figures. Paying Expense on a closed claim is not allowed. | MVP |
| DOM-04 | Merged into DOM-39. | — | — |

Reopen details: the previous outcome stays in the history; the excess is not reset (DOM-91); no reopen time limit is set. No regulator rule setting a reopen window was found; real limits come from each country's limitation law and policy terms, which are not guessed. Each cost type's reserve stays at the amount already paid (DOM-85). A claim closed as Duplicate may be reopened by any adjuster with a reason (for example "closed in error"); the duplicate link stays in the history.

Duplicate details: the original claim must exist, be on the same policy, be a different claim, and not itself be closed as Duplicate. Duplicate is allowed from Approved with the same guards (no Indemnity paid). The original claim's history gets an entry: "claim {number} closed as duplicate of this claim".

### 4.3 Who may do what

Only the assignee changes status, reserves, follow-ups and payments. Another adjuster may take over an open claim with a reason, and then becomes the assignee. Anyone may add evidence. The Claims Manager does nothing but read, except approving or rejecting large payments once Stretch 2 is built (DOM-69).

| Action | Assignee | Other adjuster | Claims Manager |
|---|---|---|---|
| Approve or reject a payment awaiting approval (Stretch 2) | No | No | Yes (reason required to reject) |
| Pick up an unassigned `Lodged` claim | — | Yes (becomes assignee) | No |
| Close an unassigned `Lodged` claim (not Settled) | — | Yes (becomes assignee) | No |
| Take over an open claim assigned to someone else | — | Yes (reason required; becomes assignee) | No |
| Change status, reserve, follow-up date | Yes | No (take over first) | No |
| Request, send or cancel a payment | Yes | No (take over first) | No |
| Reopen a closed claim | Yes | Yes (becomes assignee) | No |
| Add a note, message or document | Yes | Yes | No |
| View any claim | Yes | Yes | Yes |

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-52 | On an assigned claim only the assignee may change status, reserve, follow-up date or payments. On an unassigned `Lodged` claim any adjuster may pick it up or close it (not as Settled) and becomes the assignee. Any adjuster may reopen a closed claim and becomes the assignee. Any adjuster may take over an open claim assigned to someone else, with a reason, and becomes the assignee (DOM-106). Reopen and take over are the only handovers in the MVP, and both are recorded with the former assignee. Anyone may add notes, messages and documents. The Claims Manager takes no actions, except approving or rejecting a payment awaiting approval (Stretch 2, DOM-69). Each person sees only the actions open to them. | Ownership and control over money. | MVP |

### 4.4 Policy and cover

The policy is reference information. Cover is decided on calendar dates. A loss outside cover is flagged, never silently rejected.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-19 | The policy is reference only and never changed here: number, line, market, currency, inception and expiry dates, optional cancellation date, excess, sum insured. | Policy administration is a separate system. | MVP |
| DOM-18 | The date of loss and policy dates are calendar dates. Cover is inclusive: inception ≤ date of loss ≤ expiry, and before any cancellation date. | Cover follows the calendar date in the policy wording. A loss on the expiry date is covered; the day after is not. | MVP |
| DOM-20 | Date of loss ≤ reported date ≤ today. The date of loss is never in the future. | Basic validity. Every demo claim follows it. | MVP |
| DOM-21 | The claim line matches the policy line (a motor claim on a motor policy). | Basic cover integrity. Every demo claim follows it. | MVP |
| DOM-22 | A date of loss outside the policy period, or on or after the cancellation date, raises a **coverage alert**. It does not block the claim. The adjuster decides; approving needs an override reason, declining as `OutsidePolicyPeriod` needs none. `OutsidePolicyPeriod` can be chosen only while a coverage alert is active. The alert shows in the caseload and on the claim. | Every notification must be registered, even uncovered ones. Silent rejection is a conduct risk. | MVP |
| DOM-23 | The policy excess and remaining excess are shown. The optional sum insured (usually property) is shown; a warning when incurred exceeds it is Later. | Adjusters need these limits to settle. | MVP (excess); Later (warning) |
| DOM-24 | Late-notification flag when the gap between loss and report passes a market threshold. | A common fraud and prejudice indicator. Threshold unknown. | Later |
| DOM-54 | Each claim shows the risk object from the policy: a vehicle (registration, make and model) for motor, or the address for property. | An adjuster can't work a claim without knowing what was damaged. | MVP |

### 4.5 Reserves

The reserve is the expected total cost. It is kept as a history of changes, each with a reason. The adjuster enters the new total; the change is worked out for them.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-05 | Reserves are a history of **movements** per cost type: `Initial`, `Adjustment` (up or down) and `Release`. Each records the change, the resulting total and a reason. Nothing is overwritten. The adjuster enters the **new total** for a cost type; the difference becomes the movement, so entering the same total twice changes nothing. Every demo claim past `Lodged` has an `Initial` Indemnity movement, except the one that shows the "no reserve set" flag (DOM-59). | Reserve history is needed for actuarial and solvency reporting and to spot reserve creep. | MVP |
| DOM-06 | Per cost type: **Outstanding = Reserve − Confirmed paid** (net of excess). **Incurred = Confirmed paid + Outstanding.** The claim total is the sum of both cost types. These figures are always worked out, never typed in. | Standard claims accounting. | MVP |
| DOM-08 | Reserve and outstanding never go below zero. The reserve of each cost type cannot be set below net Confirmed paid plus net payments still waiting to be sent (Requested, and Authorised if Stretch 2 is built) on that cost type. This is the reserve floor. | Accounting integrity. Cutting the reserve under a waiting payment would let that payment overpay the reserve once sent (DOM-07, DOM-68, R2). | MVP |
| DOM-61 | Reserves can change in InAssessment, AwaitingInformation and Approved, by the assignee only, per cost type. Release happens only by closing. Reserves are net of excess. | Keeps the ledger in step with the lifecycle. | MVP |
| DOM-81 | To approve, Indemnity **outstanding** must be above zero (on a first approval this is the same as the reserve). Exception (H50): a reopened claim that already has Indemnity paid above zero (net, Confirmed) may be approved again with nothing left outstanding, so a late Expense invoice can be paid and the claim closed as Settled without inventing an Indemnity reserve; a reserve change stays optional. Expense reserve may be zero. Each reserve must be at least its own reserve floor (DOM-08). A reason is always required for a reserve change (DOM-05); approval itself needs a reason only as the coverage override (DOM-22). | Approving with nothing left to pay makes no sense. | MVP |
| DOM-13 | Reserve changes above an adjuster's authority limit need a supervisor's approval. | Standard delegated authority. A minimal form, Manager approval of large payments, is Stretch 2 (DOM-69); it covers payments only, not reserve changes. | Later |

### 4.6 Cost types

Every reserve and payment is either **Indemnity** (the loss) or **Expense** (handling costs). They are kept apart so an overrun in one cannot hide in the other.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-12 | Each reserve movement and payment is Indemnity or Expense. Reserve, paid, outstanding and incurred are shown per cost type, plus a total. | Expenses are reported separately. | MVP |
| DOM-80 | The total of both cost types is valid because a claim has one currency. | Standard reserving; makes summaries meaningful. | MVP |
| DOM-82 | **Indemnity** is paid only on an `Approved` claim, to the claimant or a partner repairer in the claim's market. **Expense** can be paid in InAssessment, AwaitingInformation or Approved, to a vendor (surveyor, assessor, legal) in the claim's market. An optional expense label (`Surveyor`, `Legal`, `Other`) describes the payment; it is not a separate reserve. | A surveyor is paid before any decision, even on claims later declined. | MVP |
| DOM-83 | Closing outcomes look at Indemnity only. Expense paid never stops a decline. Closing releases the remaining reserve of **both** cost types. | A declined claim can still carry a surveyor fee. | MVP |
| DOM-84 | Overpayment, below-zero and available-to-pay checks run per cost type. Reserve never moves between cost types by itself; each change is its own entry. | Stops an indemnity overrun hiding under an expense reserve. | MVP |
| DOM-85 | On reopen the reserve of each cost type stays at the amount already paid, so outstanding is zero until the adjuster sets a new total. The new total cannot be below the reserve floor (DOM-08). Closed claims show final paid per cost type. | Outstanding never goes below zero (DOM-08) and the reserve history stays true. | MVP |
| DOM-86 | Exposure summaries show outstanding per currency, then market, line and cost type, with Indemnity and Expense in separate columns and a total per currency. Incurred follows the same split. IBNR is excluded. | Expense reserves are stated, not hidden. | MVP |

Recoveries and subrogation are Later.

### 4.7 Payments

Payments are simulated: no real money moves. A payment is requested, then sent (Confirmed) or rejected by the bank (Failed), or cancelled before sending. Only Confirmed money counts as paid. Once Stretch 2 is built, a payment that reaches the approval threshold must first be approved by the Claims Manager (DOM-69).

```mermaid
stateDiagram-v2
    [*] --> Requested: Request (assignee)
    Requested --> Confirmed: Send (below threshold)
    Requested --> Failed: Bank rejection (simulated)
    Requested --> Cancelled: Cancel with reason
    Requested --> Authorised: Stretch 2 - Approve (Claims Manager)
    Requested --> Rejected: Stretch 2 - Reject with reason (Claims Manager)
    Authorised --> Confirmed: Stretch 2 - Send (assignee)
    Authorised --> Failed: Stretch 2 - Bank rejection (simulated)
    Authorised --> Cancelled: Stretch 2 - Cancel with reason (assignee)
    Confirmed --> [*]
    Failed --> [*]
    Cancelled --> [*]
    Rejected --> [*]
    note right of Authorised: Stretch 2 only. Authorised and Rejected exist only once Manager approval is built.
```

| From → To | Who | Condition | Scope |
|---|---|---|---|
| (new) → Requested | Assignee | DOM-67. With Stretch 2, the payment is marked "Awaiting approval" if it reaches the threshold (DOM-69). | MVP |
| Requested → Confirmed | Assignee | Send. Only when no approval is needed (below threshold, or Stretch 2 not built). Re-checks available to pay. | MVP |
| Requested → Failed | Assignee | Simulated bank rejection. Only when no approval is needed. | MVP |
| Requested → Cancelled | Assignee | Reason required. Also allowed while awaiting approval. | MVP |
| Requested → Authorised | Claims Manager | Approve. Only for a payment awaiting approval. | **Stretch 2** |
| Requested → Rejected | Claims Manager | Reject. Reason required (10–1000 characters). Final; frees the committed amount and any excess it took. | **Stretch 2** |
| Authorised → Confirmed | Assignee | Send. Re-checks available to pay; approval never overrides DOM-67. | **Stretch 2** |
| Authorised → Failed | Assignee | Simulated bank rejection. | **Stretch 2** |
| Authorised → Cancelled | Assignee | Reason required. Final; frees the amount and any excess it took. | **Stretch 2** |
| Confirmed, Failed, Cancelled, Rejected → anything | — | Refused. These states are final. | MVP; Stretch 2 (Rejected) |

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-67 | **Request:** the assignee requests a payment (Indemnity only on an Approved claim; Expense per DOM-82). It starts as `Requested`. The amount entered is **gross**; the check is on **net**: net above zero and no more than available to pay for that cost type. A confirmation step shows gross, excess and net before saving. If the request is refused as above available to pay, the message shows gross, excess and net together with available to pay, so the adjuster sees that the net amount is what was checked. | Stops two requests committing the same money. | MVP |
| DOM-68 | **Available to pay = Outstanding − payments still Requested** (and, with Stretch 2, Authorised). Only Confirmed payments reduce outstanding. A Requested or Authorised amount is "committed but not paid". A Rejected payment (Stretch 2) frees its amount at once. | Two requests can never together exceed the reserve. Paid means money actually moved. | MVP |
| DOM-07 | A payment's net amount can never exceed available to pay for its cost type. To pay more, the adjuster first raises the reserve, with a reason. | Paying over the reserve hides under-reserving. | MVP |
| DOM-09 | Indemnity payments only on an `Approved` claim. Expense per DOM-82. Interim or emergency indemnity before a decision is Later. | Paying before a cover decision is a leakage risk. | MVP (strict); Later (interim) |
| DOM-10 | A payment records cost type, payee type (Claimant, Repairer, Vendor), payee, gross, excess applied, net, currency, requested date and time, confirmed date and time, and a reference. Payments are never edited or deleted; each change of state is added to its history. | Financial ledgers are permanent. | MVP |
| DOM-11 | The same payment instruction submitted twice results in **one** payment, never two. Sending or cancelling the same payment twice has the effect of doing it once. A repeated instruction is never mistaken for a colleague's conflicting change. | A double payment is the most expensive failure. | MVP |
| DOM-69 | **MVP:** the assignee who requests a payment also sends it; after a take over (DOM-106) the new assignee sends or cancels it. No second approver and no authority limit. The Claims Manager cannot pay. **Stretch 2, Manager approval of large payments (H44):** (1) **When approval is needed.** A payment needs Claims Manager approval if **either** its net amount **or** the claim's paid plus committed total for all cost types (Confirmed, plus payments Requested or Authorised, including this payment) reaches the market's threshold (at or above). Below the threshold nothing changes: no approval step, and the payment can be sent at once. (2) **Thresholds**, one per currency, illustrative demo values that the business may change per market (§5): GBP 5,000; EUR 6,000; INR 5,00,000; AUD 10,000; USD 7,500. (3) **Who decides.** Only the Claims Manager may approve or reject. Rejecting needs a reason (10–1000 characters, like other reasons). The Manager still cannot request, send or cancel a payment, and cannot be assigned a claim (DOM-63). The person who requested a payment can never approve it; since only the Manager approves and the Manager cannot request, this always holds. (4) **Lifecycle** (§4.7 table): `Requested → Authorised → Confirmed` or `Failed`; `Requested → Rejected` (final, frees the committed amount and any excess it took; if the adjuster still needs to pay, they request a new payment); `Requested → Cancelled`; `Authorised → Cancelled` (assignee, reason required). (5) **What the adjuster sees.** "Awaiting approval": Send is not available. "Approved": Send is available. "Rejected": with the Manager's name, the date and the reason. (6) **Interactions.** Authorised counts as committed in available to pay (DOM-68); Rejected frees it. A payment awaiting approval or authorised blocks close and back to assessment (DOM-73) with the same message, "A payment is waiting. Send or cancel it first."; for a payment awaiting approval, the assignee cancels it. On take over (DOM-106) a payment awaiting approval, or an approved one, stays with the claim, and the approval stays valid; the new assignee sends or cancels it. Reopening does not revive an old Rejected, Failed or Cancelled payment; it stays as history. Sending re-checks available to pay: if the reserve was lowered after approval, the send is refused; approval never overrides DOM-67. Approvals do not expire in the demo. (7) **History.** Each approval and rejection records the approver, the time, the threshold in force and the payment amount at the moment of decision, so the decision stays explainable if the threshold later changes. Flags are unchanged by this stretch. | A four-eyes check is the realistic production answer. Checking the claim total as well as the single payment stops a large payment being split into small ones to avoid approval. Rejected is final, like Failed (DOM-71), so there is no edit loop. Real insurers use a multi-tier authority matrix; the demo builds only the lowest tier and names the rest (§6, S7). | MVP; Stretch 2 (approval) |
| DOM-70 | **Transfer page (simulated):** lists the claim's Requested payments (with Stretch 2, also Authorised ones; a payment awaiting approval is shown as "Awaiting approval" with Send not available). "Send payment" gives `Confirmed` with a generated reference (for example `SIM-…`) and a confirmed date and time. A clearly labelled demo control, "Simulate bank rejection", gives `Failed` with reason `SimulatedRejection`. The payee is shown as a fictional masked label (for example `Account ****1234, synthetic`). No bank details are collected. | Shows both outcomes without pretending to hold bank data. | MVP |
| DOM-71 | `Failed` is final and frees the committed amount. A new attempt is a **new** payment, optionally linked to the failed one. The request on a Failed payment offers "Retry", which links the new payment to the failed one; only a linked retry clears flag (i) (DOM-36). `Cancelled` (assignee, reason required, from Requested, or from Authorised once Stretch 2 is built) is final and frees the amount and any excess it took. **Stretch 2:** `Rejected` (Claims Manager, reason required) is final in the same way and frees the amount and any excess it took; a new attempt is a new payment. | A failed transfer is never edited into a success. | MVP |
| DOM-72 | Sending an already Confirmed payment again returns the original result and never makes a second transfer. Same for cancel. (See DOM-11.) | The double-payment risk has two touchpoints: request and send. | MVP |
| DOM-73 | A claim with any Requested payment (with Stretch 2, also one awaiting approval or Authorised) cannot be closed: send or cancel it first. The close release happens only after this check. No payment can be sent on a closed claim. Back to assessment (Approved → InAssessment) is refused while any Indemnity payment is Requested (with Stretch 2, also awaiting approval or Authorised), with the same message: send or cancel it first. A payment awaiting approval is cancelled by the assignee. | Otherwise closing would zero the reserve under a pending payment, and an Indemnity payment on a claim no longer Approved could be neither sent nor reasonably left open. | MVP |
| DOM-74 | The value date of a payment is its confirmed date. Dates cannot be back- or forward-dated. Every payment step is recorded in the claim history. Sanctions screening, KYC and tax withholding are gaps (S5). | Audit and completeness. | MVP |
| DOM-50 | Two payments made at the same moment can never together exceed the reserve. | Prevents a concurrent overpayment. | MVP |

**Mistaken payment.** While `Requested`: cancel it with a reason. Once `Confirmed`: add a file note "payment {ref} recorded in error; finance to recover". Never hide it with a reserve change. A full reversing entry (Void payment) is README next, as is a `Sent` (in flight) state.

Limits until Void payment is built:
- A file note is not a financial correction. The paid amount, the excess taken and the payee's payment advice letter stay as recorded.
- Recovery happens outside the workbench. Paid figures on the caseload and dashboard include the mistaken payment.
- A mistaken **Indemnity** payment forces a Settled close, even if the claim should have been declined, so the outcome mix can be wrong.
- A mistaken **Expense** payment has no effect on the outcome.

### 4.8 Excess

The adjuster enters the gross invoice. The excess is taken off the first Indemnity payment(s) automatically. Reserves stay net of excess.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-87 | Excess applies **once per claim**, to **Indemnity payments only**. Expense payments never carry excess. The amount comes from the policy. | The excess is the policyholder's share of the loss, not of the insurer's handling costs. | MVP |
| DOM-88 | On an Indemnity request: excess applied = the smaller of remaining excess and gross; net = gross − excess applied. Remaining excess = policy excess − excess applied on Requested, Authorised (Stretch 2) or Confirmed payments. So the first payment(s) absorb the excess until it is used up. | Matches the practice of deducting from the first settlement. | MVP |
| DOM-89 | Net must be above zero. A request with a gross amount of zero or less is refused ("The amount must be more than zero") and nothing is recorded; this is a different refusal from the excess one. Otherwise, if gross is no more than remaining excess, the request is refused ("this amount is absorbed by the policy excess") and nothing is recorded. A refused request changes nothing, including remaining excess. A loss below the excess is normally found in assessment from the estimate and closed `Declined (BelowExcess)` without approval, because approval needs Indemnity outstanding above zero. The refused payment after approval is only the safety net: if every invoice stays within the excess, the claim closes `Declined (BelowExcess)`, and the claimant receives an "Approved" letter followed by a "Declined" letter. | No zero-value payments. Instalments of one invoice that are each below the excess cannot be paid until combined (README note). Deciding early avoids two contradictory letters. | MVP |
| DOM-90 | Reserve and outstanding are **net**: Indemnity outstanding = reserve − net Confirmed paid. The overpayment check uses net. | The reserve is the insurer's own expected outlay. | MVP |
| DOM-91 | Excess taken by a payment that is Failed, Cancelled, Rejected (Stretch 2) (or Voided, once built) is given back. Remaining excess is always worked out, never typed in. Reopening does **not** reset the excess: it is per claim, not per episode. If excess comes back while another Indemnity payment already went ahead without it, the excess is not moved onto that payment; the claim shows a warning instead (H51). | A failed transfer must not shrink the policyholder's deduction. | MVP |
| DOM-92 | Each payment shows gross, excess applied, net and currency on the confirmation step, the transfer page and the payment letter (for a repairer, as set out in DOM-77). | Clear to the adjuster, the claimant and the repairer. | MVP |

**Worked example.** Excess GBP 500.00; Indemnity reserve GBP 3,000.00 (net).
- Invoice A, gross GBP 1,500.00 → excess GBP 500.00, net GBP 1,000.00.
- Invoice B, gross GBP 800.00 → excess GBP 0.00, net GBP 800.00.
- Outstanding after both are Confirmed: GBP 1,200.00.

**Edge cases (gaps, S6):** excess that varies by peril or cover (windscreen, theft, young driver, percentage-of-loss property excess), so one excess per policy is kept; India own-damage cover has a compulsory deductible plus an optional voluntary one, and the demo holds one combined excess figure per policy; GST (India) and VAT (UK, IE, FR), where excess is taken from the invoice as entered and tax is a gap (DOM-104); sum-insured cap and under-insurance (average clause).

### 4.9 Money, currencies and markets

A claim has one currency, taken from the policy. Amounts always show their ISO currency code. Different currencies are never added together.

| Market | Code | Currency | Decimals |
|---|---|---|---|
| United Kingdom | UK | GBP | 2 |
| Ireland | IE | EUR | 2 |
| France | FR | EUR | 2 |
| India | IN | INR | 2 (paise) [FACT, ISO 4217] |
| Australia | AU | AUD | 2 |
| United States | US | USD | 2 |

India replaces Singapore (H30). IE and FR share EUR, which shows "two markets, one currency" grouping. The market list is business reference information; adding a market does not change the rules.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-14 | Every amount is exact (no rounding drift) and always carries its ISO currency code, for example `AUD 1,250.00`, never a bare symbol. Dates show unambiguously, for example `14 Dec 2026`, in every market. | Rounding errors in money are unacceptable; symbols are ambiguous. | MVP |
| DOM-15 | A claim's currency comes from its policy and never changes. Every reserve and payment on it uses that currency. | Insurers settle in policy currency; exchange is handled by finance. | MVP |
| DOM-16 | Decimal places follow the currency's ISO 4217 minor unit (0 for JPY, 2 for most, 3 for KWD). All six markets use 2. An amount with too many decimals is refused. | Correct even if a non-2-decimal market is added later. | MVP |
| DOM-17 | Totals across claims are **per currency**, then market, line and cost type. Currencies are never added together, on any screen. No total is shown for mixed currencies. Exposure is outstanding on open claims; IBNR is excluded. | Adding EUR to INR gives a meaningless number. | MVP |
| DOM-99 | India: market `IN`, currency `INR`, claim numbers `IN-MOT-000123` / `IN-PRP-000123`. | Same rules as every market. | MVP |
| DOM-100 | INR amounts use Indian (lakh and crore) grouping, for example `INR 12,50,000.00`; every other currency keeps its usual grouping. The format follows the **currency**, not the person viewing. The ISO code is always shown. When typing an amount, only plain numbers and a decimal point are accepted. | Natural for Indian adjusters; the code prevents misreading `12,50,000` against `1,250,000`. | MVP |
| DOM-101 | Calendar dates (loss, cover) are never shifted by time of day or by where the user sits. Times of day are shown the same way for every market. **"Today"** means one reference calendar date for the whole business, the same in every market and shown with its label; near midnight it can differ from a user's local date (notably India). The 48-hour pick-up deadline counts clock hours, weekends included. Both are business defaults per market. | Prevents an off-by-one cover decision near midnight in India, and gives every follow-up and deadline one meaning. | MVP |
| DOM-102 | **India motor surveyor flag.** On an IN motor claim whose estimated loss before excess is **above INR 50,000** (the Indemnity reserve plus the policy excess), show the advisory "Surveyor required (IN motor)". Advisory only, never a block. In real life the insurer appoints the surveyor; the flag is a demo simplification. Surveyor costs are Expense paid to a vendor. No "surveyor assigned" field. The INR 50,000 figure is as reported (Government reply to Parliament, December 2025, citing the 2024 IRDAI master circular on policyholder protection; primary text not read), simplified for demo (H41). | In India a registered surveyor is expected for motor losses above a set amount. The INR 50,000 figure is as reported (2015 press reports and the December 2025 Government reply to Parliament); the primary text was not read, so it is not called confirmed. The measure is the loss amount, not the net reserve. The 2025-26 surveyor registration reform and the proposed INR 75,000 figure are unconfirmed [UNVERIFIED]. | Stretch 4 |
| DOM-103 | **India settlement timeline.** The business default "regulatory settlement days" is **30**, counted from the final survey report or the last necessary document, whichever is later. Late payment carries interest at about bank rate plus 2% in real life; the demo shows neither interest nor enforcement. Based on secondary summaries of the IRDAI 2017 regulations, simplified for demo. The workbench does not record the survey report or last-document date, so it cannot run the real clock (see DOM-96). | Secondary summaries of the IRDAI 2017 regulations say the insurer settles (or rejects) within 30 days of the final survey report or last necessary document. A "7 days" figure also circulates; it is not used as a settlement deadline here. Its two meanings are set out in the README notes (§6). | MVP (value only); dashboard tile Stretch 1; enforcement Later |
| DOM-104 | **GST on repair invoices.** No tax is calculated or split. The payment amount is the invoice as entered. Reserves and payments carry no tax amount. Repair labour carries 18% GST. Most motor parts moved to 18% from 22 September 2025, per press sources. No rate is used anywhere. Input-tax credit and policyholder-versus-insurer tax are real accounting questions for production. | Don't calculate tax in the demo. | Gap |
| DOM-105 | **Other India items, acknowledged only:** clear written reasons for a rejection, as summarised by secondary sources of the IRDAI 2017 regulations (the Declined letter, DOM-76(b), gives them). Complaints go to the Insurance Ombudsman, named on the decline letter (H39). The decline reason `InformationNotProvided` is not offered on IN claims; the adjuster decides on the facts available. This is a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect (H42). Personal data falls under the DPDP Act 2023 and Rules 2025 (in force in phases to about May 2027). There is no blanket localisation; cross-border transfer is allowed unless the government restricts it. Sector rules were not checked. Third-party motor liability (compulsory in India) is out of scope (S11), so Indian demo claims are **own-damage** only. | Honest scoping. | Gap (H42 rule: MVP) |

**Sources (researched 2026-12-15).** Mostly secondary sources and some regulator statements; not legal advice and not a compliance claim.
- IRDAI document: https://irdai.gov.in/document-detail?documentId=397348
- Regulations 2017 summary: https://taxguru.in/corporate-law/irda-protection-of-policyholders-interests-regulations-2017.html
- Section 64UM text: https://www.advocatekhoj.com/library/bareacts/insurance/64um.php
- Surveyor threshold 2015: https://business-standard.com/article/finance/motor-claims-only-above-rs-50-000-to-attract-services-of-insurance-surveyors-and-loss-assessors-irdai-115040701268_1.html
- Government statement on INR 50,000: https://upstox.com/news/personal-finance/insurance/car-insurance-survey-not-required-for-loss-below-50-000-says-finance-ministry-check-irdai-rules-here/article-186369
- No rejection for documents: https://business-standard.com/finance/insurance/general-insurer-cannot-reject-claims-citing-lack-of-documents-irdai-124061100946_1.html
- GST on parts: https://pib.gov.in/PressReleasePage.aspx?PRID=2163763
- DPDP Rules: https://www.hoganlovells.com/en/publications/indias-digital-personal-data-protection-act-2023-brought-into-force-
- FCA ICOBS 8.1: https://handbook.fca.org.uk/handbook/ICOBS/8/1.html
- Ireland Central Bank code: https://www.centralbank.ie/regulation/consumer-protection/consumer-protection-codes-regulations
- France Code des assurances: https://www.legifrance.gouv.fr/codes/id/LEGIARTI000006792058/2018-11-09/
- Ireland Consumer Protection Code 2025: https://www.centralbank.ie/regulation/consumer-protection/consumer-protection-code
- Ireland Consumer Protection Regulations, Part 4 (insurance): https://www.centralbank.ie/regulation/consumer-protection/consumer-protection-code/section-48-regulations/part-4-insurance
- Australia GI Code: https://www.afca.org.au/about-afca/codes-of-practice/general-insurance-code-of-practice
- Australia GI Code (Insurance Council, read word for word): https://insurancecouncil.com.au/cop/
- NAIC claims settlement chart: https://content.naic.org/sites/default/files/model-law-chart-mc-50-claims-settlement-provisions.pdf

Payment approval and authority limits (DOM-69, H44). Practitioner blogs, vendor product guides, other-sector rules and regulator guidance; none sets a claims payment threshold, so the demo values are illustrative.
- Adjuster authority: https://www.propertyinsurancecoveragelaw.com/blog/adjuster-authority-in-insurance-claims/
- Who has the checkbook: https://www.propertyinsurancecoveragelaw.com/blog/who-really-has-the-checkbook-understanding-adjuster-authority-in-property-insurance-claims/
- Reserve authority (trade press): https://www.workcompcentral.com/news/article/id/86168f6586c672987dfc3a9b5fb79e1dj
- ServiceNow, approve a reserve or payment: https://www.servicenow.com/docs/r/financial-services-operations/insurance-claims/approve-personal-claim-reserves-payments.html
- Oracle Siebel Insurance, managing claims: https://docs.oracle.com/cd/F14158_13/books/InsureSIA/managing-claims.html
- Oracle Siebel Insurance, claims finance: https://docs.oracle.com/cd/E63029_01/books/InsureSIA/FinanceSIAclaims15.html
- Split payments, 22 CFR 213.5 (other sector): https://www.law.cornell.edu/cfr/text/22/213.5
- Split payments, NC State purchasing card guidance (other sector): https://procurement.ofa.ncsu.edu/2023/08/21/pcard-compliance-split-transactions/
- Lloyd's underwriting and claims permissions: https://www.lloyds.com/market-resources/delegated-authorities/changes-to-permissions/underwriting-and-claims
- Lloyd's Coverholder Welcome Pack: https://assets.lloyds.com/media/5e91ea0e-d233-4a18-9273-5f175f26c107/Coverholder%20Welcome%20Pack%20-%20March%2021n.pdf
- FCA SYSC 3.2: https://handbook.fca.org.uk/handbook/SYSC/3/2.html
- FCA SYSC 5.1: https://handbook.fca.org.uk/handbook/sysc5/sysc5s1

### 4.10 Documents (evidence)

Documents are evidence. They are typed, kept forever, and attached only after the adjuster confirms the claim.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-25 | Each document has a type (Photo, Repair Estimate, Invoice, Police/Incident Report, Proof of Ownership, Correspondence, Other), who added it, when, its original name and its size. Type is required. | Categorised evidence drives decisions and audits. | MVP |
| DOM-26 | Documents are **never deleted or overwritten**. A replacement is added as a new document. Before attaching, the adjuster confirms the claim number. | Disputes and litigation need the original. | MVP |
| DOM-27 | Accepted evidence: PDF and photos (JPG, PNG), up to **10 MB** each. Anything else is refused with a clear reason. iPhone HEIC photos are not accepted (gap S19). | Control over what enters the claim file. | MVP |
| DOM-28 | A document is either fully attached with all its details, or not attached at all. | No half-filed evidence. | MVP |
| DOM-29 | Virus scanning and automatic reading or classification of documents. | Production standard. | Later |

### 4.11 Repairer messages and file notes

Messages with repairers replace email threads. They are evidence, so they are never changed. File notes are the adjuster's internal working notes.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-30 | Partner repairers are reference information (name, type, market), for every market including IN (fictional). Each message names one repairer. Assigning a repairer to a claim and matching repairer type are Later. | Insurers use approved repairer networks per line and market. | MVP |
| DOM-31 | Messages form a thread per claim and repairer. Each has a direction (Outbound or Inbound), author, date and time, text (1–4000 characters) and optional documents. Inbound messages record the sending repairer and who logged them. Messages are never edited or deleted. Only repairers in the claim's market can be chosen. Vendors are not message recipients. | Replaces email threads [BRIEF B3]. Messages are evidence. | MVP |
| DOM-32 | Repairer replies are **simulated**: the adjuster logs the reply, or it is part of the demo data. Outbound delivery is shown as sent at once. No real email or portal. | No integration was requested. | MVP |
| DOM-33 | Messages to repairers should not include claimant information the repair doesn't need (policy financials, other claims). Letters follow the same principle (DOM-77). On-screen reminder only; it is not enforced. | Privacy by design. | MVP (on-screen reminder only, not enforced); enforced filtering Later |
| DOM-34 | Repair authorisation: the adjuster authorises a repairer up to an amount no higher than outstanding. | Standard motor practice. | Later |
| DOM-53 | File notes: internal, never edited or deleted (author, date and time, text of 1–4000 characters). Allowed in any status, including Closed. | The adjuster's main working tool. | MVP |

### 4.12 Customer and payee notifications

Three business events produce a letter (simulated email) automatically. Each letter is kept on the claim as evidence. No real email is sent.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-75 | Each notification is kept on the claim, never changed: recipient (claimant or repairer), channel "Email (simulated)", template, subject, text, the business event that caused it, date and time, status "Sent (simulated)". It happens together with the business action, or not at all. | A letter never exists for an action that did not happen. The record proves a letter would have gone out. | MVP |
| DOM-76 | Triggers: (a) claim **Approved** → claimant; (b) claim closed **Declined** → claimant, showing only the **decline reason label and the customer-facing explanation** (never the internal file note), and ending with one line naming the external complaints body for the claim's market (UK Financial Ombudsman Service, IE Financial Services and Pensions Ombudsman, FR Médiateur de l'Assurance, IN Insurance Ombudsman, AU AFCA, US state insurance department) (H39); (c) payment **Confirmed** → payee (claimant or repairer; a vendor gets nothing). One letter per business event and recipient. A new approval, decline or payment after a reopen is a new event and gets its own letter. Likewise, approve, then back to assessment, then approve again produces a second Approved letter, because each approval is a new business event. Only a repeat of the same action is suppressed. The list of triggers is set by the business. Other letters are not built (S23). | Written decline reasons and payment advice are common good practice. Of the market rules, only Australia's General Insurance Code was read word for word: on a denial it asks for written reasons and details of the complaints process. Ireland's 2025 Consumer Protection Code (as summarised), India's 2017 regulations (as summarised by secondary sources) and UK ICOBS 8.1 point the same way. None of this is claimed as compliance. Naming the complaints body on the letter (H39) is a good-practice design choice for the demo, not a confirmed legal requirement in every market. | MVP |
| DOM-77 | Letters come from a template with the claim number and the facts of that event only. Never reserves, other payees or internal notes. The **Approved** letter states the policy excess. The **Declined** letter ends with one line naming the external complaints body for the claim's market (UK Financial Ombudsman Service, IE Financial Services and Pensions Ombudsman, FR Médiateur de l'Assurance, IN Insurance Ombudsman, AU AFCA, US state insurance department) (H39). A payment advice to the claimant shows gross, excess applied and net for their own payment. A payment advice to a **repairer** shows the invoice amount (gross), the amount paid (net) and the balance to collect from the policyholder (the excess applied). | Data minimisation; no reserve leakage. The excess is the customer's own contract term, so the customer learns it before the garage asks for it, and the repairer sees why the payment is short. | MVP |
| DOM-78 | A failure to produce a letter never stops the adjuster's action. The failure is added to the claim history as its own entry (`NotificationFailed`), linked to the action that caused it (DOM-39). | The business action matters more than the letter; a failed letter is a separate business fact and stays visible. | MVP |
| DOM-79 | **Manual email to the claimant:** an adjuster can write to the claimant from the message composer. It is recorded as sent and never creates a "reply owed" flag; claimant replies are not simulated. Letters and manual messages both appear in the claim history. | "Reply owed" stays repairer-only. | Stretch 3 |

### 4.13 Caseload and needs-attention flags

The adjuster's list puts claims needing action first. Flags are always worked out from the claim's facts, never set by hand.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-36 | Needs-attention flags, worked out from the facts every time ("today" and clock hours as in DOM-101): (a) **follow-up overdue**: follow-up date before today, on any open claim; (b) **reply owed**: the most recent message in a repairer thread is inbound, on any claim including Closed; any outbound message in that repairer thread clears it; with two or more repairer threads the flag stays on while the latest message of any thread is inbound; (c) **pick-up overdue**: `Lodged` more than 48 clock hours (weekends included) after it was reported; (e) **coverage alert** (DOM-22); (g) **no reserve set**: an open claim past `Lodged` with no Indemnity reserve set since it was picked up or last reopened, except a reopened claim that already has Indemnity paid above zero (H50); it clears only when an Indemnity reserve has been set since then, and an Expense reserve alone does not clear it; (h) **no follow-up date**: an open claim past `Lodged` with no follow-up date; (i) **payment needs action**: on an open claim only, a Failed payment with no retry, or a payment Requested for more than 2 days (48 clock hours, weekends included); closing the claim resolves it, and a new payment requested through "Retry" on the Failed payment is linked to it and clears the flag (DOM-71). (d) inactivity and (f) high-value are Later. | Mirrors the service-level, diary and leakage controls of a real claims desk. Flags (g)–(i) stop a claim, its exposure or a customer's payment from going silent. The 48 h pick-up and 2-day payment flags are internal service levels. External comparisons (for context only; no new flags): Australia's General Insurance Code asks for a first response within 10 business days, updates at least every 20 business days, a decision normally within 4 months, and written reasons and the complaints process on a denial; Ireland's 2025 Consumer Protection Code asks for the decision and reasons to be sent within 5 working days of deciding and updates within 10 working days of a development (our letters go out at the moment of the decision, so this is already met); the NAIC model, per a state comparison chart, gives 15 calendar days to acknowledge. Our pick-up level is stricter. | MVP (a, b, c, e, g, h, i) |
| DOM-37 | The caseload can be filtered by status and market and sorted flagged first; within the flagged and the unflagged groups, claims with a follow-up date come first (earliest first), then claims without one; ties go to the oldest reported first. Outstanding totals are per currency. Lists: "My open claims" (default; closed claims with a reply owed appear here with that flag, because a closed claim keeps its last assignee), "Unassigned (Lodged)" (oldest reported first), "All open claims" (with assignee, Indemnity and Expense outstanding columns, and a filter by assignee), "Closed claims" (newest closed first; DOM-107). The "All open claims" summary shows the number of unassigned `Lodged` claims separately, because they carry no reserve and so are not in the outstanding figures. Line, claim age and outstanding filters are Later. The list shows when it was last refreshed. | The adjuster's view of their workload [BRIEF B9]; the assignee column and filter give the stakeholder "claims per adjuster" (H22). | MVP |
| DOM-107 | **Finding any claim.** Any adjuster and the Claims Manager can find any claim, open or closed, by its claim number (exact match, ignoring letter case and surrounding spaces). A "Closed claims" list shows each closed claim with its outcome and final paid per cost type, newest closed first. | A complaint about a closed claim must be answerable and reopenable; the Manager must be able to look up a closed file. | MVP |
| DOM-38 | Claim age = days since reported. Days in current status is Later. | Ageing is standard. | MVP |
| DOM-55 | The claim summary shows: status and the actions open to **this** person; active flags; policy (number, line, period, excess, optional sum insured) with the policyholder; claimant; risk object; money per cost type and total (reserve, paid (Confirmed), outstanding, available to pay, currency); excess and remaining excess; assignee; follow-up date; history. The policyholder is shown with the policy because the excess is their contract term and the roles stay separate (R18). Lists still show only the claimant name (DOM-46). | "Review claim details" [BRIEF B4] needs a defined view. | MVP |

**Follow-up date:** set by the assignee in InAssessment, AwaitingInformation or Approved; required when moving to AwaitingInformation; today or later ("today" as in DOM-101); kept on take over; recorded in history, no reason needed; kept when moving between InAssessment and AwaitingInformation; cleared on close; not used on Lodged.

**Claim number:** unique, `{market}-{MOT|PRP}-{6-figure sequence}`, for example `AU-MOT-000123`.

### 4.14 Manager dashboard (Stretch 1)

A read-only page for the Claims Manager with a small fixed set of tiles. Every money figure is per currency. There is never a single cross-currency total.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-93 | Filters: market, line, adjuster, period (reported date). Default: all, current month. The period applies only to what happened in it: pick-up within 48 hours, reopen rate and reasons, outcome mix, average days to close, failed payments. Figures about the open claims today (workload, ageing, flags, overdue counts, the India tile, outstanding, paid, incurred, payments waiting) ignore the period (H46). Shows when the figures were last refreshed. | Basic slicing. | Stretch 1 |
| DOM-94 | Workload: open claims by status; unassigned `Lodged`; count per flag (follow-up overdue, reply owed, pick-up overdue, coverage alert, no reserve set, no follow-up date, payment needs action); open claims per adjuster with flagged count. | Reuses the existing flags, no new rules. | Stretch 1 |
| DOM-95 | Ageing: open claims by age from reported date, buckets **0–7, 8–30, 31–90, >90 days** [SME defaults]; plus the oldest open claim. | Standard ageing report. | Stretch 1 |
| DOM-96 | Service levels: (a) pick-up within 48 h = claims picked up within 48 h of report ÷ claims picked up in the period; (b) claims now past the pick-up deadline; (c) follow-ups overdue. For IN, one extra tile labelled "IN open claims 30+ days since report (approximate)": open IN claims whose days since report exceed the regulatory settlement days (DOM-103). It is an approximation only: the real 30-day clock starts at the final survey report or last necessary document, which the demo does not record (H40). Pick-up and close times come from the claim history. | Service levels are measurable only from recorded history. | Stretch 1 |
| DOM-97 | Quality: reopen rate = claims reopened at least once ÷ claims closed or reopened in the period; outcome mix (Settled, Declined, Withdrawn, Duplicate); average days from report to close. Show counts next to rates (small demo samples). The reopen rate counts every reopen reason, including "late invoice" and "closed in error"; the tile says so and lists each reopen with its reason, with the total count (reasons are free text, so they are not grouped into categories, H47). | Reopen rate is a standard quality indicator. | Stretch 1 |
| DOM-98 | Money: outstanding, paid (Confirmed) and incurred by currency → market → line → cost type; payments waiting to be sent (count and amount); failed payments in the period. No exchange, no grand total; one tile per currency. A reporting-currency view is README next and would need a stated rate table (source, date, "indicative") beside the original amounts. Any design showing one "total exposure" figure is rejected. | DOM-17. | Stretch 1 |

Out of scope even for the stretch: reserve adequacy and development, IBNR, trend charts, fraud referral rates, fraud scoring, broker or branch views, exports. Designs are reviewed by the product owner.

### 4.15 Audit trail (who did what, when, why)

Every change is recorded with the person, the time and the reason. The record can never be changed. The claim history is built from it.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-39 | Every change to a claim is recorded: what happened, who, when, a before-and-after summary and the reason. The change and its record happen together, or not at all. One action gives one record covering everything it did (for example status plus reserve release). If a letter fails, that failure is added to the history as its own linked entry (DOM-78). A Duplicate close also adds a linked entry to the original claim's history (§4.2). Adding a note, message or document is also recorded. Letters link to the record of the event that caused them. | Regulators and complaint handlers need a complete trail. It removes the "spreadsheet" problem. | MVP |
| DOM-41 | The audit trail can never be edited or deleted. | Integrity. | MVP |
| DOM-42 | The claim history shows the claim's audit records in time order, linking to the message, document, reserve movement, payment step or letter involved. | One view of everything that happened. | MVP |

### 4.16 Personal data

Only fictional people are used. Personal data is kept to what is needed and never copied into audit summaries.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-43 | Only fictional demo data. No real personal data anywhere. | Basic hygiene. | MVP |
| DOM-44 | Personal data is listed: claimant name, phone, email, address, vehicle registration, bank details. Bank details are **not collected**. The masked payee label on the transfer page is fictional (DOM-70). | Data minimisation. | MVP |
| DOM-45 | Personal data never appears in audit before-and-after summaries or in operational records. Letter text contains claimant data by necessity, so it is kept only with the claim. Contact details cannot be edited in the MVP. | A common leak path. | MVP |
| DOM-46 | Lists show only what triage needs (name, claim number). Full contact details only on the claim page. | Need-to-know. | MVP |
| DOM-47 | Market privacy rules (EU and UK GDPR, India DPDP Act 2023, other national laws), retention periods, subject-access and erasure requests. Depend on the markets; **not guessed**. | Varies by jurisdiction. | Later |

### 4.17 Working together and reliability

Two adjusters may look at the same claim. Nobody overwrites a colleague's work without knowing. Repeated instructions never double up.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-49 | An adjuster must never unknowingly overwrite a colleague's change. If the claim changed since they opened it, their change is refused with nothing done; they are told who changed it and when, and must review it first. | No silent loss of a status or reserve decision [BRIEF B11]. | MVP |
| DOM-51 | Adding a note, message or document never conflicts with a colleague's change and never makes a colleague's view of the claim out of date. Status, reserve, payment, assignment and follow-up date changes do: each makes an older view of the claim out of date, so a change based on that view is refused (DOM-49). | Avoids needless refusals. | MVP |
| DOM-58 | If an adjuster cannot tell whether a payment request or send went through, repeating the same instruction gives the original result (DOM-11), and "pay again" is not offered until the outcome is known. After every action the adjuster sees the updated claim. Lists show when they were last refreshed. A visible "in flight" (`Sent`) payment state is README next. | Slow responses must not cause double payments; adjusters must know how current their view is. | MVP |

(DOM-11, DOM-50 and DOM-72 in §4.7 also belong here.)

### 4.18 What the adjuster is told when an action is refused

Every refusal gives a clear, consistent reason and, where useful, what to do next (DOM-57). Nothing is changed when an action is refused.

| What the adjuster tried | Why it is refused | What they are told |
|---|---|---|
| A status change not in the lifecycle | Only listed transitions are allowed (DOM-01) | "That step isn't allowed from {status}." Plus the allowed next steps. |
| Any change on a claim assigned to someone else | Only the assignee acts (DOM-52) | "Only {assignee} can do this. You can take over the claim with a reason, or add notes, messages and documents." |
| Any action, as Claims Manager | Read-only role (DOM-63) | "Claims Managers have view-only access." |
| Approve or reject a payment, as anyone other than the Claims Manager (including the adjuster who requested it) (Stretch 2) | Only the Manager decides; the requester never approves their own payment (DOM-63, DOM-69) | "Only the Claims Manager can approve or reject a payment." |
| Reject a payment without a reason, or with one that is too short or too long (Stretch 2) | DOM-69 | "Give a reason of 10–1000 characters to reject this payment." |
| Send a payment that is awaiting approval (Stretch 2) | DOM-69 | "This payment is awaiting approval by the Claims Manager. It can be sent once approved." |
| Approve or reject a payment that is not awaiting approval (Stretch 2) | DOM-69, §4.7 | "This payment is not awaiting approval." |
| A status, reserve or payment change on a closed claim | Closed claims are locked (DOM-03) | "This claim is closed. Reopen it first." |
| Approve while a coverage alert is active, without a reason | Override must be justified (DOM-22) | "Cover alert: give an override reason to approve." |
| Approve with Indemnity outstanding at zero | DOM-81 | "Set an Indemnity reserve above what is already paid first." |
| A payment above available to pay | DOM-07, DOM-67 | "Gross {gross} − excess {excess} = net {net}. Net exceeds available to pay ({amount}). Raise the reserve first." |
| A payment with a gross amount of zero or less | DOM-89 | "The amount must be more than zero." |
| A payment fully absorbed by the excess | DOM-89 | "This amount is absorbed by the policy excess." |
| An Indemnity payment before approval | DOM-09 | "Indemnity can be paid only on an approved claim." |
| A payment to the wrong kind of payee or outside the claim's market | DOM-82 | "Indemnity goes to the claimant or a repairer; Expense to a vendor, in {market}." |
| An amount in another currency or with too many decimals | DOM-15, DOM-16 | "Amounts on this claim are in {currency} with {n} decimals." |
| A reserve below paid plus payments waiting to be sent | DOM-08 | "The reserve can't be lower than paid and waiting payments ({amount})." |
| Close with a payment waiting to be sent | DOM-73 | "A payment is waiting. Send or cancel it first." |
| Back to assessment while an Indemnity payment is waiting to be sent | DOM-73 | "A payment is waiting. Send or cancel it first." |
| Decline as `OutsidePolicyPeriod` with no coverage alert active | DOM-22 | "Outside policy period can be chosen only when a coverage alert is active." |
| Decline as "Information not provided" on an India claim | Not offered on India claims: a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect (DOM-02, DOM-105, H42) | Told to decide on the facts available: "On India claims, decide on the facts available; 'Information not provided' can't be used." |
| Decline without a decline reason or customer-facing explanation | DOM-02 | "Choose a decline reason and write the explanation for the customer." |
| Take over a claim that is closed, unassigned or already yours | DOM-106 | "Only an open claim assigned to someone else can be taken over." |
| Close as Settled with nothing paid, or Declined/Withdrawn/Duplicate with Indemnity paid | DOM-02 | "This outcome doesn't match the payments on the claim." |
| Close as Duplicate with an invalid original | §4.2 | "The original must be another claim on the same policy, not itself a duplicate." |
| Save over a colleague's newer change | DOM-49 | "Updated by {name} at {time}. Review the changes and try again." |
| Attach a file of the wrong type or over 10 MB | DOM-27 | "Only PDF, JPG or PNG up to 10 MB." |
| A reason that is missing, too short or too long | §5 | "Give a reason of 10–1000 characters." |
| A follow-up date in the past | §4.13 | "The follow-up date must be today or later." |

### 4.19 Scenarios the business must be able to demonstrate

The demo claims must show every path in the walkthrough. All demo dates are relative to today, so flags stay true, and the demo can be reset to its starting state.

| ID | Rule | Why it matters | Scope |
|---|---|---|---|
| DOM-59 | The demo must include, at least: | The walkthrough must show every path. | MVP |

- one claim in each status and with each flag (follow-up overdue, reply owed, pick-up overdue, coverage alert, no reserve set, no follow-up date, payment needs action);
- for payment needs action: one Failed payment with no retry, and one payment Requested for more than 2 days;
- both lines; every market; at least two currencies; two markets sharing one currency (IE, FR);
- two adjusters and one Claims Manager;
- one claim already taken over from a colleague, with the former assignee in its history;
- closed claims with each outcome (Settled, Declined, Withdrawn, Duplicate), so the Closed claims list and claim-number search have content; the Duplicate's original claim shows the duplicate entry;
- one claim close to using up its reserve (§5);
- one closed claim with a reply owed, so it appears in its last assignee's "My open claims";
- one Approved claim carrying a coverage-override reason ("Who approved this and why?");
- one AwaitingInformation claim with an overdue follow-up ("The claimant never sends what we asked for");
- one Declined claim suitable for reopening ("A complaint overturned a decline");
- payments that are Requested, Failed and Cancelled;
- Expense paid on an open claim, and on a declined claim;
- excess fully used on one claim (remaining 0.00) and untouched on another (full excess remaining); one claim closed `Declined (BelowExcess)`;
- each letter type already in a claim history, including a repairer payment advice showing the balance to collect from the policyholder;
- repairers and vendors in every market, including IN;
- at least three INR claims, all own-damage: one IN motor claim whose estimated loss before excess (Indemnity reserve plus policy excess) is above INR 50,000, so the surveyor flag shows (Stretch 4); one small IN motor claim whose loss before excess is below INR 50,000, so the flag visibly stays off; and one IN property claim;
- every claim past `Lodged` with an initial Indemnity reserve (except the one showing "no reserve set"), consistent dates (DOM-20) and matching line (DOM-21), and a risk object matching its line (DOM-54).

### 4.20 Technical rules index

These rules are wholly about how the workbench is built. They live in `00-system-design-notes.md`.

| ID | Pointer |
|---|---|
| DOM-56 | Technical; see 00-system-design-notes.md (which actions answer immediately and which could run in the background). |
| DOM-60 | Technical; see 00-system-design-notes.md (module boundaries, design input). |
| DOM-64 | Technical; see 00-system-design-notes.md (access checks). |
| DOM-65 | Technical; see 00-system-design-notes.md (two adjusters working side by side in the demo). |
| DOM-66 | Technical; see 00-system-design-notes.md (demo-only access and its labelling). |

Mixed rules keep their business part above; their technical part is in the design notes under the same ID: DOM-02, 07, 10, 11, 14, 16, 18, 22, 25, 27, 28, 36, 37, 39, 40, 42, 45, 49, 50, 51, 52, 57, 58, 59, 62, 67, 69, 70, 72, 73, 74, 75, 76, 77, 78, 85, 96, 99, 100, 101, 106, 107.

---

## 5. Business defaults

Values the business sets. They are SME defaults, labelled as assumptions, not regulatory values. Changing a value is not a rule change; adding or removing a rule or flag is (H20).

| Item | Default | Who may change it |
|---|---|---|
| "Today" | One reference calendar date for the whole business, the same in every market, shown with its label (DOM-101) | Business, per market |
| Pick-up deadline (flag c) | 48 clock hours after report, weekends included. An internal service level, stricter than the external standards found (AU Code 10 business days to a first response, NAIC 15 calendar days to acknowledge) | Business, per market |
| Follow-up overdue (flag a) | Follow-up date before today | Business |
| Reply owed (flag b) | Most recent repairer message is inbound; cleared by any outbound message in that thread; with two or more threads, on while the latest message of any thread is inbound | Business |
| No reserve set (flag g) | Open claim past Lodged with no Indemnity reserve set since pick-up or last reopen; an Expense reserve alone does not clear it | Business |
| No follow-up date (flag h) | Open claim past Lodged with no follow-up date | Business |
| Payment needs action (flag i) | Open claims only: Failed payment with no linked retry, or payment Requested for more than 2 days (48 clock hours, weekends included). Closing the claim resolves it. An internal service level; no external standard sets a payment-chase time | Business, per market |
| Decline reasons | NotCovered, OutsidePolicyPeriod, Excluded, BelowExcess, InformationNotProvided (not on IN claims, H42), Other | Business |
| Complaints body named on the Declined letter | UK Financial Ombudsman Service; IE Financial Services and Pensions Ombudsman; FR Médiateur de l'Assurance; IN Insurance Ombudsman; AU AFCA; US state insurance department (H39) | Business, per market |
| Reason length (override, transitions, reserve, close, customer explanation, cancel, take over, payment rejection) | 10–1000 characters | Business |
| Message length | 1–4000 characters | Business |
| File note length | 1–4000 characters | Business |
| Claim-number search | Exact match on the whole claim number, ignoring letter case and surrounding spaces | Business |
| Caseload order | Flagged first; within the flagged and the unflagged groups, claims with a follow-up date first (earliest first), then claims without one; ties go to the oldest reported first | Business |
| "Unassigned (Lodged)" order | Oldest reported first | Business |
| "Closed claims" order | Newest closed first | Business |
| "Close to using up its reserve" (demo claim) | Indemnity available to pay above zero and at most 10% of the Indemnity reserve; zero means used up, not close | Business |
| Ageing buckets (dashboard) | 0–7, 8–30, 31–90, >90 days | Business |
| India regulatory settlement days | 30, from the final survey report or last necessary document, whichever is later. Based on secondary summaries of the IRDAI 2017 regulations, simplified for demo | Business |
| India motor surveyor threshold | INR 50,000, above, on estimated loss before excess (Indemnity reserve plus policy excess). As reported (Government reply to Parliament, December 2025, citing the 2024 IRDAI master circular on policyholder protection; primary text not read), simplified for demo | Business |
| Large-payment approval threshold (Stretch 2) | At or above, on the payment's net amount or on the claim's paid plus committed total (Requested and Authorised, including this payment): GBP 5,000; EUR 6,000; INR 5,00,000; AUD 10,000; USD 7,500. Illustrative demo values, not market data (H44) | Business, per market |
| Notification triggers | Approved, Declined, payment Confirmed | Business |
| Document limits | PDF, JPG, PNG; 10 MB | Business |
| Documents per repairer message | Up to 3 (H49). Refusal: "Attach up to 3 documents per message." | Business |
| Markets and currencies | UK GBP, IE EUR, FR EUR, IN INR, AU AUD, US USD | Product owner |
| Currency decimals | ISO 4217 minor unit (2 for all six) | Fixed by ISO 4217 |
| Inactivity, high-value, late-notification thresholds | Not set (Later) | Business, per market |

**Research basis:** the markets are assumed (H30). India figures were researched in December 2026, mostly from secondary sources, press reports and a Government reply to Parliament; a primary-source check found none of the India figures in a primary text that could be read, so they are labelled "as reported" or "as summarised". Only Australia's General Insurance Code was read word for word; Ireland's 2025 Consumer Protection Code was read in summary; France's insurance code could not be read directly; the US NAIC model text was not read. None of this is legal advice or a compliance claim. Other markets' rules are described as base structure only. The 48 h pick-up and 2-day payment flags are internal service levels. For comparison: Australia's Code asks for a first response within 10 business days, updates at least every 20 business days, a decision normally within 4 months, and written reasons and the complaints process on a denial; Ireland's Code asks for the decision and reasons within 5 working days of deciding and updates within 10 working days of a development (our letters go out at the moment of the decision, so this is already met); the US NAIC model, per a state comparison chart, gives 15 calendar days to acknowledge.

---

## 6. Known gaps and what's next

**What we would do next, in priority order:** (1) market-scoped access (DOM-48); (2) reassignment and a team-lead view; (3) Void payment and the `Sent` payment state; (4) authority limits; (5) real repairer and letter delivery; (6) catastrophe events; (7) market privacy and retention rules; (8) reporting-currency view. Any stretch item not delivered joins this list.

| # | What the MVP does | In production |
|---|---|---|
| S2 | Policies, repairers, vendors and people are reference information. | Links to policy administration and repairer network records. |
| S3 | Claims exist already; no new-claim intake. | Intake from portal, call centre, broker, telematics. |
| S4 | Indemnity and Expense reserves; no cover lines or recoveries. | Reserves by cover; recoveries; case and IBNR reporting. |
| S5 | Payments are simulated; no bank details. | Payment approval, bank and finance links, sanctions screening, KYC, tax withholding. |
| S6 | Excess once per claim, Indemnity only. | Per-peril and percentage excess, limits, average clause, tax. |
| S7 | No authority limits in the MVP. Stretch 2 adds one tier only: Claims Manager approval of payments whose net amount, or the claim's paid plus committed total, reaches an illustrative per-currency threshold (DOM-69). No reserve or settlement authority, no second approver, no approval expiry, no delegation during absence. | A delegated authority matrix with several tiers; separate payment, reserve and settlement limits by line, cause of loss and market; second approver or committee for large items; approvals that expire, can be delegated, and are reported to audit; referral of reserve movements above a limit; capped and monitored authority for coverholders and third-party administrators. |
| S8 | Repairer messages simulated in the workbench. | Repairer portal or email links with delivery receipts. |
| S9 | Documents checked for type and size only. | Virus scanning, retention policies, automatic classification. |
| S10 | One set of flag thresholds. | Service levels per market and line; diary and task management. |
| S11 | First-party claims only; one claimant. | Multiple claimants, third-party motor, injury, liability, subrogation. |
| S12 | No exchange; totals per currency. | Reporting currency with a stated rate table (source, date, "indicative") beside original amounts (README next). |
| S13 | Generic privacy controls. | Market-specific retention, data residency, subject-access and erasure. |
| S14 | No fraud indicators beyond the coverage flag (late notification is Later). | Fraud scoring and investigation referral. |
| S15 | No total loss or salvage. | Total-loss valuation, salvage, write-off categories. |
| S16 | Pick up, reopen and take over by an adjuster with a reason (DOM-106). No reassignment by a team lead. | Team-lead reassignment and workload balancing. |
| S17 | Loss event recorded on the claim. | Catastrophe event linking many claims. |
| S18 | A document on the wrong claim can't be withdrawn. | Quarantine and restricted access, with a data-protection incident process. |
| S19 | HEIC photos not accepted. | Accept and convert HEIC. |
| S20 | Letters are records only; no real email. | Delivery per market and language, with retry. |
| S21 | No tax calculation; invoice amount as entered. | GST/VAT treatment, input-tax credit. |
| S22 | India items are researched defaults or notes, not enforced (DOM-102, 103, 104, 105). | Confirmed per-market regulatory rules and enforcement. |
| S23 | Only three letters (Approved, Declined, payment Confirmed). Not built: acknowledgement at pick-up; information request; approval withdrawn (back to assessment); Withdrawn or Duplicate confirmation; reopen notice; failed payment notice to the payee. The product owner accepts this gap. | A full letter set per market and language. |
| S24 | No check that an Indemnity payee matches the repair route (cash to the claimant or payment to a repairer, with an invoice on file). A claim could be paid twice for the same loss within the reserve. | Repair-route and invoice matching before payment. |

S1 (demo access) is in the design notes.

**Regulatory notes for the README** (items still unconfirmed or simplified):
- Surveyor flag uses INR 50,000 for motor, as reported (Government reply to Parliament, December 2025, citing the 2024 IRDAI master circular on policyholder protection; primary text not read), simplified for demo. A proposed INR 75,000 and the 2025-26 registration reform were not confirmed.
- India settlement uses a business default of 30 days from the final survey report or last necessary document, based on secondary summaries of the 2017 regulations.
- India "7 days" has two meanings, and neither is used as a settlement deadline: (a) under the 2017 regulations, the insurer lists all essential documents within 7 days of the claim being reported (a document-request deadline); (b) press reports of the 2024 general-insurance circular describe a decision within 7 days of the survey report, a surveyor allocated within 24 hours and the survey report within 15 days. Meaning (b) is unconfirmed.
- The India dashboard tile counts days since report, an approximation: the real 30-day clock starts at the final survey report or last necessary document, which the demo does not record (H40).
- Interest (about bank rate plus 2%) is not calculated.
- "Information not provided" is not offered on IN claims. This is a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect (H42).
- GST is not calculated; repair labour is 18% and most parts moved to 18% in September 2025 per press sources.
- India DPDP Rules 2025 have no blanket localisation; IRDAI record-keeping rules were not checked.
- Deductible amounts per vehicle size are not modelled; one combined excess per policy.
- Local claim timelines and denial wording were reviewed at base structure only; the demo uses internal service levels. Only Australia's General Insurance Code was read word for word.
- Ireland: the 2025 Consumer Protection Code (as summarised) asks for the decision and reasons within 5 working days of deciding and updates within 10 working days of a development; the demo's letters go out at the moment of the decision.
- Australia: the General Insurance Code asks for a first response within 10 business days, updates at least every 20 business days, a decision normally within 4 months, and written reasons and the complaints process on a denial.
- Naming the complaints body on the Declined letter (H39) is a good-practice design choice for the demo, not a confirmed legal requirement in every market.
- No reopen time limit is imposed; real limits depend on each country's limitation law and policy terms.
- France: French law, per an unofficial reading of the insurance code, expects consumer insurance information in French; the demo's letters are English only.
- US: US rules are set by each state; the NAIC model's 15-day acknowledgement comes from a state comparison chart; the model text was not read.
- **Payment approval (demo, Stretch 2).** Payments whose net amount reaches a per-currency threshold, or that would take the claim's paid-plus-committed total to that threshold, need Claims Manager approval before the assignee can send them. The Manager can approve or reject with a reason. The requester cannot approve their own payment, and the Manager cannot request or send. The thresholds are illustrative demo values, not market data.
- **Payment approval in production.** Insurers use a delegated authority matrix with several tiers (for example adjuster, senior adjuster, team leader, claims manager, head of claims). Payment authority, reserve authority and settlement authority each have separate limits, often varying by line of business, cause of loss and market. Limits are checked on cumulative claim exposure as well as single payments, with controls on split payments. Large or unusual items go to a second approver or a committee, with approvals expiring, being delegated during absence, and being reported to audit. Reserve movements above an adjuster's limit need referral (this demo covers payments only, see DOM-13). Delegated authority to coverholders and third-party administrators is capped by the insurer or by Lloyd's and monitored. The principle of segregation of duties is expected by regulators such as the FCA (SYSC 3.2.5 G). Authority limits and the approval rules would be agreed with the insurer's own governance, compliance and reinsurance requirements. This demo has none of that. Confidence: high on the overall structure (limits by role, referral, segregation, approve or reject); medium on cumulative-per-claim checking and net versus gross; low on any exact tiers or amounts, which are demo placeholders.

---

## 7. Business risks a naive build would get wrong

| # | Naive approach | Why it's wrong | Guard |
|---|---|---|---|
| R1 | Closing a claim with money still reserved | Overstates or loses liabilities. | DOM-02 |
| R2 | Paying more than the reserve | Hides under-reserving. | DOM-07, DOM-50 |
| R3 | Letting outstanding be typed in | It drifts from reserves and payments. | DOM-06 |
| R4 | Overwriting the reserve | Destroys reserve history. | DOM-05 |
| R5 | Adding outstanding across markets | Adds different currencies. | DOM-17 |
| R6 | Rounding money, assuming 2 decimals, Western grouping for INR | Wrong amounts; `12,50,000` misread. | DOM-14, DOM-16, DOM-100 |
| R7 | Free choice of any status | Illegal jumps (Lodged → Settled with no payment). | DOM-01 |
| R8 | Double-click creates two payments | A real double payment. | DOM-11 |
| R9 | Last save wins between two adjusters | Silent loss of a decision. | DOM-49 |
| R10 | Deleting documents or messages | Destroys evidence. | DOM-26, DOM-31 |
| R11 | Rejecting claims outside cover | Unregistered notifications; conduct risk. | DOM-22 |
| R12 | A change saved without its audit record | Gaps in the trail. | DOM-39 |
| R14 | Personal data in audit text | Privacy breach path. | DOM-45 |
| R15 | Deciding cover by time of day, not calendar date | Off-by-one cover decisions at midnight. | DOM-18 |
| R16 | Flags set by hand | They go stale and aren't trusted. | DOM-36 |
| R17 | Declined claim with payments, or Settled with none | Contradictory financial outcome. | DOM-02 |
| R18 | Policyholder and claimant treated as one | Breaks with the first third-party claim; letters go to the claimant while the excess belongs to the policyholder's contract. | Policyholder and claimant kept apart, even when the same person; insured not separate (S11) |
| R19 | A repeated payment instruction reported as a colleague's conflict | The adjuster re-submits; double payment possible. | DOM-11 |
| R20 | Two meanings of "reserve", or mixing cost types | Wrong outstanding; hidden overrun. | Glossary, DOM-84 |

R13 (forged actor) is in the design notes.

---

## 8. Role-play preparation

| Question | Short answer |
|---|---|
| "How do I contact the claimant?" | Letters go automatically on approval, decline and payment (DOM-76). File notes otherwise. Manual email is Stretch 3 (DOM-79). |
| "Why can't I pay before approval?" (hire car, emergency accommodation) | Interim indemnity is Later, with authority control. Expense, such as a surveyor, can be paid during assessment (DOM-82). |
| "The repairer collects the excess." | The excess comes off the first Indemnity payment; the repairer collects it from the policyholder, so we pay the repairer net (DOM-88). The repairer's payment advice shows invoice (gross), amount paid (net) and the balance to collect from the policyholder (DOM-77). |
| Customer: "Why do I have to pay the garage? Nobody told me about an excess." | The Approved letter states the policy excess (DOM-77), so the customer knows before the repair is paid. The repairer's advice shows the balance to collect. |
| "The claim is below the excess." | Normally spotted in assessment from the estimate: close as `Declined (BelowExcess)` without approving. If found after approval, the payment is refused as absorbed by the excess (DOM-89) and the customer gets an Approved letter then a Declined letter. |
| "The claimant never sends what we asked for." | Close as `Declined (InformationNotProvided)` with a customer explanation (DOM-02). Never closed automatically. On an India claim that reason is not offered: decide on the facts available, approve or decline for a substantive reason. This is a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect (H42). |
| "How does the customer complain about a decline?" | The Declined letter ends with one line naming the complaints body for the claim's market, for example the Financial Ombudsman Service in the UK or the Insurance Ombudsman in India (H39). |
| "Give me one exposure figure for all six markets." | Totals are per currency by design. One figure needs an exchange policy and reporting currency: README next. |
| "A storm caused hundreds of claims." | No catastrophe event yet (S17). |
| "My colleague is on leave." | Take over the claim with a reason (DOM-106). The follow-up date and any waiting payments stay, and you can now send or cancel them. The history shows who held it before. Reassignment by a team lead is a gap (S16). |
| "I closed this as a duplicate by mistake." | Reopen it with a reason such as "closed in error" (§4.2). The duplicate link stays in the history. |
| "How do I find a closed claim?" | Search by claim number, or use the Closed claims list with outcome and final paid per cost type (DOM-107). Adjusters and the Manager can both do this. |
| "Can we review reserve adequacy?" | The reserve movement history supports it later. |
| "Who approved this and why?" | The audit record and the coverage-override reason. |
| "Who signs off a large payment?" | Stretch 2: payments at or above an illustrative per-currency threshold, on the payment or on the claim's paid plus committed total, need the Claims Manager's approval before sending; the Manager can reject with a reason (DOM-69). Real insurers use a multi-tier authority matrix (§6, S7). |
| "What about tax on repair invoices?" | Depends on market and policyholder status. Not guessed; a gap (DOM-104). |
| "Total loss and salvage?" | Gap S15. |
| "A complaint overturned a decline." | Find it by claim number (DOM-107), reopen, then close as Settled. |
| Business stakeholder: ageing, service levels, reopen rates | Manager dashboard, Stretch 1 (DOM-93..98). In the MVP the Manager uses "All open claims": outstanding per currency, market, line and cost type, counts by status and flag, the number of unassigned Lodged claims, and claims per adjuster through the assignee column and filter. Closed files via the Closed claims list. |
| "I typed the wrong payment amount." | Cancel while Requested; the confirmation step shows gross, excess and net. If Confirmed, file note only: paid figures, excess taken and the advice letter stay as recorded, and finance recovers outside the workbench. Void payment is README next. |

---

## 9. Decision log

Business decisions in current form. Questions Q1–Q12 from the SME draft are noted in the Topic column.

| ID | Topic | Decision | Followed SME advice? |
|---|---|---|---|
| H1 | Time budget | Superseded by H31. | n/a |
| H2 | Scope | The SME scope cut is accepted; extended by H24–H31. | Yes |
| H3 | Financials (Q4, Q8) | Reserve as movements, plus payments. Indemnity/Expense split (H25). Payments simulated (H26). | Yes |
| H4 | Claim creation (Q3) | Existing claims only; no intake. DOM-20/21 are checks on the demo claims. | Yes |
| H5 | DOM-55..60 | All six kept. | Yes |
| H6 | Markets (Q1) | Superseded by H30. | Yes |
| H7 | Acting person (Q2) | Superseded by H24. | Yes |
| H8 | Ownership (Q7) | All adjusters see all claims; only the assignee changes status, reserve or payments (another adjuster may take over, H32); anyone adds notes, messages and documents. | Yes |
| H9 | Lifecycle (Q5) | Lodged → InAssessment ⇄ AwaitingInformation → Approved → Closed (Settled / Declined / Withdrawn / Duplicate); Approved → InAssessment; reopen from Closed (any outcome, H33). Close always releases remaining reserve. | Yes |
| H10 | Repairers (Q6) | Message thread per claim and repairer; replies logged or in demo data; delivery simulated. | Yes |
| H11 | Cover (Q10) | Flag; override reason required to approve; declining as OutsidePolicyPeriod needs none. | Yes |
| H12 | Thresholds (Q11) | Business defaults: pick-up overdue at 48 h after report; follow-up overdue when the date is before today; reply owed when the most recent repairer message is inbound, on any claim. India settlement days (DOM-103) and India motor surveyor threshold (DOM-102). | Yes, revised (from "2 days") |
| H13 | Excess (Q9) | Superseded by H27. | Yes |
| H14 | Documents | PDF, JPG, PNG up to 10 MB; never deleted; attached completely or not at all. | Yes |
| H22 | Business stakeholder view | "All open claims" list (MVP): outstanding by currency → market → line → cost type, Indemnity and Expense columns, per-currency total, counts by status and flag, claims per adjuster (assignee column and filter, H34). Read-only Claims Manager (DOM-63). Dashboard is Stretch 1 (H29). | Yes |
| H23 | Mistaken payment | Cancel while Requested; confirmation step before saving; file note for Confirmed payments; Indemnity case can then close only as Settled; Void payment is README next. Field defaults accepted. | Yes |
| H24 | People and roles | Each adjuster is individually identified, plus one read-only Claims Manager; every action is recorded under the person. Market-scoped access stays Later. | Yes |
| H25 | Cost types (Q8) | Indemnity and Expense from the start (DOM-80..86). Expense subtype is a label. Recoveries Later. | Partly (SME advised deferring) |
| H26 | Simulated payments | Requested → Confirmed or Failed; Requested → Cancelled. Paid = Confirmed only. The requester sends; Manager approval is Stretch 2 (H44). `Sent` state and Void payment are README next. | Yes |
| H27 | Automatic excess (Q9) | Gross entered; excess applied once per claim, Indemnity only; reserves net (DOM-87..92). | Yes |
| H28 | Notifications | Automatic letters on three events, together with the action (DOM-75..78). Manual claimant email is Stretch 3. | Yes |
| H29 | Manager dashboard | Stretch 1. Product owner reviews designs; per-currency tiles only. "All open claims" stays MVP. | Yes |
| H30 | Markets | UK GBP, IE EUR, FR EUR, IN INR, AU AUD, US USD; India replaces Singapore. The brief names no markets. DOM-102 is Stretch 4. | Partly (SME preferred seven) |
| H31 | Scope order | MVP first; then Stretch 1 Manager dashboard, 2 Manager approval of large payments, 3 manual claimant email, 4 India motor surveyor flag. README next: Void payment, `Sent` state, reporting-currency view. The time-budget part is in the design notes. | No (SME flagged budget risk) |
| H32 | Absent adjuster (W2) | Take over (MVP): any adjuster may take over an open claim assigned to someone else; reason required; recorded with the former assignee in the history; follow-up date kept; Claims Manager stays read-only (DOM-106, DOM-52). Reassignment by a team lead and workload balancing remain a gap (S16). | Yes |
| H33 | Duplicate closed in error (W3) | A claim closed as Duplicate may be reopened by any adjuster with a reason; the duplicate link stays in the history. | Yes |
| H34 | Finding claims (W5) | MVP: Closed claims list (outcome, final paid per cost type) and search by claim number for adjusters and the Manager; assignee column and filter on "All open claims", which fulfils H22's "claims per adjuster" (DOM-37, DOM-107). | Yes |
| H35 | Silent claims (W6) | Three new MVP flags: (g) no reserve set, (h) no follow-up date, (i) payment needs action (Failed with no retry, or Requested more than 2 days, business default per market). The "All open claims" summary shows unassigned Lodged claims separately (DOM-36, DOM-37, DOM-94). | Yes |
| H36 | Excess told to the customer (W8) | The Approved letter states the policy excess; a repairer payment advice shows invoice (gross), amount paid (net) and the balance to collect from the policyholder (DOM-77). | Yes |
| H37 | Close reasons (W10, F1) | Declined: decline reason from the list plus a customer-facing explanation; internal reasoning in a file note; the decline letter shows only the reason label and the customer explanation. Withdrawn: text only. Duplicate: original claim number plus text (DOM-02, DOM-76). | Yes |
| H38 | Claimant never replies (W11) | New decline reason `InformationNotProvided`; manual close only, no automatic closure (DOM-02). Not offered on India (IN) claims: a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect (H42). | Yes |
| H39 | Complaints body on the decline letter | Every Declined letter ends with one line naming the external complaints body for the claim's market: UK Financial Ombudsman Service, IE Financial Services and Pensions Ombudsman, FR Médiateur de l'Assurance, IN Insurance Ombudsman, AU AFCA, US state insurance department. MVP (DOM-76(b), DOM-77). | Yes |
| H40 | India dashboard tile | Keep the India tile (Stretch 1), labelled "IN open claims 30+ days since report (approximate)". The real 30-day clock starts at the final survey report or last necessary document, which the demo does not record (README note) (DOM-96, DOM-103). | Yes |
| H41 | India surveyor flag basis | The India motor surveyor flag (Stretch 4) checks the estimated loss before excess (Indemnity reserve plus the policy excess) against INR 50,000, "above" (DOM-102). | Yes |
| H42 | No India decline for missing documents | The decline reason `InformationNotProvided` is not available on India (IN) claims. This is a conservative demo choice, based on India's health-insurance rule (not rejecting a claim only for a missing document) and a press-reported 2024 general-insurance circular to the same effect. Other markets keep it (DOM-02, DOM-105). | Yes |
| H43 | Manager starting page | The Claims Manager's starting page is "All open claims" (DOM-63). | Yes |
| H44 | Payment approval (Stretch 2) | Approval needed if either the payment's net amount or the claim's paid plus committed total (Requested and Authorised, including this payment) reaches the market's threshold, at or above. Illustrative thresholds, adjustable by the business per market: GBP 5,000; EUR 6,000; INR 5,00,000; AUD 10,000; USD 7,500. Claims Manager only approves or rejects; rejecting needs a reason (10–1000 characters); the one exception to the Manager's read-only role; the requester never approves their own payment. Rejected is final and frees the committed amount; Authorised can be cancelled by the assignee with a reason. Approval travels with the claim on take over; no expiry in the demo; sending re-checks available to pay. No new flag. One tier only; the full authority matrix is described as production (§6, S7) (DOM-63, DOM-68, DOM-69, DOM-71, DOM-73). | Yes |
| H45 | Speed and supported browsers | Accepted as recommended; details in 00-system-design-notes.md. | Yes |
| H46 | Dashboard period | The dashboard period (reported date, default current month) applies only to measures of what happened in the period. Figures describing the open claims today ignore it, so older open claims, the 31–90 and over-90-day ageing groups and the full outstanding always show. Each figure that uses the period is marked (DOM-93, Stretch 1). | Yes |
| H47 | Reopen reasons on the dashboard | Reopen reasons are free text, so the quality tile lists each reopen with its reason and shows the total count, with the note that every reopen counts, including late invoice and closed in error. No reason categories (DOM-97, Stretch 1). | Yes |
| H48 | Meaning of the dashboard period | The period always means the claim's reported date, also for pick-up within 48 hours and failed payments; those tiles are labelled "claims reported in {period}" (DOM-93, H46). | Yes |
| H49 | Documents per repairer message | A repairer message can carry up to 3 documents, each following the normal document limits; the business may change the number. Too many is refused with "Attach up to 3 documents per message." and nothing is recorded (DOM-27, DOM-31). | Yes |
| H50 | Re-closing after a late invoice | A reopened claim that already has Indemnity paid above zero (net, Confirmed) can be approved again without any Indemnity left outstanding; reserve floors still apply and a reserve change is optional. Flag (g) does not apply to such a claim. Avoids a made-up Indemnity reserve just to re-close after paying a late Expense invoice (DOM-81, DOM-36(g), DOM-02, DOM-03). | Yes |
| H51 | Excess due but not deducted | When a claim has Indemnity paid or waiting (Requested or Confirmed) but its remaining excess is above zero, for example because the payment that took the excess failed or was cancelled after a later payment was requested without excess, the claim shows the warning "Excess {amount} not yet deducted. It comes off the next Indemnity payment or a retry." The close confirmation shows the same warning. Nothing is moved automatically and the warning never blocks closing; the normal closing rules still apply (DOM-88, DOM-91). | Yes |

Project, process and technical decisions (H15–H21, H52 and the technical parts of H7, H14, H24) are in 00-system-design-notes.md.

---

## Appendix A. Brief extract

Business statements only. Technical and process rows (B5, B6, B7, B11, B12, B13, B15, B16, B17, B20, B22–B25) are in 00-system-design-notes.md.

| # | Statement | Page | Business relevance |
|---|---|---|---|
| B1 | ProtectYou "processes **motor and property** claims" | 2 | Two lines of business. |
| B2 | "across **six markets**" | 2 | Markets not named; chosen in H30. |
| B3 | Adjusters today use "legacy screens, spreadsheets, and email threads" | 2 | The pain is fragmentation; one claim view and a clear history are the value. |
| B4 | Workbench is "a unified interface for **adjusters** to **manage their caseload**, **review claim details**, **update claim status**, **attach documents**, and **communicate with partner repairers**" | 2 | The five core capabilities; the partner repairer is the only named outside party. |
| B8 | Core entities prompt: "claim, claimant, policy, event, document" | 3 | All five are covered. |
| B9 | "What does a claims adjuster need to see to manage their workload effectively?" | 3 | Caseload and flags. |
| B10 | "What does the system need to know about **outstanding liability exposure**?" | 3 | Reserve, paid and outstanding per claim. |
| B14 | Walkthrough includes a "stakeholder scenario — panel plays a **claims adjuster or business stakeholder**" (10 min) | 3 | The business language must hold up with a real adjuster. |
| B18 | "What would you tackle first if you had more time?" | 3 | §6. |
| B19 | Guiding questions "are prompts — not a specification" | 3 | Our business choices must be justified. |
| B21 | "If you have questions, contact the hiring panel" | 3 | Open business facts are assumed and labelled. |

**Left open by the brief, and where it is settled:** O1 markets (H30); O2 roles beyond adjuster (DOM-63); O3 claim intake (H4); O4 payments (H26); O5 repairer communication (H10); O7 lifecycle (H9); O8 document types and size (DOM-25, DOM-27); O9 policy ownership (DOM-19); O10 third parties (S11). O6 (identity) is in the design notes.
