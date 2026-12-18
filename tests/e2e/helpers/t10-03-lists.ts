/**
 * Helpers of T10.03 (lists, search, Manager view-only) and T10.09 (timing).
 *
 * Test, expect, display text (`t`), the demo password and the sign-in come from the T10.01 harness
 * (`../fixtures`), so every spec gets the RATE-HEADROOM watcher. Only task-specific helpers live here:
 * the claim-table parsers, `tPlural`, the start-page wait and the token reader.
 */
import type { Locator, Page } from '@playwright/test';
import { demoPassword, expect, signInAs, t, test, type DemoUser } from '../fixtures';

export { demoPassword, expect, t, test, type DemoUser };

/** `key.one` or `key.other` for the count. */
export const tPlural = (key: string, count: number, params: Record<string, string | number> = {}): string =>
  t(`${key}.${count === 1 ? 'one' : 'other'}`, { count, ...params });

export const START_PATH: Record<DemoUser, string> = {
  'adjuster.a': '/caseload/mine',
  'adjuster.b': '/caseload/mine',
  manager: '/caseload/open',
};

export async function fillSignIn(page: Page, username: string, password: string): Promise<void> {
  await page.getByRole('textbox', { name: t('auth.username') }).fill(username);
  await page.getByLabel(t('auth.password'), { exact: true }).fill(password);
  await page.getByRole('button', { name: t('auth.signIn'), exact: true }).click();
}

/** Signs in through S-01 and waits for the role's start page. */
export async function signIn(page: Page, user: DemoUser): Promise<void> {
  await signInAs(page, user);
  await page.waitForURL(`**${START_PATH[user]}`);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
}

/** The token of this tab, from `sessionStorage['py.session']` (per-tab session, FR-05). */
export async function tokenOf(page: Page): Promise<string> {
  const raw = await page.evaluate(() => sessionStorage.getItem('py.session'));
  if (!raw) throw new Error('No session in this tab');
  return (JSON.parse(raw) as { accessToken: string }).accessToken;
}

export interface TableRow {
  readonly cells: Readonly<Record<string, string>>;
  readonly text: string;
}

/** Waits for the claim table of the page to finish loading (rows or the empty message). */
export async function tableLoaded(page: Page): Promise<void> {
  await expect(page.locator('table.py-claim-table')).toHaveAttribute('aria-busy', 'false');
}

/** The rows now shown, each as { header text -> cell text }. */
export async function readTable(page: Page): Promise<TableRow[]> {
  await tableLoaded(page);
  return page.locator('table.py-claim-table').evaluate((table) => {
    const headers = Array.from(table.querySelectorAll('thead th')).map((th) => (th.textContent ?? '').trim());
    return Array.from(table.querySelectorAll('tbody tr')).map((tr) => {
      const cells: Record<string, string> = {};
      Array.from(tr.querySelectorAll('td')).forEach((td, i) => {
        cells[headers[i] ?? String(i)] = (td.textContent ?? '').replace(/\s+/g, ' ').trim();
      });
      return { cells, text: (tr.textContent ?? '').replace(/\s+/g, ' ').trim() };
    });
  });
}

/** Every page of a list, by the `page` query parameter (25 rows a page). */
export async function readAllPages(page: Page, path: string): Promise<TableRow[]> {
  const all: TableRow[] = [];
  for (let n = 1; n <= 20; n += 1) {
    await page.goto(n === 1 ? path : `${path}${path.includes('?') ? '&' : '?'}page=${n}`);
    const rows = await readTable(page);
    if (rows.length === 0) break;
    all.push(...rows);
    if (rows.length < 25) break;
  }
  return all;
}

export const claimNumberOf = (row: TableRow): string => row.cells[t('common.claimTable.claimNumber')] ?? '';
export const headerNames = (keys: readonly string[]): string[] => keys.map((key) => t(key));

const FLAG_LABELS = ['FollowUpOverdue', 'ReplyOwed', 'PickUpOverdue', 'CoverageAlert', 'NoReserveSet', 'NoFollowUpDate',
  'PaymentNeedsAction'].map((code) => t(`enum.flag.${code}`));
export const flagsOf = (row: TableRow): string[] => {
  const text = row.cells[t('common.claimTable.flags')] ?? '';
  return FLAG_LABELS.filter((label) => text.includes(label));
};
/** A row is "flagged" for ordering when it carries a flag that the order rule counts (FR-14); every shown flag counts. */
export const isFlagged = (row: TableRow): boolean => flagsOf(row).length > 0;

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
/** "14 Dec 2026" (AC-62.1) to a sortable number, or null for no date. */
export function parseCalendarDate(text: string): number | null {
  const match = /^(\d{1,2}) ([A-Z][a-z]{2}) (\d{4})$/.exec(text.trim());
  if (!match) return null;
  const month = MONTHS.indexOf(match[2]!);
  return month < 0 ? null : Number(match[3]) * 10000 + (month + 1) * 100 + Number(match[1]);
}

export interface ParsedMoney { readonly currency: string; readonly minor: bigint }
/** Every "GBP 1,234.50" or "INR 12,50,000.00" in a text, as currency and minor units (2 decimals). */
export function parseMoneyAll(text: string): ParsedMoney[] {
  return Array.from(text.matchAll(/\b([A-Z]{3}) (-?[\d,]+)\.(\d{2})\b/g)).map((m) => ({
    currency: m[1]!,
    minor: BigInt(`${m[2]!.replace(/,/g, '')}${m[3]!}`),
  }));
}

export const businessTodayText = (page: Page): Locator => page.getByText(/^Today .+ \(UTC calendar date\)$/);
