/**
 * TS1.04 Manager dashboard S-10 (US-65; AC-65.1 to AC-65.4, AC-65.15). Read-only: nothing here changes data.
 * The figures shown are compared with the answer of E41 for the same session, so the checks hold for any demo data.
 */
import { expect, expectNoAxeViolations, t, test } from './fixtures';
import { signIn, tokenOf } from './helpers/t10-03-lists';

interface MoneyTileWire { currency: string; }
interface DashboardWire {
  workload: { unassignedLodged: number; openByStatus: { status: string; count: number }[] };
  money: MoneyTileWire[];
  quality: { reopenTotal: number };
}

test.describe('Manager dashboard (S-10)', () => {
  test('AC-65.1 the Manager opens the dashboard from its tab and sees every tile', async ({ page }) => {
    await signIn(page, 'manager');
    await page.getByRole('tab', { name: t('shell.tabs.dashboard') }).click();
    await expect(page).toHaveURL(/\/dashboard$/);
    await expect(page.getByRole('heading', { level: 1, name: t('dashboard.title') })).toBeVisible();
    await expect(page.getByText(/^As of /)).toBeVisible();
    for (const label of ['market', 'line', 'adjuster', 'period']) {
      await expect(page.getByRole('combobox', { name: t(`dashboard.filters.${label}` as 'dashboard.filters.market') })).toBeVisible();
    }
    await expect(page.getByRole('button', { name: t('dashboard.filters.reset') })).toBeVisible();
    for (const title of ['dashboard.workload.title', 'dashboard.ageing.title', 'dashboard.serviceLevels.title',
      'dashboard.workload.flagsTitle', 'dashboard.workload.perAdjusterTitle'] as const) {
      await expect(page.getByRole('heading', { level: 2, name: t(title) })).toBeVisible();
    }
    await expect(page.getByRole('heading', { level: 2, name: t('dashboard.money.title') })).toBeVisible();
  });

  test('AC-65.4 the dashboard offers no claim action and its money tiles total only within one currency (AC-65.13)', async ({ page }) => {
    await signIn(page, 'manager');
    await page.goto('/dashboard');
    await expect(page.getByRole('heading', { level: 1, name: t('dashboard.title') })).toBeVisible();
    for (const action of ['PickUp', 'Approve', 'Reopen', 'TakeOver'] as const) {
      await expect(page.getByRole('button', { name: t(`enum.claimAction.${action}`), exact: true })).toHaveCount(0);
    }
    // LD-33: the Total column is per market and line within one currency; no tile shows a figure across currencies.
    await expect(page.getByText(/total exposure/i)).toHaveCount(0);
  });

  test('the tiles show what E41 returned (workload and one money tile per currency)', async ({ page }) => {
    await signIn(page, 'manager');
    const token = await tokenOf(page);
    await page.goto('/dashboard');
    await expect(page.getByRole('heading', { level: 1, name: t('dashboard.title') })).toBeVisible();
    const response = await page.request.get('/api/dashboard', { headers: { Authorization: `Bearer ${token}` } });
    expect(response.status()).toBe(200);
    const body = (await response.json()) as DashboardWire;
    const workload = page.locator('section', { has: page.getByRole('heading', { name: t('dashboard.workload.title'), exact: true }) }).first();
    await expect(workload.getByText(t('dashboard.workload.unassignedLodged'))).toBeVisible();
    await expect(workload).toContainText(String(body.workload.unassignedLodged));
    const tiles = page.locator('.py-money-tile__toggle');
    await expect(tiles).toHaveCount(body.money.length);
    const codes = body.money.map((m) => m.currency);
    expect(codes).toEqual([...codes].sort());
    await expect(tiles).toHaveText(codes);
  });

  test('AC-65.1 a filter change reads the dashboard again and Reset filters restores the defaults', async ({ page }) => {
    await signIn(page, 'manager');
    await page.goto('/dashboard');
    await expect(page.getByRole('heading', { level: 1, name: t('dashboard.title') })).toBeVisible();
    const reads = page.waitForRequest((r) => r.url().includes('/api/dashboard') && r.url().includes('market=UK'));
    await page.getByRole('combobox', { name: t('dashboard.filters.market') }).click();
    await page.getByRole('option', { name: 'UK', exact: true }).click();
    await reads;
    const reset = page.waitForRequest((r) => r.url().includes('/api/dashboard') && !r.url().includes('market='));
    await page.getByRole('button', { name: t('dashboard.filters.reset') }).click();
    await reset;
  });

  test('AC-65.3 an Adjuster is sent to the forbidden page and E41 refuses with 403', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await expect(page.getByRole('tab', { name: t('shell.tabs.dashboard') })).toHaveCount(0);
    const token = await tokenOf(page);
    await page.goto('/dashboard');
    await expect(page).toHaveURL(/\/forbidden$/);
    await expect(page.getByRole('heading', { level: 1, name: t('mirror.MANAGER_ONLY.Detail') })).toBeVisible();
    const response = await page.request.get('/api/dashboard', { headers: { Authorization: `Bearer ${token}` } });
    expect(response.status()).toBe(403);
  });

  test('NFR-01 the dashboard has no axe violations', async ({ page }) => {
    await signIn(page, 'manager');
    await page.goto('/dashboard');
    await expect(page.getByRole('heading', { level: 1, name: t('dashboard.title') })).toBeVisible();
    await expect(page.getByRole('heading', { level: 2, name: t('dashboard.money.title') })).toBeVisible();
    await page.evaluate(() => Promise.all(document.getAnimations().map((a) => a.finished.catch(() => undefined))));
    await expectNoAxeViolations(page);
  });
});
