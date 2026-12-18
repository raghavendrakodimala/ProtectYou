import { expect, test, t, textsUnder, type DemoUser } from './fixtures';
import type { Page } from '@playwright/test';

/**
 * LD-20 CSP-violation check (BF-02; SEC-03, SEC-04; NFR-11): visit every screen and open each
 * dialog, then fail on any `securitypolicyviolation` event or CSP console error.
 * Covers S-01...S-09 and S-12 (pages) and D-02...D-19 (dialogs), as far as the seeded claims offer
 * the actions: an action not offered on a claim is skipped, never forced.
 */
const SECTIONS = ['summary', 'financials', 'payments', 'documents', 'messages', 'notes', 'letters', 'history'];
const CLAIMS = ['UK-MOT-000123', 'UK-MOT-000124', 'UK-MOT-000101', 'UK-MOT-000150', 'UK-MOT-000131', 'UK-PRP-000144'];
const LISTS = ['/caseload/mine', '/caseload/unassigned', '/caseload/open', '/caseload/closed'];

/** Dialog-opening buttons: every claim action and payment action, except those that navigate away. */
const DIALOG_LABELS = [...textsUnder('enum.claimAction'), ...textsUnder('enum.paymentAction')].filter(
  (label) => label !== t('enum.claimAction.OpenTransferPage'),
);

async function openEachDialog(page: Page): Promise<number> {
  let opened = 0;
  for (const label of DIALOG_LABELS) {
    const buttons = page.getByRole('button', { name: label, exact: true });
    const count = await buttons.count();
    for (let i = 0; i < count; i++) {
      const button = buttons.nth(i);
      if (!(await button.isVisible()) || !(await button.isEnabled())) continue;
      await button.click();
      const dialog = page.getByRole('dialog');
      if (await dialog.first().isVisible().catch(() => false)) {
        opened++;
        await page.keyboard.press('Escape'); // closing without submitting changes no data
        await expect(dialog).toHaveCount(0);
      }
    }
  }
  return opened;
}

async function walk(page: Page, role: DemoUser): Promise<void> {
  for (const list of LISTS) {
    await page.goto(list);
    await page.waitForLoadState('networkidle');
  }
  for (const claim of CLAIMS) {
    for (const section of SECTIONS) {
      await page.goto(`/claims/${claim}/${section}`);
      await page.waitForLoadState('networkidle');
      if (role !== 'manager') await openEachDialog(page); // the Manager is view-only (no actions)
    }
    await page.goto(`/claims/${claim}/transfer`); // S-09 (assignee only; others are redirected)
    await page.waitForLoadState('networkidle');
  }
  await page.goto('/forbidden');
  await page.goto('/no-such-page'); // S-12 not found
  await page.waitForLoadState('networkidle');
}

test('S-01: the sign-in screen raises no CSP violation', async ({ page, csp }) => {
  await page.goto('/sign-in');
  await expect(page.getByRole('button', { name: t('auth.signIn'), exact: true })).toBeVisible();
  expect(await csp.violations()).toEqual([]);
});

for (const user of ['adjuster.a', 'manager'] as const) {
  test(`all screens and dialogs as ${user} raise no CSP violation`, async ({ page, signIn, csp }) => {
    test.setTimeout(240_000);
    await signIn(user);
    await walk(page, user);
    expect(await csp.violations()).toEqual([]);
  });
}
