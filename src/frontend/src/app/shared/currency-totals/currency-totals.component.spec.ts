import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CurrencyTotal, Money } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { CurrencyTotalsComponent } from './currency-totals.component';

const reference = { minorUnits: (currency: string) => ({ AUD: 2, EUR: 2, GBP: 2, INR: 2 } as Record<string, number>)[currency] };

const total = (currency: string, amount: string): CurrencyTotal => {
  const money: Money = { currency, amount };
  return { currency, outstanding: money, indemnityOutstanding: null, expenseOutstanding: null };
};

@Component({
  standalone: true,
  imports: [CurrencyTotalsComponent],
  template: '<app-currency-totals [totals]="totals()" />',
})
class Host {
  readonly totals = signal<CurrencyTotal[] | null>(null);
}

describe('CurrencyTotalsComponent', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [{ provide: ReferenceStore, useValue: reference }] });
  });

  const render = async (totals: CurrencyTotal[] | null) => {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.totals.set(totals);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  };

  it('lists outstanding per currency side by side, never summed (US-09, AC-09.1)', async () => {
    const root = await render([total('AUD', '1250.00'), total('EUR', '0.00'), total('GBP', '5400.00'), total('INR', '135000.00')]);
    expect(root.querySelector('.py-currency-totals__label')?.textContent).toBe('Outstanding on this list (all pages):');
    expect([...root.querySelectorAll('app-money')].map((m) => m.textContent?.trim())).toEqual(
      ['AUD 1,250.00', 'EUR 0.00', 'GBP 5,400.00', 'INR 1,35,000.00']);
    const separators = root.querySelectorAll('.py-currency-totals__separator');
    expect(separators).toHaveLength(3);
    expect(separators[0].textContent).toBe(' · ');
    expect(separators[0].getAttribute('aria-hidden')).toBe('true');
  });

  it('shows nothing when the list has no totals', async () => {
    expect((await render(null)).querySelector('p')).toBeNull();
    expect((await render([])).querySelector('p')).toBeNull();
  });
});
