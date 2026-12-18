import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import en from '../../core/i18n/messages/en.json';
import { OpenSummary } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ListFilterValue } from '../../shared/list-filters/list-filters.component';
import { ExposureSummaryComponent } from './exposure-summary.component';

const money = (amount: string, currency: string) => ({ amount, currency });

/** E09 fixture typed by `api.models.ts`: the claims of AC-54.1, AC-55.1 and AC-55.2. */
const SUMMARY: OpenSummary = {
  asOf: '2026-12-15T10:42:00Z',
  exposure: [
    {
      currency: 'INR',
      lines: [
        { market: 'IN', line: 'Motor', indemnityOutstanding: money('120000.00', 'INR'), expenseOutstanding: money('15000.00', 'INR'),
          indemnityIncurred: money('150000.00', 'INR'), expenseIncurred: money('18000.00', 'INR'),
          totalOutstanding: money('135000.00', 'INR'), totalIncurred: money('168000.00', 'INR') },
      ],
      indemnityOutstanding: money('120000.00', 'INR'), expenseOutstanding: money('15000.00', 'INR'), totalOutstanding: money('135000.00', 'INR'),
      indemnityIncurred: money('150000.00', 'INR'), expenseIncurred: money('18000.00', 'INR'), totalIncurred: money('168000.00', 'INR'),
    },
    {
      currency: 'EUR',
      lines: [
        { market: 'IE', line: 'Motor', indemnityOutstanding: money('4000.00', 'EUR'), expenseOutstanding: money('500.00', 'EUR'),
          indemnityIncurred: money('4200.00', 'EUR'), expenseIncurred: money('650.00', 'EUR'),
          totalOutstanding: money('4500.00', 'EUR'), totalIncurred: money('4850.00', 'EUR') },
        { market: 'FR', line: 'Property', indemnityOutstanding: money('10000.00', 'EUR'), expenseOutstanding: money('0.00', 'EUR'),
          indemnityIncurred: money('10000.00', 'EUR'), expenseIncurred: money('0.00', 'EUR'),
          totalOutstanding: money('10000.00', 'EUR'), totalIncurred: money('10000.00', 'EUR') },
      ],
      indemnityOutstanding: money('14000.00', 'EUR'), expenseOutstanding: money('500.00', 'EUR'), totalOutstanding: money('14500.00', 'EUR'),
      indemnityIncurred: money('14200.00', 'EUR'), expenseIncurred: money('650.00', 'EUR'), totalIncurred: money('14850.00', 'EUR'),
    },
  ],
  countsByStatus: { Lodged: 2, InAssessment: 4, AwaitingInformation: 1, Approved: 3 },
  countsByFlag: { FollowUpOverdue: 3, ReplyOwed: 1 },
  unassignedLodged: 2,
  openCount: 10,
};

@Component({
  selector: 'app-host',
  imports: [ExposureSummaryComponent],
  template: `<app-exposure-summary [summary]="summary()" [filters]="filters()" />`,
})
class Host {
  readonly summary = signal<OpenSummary>(SUMMARY);
  readonly filters = signal<ListFilterValue>({ status: null, market: null, assigneeId: null });
}

describe('ExposureSummaryComponent (S-05b)', () => {
  let root: HTMLElement;
  let host: Host;
  let fixture: ComponentFixture<Host>;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [{
        provide: ReferenceStore,
        useValue: {
          adjusters: () => [{ id: 'adj-a', displayName: 'Adjuster A' }],
          minorUnits: (currency: string) => ({ EUR: 2, INR: 2 } as Record<string, number>)[currency],
        },
      }],
    });
    fixture = TestBed.createComponent(Host);
    host = fixture.componentInstance;
    await fixture.whenStable();
    root = fixture.nativeElement as HTMLElement;
  });

  const text = (): string => root.textContent ?? '';
  const sections = (): HTMLElement[] => [...root.querySelectorAll<HTMLElement>('.py-exposure__currency')];
  const rows = (section: HTMLElement): string[][] => [...section.querySelectorAll('tbody tr')]
    .map((tr) => [...tr.children].map((cell) => cell.textContent?.trim() ?? ''));

  const totalRow = (section: HTMLElement): string[] => [...(section.querySelector('tfoot tr')?.children ?? [])]
    .map((cell) => cell.textContent?.trim() ?? '');

  it('shows the counts by status and Unassigned Lodged apart from the money (AC-55.1)', () => {
    expect(text()).toContain(en.caseload.open.summary.countsTitle);
    expect(text()).toContain(en.caseload.open.summary.byStatus);
    for (const count of ['Lodged 2', 'In assessment 4', 'Awaiting information 1', 'Approved 3']) {
      expect(text()).toContain(count);
    }
    expect(text()).toContain('Unassigned Lodged: 2 (no reserve; not in figures)');
  });

  it('shows a count for every flag in rule order, zeros included (AC-55.2)', () => {
    const flagCard = [...root.querySelectorAll('.py-exposure__card')]
      .find((card) => card.querySelector('h2')?.textContent?.trim() === en.caseload.open.summary.flagsTitle);
    const counts = [...(flagCard?.querySelectorAll('.py-exposure__count') ?? [])].map((c) => c.textContent?.trim());
    expect(counts).toEqual([
      'Follow-up overdue 3', 'Reply owed 1', 'Pick-up overdue 0', 'Coverage alert 0', 'No reserve set 0',
      'No follow-up date 0', 'Payment needs action 0',
    ]);
  });

  it('shows one section per currency, ordered by code, lines ordered by market, cost types in columns (AC-54.1)', () => {
    expect(sections().map((s) => s.querySelector('h3')?.textContent?.trim())).toEqual(['EUR', 'INR']);
    const [eur, inr] = sections();
    expect([...eur.querySelectorAll('thead th')].map((th) => th.textContent?.trim())).toEqual([
      en.caseload.open.summary.marketLine, 'Indemnity (EUR)', 'Expense (EUR)', 'Total (EUR)',
    ]);
    expect(rows(eur)).toEqual([
      ['FR Property', 'EUR 10,000.00', 'EUR 0.00', 'EUR 10,000.00'],
      ['IE Motor', 'EUR 4,000.00', 'EUR 500.00', 'EUR 4,500.00'],
    ]);
    expect(totalRow(eur)).toEqual(['EUR total', 'EUR 14,000.00', 'EUR 500.00', 'EUR 14,500.00']);
    expect(rows(inr)).toEqual([['IN Motor', 'INR 1,20,000.00', 'INR 15,000.00', 'INR 1,35,000.00']]);
    expect(totalRow(inr)).toEqual(['INR total', 'INR 1,20,000.00', 'INR 15,000.00', 'INR 1,35,000.00']);
    expect(eur.querySelector('caption')?.textContent?.trim()).toBe('Outstanding per market and line, EUR');
  });

  it('never combines currencies: no figure outside a currency section', () => {
    const outside = [...root.querySelectorAll('app-money')].filter((m) => !m.closest('.py-exposure__currency'));
    expect(outside).toEqual([]);
    expect(text()).not.toContain('149,500');
  });

  it('the toggle switches to incurred with the same split (AC-54.2)', async () => {
    const incurred = [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === en.caseload.open.summary.incurred);
    expect(root.querySelector('mat-button-toggle-group')?.getAttribute('aria-labelledby')).toBeTruthy();
    incurred?.click();
    await fixture.whenStable();
    const [eur] = sections();
    expect(rows(eur)).toEqual([
      ['FR Property', 'EUR 10,000.00', 'EUR 0.00', 'EUR 10,000.00'],
      ['IE Motor', 'EUR 4,200.00', 'EUR 650.00', 'EUR 4,850.00'],
    ]);
    expect(totalRow(eur)).toEqual(['EUR total', 'EUR 14,200.00', 'EUR 650.00', 'EUR 14,850.00']);
    expect(eur.querySelector('caption')?.textContent?.trim()).toBe('Incurred per market and line, EUR');
  });

  describe('empty (openCount 0)', () => {
    const EMPTY: OpenSummary = { ...SUMMARY, exposure: [], countsByStatus: {}, countsByFlag: {}, unassignedLodged: 0, openCount: 0 };

    it('with no filter shows "No open claims." in place of the counts, flags, toggle and tables', async () => {
      host.summary.set(EMPTY);
      await fixture.whenStable();
      expect(sections()).toEqual([]);
      expect(text()).toContain(en.caseload.open.empty);
      expect(text()).not.toContain(en.caseload.open.summary.empty);
      expect(root.querySelector('.py-exposure__counts')).toBeNull();
      expect(root.querySelector('mat-button-toggle-group')).toBeNull();
      expect(text()).toContain(en.caseload.open.summary.note);
      expect(text()).not.toContain('Filtered:');
    });

    it('with a filter shows "No open claims match these filters." and the Filtered label', async () => {
      host.summary.set(EMPTY);
      host.filters.set({ status: null, market: 'IN', assigneeId: null });
      await fixture.whenStable();
      expect(text()).toContain('No open claims match these filters.');
      expect(text()).toContain('Filtered: market IN');
      expect(root.querySelector('.py-exposure__counts')).toBeNull();
    });
  });

  describe('Filtered label', () => {
    const label = (): string | undefined => root.querySelector('.py-exposure__filtered')?.textContent?.trim();

    it('is absent with 0 filters', () => {
      expect(label()).toBeUndefined();
    });

    it('shows one filter', async () => {
      host.filters.set({ status: 'AwaitingInformation', market: null, assigneeId: null });
      await fixture.whenStable();
      expect(label()).toBe('Filtered: status Awaiting information');
    });

    it('shows three filters in filter-bar order with the adjuster name', async () => {
      host.filters.set({ status: 'Lodged', market: 'IN', assigneeId: 'adj-a' });
      await fixture.whenStable();
      expect(label()).toBe('Filtered: status Lodged, market IN, assignee Adjuster A');
      expect(root.querySelector('caption')?.textContent).not.toContain('IN');
      expect(root.querySelector('.py-exposure__filtered')?.getAttribute('aria-live')).toBeNull();
    });
  });
});
