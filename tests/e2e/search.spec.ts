/**
 * T10.03 part 2: Find claim by number (S-07, S-12). Covers AC-12.1 to 12.4, AC-04.3 (search works for the Manager) and
 * H55 (a number nobody holds opens the claim page, which shows "No claim has the number X.", G5 accepted).
 * Read-only.
 */
import { expect, signIn, t, test, type DemoUser } from './helpers/t10-03-lists';
import type { Page } from '@playwright/test';

async function search(page: Page, text: string): Promise<void> {
  const input = page.getByRole('searchbox', { name: t('shell.search.inputLabel') });
  await input.fill(text);
  await input.press('Enter');
}

const claimHeading = (page: Page, number: string) => page.getByRole('heading', { level: 1, name: number, exact: true });
const notFound = (number: string) => t('mirror.CLAIM_NOT_FOUND.Detail', { claimNumber: number });

test.describe('Find claim by number (US-12)', () => {
  test('AC-12.1 Adjuster B finds an open claim FR-PRP-000210', async ({ page }) => {
    await signIn(page, 'adjuster.b');
    await search(page, 'FR-PRP-000210');
    await expect(page).toHaveURL(/\/claims\/FR-PRP-000210/);
    await expect(claimHeading(page, 'FR-PRP-000210')).toBeVisible();
  });

  test('AC-12.2, AC-04.3 the Manager finds the closed claim UK-MOT-000101, opened view-only', async ({ page }) => {
    await signIn(page, 'manager');
    await search(page, 'UK-MOT-000101');
    await expect(claimHeading(page, 'UK-MOT-000101')).toBeVisible();
    await expect(page.getByText(t('claim.header.viewOnly'), { exact: true })).toBeVisible();
  });

  for (const number of ['US-PRP-999999', 'UK-MOT-0001', 'XX-MOT-999999']) {
    test(`AC-12.3 "${number}" is not a claim: the page says no claim has that number`, async ({ page }) => {
      await signIn(page, 'adjuster.a');
      await search(page, number);
      await expect(page).toHaveURL(new RegExp(`/claims/${number}`));
      await expect(page.getByRole('heading', { level: 1, name: notFound(number) })).toBeVisible();
      await expect(page.getByRole('button', { name: t('system.notFound.back') })).toBeVisible();
    });
  }

  test('AC-12.4 lower case and surrounding spaces still open UK-MOT-000123', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await search(page, ' uk-mot-000123 ');
    await expect(page).toHaveURL(/\/claims\/UK-MOT-000123/);
    await expect(claimHeading(page, 'UK-MOT-000123')).toBeVisible();
  });

  test('an empty entry does nothing (no navigation)', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const before = page.url();
    await search(page, '   ');
    expect(page.url()).toBe(before);
  });

  test('AC-12.3 an invalid pattern (path-like text) never echoes server text and never opens a page', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const odd = '../etc/passwd';
    await search(page, odd);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.getByText('Exception', { exact: false })).toHaveCount(0);
    await expect(page.getByText('at Microsoft', { exact: false })).toHaveCount(0);
  });

  test('the "Back to the previous list" link returns to the list the user came from', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await search(page, 'XX-MOT-999999');
    await page.getByRole('button', { name: t('system.notFound.back') }).click();
    await expect(page).toHaveURL(/\/caseload\//);
  });

  for (const user of ['adjuster.a', 'manager'] as DemoUser[]) {
    test(`US-12 a deep link to an unknown claim number shows the not-found text (${user})`, async ({ page }) => {
      await signIn(page, user);
      await page.goto('/claims/XX-MOT-999999');
      await expect(page.getByRole('heading', { level: 1, name: notFound('XX-MOT-999999') })).toBeVisible();
    });
  }
});
