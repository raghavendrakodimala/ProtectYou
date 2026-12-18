/**
 * T10.05 (2 of 3): failure and retry, cancel. US-39, US-40, US-36 (retry figures); AC-27.1 on the cancel reason.
 *
 * Claim UK-MOT-000123, baseline as in refusals.spec.ts. No test sends a payment to Confirmed here: a Confirmed
 * Indemnity payment would take the policy excess for good and break the AC-34.x/AC-36.x baseline for every other
 * spec and for the second browser project. Sending is covered where the claim is expendable (excess-warning.spec.ts).
 */
import { expect, test } from './fixtures';
import {
  Actor, REFUSAL, claimUrl, confirmRequestPayment, dialog, openCancelDialog, reasonBox, repairerId,
  requestIndemnityPayment, resetApprovedBaseline, simulateRejection, snackbar, startSignedIn, t, transferCard,
} from './helpers/t10-05-refusals';

const CLAIM = 'UK-MOT-000123';
const transferUrl = `/claims/${CLAIM}/transfer`;

let a: Actor;
let repairer: string;

test.describe.configure({ mode: 'serial' });

test.beforeEach(async ({ request }) => {
  a = await Actor.signIn(request, 'adjuster.a');
  repairer = await repairerId(a, 'UK', 'Northside Motors');
  await resetApprovedBaseline(a, CLAIM, '3000.00');
});

test.afterEach(async () => {
  await resetApprovedBaseline(a, CLAIM, '3000.00');
});

const amount = (m: { amount: string }) => Number(m.amount);

test.describe('simulated bank rejection (US-39)', () => {
  test('AC-39.1 the rejection control is labelled as a demo control', async ({ page }) => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await startSignedIn(page, a);
    await page.goto(transferUrl);

    const card = transferCard(page, paymentNumber);
    await expect(card.getByText(t('transfer.card.demoControl'))).toBeVisible();
    await expect(card.getByRole('button', { name: t('transfer.card.simulateRejection') })).toBeVisible();
    await expect(page.getByText(t('transfer.banner'))).toBeVisible();
  });

  test('AC-39.2 a rejected payment is Failed, frees its net and excess, records no advice and raises the flag', async ({ page }) => {
    const { summary: requested, paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    const waiting = requested.payments.find((p) => p.paymentNumber === paymentNumber);
    expect(amount(waiting!.excessApplied)).toBe(500);
    expect(amount(waiting!.net)).toBe(1000);
    expect(amount(requested.financials.indemnity.availableToPay)).toBe(2000);
    expect(amount(requested.policy.remainingExcess)).toBe(0);

    await startSignedIn(page, a);
    await page.goto(transferUrl);
    await simulateRejection(page, paymentNumber);
    await expect(snackbar(page)).toContainText(t('announce.paymentRejectionSimulated', { paymentNumber }));

    const after = await a.claim(CLAIM);
    expect(after.payments.find((p) => p.paymentNumber === paymentNumber)?.status).toBe('Failed');
    expect(amount(after.financials.indemnity.availableToPay)).toBe(3000);
    expect(amount(after.policy.remainingExcess)).toBe(500);
    expect(after.flags).toContain('PaymentNeedsAction');
    // No payment advice for a payment that never went out.
    expect(after.sectionCounts.letters).toBe(requested.sectionCounts.letters);
  });

  test('AC-39.3 a Failed payment cannot be sent and stays Failed', async () => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await a.mustCommand(CLAIM, `payments/${paymentNumber}/simulate-rejection`, null);

    const send = await a.command<{ code: string; detail: string }>(CLAIM, `payments/${paymentNumber}/send`, null);
    expect(send.status).toBe(409);
    expect(send.body.code).toBe('PAYMENT_INVALID_TRANSITION');
    expect(send.body.detail).toBe(REFUSAL.paymentFinal('Failed'));
    expect((await a.claim(CLAIM)).payments.find((p) => p.paymentNumber === paymentNumber)?.status).toBe('Failed');
  });

  test('AC-39.4 Retry on the failed payment records a linked Requested payment and clears the flag', async ({ page }) => {
    const { paymentNumber: failed } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await a.mustCommand(CLAIM, `payments/${failed}/simulate-rejection`, null);
    expect((await a.claim(CLAIM)).flags).toContain('PaymentNeedsAction');

    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM, 'payments'));
    await page.getByRole('button', { name: t('claim.sections.payments.rowMenu', { number: failed }) }).click();
    await page.getByRole('menuitem', { name: t('claim.sections.payments.retry') }).click();

    const d = dialog(page);
    await expect(d.getByRole('heading', { name: t('claim.dialogs.requestPayment.retryTitle', { number: failed }) })).toBeVisible();
    await expect(d.getByText(t('claim.dialogs.requestPayment.retryBanner', { number: failed }))).toBeVisible();
    await d.locator('.py-request-payment__review').click();
    await expect(d.getByRole('heading', { name: t('claim.dialogs.requestPayment.retryTitleConfirm', { number: failed }) })).toBeVisible();
    await confirmRequestPayment(d);
    await expect(snackbar(page)).toContainText(/^\s*Payment #\d+ requested\.\s*$/);

    const after = await a.claim(CLAIM);
    const retry = after.payments.find((p) => p.retryOfPaymentNumber === failed);
    expect(retry?.status).toBe('Requested');
    const original = after.payments.find((p) => p.paymentNumber === failed);
    expect(original?.status).toBe('Failed');
    expect(original?.retriedByPaymentNumber).toBe(retry?.paymentNumber);
    // Earlier tests of this file leave other Failed payments that were never retried; the flag stays for those only.
    const otherUnretried = after.payments.some((p) => p.status === 'Failed' && p.retriedByPaymentNumber == null);
    expect(after.flags.includes('PaymentNeedsAction')).toBe(otherUnretried);
  });

  test('AC-39.4 a failed payment that was already retried cannot be retried again', async () => {
    const { paymentNumber: failed } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await a.mustCommand(CLAIM, `payments/${failed}/simulate-rejection`, null);
    await requestIndemnityPayment(a, CLAIM, repairer, '1500.00', failed);

    const again = await a.command<{ code: string; detail: string }>(CLAIM, 'payments', {
      costType: 'Indemnity', payeeType: 'Repairer', payeeId: repairer, expenseLabel: null,
      grossAmount: '1500.00', retryOfPaymentNumber: failed,
    });
    expect(again.status).toBe(422);
    expect(again.body.code).toBe('RETRY_TARGET_INVALID');
    expect(again.body.detail).toBe(REFUSAL.retryTarget);
  });

  test('AC-39.5 a new payment without Retry is not linked and the flag stays', async () => {
    const { paymentNumber: failed } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await a.mustCommand(CLAIM, `payments/${failed}/simulate-rejection`, null);
    const { summary, paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '900.00');

    const fresh = summary.payments.find((p) => p.paymentNumber === paymentNumber);
    expect(fresh?.retryOfPaymentNumber).toBeNull();
    expect(summary.payments.find((p) => p.paymentNumber === failed)?.retriedByPaymentNumber).toBeNull();
    expect(summary.flags).toContain('PaymentNeedsAction');
  });
});

test.describe('cancel a requested payment (US-40)', () => {
  test('AC-40.1 cancel with a reason frees the net and gives back the excess', async ({ page }) => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await startSignedIn(page, a);
    await page.goto(transferUrl);

    const d = await openCancelDialog(page, paymentNumber);
    await expect(d.getByText(/Cancelling frees net .+ and gives back excess .+\./)).toBeVisible();
    await reasonBox(d).fill('Wrong invoice amount entered');
    await d.getByRole('button', { name: t('claim.dialogs.cancelPayment.confirm'), exact: true }).click();
    await expect(snackbar(page)).toContainText(t('announce.paymentCancelled', { paymentNumber }));

    const after = await a.claim(CLAIM);
    expect(after.payments.find((p) => p.paymentNumber === paymentNumber)?.status).toBe('Cancelled');
    expect(amount(after.financials.indemnity.availableToPay)).toBe(3000);
    expect(amount(after.policy.remainingExcess)).toBe(500);
  });

  test('AC-27.1 a cancel reason of 9 characters is refused with the length text; the payment stays Requested', async ({ page }) => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await startSignedIn(page, a);
    await page.goto(transferUrl);

    const d = await openCancelDialog(page, paymentNumber);
    await reasonBox(d).fill('123456789');
    await d.getByRole('button', { name: t('claim.dialogs.cancelPayment.confirm'), exact: true }).click();
    await expect(d.getByText('Give a reason of 10–1000 characters.').first()).toBeVisible();
    await expect(d).toBeVisible();
    expect((await a.claim(CLAIM)).payments.find((p) => p.paymentNumber === paymentNumber)?.status).toBe('Requested');
  });

  test('AC-27.1 reason boundaries on cancel (API): 9 and 1001 refused, 10 and 1000 accepted', async () => {
    const one = await requestIndemnityPayment(a, CLAIM, repairer, '600.00');
    for (const length of [9, 1001]) {
      const refused = await a.command<{ code: string; detail: string }>(
        CLAIM, `payments/${one.paymentNumber}/cancel`, { reason: 'x'.repeat(length) });
      expect(refused.status, `length ${length}`).toBe(422);
      expect(refused.body.code).toBe('REASON_LENGTH_INVALID');
      expect(refused.body.detail).toBe('Give a reason of 10–1000 characters.');
    }
    const ok10 = await a.command(CLAIM, `payments/${one.paymentNumber}/cancel`, { reason: 'x'.repeat(10) });
    expect(ok10.status).toBe(200);

    const two = await requestIndemnityPayment(a, CLAIM, repairer, '600.00');
    const ok1000 = await a.command(CLAIM, `payments/${two.paymentNumber}/cancel`, { reason: 'y'.repeat(1000) });
    expect(ok1000.status).toBe(200);
  });

  test('AC-40.2 a Failed or Cancelled payment cannot be cancelled', async () => {
    const { paymentNumber: failed } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await a.mustCommand(CLAIM, `payments/${failed}/simulate-rejection`, null);
    const refusedFailed = await a.command<{ code: string; detail: string }>(
      CLAIM, `payments/${failed}/cancel`, { reason: 'Cancelling a failed payment' });
    expect(refusedFailed.status).toBe(409);
    expect(refusedFailed.body.code).toBe('PAYMENT_INVALID_TRANSITION');
    expect(refusedFailed.body.detail).toBe(REFUSAL.paymentFinal('Failed'));

    const { paymentNumber: cancelled } = await requestIndemnityPayment(a, CLAIM, repairer, '600.00');
    await a.mustCommand(CLAIM, `payments/${cancelled}/cancel`, { reason: 'Cancelled for this check' });
    // Cancelling a Cancelled payment is a natural no-op (LD-09, INV-32): 200, the current summary, no version bump.
    const before = await a.claim(CLAIM);
    const repeated = await a.command<{ version: number }>(
      CLAIM, `payments/${cancelled}/cancel`, { reason: 'Cancelling it a second time' });
    expect(repeated.status).toBe(200);
    expect(repeated.body.version).toBe(before.version);
  });

  test('AC-40.3 the same cancel repeated with its key returns the original result and changes nothing else', async () => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    const before = await a.claim(CLAIM);
    const key = globalThis.crypto.randomUUID();
    const path = `/api/claims/${CLAIM}/payments/${paymentNumber}/cancel`;
    const first = await a.post<{ version: number }>(path, { reason: 'Wrong invoice amount entered' }, before.version, key);
    const second = await a.post<{ version: number }>(path, { reason: 'Wrong invoice amount entered' }, before.version, key);

    expect(first.status).toBe(200);
    expect(second.status).toBe(200);
    expect(second.body.version).toBe(first.body.version);
    const after = await a.claim(CLAIM);
    expect(after.version).toBe(first.body.version);
    expect(after.payments.filter((p) => p.status === 'Cancelled' && p.paymentNumber === paymentNumber)).toHaveLength(1);
  });

  test('a cancel on a payment that changed meanwhile is refused in place and the dialog stays open', async ({ page }) => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    await startSignedIn(page, a);
    await page.goto(transferUrl);

    const d = await openCancelDialog(page, paymentNumber);
    await reasonBox(d).fill('Wrong invoice amount entered');
    // Someone else (the same person in another window) rejects the payment first; the open dialog is now stale.
    await a.mustCommand(CLAIM, `payments/${paymentNumber}/simulate-rejection`, null);
    await d.getByRole('button', { name: t('claim.dialogs.cancelPayment.confirm'), exact: true }).click();

    // The server's refusal (a stale version, or the payment now being final) is shown in place and the dialog stays open.
    await expect(d.locator('.py-refusal-alert, app-stale-change-panel').first()).toBeVisible();
    await expect(d).toBeVisible();
    expect((await a.claim(CLAIM)).payments.find((p) => p.paymentNumber === paymentNumber)?.status).toBe('Failed');
  });
});
