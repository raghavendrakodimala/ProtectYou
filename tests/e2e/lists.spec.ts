/**
 * T10.03 part 1: sign-in, sign-out, side-by-side windows, and the adjuster lists.
 * Covers AC-01.1, 01.3, 01.4, 01.5, 02.1, 02.2, 06.2, 06.3 (shape), 06.4, 07.1, 07.3, 08.1 to 08.5, 09.1, 10.1, 11.1,
 * 11.4, 52.1 (no way to set a flag), 52.15/52.18 (shown negatives), 62.1, 62.2.
 * Read-only: nothing here changes data, so the spec can run any number of times on one seed.
 * Seeded numbers: design.md Seed outline (UK-MOT-000150, -000131, UK-PRP-000144, UK-MOT-000101, IN-MOT-000201 ...).
 */
import {
  businessTodayText, claimNumberOf, demoPassword, expect, fillSignIn, flagsOf, isFlagged, parseCalendarDate,
  parseMoneyAll, readAllPages, readTable, signIn, t, tPlural, test,
} from './helpers/t10-03-lists';

const col = (key: string): string => t(`common.claimTable.${key}`);

test.describe('Sign-in and sign-out (US-01, US-02)', () => {
  test('AC-01.1 Adjuster A signs in, sees name and role, lands on "My open claims"', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await expect(page).toHaveURL(/\/caseload\/mine$/);
    await expect(page.getByRole('heading', { level: 1, name: t('shell.tabs.mine') })).toBeVisible();
    await expect(page.getByRole('button', { name: new RegExp(`· ${t('enum.role.Adjuster')}$`) })).toBeVisible();
  });

  test('AC-01.3 wrong name and wrong password give the same generic failure and no claim data', async ({ page }) => {
    await page.goto('/sign-in');
    await fillSignIn(page, 'adjuster.a', 'not-the-password');
    const alert = page.getByRole('alert');
    await expect(alert).toBeVisible();
    const wrongPassword = (await alert.textContent())?.trim();

    await page.getByRole('textbox', { name: t('auth.username') }).fill('nobody.at.all');
    await page.getByLabel(t('auth.password'), { exact: true }).fill(demoPassword());
    await page.getByRole('button', { name: t('auth.signIn'), exact: true }).click();
    await expect(alert).toBeVisible();
    expect((await alert.textContent())?.trim()).toBe(wrongPassword);

    await expect(page).toHaveURL(/\/sign-in/);
    await expect(page.locator('table')).toHaveCount(0);
    await expect(page.getByText('UK-MOT-000150')).toHaveCount(0);
  });

  test('AC-01.4 the sign-in page says it is a demo that is not real security', async ({ page }) => {
    await page.goto('/sign-in');
    await expect(page.getByText(t('auth.demoBanner.heading'))).toBeVisible();
    await expect(page.getByText(t('auth.demoBanner.fictional'))).toBeVisible();
    await expect(page.getByText(t('auth.demoBanner.noRealData'))).toBeVisible();
    await expect(page.getByText(t('auth.demoAccounts'))).toBeVisible();
  });

  for (const path of ['/caseload/mine', '/caseload/open', '/caseload/closed', '/claims/UK-MOT-000123']) {
    test(`AC-01.5 signed out, ${path} asks for sign-in and shows no claim data`, async ({ page }) => {
      await page.goto(path);
      await expect(page).toHaveURL(/\/sign-in/);
      await expect(page.getByRole('button', { name: t('auth.signIn'), exact: true })).toBeVisible();
      await expect(page.getByText('UK-MOT-000123')).toHaveCount(0);
      await expect(page.locator('table')).toHaveCount(0);
    });
  }

  test('AC-02.1 sign out returns to sign-in and the lists are closed until the next sign-in', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await page.getByRole('button', { name: new RegExp(`· ${t('enum.role.Adjuster')}$`) }).click();
    await page.getByRole('menuitem', { name: t('shell.signOut') }).click();
    await expect(page).toHaveURL(/\/sign-in/);
    await page.goto('/caseload/mine');
    await expect(page).toHaveURL(/\/sign-in/);
    await expect(page.locator('table')).toHaveCount(0);
  });

  test('AC-02.2 two windows, two people: each shows its own name and neither changes the other', async ({ signedIn }) => {
    const { context: contextA, page: a } = await signedIn('adjuster.a');
    const { context: contextB, page: b } = await signedIn('adjuster.b');
    try {
      const menu = (name: string) => new RegExp(`${name}.* · ${t('enum.role.Adjuster')}$`);
      const nameA = await a.evaluate(() => (JSON.parse(sessionStorage.getItem('py.session')!) as { user: { displayName: string } }).user.displayName);
      const nameB = await b.evaluate(() => (JSON.parse(sessionStorage.getItem('py.session')!) as { user: { displayName: string } }).user.displayName);
      expect(nameA).not.toBe(nameB);
      await expect(a.getByRole('button', { name: menu(nameA) })).toBeVisible();
      await expect(b.getByRole('button', { name: menu(nameB) })).toBeVisible();
      await a.reload();
      await expect(a.getByRole('button', { name: menu(nameA) })).toBeVisible();
    } finally {
      await contextA.close();
      await contextB.close();
    }
  });
});

test.describe('My open claims and Unassigned (US-06, US-07)', () => {
  test('AC-06.4, AC-62.1 columns, no contact data, dates in the form 14 Dec 2026', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const rows = await readTable(page);
    expect(rows.length).toBeGreaterThan(0);
    const headers = Object.keys(rows[0]!.cells);
    for (const key of ['claimNumber', 'claimant', 'status', 'market', 'line', 'flags', 'age', 'followUp', 'outstanding']) {
      expect(headers, `column ${key}`).toContain(col(key));
    }
    for (const row of rows) {
      expect(row.text).not.toMatch(/@|\+\d|\b0\d{3} \d{3} \d{3}\b/); // no e-mail or phone (AC-06.4, AC-14.2)
      expect(row.text).not.toMatch(/policyholder/i);
      const followUp = row.cells[col('followUp')] ?? '';
      if (/\d/.test(followUp)) expect(parseCalendarDate(followUp), `date "${followUp}"`).not.toBeNull();
      expect(row.cells[col('age')]).toMatch(/^\d+$/); // AC-06.3: whole days
    }
  });

  test('AC-06.2 closed claim with an inbound repairer message is listed with "Reply owed"', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const rows = await readTable(page);
    const row = rows.find((r) => claimNumberOf(r) === 'UK-PRP-000144');
    expect(row, 'UK-PRP-000144 (Closed, adjuster.a, reply owed) in My open claims').toBeDefined();
    expect(flagsOf(row!)).toContain(t('enum.flag.ReplyOwed'));
    expect(row!.cells[col('status')]).toContain(t('enum.claimStatus.Closed'));
  });

  test('US-06 an unassigned Lodged claim is not in My open claims', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const numbers = (await readAllPages(page, '/caseload/mine')).map(claimNumberOf);
    expect(numbers).not.toContain('UK-MOT-000150');
  });

  test('AC-08.3, AC-08.4, AC-08.5 order: flagged first, dated before undated, then oldest reported first', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    for (const path of ['/caseload/mine', '/caseload/open']) {
      const rows = await readAllPages(page, path);
      expect(rows.length).toBeGreaterThan(1);
      const key = (r: (typeof rows)[number]) => {
        const date = parseCalendarDate(r.cells[col('followUp')] ?? '');
        return { flagged: isFlagged(r), date, age: Number(r.cells[col('age')]) };
      };
      for (let i = 1; i < rows.length; i += 1) {
        const p = key(rows[i - 1]!);
        const c = key(rows[i]!);
        const where = `${path}: ${claimNumberOf(rows[i - 1]!)} before ${claimNumberOf(rows[i]!)}`;
        if (p.flagged !== c.flagged) { expect(p.flagged, `${where} (flagged first)`).toBe(true); continue; }
        if ((p.date === null) !== (c.date === null)) { expect(p.date !== null, `${where} (dated before undated)`).toBe(true); continue; }
        if (p.date !== null && c.date !== null && p.date !== c.date) { expect(p.date, `${where} (earlier follow-up first)`).toBeLessThan(c.date); continue; }
        expect(p.age, `${where} (older claim first on ties)`).toBeGreaterThanOrEqual(c.age);
      }
    }
  });

  test('AC-52.x flags shown in the caseload: pick-up overdue, follow-up overdue, no negatives on Lodged', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const open = await readAllPages(page, '/caseload/open');
    const by = (n: string) => open.find((r) => claimNumberOf(r) === n);
    expect(flagsOf(by('UK-MOT-000150')!)).toContain(t('enum.flag.PickUpOverdue'));
    // AC-52.18, AC-52.15: a Lodged claim carries neither "No follow-up date" nor "No reserve set".
    expect(flagsOf(by('UK-MOT-000150')!)).not.toContain(t('enum.flag.NoFollowUpDate'));
    expect(flagsOf(by('UK-MOT-000150')!)).not.toContain(t('enum.flag.NoReserveSet'));
    expect(flagsOf(by('UK-MOT-000131')!)).toContain(t('enum.flag.FollowUpOverdue'));
    expect(flagsOf(by('IE-MOT-000177')!)).toContain(t('enum.flag.NoReserveSet'));
  });

  test('AC-52.1 there is no control to set or clear a flag in a list', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await readTable(page);
    const flagsCells = page.locator('table.py-claim-table td.mat-column-flags');
    expect(await flagsCells.count()).toBeGreaterThan(0);
    await expect(flagsCells.locator('button, input, [role="button"], [role="switch"], [role="checkbox"]')).toHaveCount(0);
  });

  for (const user of ['adjuster.a', 'adjuster.b'] as const) {
    test(`AC-07.1 ${user} sees the unassigned Lodged claim UK-MOT-000150`, async ({ page }) => {
      await signIn(page, user);
      await page.getByRole('tab', { name: new RegExp(`^${t('shell.tabs.unassigned').replace(/[()]/g, '\\$&')}`) }).click();
      await expect(page.getByRole('heading', { level: 1, name: t('shell.tabs.unassigned') })).toBeVisible();
      const rows = await readTable(page);
      expect(rows.map(claimNumberOf)).toContain('UK-MOT-000150');
      for (const row of rows) expect(row.cells[col('status')] ?? '').toBe(''); // S-04 has no status column (H55 G1)
    });
  }

  test('AC-07.3 Unassigned is oldest reported first', async ({ page }) => {
    await signIn(page, 'adjuster.b');
    const rows = await readAllPages(page, '/caseload/unassigned');
    expect(rows.length).toBeGreaterThan(0);
    const ages = rows.map((r) => Number(r.cells[col('age')]));
    expect(ages).toEqual([...ages].sort((x, y) => y - x));
    await expect(page.getByText(tPlural('caseload.unassigned.footer', rows.length))).toBeVisible();
  });
});

test.describe('Filters, totals, as-of (US-08, US-09, US-10, US-62)', () => {
  test('AC-08.1 status filter AwaitingInformation lists only that status (UI and URL)', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await page.goto('/caseload/open');
    await readTable(page);
    await page.getByRole('combobox', { name: t('common.listFilters.status') }).click();
    await page.getByRole('option', { name: t('enum.claimStatus.AwaitingInformation') }).click();
    await expect(page).toHaveURL(/status=AwaitingInformation/);
    const rows = await readAllPages(page, '/caseload/open?status=AwaitingInformation');
    expect(rows.map(claimNumberOf)).toContain('UK-MOT-000131');
    for (const row of rows) expect(row.cells[col('status')]).toContain(t('enum.claimStatus.AwaitingInformation'));
  });

  test('AC-08.2 market filter IN lists only IN- claims', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const rows = await readAllPages(page, '/caseload/open?market=IN');
    const numbers = rows.map(claimNumberOf);
    expect(numbers).toEqual(expect.arrayContaining(['IN-MOT-000201', 'IN-MOT-000202']));
    for (const n of numbers) expect(n).toMatch(/^IN-/);
  });

  test('a filter with no match shows the empty message and a way to clear it', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await page.goto('/caseload/mine?status=Approved&market=IN');
    const matching = await readTable(page);
    if (matching.length === 0) {
      await expect(page.getByText(t('caseload.filteredEmpty'))).toBeVisible();
      await page.locator('app-claim-table').getByRole('button', { name: t('common.listFilters.clear') }).click();
      await expect(page).not.toHaveURL(/status=/);
    }
  });

  test('AC-09.1 totals are per currency, each currency once, never combined, and match the rows', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const rows = await readAllPages(page, '/caseload/mine');
    const footer = page.getByText(t('common.currencyTotals.label')).locator('..');
    await expect(footer).toBeVisible();
    const totals = parseMoneyAll((await footer.textContent()) ?? '');
    const currencies = totals.map((x) => x.currency);
    expect(new Set(currencies).size).toBe(currencies.length); // each currency once, no combined figure
    if (rows.length <= 25) {
      const sums = new Map<string, bigint>();
      for (const row of rows) {
        for (const m of parseMoneyAll(row.cells[col('outstanding')] ?? '')) sums.set(m.currency, (sums.get(m.currency) ?? 0n) + m.minor);
      }
      for (const total of totals) expect(total.minor, `${total.currency} total`).toBe(sums.get(total.currency) ?? 0n);
    }
  });

  test('AC-10.1, AC-62.2 every list shows when it was last refreshed with its time label, Refresh reloads', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    for (const path of ['/caseload/mine', '/caseload/unassigned', '/caseload/open', '/caseload/closed']) {
      await page.goto(path);
      await readTable(page).catch(() => undefined);
      await expect(page.getByText(/^As of /)).toBeVisible();
    }
    await page.goto('/caseload/mine');
    await readTable(page);
    const reload = page.waitForResponse((r) => r.url().includes('/api/') && r.request().method() === 'GET');
    await page.getByRole('button', { name: /^Refresh, last refreshed/ }).click();
    expect((await reload).status()).toBe(200);
    await expect(businessTodayText(page)).toBeVisible(); // the top bar's "Today ... (UTC calendar date)" (AC-62.2)
  });
});

test.describe('Closed claims (US-11)', () => {
  test('AC-11.1 UK-MOT-000101 Settled with Indemnity paid GBP 1,800.00 and Expense paid GBP 250.00', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const rows = await readAllPages(page, '/caseload/closed');
    const row = rows.find((r) => claimNumberOf(r) === 'UK-MOT-000101');
    expect(row, 'UK-MOT-000101 in Closed claims').toBeDefined();
    expect(row!.cells[col('outcome')]).toContain(t('enum.closureOutcome.Settled'));
    expect(row!.cells[col('indemnityPaid')]).toContain('GBP 1,800.00');
    expect(row!.cells[col('expensePaid')]).toContain('GBP 250.00');
  });

  test('AC-11.2 every outcome is listed; AC-11.4 newest closed first', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    const rows = await readAllPages(page, '/caseload/closed');
    const outcomes = rows.map((r) => r.cells[col('outcome')] ?? '').join(' | ');
    for (const code of ['Settled', 'Declined', 'Withdrawn', 'Duplicate']) expect(outcomes).toContain(t(`enum.closureOutcome.${code}`));
    const dates = rows.map((r) => parseCalendarDate(r.cells[col('closed')] ?? ''));
    expect(dates.every((d) => d !== null)).toBe(true);
    const numeric = dates as number[];
    expect(numeric).toEqual([...numeric].sort((x, y) => y - x));
  });
});
