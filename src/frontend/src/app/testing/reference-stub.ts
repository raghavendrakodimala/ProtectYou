import { formatMoney, formatSignedMoney } from '../core/format/money.pipe';
import { Money } from '../core/models/api.models';

/**
 * The money members of a `ReferenceStore` stand-in (`minorUnits`, `formatMoney`, `formatSignedMoney`) built from
 * one minor-units lookup, so a stub keeps behaving as the real store does (`undefined` for an unknown currency).
 */
export function moneyStub(minorUnits: (currency: string) => number | undefined) {
  const withUnits = (money: Money, format: (m: Money, units: number) => string): string | undefined => {
    const units = minorUnits(money.currency);
    return units === undefined ? undefined : format(money, units);
  };
  return {
    minorUnits,
    formatMoney: (money: Money) => withUnits(money, formatMoney),
    formatSignedMoney: (money: Money) => withUnits(money, formatSignedMoney),
  };
}
