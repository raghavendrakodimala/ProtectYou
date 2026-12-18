/**
 * T10.05 (1 of 3): refusal paths. US-28, US-29, US-36; NFR-02 "E2E per refusal path".
 *
 * Claim UK-MOT-000123 (Approved, assigned to Adjuster A, excess GBP 500.00, Indemnity reserve GBP 3,000.00,
 * nothing paid; AC-34.x, AC-36.x). Every test starts from the same baseline through the API
 * (`resetApprovedBaseline`: A is the assignee, nothing waiting, reserve as the test needs) and never creates a
 * Confirmed payment, so the specs repeat and can run in both browser projects. They change one shared database,
 * so they must not run in parallel with other specs that touch UK-MOT-000123 (see the T10.05 report).
 */
import { expect, test } from './fixtures';
import {
  Actor, REFUSAL, claimUrl, confirmRequestPayment, dialog, fillGross, fillRequestPayment, refusalAlert,
  repairerId, requestIndemnityPayment, resetApprovedBaseline, snackbar, startSignedIn, t, takeOverInAlert,
} from './helpers/t10-05-refusals';

const CLAIM = 'UK-MOT-000123';
const REPAIRER = 'Northside Motors';
const GBP = 'GBP';

let a: Actor;
let b: Actor;
let manager: Actor;
let repairer: string;

test.describe.configure({ mode: 'serial' });

test.beforeEach(async ({ request }) => {
  a = await Actor.signIn(request, 'adjuster.a');
  b = await Actor.signIn(request, 'adjuster.b');
  manager = await Actor.signIn(request, 'manager');
  repairer = await repairerId(a, 'UK', REPAIRER);
  await resetApprovedBaseline(a, CLAIM, '3000.00');
});

test.afterEach(async () => {
  // Leave the claim as found: A assigned, nothing waiting.
  await resetApprovedBaseline(a, CLAIM, '3000.00');
});

test.describe('payment refusals in D-10 (US-36)', () => {
  test('AC-36.1 gross equal to the remaining excess is refused, nothing recorded', async ({ page }) => {
    const before = await a.claim(CLAIM);
    expect(Number(before.policy.remainingExcess.amount)).toBe(500);

    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM));
    const d = await fillRequestPayment(page, { repairerName: REPAIRER, gross: '500.00', currency: GBP });

    await expect(refusalAlert(d)).toContainText(REFUSAL.withinExcess);
    await expect(d.locator('.py-request-payment__confirm')).toBeDisabled();

    const after = await a.claim(CLAIM);
    expect(after.payments.length).toBe(before.payments.length);
    expect(Number(after.policy.remainingExcess.amount)).toBe(500);
  });

  test('AC-36.2 gross one cent above the remaining excess is accepted with net 0.01', async ({ page }) => {
    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM));
    const d = await fillRequestPayment(page, { repairerName: REPAIRER, gross: '500.01', currency: GBP });

    await expect(d.locator('.py-request-payment__excess')).toContainText('500.00');
    await expect(d.locator('.py-request-payment__net')).toContainText('0.01');
    await confirmRequestPayment(d);
    await expect(snackbar(page)).toContainText(/^\s*Payment #\d+ requested\.\s*$/);

    const after = await a.claim(CLAIM);
    const created = after.payments.filter((p) => p.status === 'Requested');
    expect(created).toHaveLength(1);
    expect(Number(created[0].excessApplied.amount)).toBe(500);
    expect(Number(created[0].net.amount)).toBeCloseTo(0.01, 2);
    expect(Number(after.policy.remainingExcess.amount)).toBe(0);
  });

  test('AC-36.3 zero gross is refused with the "more than zero" text, not the excess text', async ({ page }) => {
    const before = await a.claim(CLAIM);
    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM));
    const d = await fillRequestPayment(page, { repairerName: REPAIRER, gross: '0.00', currency: GBP });

    await expect(refusalAlert(d)).toContainText(REFUSAL.notPositive);
    await expect(refusalAlert(d)).not.toContainText(REFUSAL.withinExcess);

    const after = await a.claim(CLAIM);
    expect(after.payments.length).toBe(before.payments.length);
    expect(Number(after.policy.remainingExcess.amount)).toBe(Number(before.policy.remainingExcess.amount));
  });

  test('AC-36.3 a negative gross sent by any means is refused with the same text (EC-48)', async () => {
    const body = {
      costType: 'Indemnity', payeeType: 'Repairer', payeeId: repairer, expenseLabel: null,
      grossAmount: '-5.00', retryOfPaymentNumber: null,
    };
    const result = await a.command<{ code: string; detail: string }>(CLAIM, 'payments', body);
    expect(result.status).toBe(422);
    expect(result.body.code).toBe('PAYMENT_AMOUNT_NOT_POSITIVE');
    expect(result.body.detail).toBe(REFUSAL.notPositive);
  });

  test('AC-36.4 and AC-36.5 above available to pay: refused with the figures, then accepted after a reserve raise', async ({ page }) => {
    await a.mustCommand(CLAIM, 'reserves', { costType: 'Indemnity', newTotal: '1000.00', reason: 'Lowered for the AC-36.4 check' });

    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM));
    let d = await fillRequestPayment(page, { repairerName: REPAIRER, gross: '1600.00', currency: GBP });

    await expect(refusalAlert(d)).toContainText(
      REFUSAL.aboveAvailable('GBP 1,600.00', 'GBP 500.00', 'GBP 1,100.00', 'GBP 1,000.00'),
    );
    // The refusal offers the next step "Set reserve" (D-10 step 2).
    await expect(refusalAlert(d).getByRole('button', { name: t('claim.dialogs.requestPayment.setReserve') })).toBeVisible();
    expect((await a.claim(CLAIM)).payments.filter((p) => p.status === 'Requested')).toHaveLength(0);

    await a.mustCommand(CLAIM, 'reserves', { costType: 'Indemnity', newTotal: '1100.00', reason: 'Raised for the AC-36.5 check' });
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toBeHidden();
    await page.reload();
    d = await fillRequestPayment(page, { repairerName: REPAIRER, gross: '1600.00', currency: GBP });
    await confirmRequestPayment(d);
    await expect(snackbar(page)).toContainText(/^\s*Payment #\d+ requested\.\s*$/);

    const after = await a.claim(CLAIM);
    const created = after.payments.find((p) => p.status === 'Requested');
    expect(Number(created?.net.amount)).toBe(1100);
    expect(Number(after.financials.indemnity.availableToPay.amount)).toBe(0);
  });

  test('AC-36.6 net exactly equal to available to pay is accepted; one cent more is refused', async () => {
    await a.mustCommand(CLAIM, 'reserves', { costType: 'Indemnity', newTotal: '1000.00', reason: 'Lowered for the AC-36.6 check' });
    const body = (gross: string) => ({
      costType: 'Indemnity', payeeType: 'Repairer', payeeId: repairer, expenseLabel: null,
      grossAmount: gross, retryOfPaymentNumber: null,
    });

    const over = await a.command<{ code: string }>(CLAIM, 'payments', body('1500.01'));
    expect(over.status).toBe(422);
    expect(over.body.code).toBe('PAYMENT_EXCEEDS_OUTSTANDING');

    const exact = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    const created = exact.summary.payments.find((p) => p.paymentNumber === exact.paymentNumber);
    expect(Number(created?.net.amount)).toBe(1000);
    expect(Number(exact.summary.financials.indemnity.availableToPay.amount)).toBe(0);
  });
});

test.describe('PAYMENT_PENDING (EC-16, EC-17)', () => {
  test('a claim cannot go back to assessment while a payment is waiting', async ({ page }) => {
    await requestIndemnityPayment(a, CLAIM, repairer, '700.00');

    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM));
    await page.getByRole('button', { name: t('claim.header.moreActions') }).click();
    await page.getByRole('menuitem', { name: t('claim.header.backToAssessment') }).click();
    const d = dialog(page);
    await expect(d.getByRole('heading', { name: t('claim.dialogs.backToAssessment.title', { claimNumber: CLAIM }) })).toBeVisible();
    await d.getByRole('textbox', { name: /Reason/ }).fill('Checking the refusal while a payment waits');
    await d.getByRole('button', { name: t('claim.dialogs.backToAssessment.confirm') }).click();

    await expect(refusalAlert(d)).toContainText(REFUSAL.paymentPending);
    expect((await a.claim(CLAIM)).status).toBe('Approved');
  });

  test('closing with a waiting payment is refused with the same text (API)', async () => {
    await requestIndemnityPayment(a, CLAIM, repairer, '700.00');
    const result = await a.command<{ code: string; detail: string }>(CLAIM, 'close', {
      outcome: 'Settled', declineReason: null, customerExplanation: null, text: null, originalClaimNumber: null,
    });
    expect(result.status).toBe(409);
    expect(result.body.code).toBe('PAYMENT_PENDING');
    expect(result.body.detail).toBe(REFUSAL.paymentPending);
  });
});

test.describe('NOT_ASSIGNEE and take over (US-28, US-29)', () => {
  test('AC-28.1 a colleague sees who owns the claim, with "Take over…" and no change controls', async ({ page }) => {
    await startSignedIn(page, b);
    await page.goto(claimUrl(CLAIM));

    await expect(page.getByText(t('claim.header.nonAssignee', { name: a.displayName }))).toBeVisible();
    await expect(page.locator('.py-claim-header__non-assignee').getByRole('button', { name: t('claim.header.takeOver') })).toBeVisible();
    await expect(page.locator('.py-action-SetReserve')).toHaveCount(0);
    await expect(page.locator('.py-action-RequestIndemnityPayment')).toHaveCount(0);
    // Notes, messages and documents stay available to the colleague (AC-28.1 text, AC-28.2).
    await expect(page.locator('.py-action-AddFileNote')).toBeVisible();
  });

  test('AC-28.1 a payment command by a non-assignee is refused naming the assignee (API)', async () => {
    const body = {
      costType: 'Indemnity', payeeType: 'Repairer', payeeId: repairer, expenseLabel: null,
      grossAmount: '600.00', retryOfPaymentNumber: null,
    };
    const result = await b.command<{ code: string; detail: string }>(CLAIM, 'payments', body);
    expect(result.status).toBe(403);
    expect(result.body.code).toBe('NOT_ASSIGNEE');
    expect(result.body.detail).toBe(REFUSAL.notAssignee('Adjuster A'));
    expect((await a.claim(CLAIM)).payments.filter((p) => p.status === 'Requested')).toHaveLength(0);
  });

  test('NOT_ASSIGNEE shown in the dialog offers "Take over…", which opens D-03 and takes over (EC-02, AC-29.1)', async ({ page }) => {
    await startSignedIn(page, a);
    await page.goto(claimUrl(CLAIM));
    // A fills D-10 step 1 while the claim is still A's.
    await page.locator('.py-action-RequestIndemnityPayment').click();
    const d = dialog(page);
    await d.locator('.py-request-payment__payee-type-Repairer').click();
    await d.locator('.py-request-payment__payee').click();
    await page.getByRole('option', { name: new RegExp(REPAIRER) }).click();
    await fillGross(d, '600.00', GBP);

    // Meanwhile B takes the claim over (E30).
    await b.mustCommand(CLAIM, 'take-over', { reason: 'Adjuster A is away for the day' });

    // Review runs the E22 preview, which has no version check: it answers 403 NOT_ASSIGNEE.
    await d.locator('.py-request-payment__review').click();
    await expect(refusalAlert(d)).toContainText(REFUSAL.notAssignee('Adjuster B'));
    await expect(takeOverInAlert(d)).toBeVisible();

    await takeOverInAlert(d).click();
    const take = dialog(page);
    await expect(take.getByRole('heading', { name: t('claim.dialogs.takeOver.title', { claimNumber: CLAIM }) })).toBeVisible();
    await expect(take.getByText(t('claim.dialogs.takeOver.currentlyAssigned', { name: 'Adjuster B' }))).toBeVisible();
    await take.getByRole('textbox', { name: /Reason/ }).fill('Adjuster A is back and owns the claim again');
    await take.getByRole('button', { name: t('claim.dialogs.takeOver.confirm') }).click();
    await expect(snackbar(page)).toContainText(t('claim.dialogs.takeOver.success', { claimNumber: CLAIM }));

    const after = await a.claim(CLAIM);
    expect(after.assignee?.displayName).toBe('Adjuster A');
    expect(Number(after.financials.indemnity.reserve.amount)).toBe(3000);
  });

  test('AC-29.1 and AC-29.3 take over keeps the waiting payment; the former assignee is then refused', async () => {
    const { paymentNumber } = await requestIndemnityPayment(a, CLAIM, repairer, '1500.00');
    const before = await a.claim(CLAIM);

    const took = await b.command<{ assignee: { displayName: string }; payments: unknown[]; financials: typeof before.financials }>(
      CLAIM, 'take-over', { reason: 'Adjuster A on leave until 5 Jan 2027' });
    expect(took.status).toBe(200);
    expect(took.body.assignee.displayName).toBe('Adjuster B');
    expect(took.body.payments).toHaveLength(before.payments.length);
    expect(took.body.financials.indemnity.reserve.amount).toBe(before.financials.indemnity.reserve.amount);

    // AC-29.3: A can no longer cancel (or send) the payment.
    const refused = await a.command<{ code: string; detail: string }>(
      CLAIM, `payments/${paymentNumber}/cancel`, { reason: 'Trying as the former assignee' });
    expect(refused.status).toBe(403);
    expect(refused.body.detail).toBe(REFUSAL.notAssignee('Adjuster B'));
    const refusedSend = await a.command<{ code: string; detail: string }>(CLAIM, `payments/${paymentNumber}/send`, null);
    expect(refusedSend.status).toBe(403);
    expect(refusedSend.body.detail).toBe(REFUSAL.notAssignee('Adjuster B'));

    // The history records the take over with the reason (AC-29.1).
    const history = await b.get<{ items: { eventType: string; reason: string | null; actor: { displayName: string } | null }[] }>(
      `/api/claims/${CLAIM}/history?order=newest&limit=5`);
    const event = history.items.find((i) => i.eventType === 'TakenOver');
    expect(event?.reason).toBe('Adjuster A on leave until 5 Jan 2027');
    expect(event?.actor?.displayName).toBe('Adjuster B');
  });

  test('AC-29.4 a take over based on a stale claim is refused naming who changed it', async () => {
    const opened = await b.claim(CLAIM);
    await a.mustCommand(CLAIM, 'reserves', { costType: 'Indemnity', newTotal: '3001.00', reason: 'A changes the claim after B opened it' });
    const stale = await b.post<{ code: string; detail: string }>(
      `/api/claims/${CLAIM}/take-over`, { reason: 'Taking over on an old view of the claim' }, opened.version);
    expect(stale.status).toBe(412);
    expect(stale.body.code).toBe('STALE_VERSION');
    expect(stale.body.detail).toMatch(/^Updated by Adjuster A at \d{2}:\d{2} UTC\. Review the changes and try again\.$/);
  });

  test('AC-29.5 taking over a claim you already own is refused', async () => {
    const result = await a.command<{ code: string; detail: string }>(CLAIM, 'take-over', { reason: 'Taking over my own claim' });
    expect(result.status).toBe(409);
    expect(result.body.code).toBe('TAKE_OVER_NOT_ALLOWED');
    expect(result.body.detail).toBe('Only an open claim assigned to someone else can be taken over.');
  });

  test('AC-29.6 the Manager cannot take over', async () => {
    const result = await manager.command<{ code: string; detail: string }>(CLAIM, 'take-over', { reason: 'Manager tries to take over' });
    expect(result.status).toBe(403);
    expect(result.body.code).toBe('ROLE_NOT_PERMITTED');
    expect(result.body.detail).toBe('Claims Managers have view-only access.');
  });
});
