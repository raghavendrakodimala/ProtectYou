# Walkthrough script with stakeholder role-play

> Written from `specs/00-domain-rules.md` section 4.19 (DOM-59) and section 8, and `ui-spec.md` flows F-01 to F-08. Claim numbers are from the seed (`reseed`). Screen IDs (S-xx, D-xx) are from `ui-spec.md`. Do one dry run on the `Demo` host before the panel, because the seed dates are relative to the day you run `reseed`.

Audience: the hiring panel. Length: about 45 minutes plus questions.

## Before you start (5 minutes)

1. Run `reseed` (see README, "Host verbs"), then start the `Demo` host.
2. Open two browser windows side by side on `http://localhost:5080/`. Window 1: sign in as `adjuster.a`. Window 2: sign in as `adjuster.b`. A third private window is used for `manager` (read-only).
3. The shared password is the `Demo:Password` user-secret (or the `Demo__Password` environment variable). Do not display it on screen.
4. Run `reseed` again between rehearsals so dates and flags are true.

## Roles to play

| Person | Plays | Sign-in |
|---|---|---|
| Presenter | Adjuster A and Adjuster B | `adjuster.a`, `adjuster.b` |
| Panel member 1 | Claims Manager (business stakeholder) | `manager` |
| Panel member 2 | Claims team lead asking operational questions | any |
| Panel member 3 | Plays the policyholder/repairer (asks customer-side questions) | none |

## Timed script

| Min | Scenario | Claim | Expected screen | Flow |
|---|---|---|---|---|
| 0-5 | Sign in as `adjuster.a`; "My open claims" with flagged claims first | list | S-03 | F-01 |
| 5-10 | Triage and pick up an unassigned Lodged claim that is past 48 h; `adjuster.b` tries to pick up the same claim in window 2 and is refused | UK-MOT-000150 | S-04, D-01, then S-08 | F-01 |
| 10-15 | Approve an InAssessment claim; the Approved letter appears with the policy excess (AUD 600.00). Then show a claim approved with a coverage-override reason and an active alert | AU-MOT-000123; UK-MOT-000188 | D-04, S-08 Letters | F-02 |
| 15-20 | Set reserves per cost type (raise the Indemnity reserve of the approved claim); a reserve below what is already paid is refused | UK-MOT-000123; UK-PRP-000186 | D-09, S-08b | F-03 |
| 20-28 | Request an Indemnity payment to the repairer: gross, excess and net are shown; send; simulated bank rejection; retry; send | UK-MOT-000123 | D-10, S-09, D-13 | F-04 |
| 28-32 | Close as Settled once the payment is confirmed; then reopen a Declined claim after a complaint (the late-invoice case UK-MOT-000180 is already reopened) | UK-MOT-000123; IE-MOT-000170 | D-05, D-07, S-08 closed banner | F-05 |
| 32-35 | `adjuster.b` takes over a colleague's claim; then open a claim already taken over and show the former assignee in History | UK-MOT-000124; UK-MOT-000185 | D-08, S-08 History | F-06 |
| 35-38 | Two windows, same adjuster, stale change refused with the updated claim shown | any open claim | stale panel | F-07 |
| 38-45 | Manager: "All open claims", exposure summary per currency, flags, assignee filter; view only | list | S-05a, S-05b | F-08 |

## DOM-59 scenarios and where to show them

Claim numbers come from the seed (`src/backend/ProtectYou.Infrastructure/Seeding/SeedScenarioCatalogue.cs`).

| Scenario | Claim |
|---|---|
| Approved claim, excess untouched, Indemnity reserve GBP 3,000.00, nothing paid | UK-MOT-000123 |
| Approved with a coverage-override reason and an active coverage alert ("Who approved this and why?") | UK-MOT-000188 |
| Same policy, candidate for Duplicate | UK-MOT-000124 |
| Closed Settled, last assignee `adjuster.a`, excess fully used | UK-MOT-000101 |
| Pick-up overdue, unassigned Lodged; excess untouched | UK-MOT-000150 |
| AwaitingInformation with overdue follow-up | UK-MOT-000131 |
| Closed with a reply owed, in the last assignee's "My open claims" | UK-PRP-000144 |
| One claim per currency (AUD, USD, EUR) | AU-PRP-000140, US-PRP-000160, FR-PRP-000210 |
| INR grouping; IN motor above INR 50,000 and below it | IN-PRP-000301, IN-MOT-000201, IN-MOT-000202 |
| Declined claim to reopen after a complaint | IE-MOT-000170 |
| No reserve set | IE-MOT-000177 |
| Settled claim reopened for a late invoice | UK-MOT-000180 |
| Closed Withdrawn | UK-MOT-000190 |
| Closed Duplicate and its original with the duplicate entry | UK-MOT-000191, UK-MOT-000192 |
| Expense paid on an open claim | UK-PRP-000195 |
| Expense paid on a declined claim | IE-PRP-000196 |
| Requested payment older than 2 days | UK-MOT-000182 |
| Failed payment with no retry | UK-MOT-000183 |
| Cancelled payment | UK-MOT-000184 |
| Taken-over claim with the former assignee in history | UK-MOT-000185 |
| Close to using up its reserve (GBP 150.00 left) | UK-PRP-000186 |
| No follow-up date set | UK-MOT-000124 |
| BelowExcess decline | UK-MOT-000187 |
| Loss on the policy's expiry date (covered, no alert) | UK-MOT-000189 |
| Letters in a history: Approved (UK-MOT-000123), Declined (IE-MOT-000170), payment advice to a repairer with the balance to collect (UK-MOT-000180) | as listed |
| Both lines, every market, two sharing a currency (IE, FR), two adjusters, one Manager | all |

## Stakeholder role-play

Panel members ask the question; the presenter shows the screen or states the gap. Every question from the domain rules section 8 appears once.

| Question | Show |
|---|---|
| "How do I contact the claimant?" | Letters go automatically on approval, decline and payment; file notes otherwise. A simulated claimant email (S3) is also available once merged. Show S-08 Letters and Notes. |
| ""Why can't I pay before approval?" | Interim indemnity is Later. Expense (a surveyor) can be paid during assessment: show UK-PRP-000195. |
| "The repairer collects the excess." | The excess comes off the first Indemnity payment; we pay the repairer net. Show UK-MOT-000123, D-10 with gross, excess and net, then the repairer's advice showing the balance to collect. |
| Customer: "Why do I have to pay the garage? Nobody told me about an excess." | The Approved letter states the policy excess. Show the Approved letter on UK-MOT-000123. |
| "The claim is below the excess." | Close as Declined (BelowExcess) without approving; if found after approval the payment is refused as absorbed by the excess. Show UK-MOT-000187. |
| "The claimant never sends what we asked for." | Close as Declined (InformationNotProvided) with a customer explanation, never automatically. Show UK-MOT-000131. On an India claim the reason is not offered (H42): decide on the facts. |
| "How does the customer complain about a decline?" | The Declined letter ends with a line naming the complaints body for the market. Show the Declined letter on IE-MOT-000170. |
| "Give me one exposure figure for all six markets." | Totals are per currency by design; one figure needs an exchange policy and reporting currency (README next). Show S-05b. |
| "A storm caused hundreds of claims." | Stated gap: no catastrophe event yet (S17). |
| "My colleague is on leave." | Take over the claim with a reason. Follow-up date and waiting payments stay; history shows the former assignee. Reassignment by a team lead is a gap (S16). Show D-08. |
| "I closed this as a duplicate by mistake." | Reopen with a reason such as "closed in error"; the duplicate link stays. Show UK-MOT-000191. |
| "How do I find a closed claim?" | Search by claim number or use the Closed claims list with outcome and final paid per cost type (S-06). |
| "Can we review reserve adequacy?" | The reserve movement history supports it later. Show the reserve movements on S-08. |
| "Who approved this and why?" | The audit record and the coverage-override reason. Show UK-MOT-000123 History. |
| "Who signs off a large payment?" | Payments at or above the currency threshold wait for the Claims Manager (S2). Show Approvals (see "If time allows"). |
| "What about tax on repair invoices?" | Not guessed; a gap (DOM-104, S21). |
| "Total loss and salvage?" | Gap S15. |
| "A complaint overturned a decline." | Find IE-MOT-000170 by claim number, reopen, then close as Settled. |
| Business stakeholder: ageing, service levels, reopen rates | Use the Manager Dashboard (S1) for ageing, service levels and reopen rate, or "All open claims" (below). |
| "I typed the wrong payment amount." | Cancel while Requested; the confirmation shows gross, excess and net. If Confirmed, file note only; finance recovers outside the workbench. Void payment is README next. |

### Manager "All open claims" segment (5 minutes)

Sign in as `manager`. The starting page is "All open claims" (S-05a). Show outstanding per currency, market, line and cost type, counts by status and flag, the number of unassigned Lodged claims, and claims per adjuster through the assignee column and filter. Open S-06 for closed files. Point out that every action button is absent: the Manager is read-only. Then answer "Give me one exposure figure for all six markets." from S-05b.

## If time allows (optional, not part of the 45 minutes)

- Sign in as `manager`, open **Dashboard**: ageing buckets and per-currency totals (answers the ageing and reopen-rate questions above).
- Open **Approvals**: UK-MOT-000193 (net GBP 6,000.00) and UK-MOT-000194 (claim total over GBP 5,000.00) wait for approval; reject one with a reason.
- On an IN motor claim above INR 50,000.00 (Indemnity reserve plus excess) point out the surveyor advisory chip. Claimant email (S3) is simulated: nothing is delivered.
