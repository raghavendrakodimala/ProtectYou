/**
 * Shared helpers of the T10.04 walkthrough and the T10.06 two-window specs.
 *
 * - Test, expect, display text (`t`, exported here as `text`), the demo password and the sign-in come from the
 *   T10.01 harness (`../fixtures`), so every spec gets the RATE-HEADROOM watcher. Text that the server sends
 *   (refusal details, stale-change message) is matched by pattern.
 */
import { type Locator, type Page } from '@playwright/test';
import { expect, newSignedInContext, signInAs, t, test, type DemoUser } from '../fixtures';

export { expect, newSignedInContext, signInAs, test, type DemoUser };

/** The English text of a resource key, `{name}` placeholders filled in (ICU plurals are not used here). */
export const text = t;

export const escapeRegExp = (value: string): string => value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** A pattern that matches a label at its start (a required field adds " *" after the label). */
export const startsWith = (value: string): RegExp => new RegExp(`^\\s*${escapeRegExp(value)}`);

export const DISPLAY_NAME: Record<DemoUser, string> = {
  'adjuster.a': 'Adjuster A',
  'adjuster.b': 'Adjuster B',
  manager: 'Manager',
};

/** Opens a claim by its number through the claim route and waits for the header `h1`. */
export async function openClaim(page: Page, claimNumber: string, section = 'summary'): Promise<void> {
  await page.goto(`/claims/${claimNumber}/${section}`);
  await expect(page.getByRole('heading', { level: 1, name: claimNumber })).toBeVisible();
}

export const claimHeader = (page: Page): Locator => page.locator('app-claim-header');

export const actionBar = (page: Page): Locator =>
  page.getByRole('toolbar', { name: text('claim.header.actions') });

export const action = (page: Page, key: string): Locator =>
  actionBar(page).getByRole('button', { name: text(`enum.claimAction.${key}`), exact: true });

export const dialog = (page: Page, titleKey: string, args: Record<string, string | number> = {}): Locator =>
  page.getByRole('dialog', { name: startsWith(text(titleKey, args)) });

/** The snackbar (polite live region, 5 s): matches by text. */
export const snackbar = (page: Page, pattern: string | RegExp): Locator =>
  page.getByText(pattern, { exact: typeof pattern === 'string' }).first();

export const statusIs = (page: Page, statusLabel: string): Locator =>
  claimHeader(page).getByText(statusLabel, { exact: false }).first();

/** Goes to a section tab of the claim page (`Summary`, `Payments`, `History`, ...). Counts in labels are ignored. */
export async function gotoSection(page: Page, tabKey: string): Promise<void> {
  await page
    .getByRole('tablist', { name: text('claim.tabs.label') }) // Material's tab nav bar exposes its nav element as a tablist
    .getByRole('tab', { name: startsWith(text(tabKey)) })
    .click();
}

/** D-09: saves a reserve total for one cost type (the action bar's "Set reserve" opens the dialog). */
export async function setReserve(
  page: Page,
  claimNumber: string,
  costType: 'Indemnity' | 'Expense',
  total: string,
  reason: string,
): Promise<void> {
  await action(page, 'SetReserve').click();
  const d = dialog(page, 'claim.dialogs.setReserve.title', { claimNumber });
  await expect(d).toBeVisible();
  await d.getByRole('radio', { name: costType }).check();
  await d.getByLabel(startsWith(text('claim.dialogs.setReserve.newTotal'))).fill(total);
  await d.getByLabel(startsWith(text('claim.dialogs.setReserve.reason'))).fill(reason);
  await d.getByRole('button', { name: text('claim.dialogs.setReserve.confirm') }).click();
  await expect(snackbar(page, text('announce.reserveSet', { costType }))).toBeVisible();
  await expect(d).toBeHidden();
}

/** D-10 steps 1 and 2: requests an Indemnity payment to the named payee; returns the payment number. */
export async function requestIndemnityPayment(
  page: Page,
  claimNumber: string,
  payeeType: 'Claimant' | 'Repairer',
  payeeName: string,
  gross: string,
  options: { beforeConfirm?: () => Promise<void> } = {},
): Promise<void> {
  await action(page, 'RequestIndemnityPayment').click();
  const d = dialog(page, 'claim.dialogs.requestPayment.title', { claimNumber });
  await expect(d).toBeVisible();
  await d.getByRole('radio', { name: 'Indemnity' }).check();
  await d.getByRole('radio', { name: payeeType }).check();
  await d.getByRole('combobox', { name: startsWith(text('claim.dialogs.requestPayment.payee')) }).click();
  await page.getByRole('option', { name: new RegExp(escapeRegExp(payeeName)) }).first().click();
  await d.getByLabel(startsWith(text('claim.dialogs.requestPayment.gross'))).fill(gross);
  await d.getByRole('button', { name: text('claim.dialogs.requestPayment.review') }).click();
  await expect(
    page.getByRole('dialog', { name: startsWith(text('claim.dialogs.requestPayment.titleConfirm', { claimNumber })) }),
  ).toBeVisible();
  await options.beforeConfirm?.();
}

export const confirmRequestButton = (page: Page): Locator =>
  page.getByRole('button', { name: text('claim.dialogs.requestPayment.confirm') });

/** The payment number named by a "Payment #n ..." snackbar. */
export async function paymentNumberFrom(locator: Locator): Promise<number> {
  const match = /#(\d+)/.exec((await locator.textContent()) ?? '');
  if (!match) throw new Error('No payment number in the message');
  return Number(match[1]);
}

/** A date `days` from today in UTC, as YYYY-MM-DD (the date field also accepts this form). */
export function isoDateFromToday(days: number): string {
  const d = new Date();
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}
