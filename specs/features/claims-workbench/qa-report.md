# QA report: stretch features S1–S4

qa-automation-tester, 2026-12-18. Branch `phase-3/implementation`. This is a black-box check of US-65 to US-69 against `requirements.md`. The MVP was verified during Phase 3: Playwright 322/322 on both browsers, recorded in `tasks.md`.

**Verdict at the first pass: PASS WITH GAPS**, with no functional defects. Some acceptance criteria had no automated test; they were closed afterwards. **Final verdict: PASS** (see "Gap closure").

## Runs

- Front-end build and the backend Release build passed (0 warnings).
- Playwright, using the reseeded Demo database: **60 passed, 0 failed, 0 flaky** in 4.6 minutes. That is 30 tests on each of Chromium and Edge.

| Spec (`tests/e2e/`) | Chromium | Edge |
|---|---|---|
| dashboard.spec.ts | 6/6 | 6/6 |
| approvals.spec.ts | 4/4 | 4/4 |
| claimant-email.spec.ts | 3/3 | 3/3 |
| surveyor-advisory.spec.ts | 3/3 | 3/3 |
| manager.spec.ts | 14/14 | 14/14 |

- Manual API probes on the Demo build: 8 probes. Each returned the status, code and exact message text the requirements give, and the claim versions did not change. The probes covered:
  - the approvals queue contents and triggers (AC-66.1, AC-66.3);
  - close with a payment awaiting approval returns 409 `PAYMENT_PENDING` (AC-67.6);
  - deciding a Confirmed payment returns 409 `PAYMENT_NOT_AWAITING_APPROVAL` (AC-66.10);
  - a 9-character reject reason returns 422 `REJECT_REASON_REQUIRED` (AC-66.8);
  - send before approval returns 409 `APPROVAL_REQUIRED` (AC-67.1);
  - a Manager claimant email returns 403 `ROLE_NOT_PERMITTED`;
  - the dashboard IN/Motor filter (AC-65.2);
  - the surveyor advisory on IN-MOT-000201/000202, which is not a flag (AC-69.1, AC-69.2, AC-69.6).

## Coverage

All of US-65 to US-69 is covered by end-to-end, integration or domain tests, with these exceptions.

**Coverage gaps (no automated test before this report):**
- AC-66.5: thresholds per currency (EUR, INR, AUD and USD), at the threshold and one minor unit below.
- AC-67.5: reserve floor with an Authorised payment.
- AC-67.7: take-over keeps payments awaiting approval and Authorised payments as they are.
- AC-67.8: available-to-pay re-check when an Authorised payment is sent.
- AC-67.9: a Rejected payment survives close and reopen.
- AC-69.5: approve, pay and close are unchanged on an advised claim.
- Boundaries: AC-65.6 (ages 7/8, 30/31, 90/91), AC-65.7 (3 of 4), AC-65.8 (non-zero counts), AC-65.9 (30 vs 31 days), AC-66.8 (reasons of 10 and 1000 characters).
- AC-67.10 (approvals do not expire): passive; covered later (see "Gap closure").

**Test hygiene:** QA-S-01. `tests/e2e/approvals.spec.ts:117` is titled with AC-67.2 but verifies AC-66.9 / EC-54.

## Follow-up

The tests for the gaps above and the QA-S-01 title fix were added; see "Gap closure" below.

## Gap closure

On 2026-12-18 tests were added at the cheapest level that exercises each behaviour. No product defect was found.

| AC | Test |
|---|---|
| 66.5 | INT `ApprovalCoverageTests`: each market (GBP, EUR, INR, AUD, USD) at the shipped threshold waits for the Manager, and one minor unit below does not. Both bind the real `appsettings.json`. A third test fails if the five shipped thresholds change. |
| 66.8 | INT `ApprovalCoverageTests` over E44: reasons of 0, 9 and 1001 characters are refused; 10 and 1000 characters are accepted. |
| 67.5 | DOM `PaymentApprovalCoverageTests`: an Authorised payment lowers available-to-pay. A reserve of 5,999.99 is refused with `RESERVE_BELOW_FLOOR` (floor 6,000.00); a reserve exactly at the floor is accepted. |
| 67.7 | DOM: take-over keeps Authorised and awaiting payments as they are. The new assignee can send; the former assignee gets `NOT_ASSIGNEE` on send and cancel. |
| 67.8 | DOM: sending an Authorised payment re-checks available-to-pay. It is refused with `PAYMENT_EXCEEDS_OUTSTANDING` and the payment stays Authorised. |
| 67.9 | DOM: a Rejected payment is unchanged through close and reopen, and a new request meets the threshold. |
| 69.5 | INT `SurveyorAdvisoryCoverageTests`: on IN-MOT-000201 the assignee approves, pays and closes with no surveyor fact. |
| 65.6–65.9 | INT `DashboardBoundaryTests`: ages 7/8, 30/31 and 90/91; 3 of 4 pick-ups reads 75%; non-zero pick-up and follow-up counts; the India 30-day settlement boundary. |
| QA-S-01 | `approvals.spec.ts` now cites AC-66.9. |

Re-run after the merge:
- Domain tests: 1509 passed.
- Affected integration groups: 380 passed.
- Approvals Playwright spec: 4 passed on Chromium.

Later the same day AC-67.10 (approvals do not expire) was also covered:
- INT `ApprovalNoExpiryTests`: after 5 days on the test clock the payment is still awaiting approval and in the E42 queue; only the US-52 flag `PaymentNeedsAction` applies; the Manager can still approve.
- DOM `PaymentApprovalNoExpiryTests`: after 3, 30 and 400 days the payment can still be approved, and after 30 days it can still be rejected.

**Final verdict: PASS.** Every acceptance criterion of US-65 to US-69 now has an automated test.
