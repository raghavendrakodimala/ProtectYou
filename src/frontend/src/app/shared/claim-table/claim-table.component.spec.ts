import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { TestbedHarnessEnvironment } from '@angular/cdk/testing/testbed';
import { MatPaginatorHarness } from '@angular/material/paginator/testing';
import { Router, provideRouter } from '@angular/router';
import { CaseloadRow, ClosedClaimRow, OpenClaimRow } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ClaimTableColumn, ClaimTableComponent, ClaimTablePage, ClaimTableRow } from './claim-table.component';

const reference = {
  minorUnits: (currency: string) => ({ EUR: 2, GBP: 2, INR: 2 } as Record<string, number>)[currency],
  declineReasonLabel: (code: string) => (code === 'LATE_NOTIFICATION' ? 'Late notification' : code),
};

/** E06 rows (ui-spec §4.0 sample data), typed by `api.models.ts`. */
const MINE: CaseloadRow[] = [
  { claimNumber: 'UK-MOT-000131', claimantName: 'Priya Fernsby', status: 'AwaitingInformation', market: 'UK', line: 'Motor',
    flags: ['FollowUpOverdue'], ageDays: 41, followUpDate: '2026-11-15', outstanding: { amount: '2400.00', currency: 'GBP' } },
  { claimNumber: 'IE-MOT-000177', claimantName: 'Ciarán Dowley', status: 'InAssessment', market: 'IE', line: 'Motor',
    flags: ['NoFollowUpDate', 'NoReserveSet'], ageDays: 2, followUpDate: null, outstanding: { amount: '0.00', currency: 'EUR' } },
];
const MINE_COLUMNS: ClaimTableColumn[] = ['claimNumber', 'claimant', 'status', 'market', 'line', 'flags', 'age', 'followUp', 'outstanding'];

const OPEN: OpenClaimRow[] = [
  { claimNumber: 'AU-PRP-000140', claimantName: 'Liam Corrowee', status: 'Lodged', market: 'AU', line: 'Property',
    flags: ['PickUpOverdue'], ageDays: 5, followUpDate: null, assignee: null,
    indemnityOutstanding: { amount: '0.00', currency: 'INR' }, expenseOutstanding: { amount: '15000.00', currency: 'INR' } },
  { claimNumber: 'FR-PRP-000210', claimantName: 'Élise Marvant', status: 'Approved', market: 'FR', line: 'Property',
    flags: [], ageDays: 18, followUpDate: '2026-12-16', assignee: { id: 'b', displayName: 'Adjuster B' },
    indemnityOutstanding: { amount: '10000.00', currency: 'EUR' }, expenseOutstanding: { amount: '0.00', currency: 'EUR' } },
];

const CLOSED: ClosedClaimRow[] = [
  { claimNumber: 'UK-MOT-000101', claimantName: 'Ben Ashcombe', market: 'UK', line: 'Motor', outcome: 'Settled',
    declineReason: null, closedAt: '2026-12-14T16:05:00Z', indemnityPaid: { amount: '1800.00', currency: 'GBP' },
    expensePaid: { amount: '250.00', currency: 'GBP' }, flags: [] },
];

/** A Declined E10 row carries its decline reason code (code audit T9.09 and T9.11, B3). */
const DECLINED: ClosedClaimRow = {
  claimNumber: 'IE-MOT-000170', claimantName: 'Aoife Brennick', market: 'IE', line: 'Motor', outcome: 'Declined',
  declineReason: 'LATE_NOTIFICATION', closedAt: '2026-12-10T09:00:00Z', indemnityPaid: { amount: '0.00', currency: 'EUR' },
  expensePaid: { amount: '300.00', currency: 'EUR' }, flags: [],
};

@Component({
  standalone: true,
  imports: [ClaimTableComponent],
  template: `
    <app-claim-table
      [rows]="rows()"
      [columns]="columns()"
      caption="My open claims, 2 claims"
      [loading]="loading()"
      [page]="page()"
      [pageSize]="25"
      [totalCount]="totalCount()"
      [pageSizeOptions]="[25, 50]"
      [linkState]="linkState()"
      (openClaim)="opened.push($event)"
      (pageChange)="pages.push($event)"
    >
      <p class="empty">empty</p>
    </app-claim-table>
  `,
})
class Host {
  readonly rows = signal<readonly ClaimTableRow[]>(MINE);
  readonly columns = signal<readonly ClaimTableColumn[]>(MINE_COLUMNS);
  readonly loading = signal(false);
  readonly page = signal(1);
  readonly totalCount = signal(2);
  readonly linkState = signal<Record<string, unknown> | undefined>(undefined);
  readonly opened: string[] = [];
  readonly pages: ClaimTablePage[] = [];
}

describe('ClaimTableComponent', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ReferenceStore, useValue: reference }],
    });
  });

  const render = async (set: (h: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    set(fixture.componentInstance);
    await fixture.whenStable();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  /** Visible text of each cell: icon ligatures and visually hidden text left out. */
  const cellTexts = (tr: Element) => [...tr.querySelectorAll('td')].map((td) => {
    const copy = td.cloneNode(true) as HTMLElement;
    copy.querySelectorAll('mat-icon, .py-visually-hidden').forEach((e) => e.remove());
    return copy.textContent?.replace(/\s+/g, ' ').trim();
  });

  it('is a semantic table: hidden caption and scope="col" headers in the given column order', async () => {
    const { root } = await render();
    const table = root.querySelector('table')!;
    expect(table.querySelector('caption')?.textContent).toBe('My open claims, 2 claims');
    expect(table.querySelector('caption')?.className).toBe('py-visually-hidden');
    const headers = [...table.querySelectorAll('thead th')];
    expect(headers.every((th) => th.getAttribute('scope') === 'col')).toBe(true);
    expect(headers.map((th) => th.textContent?.trim())).toEqual(
      ['Claim number', 'Claimant', 'Status', 'Market', 'Line', 'Flags', 'Age (days)', 'Follow-up', 'Outstanding']);
  });

  it('sits in a labelled, focusable scroll region (ui-spec §9.6) with the claim-number column sticky', async () => {
    const { root } = await render();
    const region = root.querySelector('[role="region"]')!;
    expect(region.getAttribute('aria-label')).toBe('My open claims, 2 claims');
    expect(region.getAttribute('tabindex')).toBe('0');
    expect(root.querySelector('thead th')?.classList).toContain('mat-mdc-table-sticky');
  });

  it('renders E06 rows in server order: link, chips with text, age, date, amount with its code', async () => {
    const { root } = await render();
    const rows = [...root.querySelectorAll('tbody tr')];
    expect(cellTexts(rows[0])).toEqual(
      ['UK-MOT-000131', 'Priya Fernsby', 'Awaiting information', 'UK', 'Motor', 'Follow-up overdue', '41', '15 Nov 2026', 'GBP 2,400.00']);
    expect(rows[1].querySelector('app-flag-chips ul')?.getAttribute('aria-label')).toBe('Flags: No reserve set, No follow-up date');
    expect(rows[1].querySelectorAll('td')[7].querySelector('.py-visually-hidden')?.textContent).toBe('not applicable');
    expect(cellTexts(rows[1])[8]).toBe('EUR 0.00');
  });

  it('right-aligns amounts and counts in tabular numerals; dates stay left-aligned (ui-spec §8.3)', async () => {
    const { root } = await render();
    const cells = root.querySelectorAll('tbody tr')[0].querySelectorAll('td');
    for (const index of [6, 8]) {
      expect(getComputedStyle(cells[index]).textAlign).toBe('end');
      expect(getComputedStyle(cells[index]).fontVariantNumeric).toBe('tabular-nums');
    }
    expect(getComputedStyle(cells[7]).textAlign).toBe('start');
    const amountHeader = root.querySelectorAll('thead th')[8];
    expect(getComputedStyle(amountHeader).textAlign).toBe('end');
  });

  it('makes the claim number the real link to the claim page', async () => {
    const { root } = await render();
    const link = root.querySelector('tbody a')!;
    expect(link.getAttribute('href')).toBe('/claims/UK-MOT-000131');
  });

  it('emits openClaim when the row is clicked (mouse convenience), not when the link is', async () => {
    const { fixture, root } = await render();
    (root.querySelectorAll('tbody tr')[1].querySelectorAll('td')[1] as HTMLElement).click();
    expect(fixture.componentInstance.opened).toEqual(['IE-MOT-000177']);
  });

  it('renders E08 rows: assignee or "Unassigned" (no dash), Indemnity and Expense outstanding', async () => {
    const { root } = await render((h) => {
      h.rows.set(OPEN);
      h.columns.set(['claimNumber', 'status', 'assignee', 'flags', 'indemnityOutstanding', 'expenseOutstanding']);
    });
    const rows = [...root.querySelectorAll('tbody tr')];
    expect(cellTexts(rows[0])).toEqual(['AU-PRP-000140', 'Lodged', 'Unassigned', 'Pick-up overdue', 'INR 0.00', 'INR 15,000.00']);
    // ui-spec T9.09/T9.11 follow-up: the word alone, no leading dash (S-05a "Assignee").
    expect(rows[0].querySelectorAll('td')[2].textContent?.trim()).toBe('Unassigned');
    expect(cellTexts(rows[1])).toEqual(['FR-PRP-000210', 'Approved', 'Adjuster B', '', 'EUR 10,000.00', 'EUR 0.00']);
    expect(rows[1].querySelector('app-flag-chips .py-visually-hidden')?.textContent).toBe('No flags');
  });

  it('renders E10 rows: outcome, closed date (UTC calendar date), final paid per cost type', async () => {
    const { root } = await render((h) => {
      h.rows.set(CLOSED);
      h.columns.set(['claimNumber', 'outcome', 'closed', 'indemnityPaid', 'expensePaid', 'flags']);
    });
    expect(cellTexts(root.querySelector('tbody tr')!)).toEqual(
      ['UK-MOT-000101', 'Settled', '14 Dec 2026', 'GBP 1,800.00', 'GBP 250.00', '']);
  });

  it('shows "{Outcome} ({decline reason label})" for a Declined row (ui-spec S-06; B3)', async () => {
    const { root } = await render((h) => {
      h.rows.set([DECLINED, ...CLOSED]);
      h.columns.set(['claimNumber', 'outcome']);
    });
    const rows = [...root.querySelectorAll('tbody tr')];
    expect(cellTexts(rows[0])).toEqual(['IE-MOT-000170', 'Declined (Late notification)']);
    expect(cellTexts(rows[1])).toEqual(['UK-MOT-000101', 'Settled']);
  });

  it('a decline reason on a row whose outcome is not Declined is not shown', async () => {
    const { root } = await render((h) => {
      h.rows.set([{ ...CLOSED[0], declineReason: 'LATE_NOTIFICATION' }]);
      h.columns.set(['claimNumber', 'outcome']);
    });
    expect(cellTexts(root.querySelector('tbody tr')!)[1]).toBe('Settled');
  });

  it('carries linkState as the router state of the claim-number link (B2)', async () => {
    const { fixture, root } = await render((h) => h.linkState.set({ returnTo: '/caseload/mine?market=UK' }));
    const navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const link = root.querySelector('tbody a') as HTMLAnchorElement;
    link.click();
    expect(navigateByUrl).toHaveBeenCalledWith(expect.anything(), expect.objectContaining({ state: { returnTo: '/caseload/mine?market=UK' } }));
    // The link handles its own activation; the row's mouse convenience does not fire as well.
    expect(fixture.componentInstance.opened).toEqual([]);
  });

  it('without linkState the claim link carries no router state', async () => {
    const { root } = await render();
    const navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    (root.querySelector('tbody a') as HTMLAnchorElement).click();
    expect(navigateByUrl).toHaveBeenCalledWith(expect.anything(), expect.objectContaining({ state: undefined }));
  });

  it('shows "Closed · {Outcome}" in the status column of a closed row', async () => {
    const { root } = await render((h) => {
      h.rows.set(CLOSED);
      h.columns.set(['claimNumber', 'status']);
    });
    expect(cellTexts(root.querySelector('tbody tr')!)[1]).toBe('Closed · Settled');
  });

  it('while loading: aria-busy, a named progress bar, and skeleton rows when there are no rows yet', async () => {
    vi.useFakeTimers();
    try {
      const fixture = TestBed.createComponent(Host);
      const h = fixture.componentInstance;
      h.loading.set(true);
      h.rows.set([]);
      h.totalCount.set(0);
      fixture.detectChanges();
      const root = fixture.nativeElement as HTMLElement;
      expect(root.querySelector('table')?.getAttribute('aria-busy')).toBe('true');
      expect(root.querySelector('mat-progress-bar')?.getAttribute('aria-label')).toBe('Loading');
      expect(root.querySelector('app-skeleton')).not.toBeNull();
      vi.advanceTimersByTime(300);
      fixture.detectChanges();
      expect(root.querySelectorAll('app-skeleton .py-skeleton__bar')).toHaveLength(8);
      expect(root.querySelector('.empty')).toBeNull();
    } finally {
      vi.useRealTimers();
    }
  });

  it('shows the projected empty content when loaded with no rows', async () => {
    const { root } = await render((h) => { h.rows.set([]); h.totalCount.set(0); });
    expect(root.querySelector('table')?.getAttribute('aria-busy')).toBe('false');
    expect(root.querySelector('mat-progress-bar')).toBeNull();
    expect(root.querySelector('.empty')).not.toBeNull();
    expect(root.querySelector('mat-paginator')).toBeNull();
  });

  it('pages 1-based with paginator texts from en.json', async () => {
    const { fixture } = await render((h) => { h.totalCount.set(60); h.page.set(2); });
    const paginator = await TestbedHarnessEnvironment.loader(fixture).getHarness(MatPaginatorHarness);
    expect(await paginator.getRangeLabel()).toBe('26–50 of 60');
    const host = (fixture.nativeElement as HTMLElement);
    expect(host.querySelector('.mat-mdc-paginator-page-size-label')?.textContent?.trim()).toBe('Rows per page');
    expect(host.querySelector('.mat-mdc-paginator-navigation-next')?.getAttribute('aria-label')).toBe('Next page');
    await paginator.goToNextPage();
    expect(fixture.componentInstance.pages).toEqual([{ page: 3, pageSize: 25 }]);
  });
});
