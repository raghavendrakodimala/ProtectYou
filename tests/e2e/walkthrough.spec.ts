/**
 * T10.04 Happy-path walkthrough (ui-spec F-01…F-05, SQ-01…SQ-06; goal G1; US-05, US-16…US-20, US-24, US-32, US-34,
 * US-38, US-49, US-50; AC-15.3 from History).
 *
 * One claim end to end on the `Demo` host after `reseed`: triage, pick up, reserve, approve, pay, close (UK-MOT-000150,
 * adjuster.a), then the role-play path on IE-MOT-000170 (reopen a Declined claim, then settle it as adjuster.b), then the
 * History links of AC-15.3. Every step is asserted from the claim that the command response returned: the page is never
 * reloaded between steps. The tests share seeded claims and run in order, so the describe is serial; a second run needs
 * a fresh `reseed` (the Playwright `globalSetup` does it for every `npx playwright test`).
 */
import {
  action, actionBar, claimHeader, confirmRequestButton, dialog, escapeRegExp, expect, gotoSection, openClaim,
  paymentNumberFrom, requestIndemnityPayment, setReserve, signInAs, snackbar, startsWith, test, text,
} from './helpers/t10-04-walkthrough';

const CLAIM = 'UK-MOT-000150';
const ACTIVE_STATUS = text('enum.claimStatus.InAssessment');

test.describe.configure({ mode: 'serial' });

test.describe('T10.04 happy path on UK-MOT-000150 (adjuster.a)', () => {
  let paymentNumber = 0;

  test('F-01 triage: the Unassigned list shows the overdue claim and opening it shows an unassigned Lodged claim', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await page.goto('/caseload/unassigned');
    const row = page.getByRole('row').filter({ hasText: CLAIM });
    await expect(row).toBeVisible();
    await expect(row).toContainText(text('enum.flag.PickUpOverdue'));
    await row.getByRole('link', { name: CLAIM }).click();
    await expect(page.getByRole('heading', { level: 1, name: CLAIM })).toBeVisible();
    await expect(claimHeader(page)).toContainText(text('enum.claimStatus.Lodged'));
    await expect(claimHeader(page)).toContainText(text('claim.header.unassigned'));
  });

  test('US-16 pick up: In assessment, assigned to me, "No reserve set" and "No follow-up date" appear', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM);
    await action(page, 'PickUp').click();
    await expect(snackbar(page, text('announce.pickedUp', { claimNumber: CLAIM }))).toBeVisible();
    await expect(claimHeader(page)).toContainText(ACTIVE_STATUS);
    await expect(claimHeader(page)).toContainText('Adjuster A');
    await expect(claimHeader(page)).toContainText(text('enum.flag.NoReserveSet'));
    await expect(claimHeader(page)).toContainText(text('enum.flag.NoFollowUpDate'));
    await expect(action(page, 'PickUp')).toHaveCount(0);
  });

  test('US-32 reserve: Indemnity 2,000.00 clears "No reserve set" and shows on Financials', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM);
    await setReserve(page, CLAIM, 'Indemnity', '2000.00', 'Initial estimate from the repairer quote.');
    await expect(claimHeader(page)).not.toContainText(text('enum.flag.NoReserveSet'));
    await gotoSection(page, 'claim.tabs.financials');
    await expect(page.getByRole('table', { name: text('common.moneyTable.caption', { currency: 'GBP' }) })).toContainText('2,000.00');
  });

  test('US-18 approve: status Approved, the Approved letter is listed, Indemnity payment is now offered', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM);
    await action(page, 'Approve').click();
    const d = dialog(page, 'claim.dialogs.approve.title', { claimNumber: CLAIM });
    await expect(d).toBeVisible();
    // A coverage alert (not expected on this claim) would require an override reason (F-02).
    const override = d.getByLabel(startsWith(text('claim.dialogs.approve.overrideReason')));
    if (await override.isVisible()) await override.fill('Policy cover confirmed with the underwriter.');
    await d.getByRole('button', { name: text('claim.dialogs.approve.confirm') }).click();
    await expect(snackbar(page, text('announce.approved', { claimNumber: CLAIM }))).toBeVisible();
    await expect(claimHeader(page)).toContainText(text('enum.claimStatus.Approved'));
    await expect(action(page, 'RequestIndemnityPayment')).toBeVisible();
    await gotoSection(page, 'claim.tabs.letters');
    await expect(page.getByRole('table').filter({ hasText: text('claim.sections.letters.event.Approved') })).toBeVisible();
  });

  test('US-34 request payment: gross 1,500.00, excess 500.00, net 1,000.00; the payment is Requested', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM);
    await requestIndemnityPayment(page, CLAIM, 'Repairer', 'Northside Motors', '1500.00');
    const step2 = page.getByRole('dialog', { name: startsWith(text('claim.dialogs.requestPayment.titleConfirm', { claimNumber: CLAIM })) });
    await expect(step2).toContainText('GBP 1,500.00');
    await expect(step2).toContainText('GBP 500.00');
    await expect(step2).toContainText('GBP 1,000.00');
    await confirmRequestButton(page).click();
    const note = snackbar(page, /Payment #\d+ requested\./);
    await expect(note).toBeVisible();
    paymentNumber = await paymentNumberFrom(note);
    await gotoSection(page, 'claim.tabs.payments');
    const row = page.locator(`#py-payment-${paymentNumber}`);
    await expect(row).toContainText(text('enum.paymentStatus.Requested'));
    await expect(row).toContainText('1,000.00');
  });

  test('US-38 send on the simulated transfer page: Confirmed with a SIM- reference and advice recorded', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM, 'payments');
    await page.getByRole('link', { name: startsWith('Open transfer page') }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText(text('transfer.title', { claimNumber: CLAIM }));
    await expect(page.getByText(text('transfer.banner'))).toBeVisible();
    const card = page.getByRole('article').filter({ hasText: `#${paymentNumber}` });
    await card.getByRole('button', { name: text('transfer.card.send') }).click();
    const d = dialog(page, 'claim.dialogs.sendPayment.title', { number: paymentNumber });
    await expect(d).toBeVisible();
    await d.getByRole('button', { name: text('claim.dialogs.sendPayment.confirm') }).click();
    await expect(snackbar(page, text('announce.paymentSent', { paymentNumber }))).toBeVisible();
    await expect(card).toContainText(new RegExp(`Confirmed · SIM-${escapeRegExp(CLAIM)}-${paymentNumber} · .+ · payment advice recorded`));
    await expect(card.getByRole('button', { name: text('transfer.card.send') })).toHaveCount(0);
  });

  test('US-20 close as Settled: step 2 shows the release, the closed banner and the Reopen action follow', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM);
    await expect(claimHeader(page)).not.toContainText(text('enum.flag.PaymentNeedsAction'));
    await actionBar(page).getByRole('button', { name: text('claim.header.closeClaim') }).click();
    await page.getByRole('menuitem', { name: text('enum.claimAction.CloseSettled') }).click();
    const step1 = dialog(page, 'claim.dialogs.closeClaim.title', { claimNumber: CLAIM });
    await expect(step1).toBeVisible();
    await step1.getByRole('button', { name: text('claim.dialogs.closeClaim.review') }).click();
    const step2 = dialog(page, 'claim.dialogs.closeClaim.titleConfirm', { claimNumber: CLAIM });
    await expect(step2).toContainText(text('claim.dialogs.closeClaim.releaseTitle'));
    await expect(step2).toContainText('GBP 1,000.00');
    await expect(step2).toContainText(text('claim.dialogs.closeClaim.noLetter'));
    await step2.getByRole('button', { name: text('claim.dialogs.closeClaim.confirm'), exact: true }).click();
    await expect(snackbar(page, text('claim.dialogs.closeClaim.success', { claimNumber: CLAIM, outcome: 'Settled' }))).toBeVisible();
    await expect(claimHeader(page)).toContainText(new RegExp(`Closed · Settled on .+ Final paid: Indemnity GBP 1,000\\.00`));
    await expect(claimHeader(page).getByRole('button', { name: text('claim.header.reopen') })).toBeVisible();
  });

  test('US-49, US-50 history lists every step with person and time; letters are visible', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM, 'history');
    const history = page.locator('.py-history__entry');
    for (const event of ['PickedUp', 'ReserveSet', 'Approved', 'PaymentRequested', 'PaymentSent', 'Closed']) {
      const entry = history.filter({ hasText: text(`enum.auditEventType.${event}`) }).first();
      await expect(entry, event).toBeVisible();
      await expect(entry, `${event}: person`).toContainText('Adjuster A');
      await expect(entry, `${event}: time`).toContainText(/\d{1,2} \w{3} 20\d\d/);
    }
    await gotoSection(page, 'claim.tabs.letters');
    // The Approved letter and the payment advice (the claim is paid to a repairer: advice goes to the repairer).
    await expect(page.getByRole('table').filter({ hasText: text('claim.sections.letters.event.Approved') })).toBeVisible();
    await expect(page.getByRole('table').filter({ hasText: text('claim.sections.letters.event.PaymentAdviceRepairer') })).toBeVisible();
  });

  test('AC-15.3 from History: View payment, View movement and View letter land on the matching item', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM, 'history');

    await page.getByRole('link', { name: text('claim.sections.history.viewPayment') }).first().click();
    await expect(page).toHaveURL(/\/payments$/);
    await expectFocusedRow(page, /^py-payment-\d+$/);

    await gotoSection(page, 'claim.tabs.history');
    await page.getByRole('link', { name: text('claim.sections.history.viewMovement') }).first().click();
    await expect(page).toHaveURL(/\/financials$/);
    await expectFocusedRow(page, /^py-movement-/);

    await gotoSection(page, 'claim.tabs.history');
    await page.getByRole('button', { name: text('claim.sections.history.viewLetter') }).first().click();
    const letter = page.getByRole('dialog', { name: text('claim.dialogs.letter.title') });
    await expect(letter).toBeVisible();
    await expect(letter.getByRole('region', { name: text('claim.dialogs.letter.body') })).toBeVisible(); // the letter text is a labelled region
  });

  test('AC-15.3 from History: View message and View document (appended on the closed claim) focus their row', async ({ page }) => {
    await signInAs(page, 'adjuster.a');
    await openClaim(page, CLAIM);

    // Appends are allowed on a closed claim (FR-44): send one message and attach one document.
    await action(page, 'SendRepairerMessage').click();
    const message = dialog(page, 'claim.dialogs.repairerMessage.title', { claimNumber: CLAIM });
    await message.getByRole('combobox', { name: startsWith(text('claim.dialogs.repairerMessage.recipient')) }).click();
    await page.getByRole('option').first().click();
    await message.getByLabel(startsWith(text('claim.dialogs.repairerMessage.text'))).fill('Please confirm the repair is complete.');
    await message.getByRole('button', { name: text('claim.dialogs.repairerMessage.confirm') }).click();
    await expect(snackbar(page, text('claim.dialogs.repairerMessage.success'))).toBeVisible();

    await action(page, 'AttachDocument').click();
    const attach = dialog(page, 'claim.dialogs.attachDocument.title', { claimNumber: CLAIM });
    await attach.locator('input[type=file]').setInputFiles({
      name: 'repair-invoice.pdf',
      mimeType: 'application/pdf',
      buffer: Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n'),
    });
    await attach.getByRole('combobox', { name: startsWith(text('claim.dialogs.attachDocument.type')) }).click();
    await page.getByRole('option').first().click();
    await attach.getByRole('checkbox', { name: new RegExp(escapeRegExp(text('claim.dialogs.attachDocument.confirmClaimNumber'))) }).check();
    await attach.getByRole('button', { name: text('claim.dialogs.attachDocument.confirm'), exact: true }).click();
    await expect(snackbar(page, text('claim.dialogs.attachDocument.success'))).toBeVisible();

    await gotoSection(page, 'claim.tabs.history');
    await page.getByRole('link', { name: text('claim.sections.history.viewMessage') }).first().click();
    await expect(page).toHaveURL(/\/messages$/);
    await expectFocusedRow(page, /^py-message-/);
    // The thread of the message is the selected one (aria-current).
    await expect(page.locator('[aria-current="true"]').first()).toBeVisible();

    await gotoSection(page, 'claim.tabs.history');
    await page.getByRole('link', { name: text('claim.sections.history.viewDocument') }).first().click();
    await expect(page).toHaveURL(/\/documents$/);
    await expectFocusedRow(page, /^py-document-/);
  });
});

test.describe('T10.04 role-play: reopen IE-MOT-000170 then settle (adjuster.b)', () => {
  const IE = 'IE-MOT-000170';

  test('US-24 reopen a Declined claim: InAssessment, I am the assignee, the previous outcome stays in History', async ({ page }) => {
    await signInAs(page, 'adjuster.b');
    await openClaim(page, IE);
    await expect(claimHeader(page)).toContainText(/Closed · Declined/);
    await claimHeader(page).getByRole('button', { name: text('claim.header.reopen') }).click();
    const d = dialog(page, 'claim.dialogs.reopen.title', { claimNumber: IE });
    await expect(d).toBeVisible();
    await d.getByLabel(startsWith(text('claim.dialogs.reopen.reason'))).fill('The customer sent further evidence that the damage is not wear and tear.');
    await d.getByRole('button', { name: text('claim.dialogs.reopen.confirm') }).click();
    await expect(snackbar(page, text('claim.dialogs.reopen.success', { claimNumber: IE }))).toBeVisible();
    await expect(claimHeader(page)).toContainText(ACTIVE_STATUS);
    await expect(claimHeader(page)).toContainText('Adjuster B');
    await expect(claimHeader(page)).toContainText(text('enum.flag.NoReserveSet'));
    await gotoSection(page, 'claim.tabs.history');
    await expect(page.locator('.py-history__entry').filter({ hasText: text('enum.auditEventType.Reopened') }).first()).toBeVisible();
  });

  test('then settle: reserve, approve, pay, close as Settled (EUR)', async ({ page }) => {
    await signInAs(page, 'adjuster.b');
    await openClaim(page, IE);
    await setReserve(page, IE, 'Indemnity', '2000.00', 'Repair estimate after the new evidence.');

    await action(page, 'Approve').click();
    const approve = dialog(page, 'claim.dialogs.approve.title', { claimNumber: IE });
    const override = approve.getByLabel(startsWith(text('claim.dialogs.approve.overrideReason')));
    if (await override.isVisible()) await override.fill('Cover confirmed after the new evidence.');
    await approve.getByRole('button', { name: text('claim.dialogs.approve.confirm') }).click();
    await expect(snackbar(page, text('announce.approved', { claimNumber: IE }))).toBeVisible();
    await expect(claimHeader(page)).toContainText(text('enum.claimStatus.Approved'));

    // Pay the claimant (the first listed claimant payee): gross 1,000.00 less the EUR 400.00 excess.
    await action(page, 'RequestIndemnityPayment').click();
    const request = dialog(page, 'claim.dialogs.requestPayment.title', { claimNumber: IE });
    await request.getByRole('radio', { name: 'Claimant' }).check();
    await request.getByRole('combobox', { name: startsWith(text('claim.dialogs.requestPayment.payee')) }).click();
    await page.getByRole('option').first().click();
    await request.getByLabel(startsWith(text('claim.dialogs.requestPayment.gross'))).fill('1000.00');
    await request.getByRole('button', { name: text('claim.dialogs.requestPayment.review') }).click();
    await expect(page.getByRole('dialog')).toContainText('EUR 600.00');
    await confirmRequestButton(page).click();
    const note = snackbar(page, /Payment #\d+ requested\./);
    await expect(note).toBeVisible();
    const number = await paymentNumberFrom(note);

    await gotoSection(page, 'claim.tabs.payments');
    await page.getByRole('link', { name: startsWith('Open transfer page') }).click();
    const card = page.getByRole('article').filter({ hasText: `#${number}` });
    await card.getByRole('button', { name: text('transfer.card.send') }).click();
    await dialog(page, 'claim.dialogs.sendPayment.title', { number })
      .getByRole('button', { name: text('claim.dialogs.sendPayment.confirm') }).click();
    await expect(snackbar(page, text('announce.paymentSent', { paymentNumber: number }))).toBeVisible();

    await page.getByRole('link', { name: new RegExp(escapeRegExp(text('transfer.back', { claimNumber: IE }))) }).click();
    await expect(page.getByRole('heading', { level: 1, name: IE })).toBeVisible();
    await actionBar(page).getByRole('button', { name: text('claim.header.closeClaim') }).click();
    await page.getByRole('menuitem', { name: text('enum.claimAction.CloseSettled') }).click();
    await dialog(page, 'claim.dialogs.closeClaim.title', { claimNumber: IE })
      .getByRole('button', { name: text('claim.dialogs.closeClaim.review') }).click();
    await dialog(page, 'claim.dialogs.closeClaim.titleConfirm', { claimNumber: IE })
      .getByRole('button', { name: text('claim.dialogs.closeClaim.confirm'), exact: true }).click();
    await expect(snackbar(page, text('claim.dialogs.closeClaim.success', { claimNumber: IE, outcome: 'Settled' }))).toBeVisible();
    await expect(claimHeader(page)).toContainText(/Closed · Settled on/);
  });
});

/** AC-15.3: the focused element is the row, it is fully in view and shows a focus outline. */
async function expectFocusedRow(page: import('@playwright/test').Page, idPattern: RegExp): Promise<void> {
  const focused = page.locator(':focus');
  await expect(focused).toHaveCount(1);
  await expect(focused).toBeVisible();
  await expect(focused).toBeInViewport({ ratio: 1 });
  const id = await focused.getAttribute('id');
  expect(id ?? '').toMatch(idPattern);
  const outline = await focused.evaluate((el) => {
    const s = getComputedStyle(el);
    return { style: s.outlineStyle, width: parseFloat(s.outlineWidth) };
  });
  expect(outline.style).not.toBe('none');
  expect(outline.width).toBeGreaterThan(0);
}
