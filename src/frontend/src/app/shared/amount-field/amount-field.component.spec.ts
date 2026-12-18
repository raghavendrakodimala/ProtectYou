import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ReferenceStore } from '../../core/reference/reference.store';
import { AmountFieldComponent, amountCharacters } from './amount-field.component';

/** Minor units as E03 would give them; read only through `ReferenceStore.minorUnits`. */
const MINOR_UNITS: Record<string, number> = { GBP: 2, JPY: 0, KWD: 3 };

@Component({
  standalone: true,
  imports: [AmountFieldComponent],
  template: `<app-amount-field label="common.dismiss" [currency]="currency()" [submitted]="submitted()" [(value)]="amount" />`,
})
class Host {
  readonly currency = signal('GBP');
  readonly submitted = signal(false);
  readonly amount = signal('');
  readonly field = viewChild.required(AmountFieldComponent);
}

describe('AmountFieldComponent', () => {
  let units: Record<string, number>;

  beforeEach(() => {
    units = { ...MINOR_UNITS };
    TestBed.configureTestingModule({
      providers: [{ provide: ReferenceStore, useValue: { minorUnits: vi.fn((c: string) => units[c]) } }],
    });
  });

  const render = async (setup: (host: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    const input = root.querySelector('input') as HTMLInputElement;
    const type = async (value: string) => {
      input.value = value;
      input.dispatchEvent(new Event('input'));
      await fixture.whenStable();
    };
    const leave = async () => {
      input.dispatchEvent(new Event('blur'));
      await fixture.whenStable();
    };
    return { fixture, host: fixture.componentInstance, root, input, type, leave };
  };

  const error = (root: HTMLElement) => root.querySelector('mat-error')?.textContent?.trim() ?? null;

  it('shows the ISO code as a fixed prefix, is part of the accessible name and uses inputmode="decimal" (§9.7)', async () => {
    const { root, input } = await render();
    expect(root.querySelector('.py-amount-field__currency')?.textContent?.trim()).toBe('GBP');
    expect(input.getAttribute('inputmode')).toBe('decimal');
    expect(input.getAttribute('aria-label')).toBe('Dismiss, GBP');
    expect(root.querySelector('mat-hint')?.textContent?.trim()).toBe('Digits and one decimal point, 2 decimals');
  });

  it('accepts only digits and one decimal point while typing; a sign cannot be typed (AC-61.1, AC-32.9)', async () => {
    expect(amountCharacters('-1,250.5.0 GBP')).toBe('1250.50');
    const { host, input, type } = await render();
    await type('-40a0.0.5');
    expect(input.value).toBe('400.05');
    expect(host.amount()).toBe('400.05');
  });

  it('checks decimals against the minor units from ReferenceStore with mirror.AMOUNT_INVALID.Detail', async () => {
    const { fixture, host, root, type, leave } = await render();
    await type('4000.005');
    expect(error(root)).toBeNull(); // never while typing
    await leave();
    expect(error(root)).toBe('Amounts on this claim are in GBP with 2 decimals.');
    expect(host.field().valid()).toBe(false);
    await type('4000.00');
    expect(error(root)).toBeNull();
    expect(host.field().valid()).toBe(true);

    host.currency.set('KWD');
    await fixture.whenStable();
    await type('4000.005');
    expect(host.field().valid()).toBe(true);

    host.currency.set('JPY');
    await fixture.whenStable();
    expect(error(root)).toBe('Amounts on this claim are in JPY with 0 decimals.');
    await type('4000');
    expect(host.field().valid()).toBe(true);
  });

  it('refuses the pattern failures the server refuses: empty, a lone point, a trailing point', async () => {
    const { fixture, host, root, input, type } = await render();
    host.submitted.set(true);
    await fixture.whenStable();
    expect(error(root)).toBe('Amounts on this claim are in GBP with 2 decimals.');
    for (const bad of ['.', '.5', '5.']) {
      await type(bad);
      expect(host.field().valid()).toBe(false);
      expect(input.getAttribute('aria-invalid')).toBe('true');
    }
  });

  it('before the minor units are known it is not valid and shows no message', async () => {
    delete units['GBP'];
    const { host, root, type, leave } = await render();
    await type('10.00');
    await leave();
    expect(host.field().valid()).toBe(false);
    expect(error(root)).toBeNull();
    expect(root.querySelector('mat-hint')).toBeNull();
  });

  it('is focusable for the error summary', async () => {
    const { host, input } = await render();
    host.field().focus();
    expect(document.activeElement).toBe(input);
  });
});
