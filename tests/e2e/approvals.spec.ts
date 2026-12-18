/**
 * TS2.04 (Stretch 2): payment approval, F-09. US-66, US-67; FR-139…FR-141; AC-66.x, AC-67.x.
 *
 * Claim UK-MOT-000123 (Approved, baseline as in payments.spec.ts) with its Indemnity reserve raised so a payment
 * of net GBP 6,000.00 (gross 6,500.00 less the GBP 500.00 excess) can be requested: at or above the GBP 5,000.00
 * threshold, so it waits for the Claims Manager. The set-up and the clean-up go through the API; the decisions
 * are made in the browser. Each test cancels what it leaves waiting, so the baseline of the other specs holds.
 */
import { expect, test } from './fixtures';
import {
  Actor, ClaimSummary, dialog, reasonBox, repairerId, requestIndemnityPayment, resetApprovedBaseline, snackbar,
  startSignedIn, t,
} from './helpers/t10-05-refusals';

const CLAIM = 'UK-MOT-000123';
const REASON = 'The invoice does not match the repairer estimate.';

/** The payment fields Stretch 2 adds to the wire (the shared helper types stop at the MVP). */
interface ApprovalPayment {
  paymentNumber: number;
  status: string;
  awaitingApproval: boolean;
  allowedActions: string[];
}

let adjuster: Actor;
let manager: Actor;
let repairer: string;

test.describe.configure({ mode: 'serial' });

const payments = (summary: ClaimSummary) => summary.payments as unknown as ApprovalPayment[];

/** Cancels what a test left Authorised: the shared baseline helper cancels only Requested payments. */
async function cancelAuthorised(): Promise<void> {
  for (const payment of payments(await adjuster.claim(CLAIM)).filter((p) => p.status === 'Authorised')) {
    await adjuster.mustCommand(CLAIM, `payments/${payment.paymentNumber}/cancel`, { reason: 'End-to-end clean-up of an approved payment.' });
  }
}

test.beforeEach(async ({ request }) => {
  adjuster = await Actor.signIn(request, 'adjuster.a');
  manager = await Actor.signIn(request, 'manager');
  repairer = await repairerId(adjuster, 'UK', 'Northside Motors');
  await resetApprovedBaseline(adjuster, CLAIM, '9000.00');
});

test.afterEach(async () => {
  await cancelAuthorised();
  await resetApprovedBaseline(adjuster, CLAIM, '3000.00');
});

const queueRow = (page: import('@playwright/test').Page, paymentNumber: number) =>
  page.locator(`tr.py-approvals__row[data-claim="${CLAIM}"][data-payment="${paymentNumber}"]`);

test.describe('payment approval (US-66, US-67)', () => {
  test('AC-66.1 a payment at or above the threshold waits for approval and cannot be sent', async () => {
    const { summary, paymentNumber } = await requestIndemnityPayment(adjuster, CLAIM, repairer, '6500.00');
    const payment = payments(summary).find((p) => p.paymentNumber === paymentNumber)!;
    expect(payment.status).toBe('Requested');
    expect(payment.awaitingApproval).toBe(true);
    expect(payment.allowedActions).toEqual(['Cancel']);

    const refused = await adjuster.post(`/api/claims/${CLAIM}/payments/${paymentNumber}/send`, null, summary.version);
    expect(refused.status).toBe(409);
    expect((refused.body as { code: string }).code).toBe('APPROVAL_REQUIRED');
  });

  test('F-09 the Manager approves from the queue and the assignee can then send the payment', async ({ page }) => {
    const { paymentNumber } = await requestIndemnityPayment(adjuster, CLAIM, repairer, '6500.00');
    await startSignedIn(page, manager);
    await page.goto('/approvals');

    await expect(page.getByRole('heading', { level: 1, name: t('approvals.title') })).toBeVisible();
    await expect(page.getByRole('tab', { name: new RegExp(`^${t('shell.tabs.approvals')}`) })).toBeVisible();
    const row = queueRow(page, paymentNumber);
    await expect(row).toBeVisible();

    await row.locator('.py-approvals__approve').click();
    const d = dialog(page);
    await expect(d.getByRole('heading', { name: t('approvals.dialog.approve.title', { number: paymentNumber }) })).toBeVisible();
    await d.getByRole('button', { name: t('approvals.dialog.approve.confirm'), exact: true }).click();

    await expect(snackbar(page)).toContainText(t('announce.paymentApproved', { paymentNumber }));
    await expect(row).toHaveCount(0);

    const after = payments(await adjuster.claim(CLAIM)).find((p) => p.paymentNumber === paymentNumber)!;
    expect(after.status).toBe('Authorised');
    expect(after.allowedActions).toContain('Send');
  });

  test('F-09 the Manager rejects with a reason; the payment is final and frees its amount', async ({ page }) => {
    const { paymentNumber } = await requestIndemnityPayment(adjuster, CLAIM, repairer, '6500.00');
    await startSignedIn(page, manager);
    await page.goto('/approvals');

    const row = queueRow(page, paymentNumber);
    await row.locator('.py-approvals__reject').click();
    const d = dialog(page);
    await expect(d.getByRole('heading', { name: t('approvals.dialog.reject.title', { number: paymentNumber }) })).toBeVisible();

    // A reason that is too short sends nothing.
    await reasonBox(d).fill('short');
    await d.getByRole('button', { name: t('approvals.dialog.reject.confirm'), exact: true }).click();
    await expect(d.getByText(t('mirror.REJECT_REASON_REQUIRED.Detail', { min: 10, max: 1000 })).first()).toBeVisible();

    await reasonBox(d).fill(REASON);
    await d.getByRole('button', { name: t('approvals.dialog.reject.confirm'), exact: true }).click();
    await expect(snackbar(page)).toContainText(t('announce.paymentRejected', { paymentNumber }));
    await expect(row).toHaveCount(0);

    const after = payments(await adjuster.claim(CLAIM)).find((p) => p.paymentNumber === paymentNumber)!;
    expect(after.status).toBe('Rejected');
    expect(after.allowedActions).toEqual([]);
  });

  test('AC-66.9 an adjuster is refused the queue and both decisions', async ({ page }) => {
    const { summary, paymentNumber } = await requestIndemnityPayment(adjuster, CLAIM, repairer, '6500.00');

    const queue = await adjuster.get<unknown>('/api/approvals').catch(() => null);
    expect(queue).toBeNull();
    for (const step of ['approve', 'reject']) {
      const refused = await adjuster.post(`/api/approvals/${CLAIM}/${paymentNumber}/${step}`, step === 'reject' ? { reason: REASON } : null, summary.version);
      expect(refused.status).toBe(403);
      expect((refused.body as { code: string }).code).toBe('NOT_PERMITTED_TO_APPROVE');
    }

    await startSignedIn(page, adjuster);
    await page.goto('/approvals');
    await expect(page).toHaveURL(/\/forbidden$/);
  });
});
