/**
 * T10.06 Unknown outcome (ui-spec §3.3 "outcome unknown", P8, D-22; design SQ-11, SQ-08; US-37; AC-37.1…37.3; NFR-06).
 *
 * The response of a payment instruction is lost after the server has processed it: the request goes through
 * (`route.fetch()`), then the browser sees a network failure (`route.abort`). The UI must say "Outcome not known yet."
 * with the single control "Check status" (never "Check again", never a "pay again" control), and "Check status" repeats
 * the same instruction with the same idempotency key, so exactly one payment results.
 *
 * Claim: UK-MOT-000123 (Approved, adjuster.a, Indemnity reserve 3,000.00, excess 500.00, Northside Motors). Assertions
 * are relative (the payment count before and after) so other specs that also use the claim do not disturb them.
 */
import type { Page } from '@playwright/test';
import {
  confirmRequestButton, dialog, expect, gotoSection, openClaim, paymentNumberFrom, requestIndemnityPayment, signInAs,
  snackbar, test, text,
} from './helpers/t10-04-walkthrough';

const CLAIM = 'UK-MOT-000123';
const NEVER_OFFERED = /pay again|send again|request again|check again|try again/i;

test.describe.configure({ mode: 'serial' });

/** Passes the first matching request to the server, drops its response, and lets later requests through. */
async function loseFirstResponse(page: Page, url: RegExp): Promise<{ hits: () => number }> {
  let hits = 0;
  await page.route(url, async (route) => {
    if (route.request().method() === 'POST' && ++hits === 1) {
      await route.fetch(); // the server processes the instruction
      await route.abort('failed'); // the browser never sees the answer
      return;
    }
    await route.continue();
  });
  return { hits: () => hits };
}

async function paymentRows(page: Page): Promise<number> {
  await gotoSection(page, 'claim.tabs.payments');
  // Rows, or the empty text when the claim has no payment yet.
  await expect(page.locator('tr.py-payments__row, .py-payments__empty').first()).toBeVisible();
  return page.locator('tr.py-payments__row').count();
}

test('AC-37.1, AC-37.3 request payment: lost response shows "Outcome not known yet." and Check status yields one payment', async ({ page }) => {
  await signInAs(page, 'adjuster.a');
  await openClaim(page, CLAIM, 'payments');
  const before = await paymentRows(page);
  const lost = await loseFirstResponse(page, new RegExp(`/api/claims/${CLAIM}/payments$`));

  await requestIndemnityPayment(page, CLAIM, 'Repairer', 'Northside Motors', '800.00');
  await confirmRequestButton(page).click();

  const d = page.getByRole('dialog');
  await expect(d.getByText(text('common.outcomeUnknown'))).toBeVisible();
  await expect(d.getByRole('button', { name: text('common.checkStatus'), exact: true })).toBeVisible();
  await expect(d.getByRole('button', { name: NEVER_OFFERED })).toHaveCount(0);
  await expect(d.getByRole('button', { name: text('claim.dialogs.requestPayment.confirm') })).toBeDisabled(); // no way to ask again until the outcome is known

  await d.getByRole('button', { name: text('common.checkStatus'), exact: true }).click();
  await expect(snackbar(page, /Payment #\d+ requested\./)).toBeVisible();
  expect(lost.hits()).toBe(2); // the same instruction was repeated once
  await expect(d).toBeHidden();
  expect(await paymentRows(page)).toBe(before + 1);
});

test('AC-37.1, NFR-06 send payment: lost response, Check status confirms the original and creates no second transfer', async ({ page }) => {
  await signInAs(page, 'adjuster.a');
  await openClaim(page, CLAIM, 'payments');

  // A payment to send: request one (no network fault), then open the transfer page.
  await requestIndemnityPayment(page, CLAIM, 'Repairer', 'Northside Motors', '700.00');
  await confirmRequestButton(page).click();
  const requested = snackbar(page, /Payment #\d+ requested\./);
  await expect(requested).toBeVisible();
  const number = await paymentNumberFrom(requested);
  const before = await paymentRows(page);

  await page.getByRole('link', { name: /Open transfer page/ }).click();
  const lost = await loseFirstResponse(page, new RegExp(`/api/claims/${CLAIM}/payments/${number}/send$`));
  const card = page.getByRole('article').filter({ hasText: `#${number}` });
  await card.getByRole('button', { name: text('transfer.card.send') }).click();
  const d = dialog(page, 'claim.dialogs.sendPayment.title', { number });
  await d.getByRole('button', { name: text('claim.dialogs.sendPayment.confirm') }).click();

  // Outcome unknown: the text and the one control, in the dialog or on the card (never a "pay again").
  await expect(page.getByText(text('common.outcomeUnknown')).first()).toBeVisible();
  const check = page.getByRole('button', { name: text('common.checkStatus'), exact: true }).first();
  await expect(check).toBeVisible();
  await expect(page.getByRole('button', { name: NEVER_OFFERED })).toHaveCount(0);

  await check.click();
  await expect(snackbar(page, text('announce.paymentSent', { paymentNumber: number }))).toBeVisible();
  expect(lost.hits()).toBe(2);
  await expect(card).toContainText(new RegExp(`Confirmed · SIM-${CLAIM}-${number} · `));
  await expect(page.getByText(text('common.outcomeUnknown'))).toHaveCount(0);

  // One payment, confirmed once: no new payment row and exactly one SIM- reference for this payment number.
  await page.getByRole('link', { name: new RegExp(text('transfer.back', { claimNumber: CLAIM })) }).click();
  expect(await paymentRows(page)).toBe(before);
  await expect(page.locator(`#py-payment-${number}`)).toContainText(text('enum.paymentStatus.Confirmed'));
  await expect(page.locator(`#py-payment-${number}`).getByText(`SIM-${CLAIM}-${number}`, { exact: true })).toHaveCount(1); // the Reference cell (the history line repeats it by design)
});
