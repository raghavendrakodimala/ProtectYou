/**
 * T10.05 (3 of 3): the H51 "excess not yet deducted" warning. US-30 (AC-30.3), US-42 (AC-42.1, AC-42.2); D-05 step 2.
 *
 * AC-30.3 in two parts, so that no claim is spoilt:
 *
 * 1. UK-MOT-000123 (baseline as in refusals.spec.ts, GBP 500.00 excess): payment A (gross 1,500.00, excess 500.00)
 *    and payment B (gross 800.00, excess 0.00) are Requested; A fails; the warning shows on the claim and in
 *    D-05 step 2 with "Close claim" still enabled; once B is cancelled the warning is gone. Nothing is sent.
 * 2. FR-PRP-000210 (open French property claim, EUR 200.00 excess): the same set-up, then B is sent and
 *    Confirmed, the warning still shows, a mistaken-payment file note is recorded (AC-42.1), only Settled can
 *    close the claim (AC-42.2), and the claim is closed as Settled with the warning on screen. The claim is
 *    reopened at the end (it is closed only for the length of the test); a repeat starts by reopening it.
 *    Each pass leaves one more Failed payment and one more file note; the figures asserted do not depend on them.
 */
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures';
import {
  Actor, ClaimSummary, claimUrl, dialog, repairerId, requestIndemnityPayment, resetApprovedBaseline,
  snackbar, startSignedIn, t, transferCard,
} from './helpers/t10-05-refusals';

const UK = 'UK-MOT-000123';
const FR = 'FR-PRP-000210';
const REASON = 'T10.05 end-to-end set-up of a known state';

let a: Actor;

test.describe.configure({ mode: 'serial' });

test.beforeEach(async ({ request }) => {
  a = await Actor.signIn(request, 'adjuster.a');
});

/** The H51 warning text with the amount filled in as the claim page formats it, for a loose match. */
function warningWith(amount: string): RegExp {
  return new RegExp(`Excess .*${amount.replace('.', '\\.')}.* not yet deducted\\. It comes off the next Indemnity payment or a retry\\.`);
}

async function openCloseSettledStep2(page: Page, claimNumber: string) {
  await page.locator('.py-claim-header__close').click();
  await page.getByRole('menuitem', { name: t('enum.claimAction.CloseSettled') }).click();
  const d = dialog(page);
  await expect(d.getByRole('heading', { name: t('claim.dialogs.closeClaim.title', { claimNumber }) })).toBeVisible();
  await d.locator('.py-close-claim__review').click();
  await expect(d.getByRole('heading', { name: t('claim.dialogs.closeClaim.titleConfirm', { claimNumber }) })).toBeVisible();
  return d;
}

test.describe('AC-30.3 part 1: the warning on a claim that stays open (UK-MOT-000123)', () => {
  test.beforeEach(async () => {
    await resetApprovedBaseline(a, UK, '3000.00');
  });
  test.afterEach(async () => {
    await resetApprovedBaseline(a, UK, '3000.00');
  });

  test('no warning at the baseline; warning on the claim and in D-05 step 2 once A fails and B waits; gone when B is cancelled', async ({ page }) => {
    const repairer = await repairerId(a, 'UK', 'Northside Motors');

    // Baseline: nothing waiting, no warning (it is not an eighth flag, and nothing is stored).
    const baseline = await a.claim(UK);
    expect(baseline.excessNotYetDeducted).toBeNull();
    await startSignedIn(page, a);
    await page.goto(claimUrl(UK));
    await expect(page.locator('.py-claim-header__warning')).toHaveCount(0);

    // Payment A takes the whole excess; payment B has none; A is then rejected by the bank.
    const first = await requestIndemnityPayment(a, UK, repairer, '1500.00');
    const second = await requestIndemnityPayment(a, UK, repairer, '800.00');
    const bBefore = second.summary.payments.find((p) => p.paymentNumber === second.paymentNumber)!;
    expect(Number(bBefore.excessApplied.amount)).toBe(0);
    await a.mustCommand(UK, `payments/${first.paymentNumber}/simulate-rejection`, null);

    const after = await a.claim(UK);
    expect(Number(after.policy.remainingExcess.amount)).toBe(500);
    const bAfter = after.payments.find((p) => p.paymentNumber === second.paymentNumber)!;
    expect(bAfter.status).toBe('Requested');
    expect(bAfter.excessApplied.amount).toBe(bBefore.excessApplied.amount);
    expect(bAfter.net.amount).toBe(bBefore.net.amount);
    expect(Number(after.excessNotYetDeducted?.amount)).toBe(500);
    // Not an eighth flag: only the payment-needs-action flag is raised by the failure.
    expect(after.flags).toContain('PaymentNeedsAction');

    // On the claim.
    await page.reload();
    const claimWarning = page.locator('.py-claim-header__warning');
    await expect(claimWarning).toBeVisible();
    await expect(claimWarning).toContainText(warningWith('500.00'));

    // In D-05 step 2, with Confirm still enabled (the warning never blocks).
    const d = await openCloseSettledStep2(page, UK);
    await expect(d.locator('.py-close-claim__warning')).toContainText(warningWith('500.00'));
    await expect(d.getByRole('button', { name: t('claim.dialogs.closeClaim.confirm'), exact: true })).toBeEnabled();
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toBeHidden();

    // Once B is cancelled nothing is waiting or Confirmed, so the warning goes.
    await a.mustCommand(UK, `payments/${second.paymentNumber}/cancel`, { reason: 'Cancelled to clear the warning' });
    expect((await a.claim(UK)).excessNotYetDeducted).toBeNull();
    await page.reload();
    await expect(page.locator('.py-claim-header__warning')).toHaveCount(0);
  });
});

test.describe('AC-30.3 part 2, AC-42.1, AC-42.2: send, mistaken payment and close with the warning (FR-PRP-000210)', () => {
  /** Reopen if closed, make A the assignee, cancel anything waiting, reserve = paid + 3,000.00, Approved. */
  async function prepare(): Promise<ClaimSummary> {
    let s = await a.claim(FR);
    if (s.status === 'Closed') s = await a.mustCommand(FR, 'reopen', { reason: REASON });
    if (s.assignee?.id !== a.session.user.id) s = await a.mustCommand(FR, 'take-over', { reason: REASON });
    for (const p of s.payments.filter((x) => x.status === 'Requested')) {
      s = await a.mustCommand(FR, `payments/${p.paymentNumber}/cancel`, { reason: REASON });
    }
    const reserve = (Number(s.financials.indemnity.paid.amount) + 3000).toFixed(2);
    if (Number(s.financials.indemnity.reserve.amount) !== Number(reserve)) {
      s = await a.mustCommand(FR, 'reserves', { costType: 'Indemnity', newTotal: reserve, reason: REASON });
    }
    if (s.status === 'InAssessment') s = await a.mustCommand(FR, 'approve', { coverageOverrideReason: null });
    expect(s.status).toBe('Approved');
    return s;
  }

  test.afterAll(async ({ request }) => {
    // Leave the claim open and assigned to Adjuster A, as the seed has it.
    const actor = await Actor.signIn(request, 'adjuster.a');
    const s = await actor.claim(FR);
    if (s.status === 'Closed') await actor.mustCommand(FR, 'reopen', { reason: REASON });
  });

  test('B is sent and Confirmed, the warning stays, the mistake is noted, only Settled is offered, and the claim closes', async ({ page }) => {
    const start = await prepare();
    expect(Number(start.policy.remainingExcess.amount)).toBe(200);
    expect(start.excessNotYetDeducted).toBeNull();
    const repairer = await repairerId(a, 'FR', 'Atelier Habitat Solene');

    const first = await requestIndemnityPayment(a, FR, repairer, '1500.00');
    const second = await requestIndemnityPayment(a, FR, repairer, '800.00');
    await a.mustCommand(FR, `payments/${first.paymentNumber}/simulate-rejection`, null);
    const failedState = await a.claim(FR);
    expect(Number(failedState.policy.remainingExcess.amount)).toBe(200);
    expect(Number(failedState.excessNotYetDeducted?.amount)).toBe(200);

    await startSignedIn(page, a);

    await test.step('B is sent on the transfer page and becomes Confirmed with a SIM- reference', async () => {
      await page.goto(`/claims/${FR}/transfer`);
      await transferCard(page, second.paymentNumber).locator('.py-transfer-card__send').click();
      const d = dialog(page);
      await expect(d.getByRole('heading', { name: t('claim.dialogs.sendPayment.title', { number: second.paymentNumber }) })).toBeVisible();
      await d.getByRole('button', { name: t('claim.dialogs.sendPayment.confirm'), exact: true }).click();
      await expect(snackbar(page)).toContainText(t('announce.paymentSent', { paymentNumber: second.paymentNumber }));
    });

    const confirmed = await a.claim(FR);
    const sent = confirmed.payments.find((p) => p.paymentNumber === second.paymentNumber)!;
    expect(sent.status).toBe('Confirmed');
    expect(sent.reference ?? '').toMatch(/^SIM-/);
    // The warning is still shown: B had no excess, so the 200.00 is still owed.
    expect(Number(confirmed.excessNotYetDeducted?.amount)).toBe(200);

    await test.step('AC-30.3 the warning is on the claim after the send', async () => {
      await page.goto(claimUrl(FR));
      await expect(page.locator('.py-claim-header__warning')).toContainText(warningWith('200.00'));
    });

    await test.step('AC-42.1 recording the Confirmed payment as made in error adds the fixed file note and changes nothing paid', async () => {
      const paidBefore = confirmed.financials.indemnity.paid.amount;
      await page.goto(claimUrl(FR, 'payments'));
      await page.getByRole('button', { name: t('claim.sections.payments.rowMenu', { number: second.paymentNumber }) }).click();
      await page.getByRole('menuitem', { name: t('claim.sections.payments.recordAsMadeInError') }).click();
      const d = dialog(page);
      const reference = sent.reference;
      await expect(d.getByRole('textbox')).toHaveValue(`payment ${reference} recorded in error; finance to recover`);
      await d.getByRole('button', { name: t('claim.dialogs.fileNote.confirm'), exact: true }).click();
      await expect(snackbar(page)).toContainText('File note added.');
      const after = await a.claim(FR);
      expect(after.financials.indemnity.paid.amount).toBe(paidBefore);
      expect(after.payments.find((p) => p.paymentNumber === second.paymentNumber)?.status).toBe('Confirmed');
    });

    await test.step('AC-42.2 only the Settled outcome is accepted (figure-dependent guard: the server refuses the others)', async () => {
      // allowedActions does not pre-check figures (LLD-2.6), so Declined is listed but the close is refused with OUTCOME_MISMATCH.
      const refused = await a.command<{ code: string }>(FR, 'close', {
        outcome: 'Withdrawn', declineReason: null, customerExplanation: null, text: 'Withdrawn after a mistaken payment', originalClaimNumber: null,
      });
      expect(refused.status).toBe(422);
      expect(refused.body.code).toBe('OUTCOME_MISMATCH');
      expect((await a.claim(FR)).allowedActions).toContain('CloseSettled');
    });

    await test.step('AC-30.3 the claim closes as Settled with the warning in D-05 step 2', async () => {
      await page.goto(claimUrl(FR));
      const d = await openCloseSettledStep2(page, FR);
      await expect(d.locator('.py-close-claim__warning')).toContainText(warningWith('200.00'));
      const confirm = d.getByRole('button', { name: t('claim.dialogs.closeClaim.confirm'), exact: true });
      await expect(confirm).toBeEnabled();
      await confirm.click();
      await expect(snackbar(page)).toContainText(t('claim.dialogs.closeClaim.success', { claimNumber: FR, outcome: t('enum.closureOutcome.Settled') }));
      const closed = await a.claim(FR);
      expect(closed.status).toBe('Closed');
    });
  });
});
