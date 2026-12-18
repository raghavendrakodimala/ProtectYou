import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltip } from '@angular/material/tooltip';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimSummary, CostTypeFigures } from '../../core/models/api.models';
import { MoneyComponent } from '../money/money.component';

/** The per-cost-type balances of a claim (`ClaimSummary.financials`, `FinancialsDto`). */
export type ClaimFinancials = ClaimSummary['financials'];

/**
 * Balances per cost type and total (design: Angular "Components" `MoneyTableComponent`; ui-spec S-08a
 * "Money block", S-08b, §8.3, §9.3; US-33, US-59, US-60).
 *
 * A semantic table: a visually hidden caption, column headers (`scope="col"`) and one row header
 * (`scope="row"`) per cost type. Every figure is the server's (no arithmetic, P4) and is rendered by
 * `MoneyComponent` (ISO code, `white-space: nowrap`), right-aligned with tabular numerals. "Paid" is
 * described as "Paid (Confirmed)"; "Available to pay" has a help button with its meaning.
 */
@Component({
  selector: 'app-money-table',
  standalone: true,
  imports: [MoneyComponent, MatIconModule, MatIconButton, MatTooltip],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <table class="py-money-table">
      <caption class="py-visually-hidden">{{ m.t('common.moneyTable.caption', { currency: currency() }) }}</caption>
      <thead>
        <tr>
          <th scope="col" class="py-money-table__label">{{ m.t('common.moneyTable.costType') }}</th>
          <th scope="col" class="py-num">{{ m.t('common.moneyTable.reserve') }}</th>
          <th scope="col" class="py-num" [matTooltip]="m.t('common.moneyTable.paidDescription')">
            {{ m.t('common.moneyTable.paid') }}
            <span class="py-visually-hidden">{{ m.t('common.moneyTable.paidDescription') }}</span>
          </th>
          <th scope="col" class="py-num">{{ m.t('common.moneyTable.outstanding') }}</th>
          <th scope="col" class="py-num">
            {{ m.t('common.moneyTable.availableToPay') }}
            <button
              mat-icon-button
              type="button"
              class="py-help"
              [attr.aria-label]="m.t('common.moneyTable.availableToPayHelp')"
              [matTooltip]="m.t('common.moneyTable.availableToPayHelp')"
            >
              <mat-icon aria-hidden="true">help</mat-icon>
            </button>
          </th>
          <th scope="col" class="py-num">{{ m.t('common.moneyTable.incurred') }}</th>
        </tr>
      </thead>
      <tbody>
        @for (row of rows(); track row.id) {
          <tr [class.py-money-table__total]="row.id === 'total'">
            <th scope="row" class="py-money-table__label">{{ row.label }}</th>
            <td class="py-num"><app-money [money]="row.figures.reserve" /></td>
            <td class="py-num"><app-money [money]="row.figures.paid" /></td>
            <td class="py-num"><app-money [money]="row.figures.outstanding" /></td>
            <td class="py-num"><app-money [money]="row.figures.availableToPay" /></td>
            <td class="py-num"><app-money [money]="row.figures.incurred" /></td>
          </tr>
        }
      </tbody>
    </table>
  `,
  styles: `
    :host {
      display: block;
      overflow-x: auto;
    }

    .py-money-table {
      border-collapse: collapse;
      width: 100%;
      font: var(--mat-sys-body-medium);
    }

    th,
    td {
      padding: 8px 12px;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    thead th,
    .py-money-table__total th,
    .py-money-table__total td {
      background: var(--mat-sys-surface-container);
    }

    thead th {
      font: var(--mat-sys-title-small);
      white-space: nowrap;
    }

    .py-money-table__label {
      text-align: start;
    }

    .py-num {
      text-align: end;
      font-variant-numeric: tabular-nums;
    }

    .py-money-table__total th,
    .py-money-table__total td {
      font-weight: 500;
    }

    .py-help {
      --mat-icon-button-state-layer-size: 24px;
      width: 24px;
      height: 24px;
      padding: 0;
      vertical-align: middle;

      mat-icon {
        font-size: 18px;
        width: 18px;
        height: 18px;
      }
    }
  `,
})
export class MoneyTableComponent {
  protected readonly m = inject(MessageService);

  /** `ClaimSummary.financials`: Indemnity, Expense and total, each with the server's figures. */
  readonly financials = input.required<ClaimFinancials>();
  /** The claim's currency (ISO code), named in the caption. */
  readonly currency = input.required<string>();

  protected readonly rows = computed<readonly { id: string; label: string; figures: CostTypeFigures }[]>(() => {
    const f = this.financials();
    return [
      { id: 'indemnity', label: this.m.enumLabel('costType', 'Indemnity'), figures: f.indemnity },
      { id: 'expense', label: this.m.enumLabel('costType', 'Expense'), figures: f.expense },
      { id: 'total', label: this.m.t('common.moneyTable.total'), figures: f.total },
    ];
  });
}
