import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { MatButtonToggle, MatButtonToggleGroup } from '@angular/material/button-toggle';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimStatus, CurrencyExposure, ExposureLine, Money, NeedsAttentionFlag, OpenSummary } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ListFilterValue } from '../../shared/list-filters/list-filters.component';
import { MoneyComponent } from '../../shared/money/money.component';
import { OPEN_STATUSES } from './count-strip.component';

/** Which figures the currency tables show (ui-spec S-05b "Show Outstanding / Incurred"; FR-104, AC-54.2). */
export type ExposureMeasure = 'outstanding' | 'incurred';

/**
 * The flags in rule order (a)…(i) of ui-spec §8.2, as the S-05b "Flags (open claims)" tile lists them
 * (not the chip order of the lists).
 */
const FLAG_RULE_ORDER: readonly NeedsAttentionFlag[] = [
  'FollowUpOverdue', 'ReplyOwed', 'PickUpOverdue', 'CoverageAlert', 'NoReserveSet', 'NoFollowUpDate', 'PaymentNeedsAction',
];

const MEASURE_LABEL: { readonly [M in ExposureMeasure]: MessageKey } = {
  outstanding: 'caseload.open.summary.outstanding',
  incurred: 'caseload.open.summary.incurred',
};

/** One market and line row of a currency table, the two cost types in separate columns. */
interface ExposureRow {
  readonly id: string;
  readonly label: string;
  readonly indemnity: Money;
  readonly expense: Money;
  readonly total: Money;
}

/** One currency section: its lines and its server totals (Indemnity, Expense, Total). */
interface ExposureSection {
  readonly currency: string;
  readonly rows: readonly ExposureRow[];
  readonly totalRow: Omit<ExposureRow, 'id' | 'label'>;
}

const byCode = (a: string, b: string): number => (a < b ? -1 : a > b ? 1 : 0);

/**
 * Exposure summary of S-05b (design: Angular "Components" `ExposureSummaryComponent`; ui-spec S-05b;
 * US-54, US-55, FR-104…FR-106, AC-54.x, AC-55.x).
 *
 * Presentational, from one E09 `OpenSummary`:
 * - "Counts": open claims by status, and "Unassigned Lodged: N (no reserve; not in figures)" apart from
 *   the money (FR-106); "Flags (open claims)": a count for every flag in rule order (a)…(i), zeros shown.
 * - A "Show Outstanding / Incurred" toggle, then one section per currency (ordered by currency code),
 *   with a table of its markets and lines (ordered by market code, then line): Indemnity and Expense in
 *   separate columns, each amount with its ISO code; under it the currency's total from the server.
 *   Currencies are never added together and the SPA does no arithmetic: only the figures E09 sends are
 *   shown (each line's Total, and the currency's Indemnity, Expense and Total in a bold final row).
 * - With `openCount` 0 the empty text replaces the counts, flags, toggle and tables: "No open claims
 *   match these filters." with a filter active, else "No open claims."
 * - "Filtered: {filters}" (status, market, assignee) shows above the note only with a filter active.
 */
@Component({
  selector: 'app-exposure-summary',
  standalone: true,
  imports: [MatButtonToggleGroup, MatButtonToggle, MoneyComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (filteredLabel(); as label) {
      <p class="py-exposure__filtered">{{ label }}</p>
    }
    <p class="py-exposure__note">{{ m.t('caseload.open.summary.note') }}</p>

    @if (summary().openCount > 0) {
    <div class="py-exposure__counts">
      <section class="py-exposure__card">
        <h2 class="py-exposure__card-title">{{ m.t('caseload.open.summary.countsTitle') }}</h2>
        <p class="py-exposure__line">
          <span class="py-exposure__label">{{ m.t('caseload.open.summary.byStatus') }}</span>
          @for (count of statusCounts(); track count.id; let last = $last) {
            <span class="py-exposure__count">{{ count.text }}</span>
            @if (!last) {
              <span aria-hidden="true"> · </span>
            }
          }
        </p>
        <p class="py-exposure__line">{{ m.t('caseload.open.summary.unassignedLodged', { count: summary().unassignedLodged }) }}</p>
      </section>
      <section class="py-exposure__card">
        <h2 class="py-exposure__card-title">{{ m.t('caseload.open.summary.flagsTitle') }}</h2>
        <p class="py-exposure__line">
          @for (count of flagCounts(); track count.id; let last = $last) {
            <span class="py-exposure__count">{{ count.text }}</span>
            @if (!last) {
              <span aria-hidden="true"> · </span>
            }
          }
        </p>
      </section>
    </div>

      <div class="py-exposure__show">
        <span [id]="showLabelId" class="py-exposure__label">{{ m.t('caseload.open.summary.show') }}</span>
        <mat-button-toggle-group
          [attr.aria-labelledby]="showLabelId"
          [value]="measure()"
          (change)="measure.set($event.value)"
        >
          <mat-button-toggle value="outstanding">{{ m.t('caseload.open.summary.outstanding') }}</mat-button-toggle>
          <mat-button-toggle value="incurred">{{ m.t('caseload.open.summary.incurred') }}</mat-button-toggle>
        </mat-button-toggle-group>
      </div>

      <div class="py-exposure__sections">
        @for (section of sections(); track section.currency) {
          <section class="py-exposure__card py-exposure__currency">
            <h3 class="py-exposure__card-title">{{ section.currency }}</h3>
            <table class="py-exposure__table">
              <caption class="py-visually-hidden">
                {{ m.t('caseload.open.summary.caption', { measure: measureLabel(), currency: section.currency }) }}
              </caption>
              <thead>
                <tr>
                  <th scope="col">{{ m.t('caseload.open.summary.marketLine') }}</th>
                  <th scope="col" class="py-num">{{ m.t('caseload.open.summary.indemnity', { currency: section.currency }) }}</th>
                  <th scope="col" class="py-num">{{ m.t('caseload.open.summary.expense', { currency: section.currency }) }}</th>
                  <th scope="col" class="py-num">{{ m.t('caseload.open.summary.total', { currency: section.currency }) }}</th>
                </tr>
              </thead>
              <tbody>
                @for (row of section.rows; track row.id) {
                  <tr>
                    <th scope="row">{{ row.label }}</th>
                    <td class="py-num"><app-money [money]="row.indemnity" /></td>
                    <td class="py-num"><app-money [money]="row.expense" /></td>
                    <td class="py-num"><app-money [money]="row.total" /></td>
                  </tr>
                }
              </tbody>
              <tfoot>
                <tr class="py-exposure__total">
                  <th scope="row">{{ m.t('caseload.open.summary.currencyTotal', { currency: section.currency }) }}</th>
                  <td class="py-num"><app-money [money]="section.totalRow.indemnity" /></td>
                  <td class="py-num"><app-money [money]="section.totalRow.expense" /></td>
                  <td class="py-num"><app-money [money]="section.totalRow.total" /></td>
                </tr>
              </tfoot>
            </table>
          </section>
        }
      </div>
    } @else {
      <p class="py-exposure__empty">{{ m.t(isFiltered() ? 'caseload.open.summary.empty' : 'caseload.open.empty') }}</p>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 16px;
    }

    .py-exposure__note,
    .py-exposure__filtered,
    .py-exposure__line,
    .py-exposure__empty {
      margin: 0;
      font: var(--mat-sys-body-medium);
    }

    .py-exposure__note {
      color: var(--mat-sys-on-surface-variant);
    }

    .py-exposure__counts,
    .py-exposure__sections {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 480px), 1fr));
      gap: 16px;
    }

    .py-exposure__card {
      display: flex;
      flex-direction: column;
      gap: 8px;
      padding: 12px 16px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
      background: var(--mat-sys-surface-container-lowest);
    }

    .py-exposure__card-title {
      margin: 0;
      font: var(--mat-sys-title-small);
    }

    .py-exposure__label {
      margin-inline-end: 8px;
    }

    .py-exposure__count {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }

    .py-exposure__show {
      display: flex;
      align-items: center;
      gap: 8px;
    }

    .py-exposure__table {
      width: 100%;
      border-collapse: collapse;
    }

    .py-exposure__table th,
    .py-exposure__table td {
      padding: 4px 8px;
      text-align: start;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    .py-exposure__table th[scope='row'] {
      font-weight: normal;
    }

    .py-exposure__table .py-num {
      text-align: end;
      font-variant-numeric: tabular-nums;
    }

    .py-exposure__table tfoot th,
    .py-exposure__table tfoot td {
      font-weight: bold;
      border-top: 2px solid var(--mat-sys-outline);
    }
  `,
})
export class ExposureSummaryComponent {
  protected readonly m = inject(MessageService);

  /** The E09 summary to show. */
  readonly summary = input.required<OpenSummary>();
  /** The active list filters (E09 `OpenSummaryQuery`); none when omitted. */
  readonly filters = input<ListFilterValue>({ status: null, market: null, assigneeId: null });

  private readonly reference = inject(ReferenceStore);

  protected readonly isFiltered = computed(() => {
    const { status, market, assigneeId } = this.filters();
    return status !== null || market !== null || assigneeId !== null;
  });

  /** "Filtered: {filters}" in filter-bar order, or `null` with no filter (ui-spec S-05b "Filtered label"). */
  protected readonly filteredLabel = computed<string | null>(() => {
    const { status, market, assigneeId } = this.filters();
    const parts: string[] = [];
    if (status !== null) parts.push(this.m.t('caseload.open.summary.filter.status', { value: this.m.enumLabel('claimStatus', status as ClaimStatus) }));
    if (market !== null) parts.push(this.m.t('caseload.open.summary.filter.market', { value: market }));
    if (assigneeId !== null) {
      const name = this.reference.adjusters().find((adjuster) => adjuster.id === assigneeId)?.displayName ?? assigneeId;
      parts.push(this.m.t('caseload.open.summary.filter.assignee', { value: name }));
    }
    return parts.length === 0
      ? null
      : this.m.t('caseload.open.summary.filtered', { filters: parts.join(this.m.t('caseload.open.summary.filter.separator')) });
  });

  protected readonly measure = signal<ExposureMeasure>('outstanding');
  protected readonly showLabelId = 'py-exposure-show-label';

  protected readonly measureLabel = computed(() => this.m.t(MEASURE_LABEL[this.measure()]));

  protected readonly statusCounts = computed(() => OPEN_STATUSES.map((status) => ({
    id: status,
    text: this.m.t('caseload.open.counts.item', {
      label: this.m.enumLabel('claimStatus', status), count: this.summary().countsByStatus[status] ?? 0,
    }),
  })));

  protected readonly flagCounts = computed(() => FLAG_RULE_ORDER.map((flag) => ({
    id: flag,
    text: this.m.t('caseload.open.counts.item', {
      label: this.m.enumLabel('flag', flag), count: this.summary().countsByFlag[flag] ?? 0,
    }),
  })));

  protected readonly sections = computed<readonly ExposureSection[]>(() => {
    const incurred = this.measure() === 'incurred';
    return [...this.summary().exposure]
      .sort((a, b) => byCode(a.currency, b.currency))
      .map((exposure: CurrencyExposure) => ({
        currency: exposure.currency,
        totalRow: incurred
          ? { indemnity: exposure.indemnityIncurred, expense: exposure.expenseIncurred, total: exposure.totalIncurred }
          : { indemnity: exposure.indemnityOutstanding, expense: exposure.expenseOutstanding, total: exposure.totalOutstanding },
        rows: [...exposure.lines]
          .sort((a, b) => byCode(a.market, b.market) || byCode(a.line, b.line))
          .map((line: ExposureLine) => ({
            id: `${line.market}-${line.line}`,
            label: this.m.t('caseload.open.summary.lineLabel', {
              market: line.market, line: this.m.enumLabel('line', line.line),
            }),
            indemnity: incurred ? line.indemnityIncurred : line.indemnityOutstanding,
            expense: incurred ? line.expenseIncurred : line.expenseOutstanding,
            total: incurred ? line.totalIncurred : line.totalOutstanding,
          })),
      }));
  });
}
