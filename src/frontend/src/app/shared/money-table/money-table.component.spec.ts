import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CostTypeFigures, Money } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ClaimFinancials, MoneyTableComponent } from './money-table.component';

const reference = { minorUnits: (currency: string) => ({ GBP: 2 } as Record<string, number>)[currency] };

const gbp = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (reserve: string, paid: string, outstanding: string, available: string, incurred: string): CostTypeFigures => ({
  reserve: gbp(reserve), paid: gbp(paid), waiting: gbp('0.00'), outstanding: gbp(outstanding),
  availableToPay: gbp(available), incurred: gbp(incurred), floor: gbp('0.00'),
});

/** ui-spec S-08a sample (figures are the server's; the table does no arithmetic). */
const FINANCIALS: ClaimFinancials = {
  indemnity: figures('3500.00', '1000.00', '2500.00', '1700.00', '3500.00'),
  expense: figures('500.00', '0.00', '500.00', '250.00', '500.00'),
  total: figures('4000.00', '1000.00', '3000.00', '1950.00', '4000.00'),
};

@Component({
  standalone: true,
  imports: [MoneyTableComponent],
  template: '<app-money-table [financials]="financials()" currency="GBP" />',
})
class Host {
  readonly financials = signal(FINANCIALS);
}

describe('MoneyTableComponent', () => {
  let root: HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: [{ provide: ReferenceStore, useValue: reference }] });
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    root = fixture.nativeElement as HTMLElement;
  });

  it('is a semantic table: caption, column headers and one row header per cost type', () => {
    const table = root.querySelector('table')!;
    expect(table.querySelector('caption')?.textContent).toBe('Balances per cost type, GBP');
    const cols = [...table.querySelectorAll('thead th')];
    expect(cols.every((th) => th.getAttribute('scope') === 'col')).toBe(true);
    expect(cols.map((th) => th.firstChild?.textContent?.trim())).toEqual(
      ['Cost type', 'Reserve', 'Paid', 'Outstanding', 'Available to pay', 'Incurred']);
    const rowHeads = [...table.querySelectorAll('tbody th')];
    expect(rowHeads.every((th) => th.getAttribute('scope') === 'row')).toBe(true);
    expect(rowHeads.map((th) => th.textContent?.trim())).toEqual(['Indemnity', 'Expense', 'Total']);
  });

  it('shows the server figures with their currency code, right-aligned in tabular numerals', () => {
    const rows = [...root.querySelectorAll('tbody tr')];
    expect([...rows[0].querySelectorAll('td')].map((td) => td.textContent?.trim())).toEqual(
      ['GBP 3,500.00', 'GBP 1,000.00', 'GBP 2,500.00', 'GBP 1,700.00', 'GBP 3,500.00']);
    expect([...rows[2].querySelectorAll('td')].map((td) => td.textContent?.trim())).toEqual(
      ['GBP 4,000.00', 'GBP 1,000.00', 'GBP 3,000.00', 'GBP 1,950.00', 'GBP 4,000.00']);
    for (const td of root.querySelectorAll('tbody td')) {
      expect(getComputedStyle(td).textAlign).toBe('end');
      expect(getComputedStyle(td).fontVariantNumeric).toBe('tabular-nums');
      expect(getComputedStyle(td.querySelector('app-money')!).whiteSpace).toBe('nowrap');
    }
  });

  it('describes Paid as "Paid (Confirmed)" and explains "Available to pay" on a help button', () => {
    const paid = root.querySelectorAll('thead th')[2];
    expect(paid.querySelector('.py-visually-hidden')?.textContent).toBe('Paid (Confirmed)');
    const help = root.querySelectorAll('thead th')[4].querySelector('button')!;
    expect(help.getAttribute('aria-label')).toBe('Outstanding minus payments waiting to be sent');
    expect(help.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
  });
});
