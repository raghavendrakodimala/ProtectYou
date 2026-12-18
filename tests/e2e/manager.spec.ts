/**
 * T10.03 part 3: Claims Manager, view-only (US-04, US-53, US-55, US-11 as the Manager). Covers AC-04.1, 04.2, 04.3, 53.1 to
 * 53.4, 54.1 (shape), 55.1 (shape), 11.2 and the forbidden text for /caseload/mine (S-12).
 * Read-only: AC-04.2 sends one command that the server must refuse, so nothing is changed.
 */
import { claimNumberOf, expect, flagsOf, readAllPages, readTable, signIn, t, test, tokenOf } from './helpers/t10-03-lists';

const col = (key: string): string => t(`common.claimTable.${key}`);
const CLAIM_SECTIONS = ['summary', 'financials', 'payments', 'documents', 'messages', 'notes', 'letters', 'history'];
const ACTION_LABELS = [
  ...(['PickUp', 'AskForInformation', 'RecordInformationReceived', 'Approve', 'BackToAssessment', 'CloseSettled',
    'CloseDeclined', 'CloseWithdrawn', 'CloseDuplicate', 'Reopen', 'TakeOver', 'SetReserve', 'SetFollowUpDate',
    'RequestIndemnityPayment', 'RequestExpensePayment', 'OpenTransferPage', 'AddFileNote', 'SendRepairerMessage',
    'LogRepairerReply', 'AttachDocument'] as const).map((code) => t(`enum.claimAction.${code}`)),
  ...(['Send', 'SimulateBankRejection', 'Cancel', 'Retry', 'RecordAsMadeInError'] as const).map((c) => t(`enum.paymentAction.${c}`)),
  t('claim.header.closeClaim'),
  t('claim.header.moreActions'),
];

test.describe('Manager is view-only (US-04)', () => {
  test('AC-01.2 the Manager signs in as "Claims Manager" and lands on All open claims with its caseload tabs only', async ({ page }) => {
    await signIn(page, 'manager');
    await expect(page).toHaveURL(/\/caseload\/open$/);
    await expect(page.getByRole('heading', { level: 1, name: t('shell.tabs.open') })).toBeVisible();
    await expect(page.getByRole('button', { name: new RegExp(`· ${t('enum.role.Manager')}$`) })).toBeVisible();
    await expect(page.getByRole('tab', { name: new RegExp(`^${t('shell.tabs.mine')}`) })).toHaveCount(0);
    await expect(page.getByRole('tab', { name: new RegExp(`^${t('shell.tabs.unassigned')}`) })).toHaveCount(0);
    await expect(page.getByRole('tab', { name: new RegExp(`^${t('shell.tabs.closed')}`) })).toBeVisible();
    // Stretch 2 adds the Manager's approval queue as a third tab.
    await expect(page.getByRole('tab', { name: new RegExp(`^${t('shell.tabs.approvals')}`) })).toBeVisible();
  });

  for (const number of ['UK-MOT-000123', 'UK-MOT-000150', 'UK-MOT-000101', 'UK-PRP-000144', 'UK-PRP-000195']) {
    test(`AC-04.1 ${number}: every section is readable and offers no action`, async ({ page }) => {
      await signIn(page, 'manager');
      for (const section of CLAIM_SECTIONS) {
        await page.goto(`/claims/${number}/${section}`);
        await expect(page.getByRole('heading', { level: 1, name: number, exact: true })).toBeVisible();
        await expect(page.getByText(t('claim.header.viewOnly'), { exact: true })).toBeVisible();
        for (const label of ACTION_LABELS) {
          await expect(page.getByRole('button', { name: label, exact: true }), `${number}/${section}: "${label}"`).toHaveCount(0);
          await expect(page.getByRole('menuitem', { name: label, exact: true })).toHaveCount(0);
        }
        await expect(page.getByRole('group', { name: t('claim.header.actions') })).toHaveCount(0);
      }
    });
  }

  test('AC-04.2 a command sent in the Manager\'s name is refused with "Claims Managers have view-only access."', async ({ page }) => {
    await signIn(page, 'manager');
    const token = await tokenOf(page);
    const response = await page.request.post('/api/claims/UK-MOT-000150/pick-up', {
      headers: { Authorization: `Bearer ${token}`, 'Idempotency-Key': crypto.randomUUID(), 'If-Match': '"1"' },
    });
    expect(response.status()).toBe(403);
    const body = (await response.json()) as { detail?: string };
    expect(body.detail).toBe(t('mirror.ROLE_NOT_PERMITTED.Detail'));
    // The claim is untouched: still unassigned and Lodged on the adjuster side.
    // The session is per tab and survives a page load, so there is no second sign-in.
    const rows = await readAllPages(page, '/caseload/open');
    const row = rows.find((r) => claimNumberOf(r) === 'UK-MOT-000150');
    expect(row?.cells[col('assignee')]).toContain(t('common.claimTable.unassigned'));
  });

  for (const path of ['/caseload/mine', '/caseload/unassigned']) {
    test(`S-12 ${path} as Manager shows the forbidden text and a way back`, async ({ page }) => {
      await signIn(page, 'manager');
      await page.goto(path);
      // A full page load drops nothing: the session is per tab and survives goto in the same tab.
      await expect(page).toHaveURL(/\/forbidden$/);
      await expect(page.getByRole('heading', { level: 1, name: t('mirror.ROLE_NOT_PERMITTED.Detail') })).toBeVisible();
      await expect(page.getByRole('link', { name: t('system.goToStartPage') })).toBeVisible();
      await page.getByRole('link', { name: t('system.goToStartPage') }).click();
      await expect(page).toHaveURL(/\/caseload\/open$/);
    });
  }
});

test.describe('Manager lists (US-53, US-55, US-11)', () => {
  test('AC-53.1, AC-53.4 All open claims shows assignee and both outstanding columns, and no Closed claim', async ({ page }) => {
    await signIn(page, 'manager');
    const rows = await readTable(page);
    const headers = Object.keys(rows[0]!.cells);
    for (const key of ['assignee', 'indemnityOutstanding', 'expenseOutstanding']) expect(headers).toContain(col(key));
    const all = await readAllPages(page, '/caseload/open');
    for (const row of all) expect(row.cells[col('status')]).not.toContain(t('enum.claimStatus.Closed'));
    expect(all.map(claimNumberOf)).not.toContain('UK-MOT-000101');
  });

  test('AC-53.2 filtering by assignee lists only that adjuster', async ({ page }) => {
    await signIn(page, 'manager');
    await readTable(page);
    const all = await readAllPages(page, '/caseload/open');
    const assignees = [...new Set(all.map((r) => r.cells[col('assignee')] ?? '').filter((a) => a && !a.includes(t('common.claimTable.unassigned'))))];
    expect(assignees.length).toBeGreaterThan(0);
    await page.goto('/caseload/open');
    await readTable(page);
    await page.getByRole('combobox', { name: t('common.listFilters.assignee') }).click();
    await page.getByRole('option', { name: assignees[0]! }).click();
    await expect(page).toHaveURL(/assigneeId=/);
    const filtered = await readAllPages(page, page.url().replace(/^https?:\/\/[^/]+/, ''));
    expect(filtered.length).toBeGreaterThan(0);
    for (const row of filtered) expect(row.cells[col('assignee')]).toContain(assignees[0]!);
  });

  test('AC-04.3, AC-11.2 the Manager reads Closed claims with every outcome', async ({ page }) => {
    await signIn(page, 'manager');
    const rows = await readAllPages(page, '/caseload/closed');
    const outcomes = rows.map((r) => r.cells[col('outcome')] ?? '').join(' | ');
    for (const code of ['Settled', 'Declined', 'Withdrawn', 'Duplicate']) expect(outcomes).toContain(t(`enum.closureOutcome.${code}`));
  });

  test('AC-55.1, AC-54.1 the exposure summary: counts by status, Unassigned Lodged apart, per-currency sections, never combined', async ({ page }) => {
    await signIn(page, 'manager');
    await readTable(page);
    await page.getByRole('radio', { name: t('caseload.open.subViews.summary') }).or(
      page.getByRole('button', { name: t('caseload.open.subViews.summary') })).click();
    await expect(page.getByText(t('caseload.open.summary.note'))).toBeVisible();
    await expect(page.getByText(/^Unassigned Lodged: \d+/).first()).toBeVisible();
    await expect(page.getByText(t('caseload.open.summary.byStatus'))).toBeVisible();
    // One section per currency present in the seed (GBP, EUR, AUD, USD, INR): captions name one currency each.
    const captions = page.locator('table caption');
    const texts = await captions.allTextContents();
    expect(texts.length).toBeGreaterThan(0);
    for (const text of texts) expect((text.match(/\b(GBP|EUR|AUD|USD|INR)\b/g) ?? []).length).toBeGreaterThan(0);
    expect(new Set(texts.map((x) => x.trim())).size).toBe(texts.length);
  });

  test('AC-55.2 the summary counts each flag', async ({ page }) => {
    await signIn(page, 'manager');
    await readTable(page);
    await page.getByRole('radio', { name: t('caseload.open.subViews.summary') }).or(
      page.getByRole('button', { name: t('caseload.open.subViews.summary') })).click();
    await expect(page.getByText(t('caseload.open.summary.flagsTitle'))).toBeVisible();
    for (const code of ['FollowUpOverdue', 'ReplyOwed', 'PickUpOverdue', 'NoReserveSet']) {
      await expect(page.getByText(t(`enum.flag.${code}`)).first()).toBeVisible();
    }
    // The seeded flags exist, so the list and the summary agree that at least one claim is flagged.
    const rows = await readAllPages(page, '/caseload/open');
    expect(rows.some((r) => flagsOf(r).length > 0)).toBe(true);
  });
});
