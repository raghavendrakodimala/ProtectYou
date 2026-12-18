import { formatDecimalString } from './number-format';

describe('formatDecimalString', () => {
  it('groups en-IN as 3 then 2s and en-GB in 3s', () => {
    expect(formatDecimalString('12000000.00', 'en-IN', 2)).toBe('1,20,00,000.00');
    expect(formatDecimalString('12000000.00', 'en-GB', 2)).toBe('12,000,000.00');
  });

  it('pads or rounds to exactly the requested fraction digits', () => {
    expect(formatDecimalString('1250', 'en-GB', 2)).toBe('1,250.00');
    expect(formatDecimalString('1234.5', 'en-GB', 3)).toBe('1,234.500');
    expect(formatDecimalString('12000', 'en-GB', 0)).toBe('12,000');
  });

  it('formats the decimal string exactly, beyond the range of a double', () => {
    expect(formatDecimalString('98765432109876543210.98', 'en-GB', 2)).toBe('98,765,432,109,876,543,210.98');
    expect(formatDecimalString('9007199254740993.01', 'en-GB', 2)).toBe('9,007,199,254,740,993.01');
  });

  it('puts a hyphen-minus before the digits of a negative value and no sign on a zero', () => {
    expect(formatDecimalString('-1250.00', 'en-GB', 2)).toBe('-1,250.00');
    expect(formatDecimalString('-0.00', 'en-GB', 2)).toBe('0.00');
    expect(formatDecimalString('0', 'en-IN', 2)).toBe('0.00');
  });
});
