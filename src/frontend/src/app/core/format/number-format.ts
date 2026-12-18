/**
 * Decimal formatting shared by the money formatter (design: Angular "Formatting (no arithmetic)";
 * HLD-6.7, DOM-100). The locale is always passed explicitly, so neither the browser locale nor the
 * page language (`MessageService.locale`) changes a format (HLD-6.15).
 */

/** The two number locales the SPA uses: `en-IN` (Indian grouping) for INR, `en-GB` for every other currency. */
export type NumberLocale = 'en-IN' | 'en-GB';

/**
 * `Intl.NumberFormat` as ECMAScript 2023 defines it: `format()` takes a decimal string and formats it
 * exactly (no conversion to `number`), and `signDisplay: 'negative'` shows no sign on a zero (also a
 * rounded or negative zero). The workspace compiles against the ES2022 library typings, which declare
 * neither, so the two members are typed here once.
 */
interface DecimalStringFormat {
  format(value: string): string;
}

type DecimalFormatOptions = Omit<Intl.NumberFormatOptions, 'signDisplay'> & { signDisplay: 'negative' };

const formatters = new Map<string, DecimalStringFormat>();

function formatterFor(locale: NumberLocale, fractionDigits: number): DecimalStringFormat {
  const cacheKey = `${locale}|${fractionDigits}`;
  let formatter = formatters.get(cacheKey);
  if (!formatter) {
    const options: DecimalFormatOptions = {
      minimumFractionDigits: fractionDigits,
      maximumFractionDigits: fractionDigits,
      signDisplay: 'negative',
    };
    formatter = new Intl.NumberFormat(locale, options as unknown as Intl.NumberFormatOptions) as unknown as DecimalStringFormat;
    formatters.set(cacheKey, formatter);
  }
  return formatter;
}

/**
 * Formats a decimal string (`"1250000.00"`, `"-1250.00"`) with exactly `fractionDigits` decimals and
 * the grouping of `locale`. The string goes to `Intl.NumberFormat` unchanged, so any size is exact; a
 * negative value gets `-` (U+002D) before the digits and zero never carries a sign (R7.1-7).
 */
export function formatDecimalString(amount: string, locale: NumberLocale, fractionDigits: number): string {
  return formatterFor(locale, fractionDigits).format(amount);
}
