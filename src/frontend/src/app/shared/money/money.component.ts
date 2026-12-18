import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { formatMoney } from '../../core/format/money.pipe';
import { MessageService } from '../../core/i18n/message.service';
import { Money } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';

/**
 * An amount with its ISO code (design: Angular "Components" `MoneyComponent` and "Formatting";
 * E-T9.03; ui-spec §8.4; US-59, US-60).
 *
 * The currency's minor units are read from `ReferenceStore` (E03) and passed to `formatMoney`; the
 * amount stays the wire's decimal string (no arithmetic). Code and amount are joined by a plain space
 * and rendered with `white-space: nowrap`, so they never wrap apart (ui-spec §8.4 intent). Tabular
 * numerals. A `null` value (not applicable) shows "—" with the screen-reader text "not applicable".
 * Until E03 has loaded, the minor units are unknown and nothing is shown rather than a guessed format.
 */
@Component({
  selector: 'app-money',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'py-money' },
  template: `
    @if (money() === null) {
      <span aria-hidden="true">—</span><span class="py-visually-hidden">{{ m.t('common.notApplicable') }}</span>
    } @else {
      {{ text() }}
    }
  `,
  styles: `
    :host {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class MoneyComponent {
  protected readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);

  readonly money = input.required<Money | null>();

  protected readonly text = computed(() => {
    const money = this.money();
    if (money === null) return '';
    const minorUnits = this.reference.minorUnits(money.currency);
    return minorUnits === undefined ? '' : formatMoney(money, minorUnits);
  });
}
