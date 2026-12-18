import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { MessageService } from '../../core/i18n/message.service';
import { CurrencyTotal } from '../../core/models/api.models';
import { MoneyComponent } from '../money/money.component';

/**
 * Outstanding per currency over the whole filtered list (design: Angular "Components"
 * `CurrencyTotalsComponent`; ui-spec S-03 "Totals", §8.4 "Totals"; US-09, FR-16, AC-09.1).
 *
 * Shows the server's `Page.totals` side by side, separated by " · ", in the order the server sends
 * them. Currencies are never added together and the SPA does no arithmetic. Nothing is shown when the
 * list has no totals.
 */
@Component({
  selector: 'app-currency-totals',
  standalone: true,
  imports: [MoneyComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (totals()?.length) {
      <p class="py-currency-totals">
        <span class="py-currency-totals__label">{{ m.t('common.currencyTotals.label') }}</span>
        @for (total of totals(); track total.currency; let last = $last) {
          <app-money [money]="total.outstanding" />
          @if (!last) {
            <span class="py-currency-totals__separator" aria-hidden="true"> · </span>
          }
        }
      </p>
    }
  `,
  styles: `
    .py-currency-totals {
      margin: 0;
      font: var(--mat-sys-body-medium);
      font-variant-numeric: tabular-nums;
    }

    .py-currency-totals__label {
      margin-inline-end: 8px;
    }
  `,
})
export class CurrencyTotalsComponent {
  protected readonly m = inject(MessageService);

  /** `Page.totals`: one entry per currency, or `null` when the list has none (E10). */
  readonly totals = input.required<readonly CurrencyTotal[] | null>();
}
