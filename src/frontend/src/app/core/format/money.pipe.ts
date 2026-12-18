import { Pipe, PipeTransform } from '@angular/core';
import { Money } from '../models/api.models';
import { NumberLocale, formatDecimalString } from './number-format';

/**
 * Money formatting (design: Angular "Formatting (no arithmetic)"; HLD-6.7, DOM-100, FR-119; ui-spec §8.4).
 *
 * `"{currency} {formatted}"`: the ISO code (never a symbol; the ₹ glyph is outside the vendored font
 * subset), a space, then the amount with exactly the currency's minor units. Grouping follows the
 * currency, not the viewer: `en-IN` for INR, `en-GB` for every other currency. The amount stays the
 * wire's decimal string throughout; the SPA never converts it to `number` and does no arithmetic.
 */

const INDIAN_GROUPING_CURRENCY = 'INR';

/** The number locale of a currency: Indian grouping for INR, groups of three otherwise. */
export function moneyLocale(currency: string): NumberLocale {
  return currency === INDIAN_GROUPING_CURRENCY ? 'en-IN' : 'en-GB';
}

/**
 * Formats `money` with `minorUnits` decimals (from `ReferenceStore.minorUnits(currency)`), for example
 * `INR 12,50,000.00`, `GBP -1,250.00`, `JPY 12,000`. Also used to format amounts before they are passed
 * to `MessageService.t()` (H52, "Values in text").
 */
export function formatMoney(money: Money, minorUnits: number): string {
  return `${money.currency} ${formatDecimalString(money.amount, moneyLocale(money.currency), minorUnits)}`;
}

/** U+2212 MINUS SIGN, the sign of a negative change (ui-spec §8.4 "Change"). */
const MINUS_SIGN = '−';

/** A decimal string whose value is zero (`"0"`, `"0.00"`, `"-0.00"`). */
const ZERO_AMOUNT = /^-?0*(\.0*)?$/;

/**
 * Formats a change with its sign before the code (ui-spec §8.4 "Change"; E-T9.03): `+GBP 500.00`,
 * `−GBP 500.00` (U+2212). SPA display only, for reserve movements (S-08b) and later preview deltas;
 * the amount stays the wire's decimal string (the sign is read from its first character, no
 * arithmetic). A zero change never occurs (LD-09); if one arrives it is shown unsigned, as `formatMoney`.
 */
export function formatSignedMoney(money: Money, minorUnits: number): string {
  if (ZERO_AMOUNT.test(money.amount)) return formatMoney(money, minorUnits);
  const negative = money.amount.startsWith('-');
  const magnitude: Money = { currency: money.currency, amount: negative ? money.amount.slice(1) : money.amount };
  return `${negative ? MINUS_SIGN : '+'}${formatMoney(magnitude, minorUnits)}`;
}

/**
 * Reads an audit money value as stored in History changes, `"{ISO} {amount}"` (for example
 * `"GBP 1200.00"`), into a `Money` by splitting at its single space (LLD-2.10 "Summary tokens",
 * R7.3-1). The amount is kept as the decimal string; it is never converted to `number`.
 */
export function parseStoredMoney(value: string): Money {
  const parts = value.split(' ');
  if (parts.length !== 2 || !parts[0] || !parts[1]) {
    throw new RangeError(`parseStoredMoney: expected "{ISO} {amount}" with one space, got "${value}"`); // text-ok: developer error for a malformed stored value, never shown to users
  }
  return { currency: parts[0], amount: parts[1] };
}

/** `{{ money | money: minorUnits }}`; `minorUnits` comes from `ReferenceStore.minorUnits(money.currency)`. */
@Pipe({ name: 'money' })
export class MoneyPipe implements PipeTransform {
  transform(money: Money, minorUnits: number): string {
    return formatMoney(money, minorUnits);
  }
}
