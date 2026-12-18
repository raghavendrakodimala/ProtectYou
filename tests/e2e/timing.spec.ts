/**
 * T10.09 Front-end timing checks (HLD-7 NFR-12f, NFR-12g, NFR-12h; [SDN] 6.2). Chromium only, Demo host after `reseed`
 * (D1 seed), Release build, warm: every measured step is run once unmeasured first.
 *
 * - NFR-12f INP <= 200 ms at p75: a `PerformanceObserver` of type `event` (durationThreshold 16) is installed before
 *   the app loads; interactions are grouped by `interactionId`, each takes its longest event duration, p75 across them.
 * - NFR-12g navigation <= 500 ms: from the click on a caseload tab (or a claim link) to the target's table rows or claim
 *   h1 being visible; p75 of five runs.
 * - NFR-12h action -> updated view <= 500 ms: for the actions that change nothing (Refresh on a list, a list filter, a
 *   claim section change, opening and closing a dialog) from the click to the updated view. A command that changes data
 *   (pick up, reserve, payment) would alter the seed other specs read; those timings belong to the G10 walkthrough
 *   after a reseed (see the report).
 * - NFR-12i (Lighthouse LCP) and NFR-12l (cold start) are manual: the spec prints the figures it can see (first
 *   contentful and largest contentful paint of the sign-in load, and the time from `goto` to the form) for the README.
 * Wall-clock measurement through Playwright adds a few ms per step; the budget is not loosened for it.
 */
import { expect, signIn, readTable, t, test } from './helpers/t10-03-lists';
import type { Page } from '@playwright/test';

const INP_BUDGET_MS = 200;
const STEP_BUDGET_MS = 500;
const RUNS = 5;

test.beforeEach(({ browserName }) => {
  test.skip(browserName !== 'chromium', 'T10.09 runs on chromium only (the INP observer and the timings are Chromium-specific)');
});

const p75 = (values: number[]): number => {
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.min(sorted.length - 1, Math.ceil(sorted.length * 0.75) - 1)]!;
};

async function observeInteractions(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const w = window as unknown as { __inp: Map<number, number> };
    w.__inp = new Map();
    new PerformanceObserver((list) => {
      for (const e of list.getEntries() as PerformanceEventTiming[]) {
        if (!e.interactionId) continue;
        w.__inp.set(e.interactionId, Math.max(w.__inp.get(e.interactionId) ?? 0, e.duration));
      }
    }).observe({ type: 'event', durationThreshold: 16, buffered: true } as PerformanceObserverInit);
  });
}

const interactionDurations = (page: Page): Promise<number[]> =>
  page.evaluate(() => Array.from((window as unknown as { __inp: Map<number, number> }).__inp.values()));

/** Milliseconds from `act()` starting to `done()` resolving. */
async function timed(act: () => Promise<void>, done: () => Promise<void>): Promise<number> {
  const start = Date.now();
  await act();
  await done();
  return Date.now() - start;
}

const report = (name: string, values: number[]): void => {
  test.info().annotations.push({ type: name, description: `p75 ${p75(values)} ms of [${values.join(', ')}]` });
};

test.describe('Timing, chromium, D1 warm (NFR-12f, NFR-12g, NFR-12h)', () => {
  test('NFR-12g navigation between caseload tabs and into a claim is within 500 ms (p75)', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const tabs = [t('shell.tabs.unassigned'), t('shell.tabs.open'), t('shell.tabs.closed'), t('shell.tabs.mine')];
    for (const name of tabs) { // warm-up: lazy chunks and first reads
      await page.getByRole('tab', { name: new RegExp(`^${name.replace(/[()]/g, '\\$&')}`) }).click();
      await readTable(page);
    }
    const tabTimes: number[] = [];
    for (let run = 0; run < RUNS; run += 1) {
      for (const name of tabs) {
        tabTimes.push(await timed(
          () => page.getByRole('tab', { name: new RegExp(`^${name.replace(/[()]/g, '\\$&')}`) }).click(),
          async () => { await expect(page.getByRole('heading', { level: 1, name })).toBeVisible(); await readTable(page); },
        ));
      }
    }
    report('NFR-12g tab navigation', tabTimes);
    expect(p75(tabTimes), `tab navigation ${tabTimes.join(', ')}`).toBeLessThanOrEqual(STEP_BUDGET_MS);

    await page.goto('/caseload/open');
    await readTable(page);
    const claimTimes: number[] = [];
    for (let run = 0; run < RUNS + 1; run += 1) { // the first run is the warm-up
      await page.goto('/caseload/open');
      await readTable(page);
      const ms = await timed(
        () => page.getByRole('link', { name: 'UK-MOT-000123', exact: true }).click(),
        () => expect(page.getByRole('heading', { level: 1, name: 'UK-MOT-000123', exact: true })).toBeVisible(),
      );
      if (run > 0) claimTimes.push(ms);
    }
    report('NFR-12g open a claim', claimTimes);
    expect(p75(claimTimes), `open a claim ${claimTimes.join(', ')}`).toBeLessThanOrEqual(STEP_BUDGET_MS);
  });

  test('NFR-12h action to updated view: Refresh, a list filter and a claim section change are within 500 ms (p75)', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await page.goto('/caseload/open');
    await readTable(page);

    const refreshTimes: number[] = [];
    for (let run = 0; run < RUNS + 1; run += 1) {
      let answered: Promise<unknown> = Promise.resolve();
      const ms = await timed(
        async () => {
          // Listen before the click: a warm answer can arrive before a listener registered afterwards.
          answered = page.waitForResponse((r) => r.url().includes('/api/') && r.request().method() === 'GET');
          await page.getByRole('button', { name: /^Refresh, last refreshed/ }).click();
        },
        async () => { await answered; await readTable(page); },
      );
      if (run > 0) refreshTimes.push(ms);
    }
    report('NFR-12h Refresh', refreshTimes);
    expect(p75(refreshTimes), `Refresh ${refreshTimes.join(', ')}`).toBeLessThanOrEqual(STEP_BUDGET_MS);

    const filterTimes: number[] = [];
    for (let run = 0; run < RUNS + 1; run += 1) {
      const market = run % 2 === 0 ? 'IN' : 'UK';
      await expect(page.getByRole('listbox')).toBeHidden(); // the previous select panel has finished closing (a click then would toggle it shut)
      const ms = await timed(
        async () => {
          await page.getByRole('combobox', { name: t('common.listFilters.market') }).click();
          await page.getByRole('option', { name: market, exact: true }).click();
        },
        async () => {
          await expect(page).toHaveURL(new RegExp(`market=${market}`));
          await expect.poll(async () => (await readTable(page)).every((r) => (r.cells[t('common.claimTable.market')] ?? '') === market)).toBe(true);
        },
      );
      if (run > 0) filterTimes.push(ms);
    }
    report('NFR-12h list filter (includes opening the select)', filterTimes);
    expect(p75(filterTimes), `filter ${filterTimes.join(', ')}`).toBeLessThanOrEqual(STEP_BUDGET_MS);

    await page.goto('/claims/UK-MOT-000123/summary');
    await expect(page.getByRole('heading', { level: 1, name: 'UK-MOT-000123', exact: true })).toBeVisible();
    const sectionTimes: number[] = [];
    const sections = ['financials', 'payments', 'history', 'summary'];
    for (let run = 0; run < RUNS + 1; run += 1) {
      for (const section of sections) {
        const ms = await timed(
          () => page.locator(`nav a[href$="/claims/UK-MOT-000123/${section}"]`).first().click(),
          () => expect(page).toHaveURL(new RegExp(`/${section}$`)),
        );
        if (run > 0) sectionTimes.push(ms);
      }
    }
    report('NFR-12h claim section change', sectionTimes);
    expect(p75(sectionTimes), `section ${sectionTimes.join(', ')}`).toBeLessThanOrEqual(STEP_BUDGET_MS);
  });

  test('NFR-12f INP is within 200 ms (p75 of the interactions of a read-only session)', async ({ page }) => {
    await observeInteractions(page);
    await signIn(page, 'adjuster.a');
    for (const name of [t('shell.tabs.unassigned'), t('shell.tabs.open'), t('shell.tabs.closed'), t('shell.tabs.mine')]) {
      await page.getByRole('tab', { name: new RegExp(`^${name.replace(/[()]/g, '\\$&')}`) }).click();
      await readTable(page);
    }
    await page.goto('/caseload/open'); // a reload resets the observer: from here the page is warm
    await readTable(page);
    for (let i = 0; i < 3; i += 1) {
      await page.getByRole('combobox', { name: t('common.listFilters.market') }).click();
      await page.getByRole('option', { name: 'IN', exact: true }).click();
      await expect(page.getByRole('listbox')).toBeHidden();
      await readTable(page);
      await page.getByRole('combobox', { name: t('common.listFilters.market') }).click();
      await page.getByRole('option', { name: t('common.listFilters.all'), exact: true }).click();
      await expect(page.getByRole('listbox')).toBeHidden();
      await readTable(page);
      await page.getByRole('button', { name: /^Refresh, last refreshed/ }).click();
      await readTable(page);
    }
    await page.getByRole('link', { name: 'UK-MOT-000123', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'UK-MOT-000123', exact: true })).toBeVisible();
    for (const section of ['financials', 'payments', 'history', 'summary']) {
      await page.locator(`nav a[href$="/claims/UK-MOT-000123/${section}"]`).first().click();
      await expect(page).toHaveURL(new RegExp(`/${section}$`));
    }
    await page.getByRole('searchbox', { name: t('shell.search.inputLabel') }).fill('UK-MOT-000101');
    await page.getByRole('searchbox', { name: t('shell.search.inputLabel') }).press('Enter');
    await expect(page.getByRole('heading', { level: 1, name: 'UK-MOT-000101', exact: true })).toBeVisible();

    const durations = await interactionDurations(page);
    expect(durations.length, 'the observer saw interactions (event timing supported)').toBeGreaterThan(5);
    report('NFR-12f INP', durations);
    expect(p75(durations), `interaction durations ${durations.join(', ')}`).toBeLessThanOrEqual(INP_BUDGET_MS);
  });

  test('NFR-12i, NFR-12l figures for the README (recorded, not gated here: Lighthouse and cold start are manual)', async ({ page }) => {
    {
      const start = Date.now();
      await page.goto('/sign-in');
      await expect(page.getByRole('textbox', { name: t('auth.username') })).toBeVisible();
      const formVisibleMs = Date.now() - start;
      const paints = await page.evaluate(
        () => new Promise<{ fcp: number; lcp: number }>((resolve) => {
          let lcp = 0;
          new PerformanceObserver((list) => { for (const e of list.getEntries()) lcp = e.startTime; })
            .observe({ type: 'largest-contentful-paint', buffered: true });
          setTimeout(() => {
            const fcp = performance.getEntriesByName('first-contentful-paint')[0]?.startTime ?? 0;
            resolve({ fcp, lcp });
          }, 500);
        }),
      );
      test.info().annotations.push({
        type: 'NFR-12i/12l figures',
        description: `sign-in form visible ${formVisibleMs} ms; FCP ${Math.round(paints.fcp)} ms; LCP ${Math.round(paints.lcp)} ms (Playwright, not Lighthouse)`,
      });
      expect(paints.fcp).toBeGreaterThan(0);
    }
  });
});

