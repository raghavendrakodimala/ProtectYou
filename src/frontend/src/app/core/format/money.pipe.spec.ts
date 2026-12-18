import { TestBed } from '@angular/core/testing';
import { Money } from '../models/api.models';
import { SupportedLocale } from '../i18n/message-key';
import { CatalogueTree, MessageService } from '../i18n/message.service';
import { MoneyPipe, formatMoney, formatSignedMoney, moneyLocale, parseStoredMoney } from './money.pipe';

const money = (currency: string, amount: string): Money => ({ currency, amount });

describe('formatMoney', () => {
  it('formats INR with Indian grouping (AC-60.1, FR-119)', () => {
    expect(formatMoney(money('INR', '1250000.00'), 2)).toBe('INR 12,50,000.00');
    expect(formatMoney(money('INR', '12000000.00'), 2)).toBe('INR 1,20,00,000.00');
  });

  it('formats every other currency in groups of three (AC-60.2, AC-59.1)', () => {
    expect(formatMoney(money('GBP', '1250000.00'), 2)).toBe('GBP 1,250,000.00');
    expect(formatMoney(money('USD', '1250000.00'), 2)).toBe('USD 1,250,000.00');
    expect(formatMoney(money('AUD', '1250.00'), 2)).toBe('AUD 1,250.00');
    expect(formatMoney(money('GBP', '0.30'), 2)).toBe('GBP 0.30');
  });

  it('uses the minor units passed in: 0 and 3 decimals', () => {
    expect(formatMoney(money('JPY', '12000'), 0)).toBe('JPY 12,000');
    expect(formatMoney(money('KWD', '1234.567'), 3)).toBe('KWD 1,234.567');
    expect(formatMoney(money('BHD', '1234.5'), 3)).toBe('BHD 1,234.500');
  });

  it('keeps large values exact (the amount is never a number)', () => {
    expect(formatMoney(money('GBP', '98765432109876543210.98'), 2)).toBe('GBP 98,765,432,109,876,543,210.98');
    expect(formatMoney(money('INR', '9007199254740993.01'), 2)).toBe('INR 9,00,71,99,25,47,40,993.01');
  });

  it('writes a negative amount as the server does, and zero without a sign (R7.1-7)', () => {
    expect(formatMoney(money('GBP', '-1250.00'), 2)).toBe('GBP -1,250.00');
    expect(formatMoney(money('INR', '-125000.00'), 2)).toBe('INR -1,25,000.00');
    expect(formatMoney(money('GBP', '0.00'), 2)).toBe('GBP 0.00');
    expect(formatMoney(money('GBP', '-0.00'), 2)).toBe('GBP 0.00');
  });

  it('picks the locale by currency, not by viewer', () => {
    expect(moneyLocale('INR')).toBe('en-IN');
    expect(moneyLocale('GBP')).toBe('en-GB');
    expect(moneyLocale('EUR')).toBe('en-GB');
  });
});

describe('formatSignedMoney', () => {
  it('puts + or U+2212 before the code (ui-spec §8.4 "Change", E-T9.03)', () => {
    expect(formatSignedMoney(money('GBP', '500.00'), 2)).toBe('+GBP 500.00');
    expect(formatSignedMoney(money('GBP', '-500.00'), 2)).toBe('−GBP 500.00');
    expect(formatSignedMoney(money('GBP', '-500.00'), 2)).not.toContain('-');
  });

  it('keeps the grouping of the currency and the minor units passed in', () => {
    expect(formatSignedMoney(money('INR', '-125000.00'), 2)).toBe('−INR 1,25,000.00');
    expect(formatSignedMoney(money('GBP', '3000.00'), 2)).toBe('+GBP 3,000.00');
    expect(formatSignedMoney(money('JPY', '-12000'), 0)).toBe('−JPY 12,000');
  });

  it('shows a zero unsigned, as formatMoney', () => {
    expect(formatSignedMoney(money('GBP', '0.00'), 2)).toBe('GBP 0.00');
    expect(formatSignedMoney(money('GBP', '-0.00'), 2)).toBe('GBP 0.00');
  });
});

describe('parseStoredMoney', () => {
  it('splits an audit value at its single space, keeping the decimal string', () => {
    expect(parseStoredMoney('GBP 1200.00')).toEqual({ currency: 'GBP', amount: '1200.00' });
    expect(parseStoredMoney('INR -125000.00')).toEqual({ currency: 'INR', amount: '-125000.00' });
  });

  it('round-trips into formatMoney for History', () => {
    expect(formatMoney(parseStoredMoney('INR 135000.00'), 2)).toBe('INR 1,35,000.00');
  });

  it('rejects a value without exactly one space', () => {
    expect(() => parseStoredMoney('GBP1200.00')).toThrowError(RangeError);
    expect(() => parseStoredMoney('GBP  1200.00')).toThrowError(RangeError);
    expect(() => parseStoredMoney(' 1200.00')).toThrowError(RangeError);
  });
});

describe('MoneyPipe', () => {
  it('formats with the minor units given as its argument', () => {
    expect(new MoneyPipe().transform(money('INR', '1250000.00'), 2)).toBe('INR 12,50,000.00');
  });

  it('does not change with the page language', () => {
    TestBed.configureTestingModule({});
    const m = TestBed.inject(MessageService);
    const pipe = new MoneyPipe();
    const before = pipe.transform(money('INR', '1250000.00'), 2);
    m['catalogues'].set({ en: m['catalogues']()['en'], xx: { format: { utc: 'TUC' } } } as Partial<
      Record<SupportedLocale, CatalogueTree>
    >);
    m['currentLocale'].set('xx' as SupportedLocale);
    expect(pipe.transform(money('INR', '1250000.00'), 2)).toBe(before);
  });
});
