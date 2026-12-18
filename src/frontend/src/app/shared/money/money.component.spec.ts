import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Money } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { MoneyComponent } from './money.component';

/** Minor units as E03 would give them; read only through `ReferenceStore.minorUnits`. */
const MINOR_UNITS: Record<string, number> = { GBP: 2, INR: 2, JPY: 0, KWD: 3 };

const fakeReferenceStore = (units: Record<string, number> = MINOR_UNITS) => ({
  minorUnits: vi.fn((currency: string) => units[currency]),
  declineReasonLabel: vi.fn((code: string) => (code === 'EXCLUDED' ? 'Excluded' : code)),
});

@Component({
  standalone: true,
  imports: [MoneyComponent],
  template: '<app-money [money]="money()" />',
})
class Host {
  readonly money = signal<Money | null>({ amount: '1250000.00', currency: 'INR' });
}

describe('MoneyComponent', () => {
  let reference: ReturnType<typeof fakeReferenceStore>;

  beforeEach(() => {
    reference = fakeReferenceStore();
    TestBed.configureTestingModule({ providers: [{ provide: ReferenceStore, useValue: reference }] });
  });

  const render = async (money: Money | null) => {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.money.set(money);
    await fixture.whenStable();
    return fixture.nativeElement.querySelector('app-money') as HTMLElement;
  };

  it('passes the minor units of the currency from ReferenceStore to formatMoney (E-T9.03)', async () => {
    const el = await render({ amount: '1250000.00', currency: 'INR' });
    expect(reference.minorUnits).toHaveBeenCalledWith('INR');
    expect(el.textContent?.trim()).toBe('INR 12,50,000.00');
  });

  it('uses 0 and 3 decimals when ReferenceStore says so', async () => {
    expect((await render({ amount: '12000', currency: 'JPY' })).textContent?.trim()).toBe('JPY 12,000');
    expect((await render({ amount: '1234.5', currency: 'KWD' })).textContent?.trim()).toBe('KWD 1,234.500');
  });

  it('joins code and amount with a plain space and never wraps them apart (white-space: nowrap)', async () => {
    const el = await render({ amount: '1250.00', currency: 'GBP' });
    expect(el.textContent?.trim()).toBe('GBP 1,250.00');
    expect(el.textContent).not.toContain(' ');
    expect(getComputedStyle(el).whiteSpace).toBe('nowrap');
    expect(getComputedStyle(el).fontVariantNumeric).toBe('tabular-nums');
  });

  it('shows a real zero as an amount, never a dash (ui-spec §8.4)', async () => {
    expect((await render({ amount: '0.00', currency: 'GBP' })).textContent?.trim()).toBe('GBP 0.00');
  });

  it('shows "—" with the screen-reader text "not applicable" for no value', async () => {
    const el = await render(null);
    expect(el.querySelector('[aria-hidden="true"]')?.textContent).toBe('—');
    expect(el.querySelector('.py-visually-hidden')?.textContent).toBe('not applicable');
  });

  it('shows nothing rather than a guessed format while the currency is not known yet', async () => {
    const el = await render({ amount: '1250.00', currency: 'AUD' });
    expect(el.textContent?.trim()).toBe('');
  });
});
