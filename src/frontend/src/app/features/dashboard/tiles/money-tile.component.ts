import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal } from '@angular/core';
import { MessageService } from '../../../core/i18n/message.service';
import { Line, Money, MoneyLine, MoneyLineTotal, MoneyTile } from '../../../core/models/api.models';
import { MoneyComponent } from '../../../shared/money/money.component';

/** Which figure the "Show" toggle displays. */
export type MoneyMeasure = 'outstanding' | 'paid' | 'incurred';

/** A market and line with its Indemnity and Expense amounts (E41 returns one entry per cost type). */
interface MoneyRow {
  readonly market: string;
  readonly line: Line;
  readonly indemnity: Money | null;
  readonly expense: Money | null;
  readonly total: Money | null;
}

/** The server's total of a market and line for the chosen measure (LD-33). */
function totalOf(totals: readonly MoneyLineTotal[], line: MoneyLine, measure: MoneyMeasure): Money | null {
  return totals.find((t) => t.market === line.market && t.line === line.line)?.[measure] ?? null;
}

/**
 * One currency tile of the S-10 Money column (ui-spec §7.1, §7.3; US-65, AC-65.13, AC-65.14; FR-138, DOM-17).
 * Shows the measure chosen by the page for each market → line, Indemnity and Expense side by side, the
 * payments waiting to be sent (count and amount, not period-based) and the failed payments for claims
 * reported in the period. The totals (headline, per market and line) are the server's (LD-33), within
 * the tile's currency; the SPA adds nothing and nothing is added across currencies. The tile is a disclosure (`aria-expanded`); the page opens the first two.
 */
@Component({
  selector: 'app-money-tile',
  standalone: true,
  imports: [MoneyComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './dashboard-tile.scss',
  styles: `
    :host { display: block; }
    .py-money-tile__toggle { all: unset; cursor: pointer; display: flex; align-items: center; gap: 8px; font: var(--mat-sys-title-small); }
    .py-money-tile__toggle:focus-visible { outline: 2px solid var(--mat-sys-primary); outline-offset: 2px; }
    .py-money-tile__headline { margin: 0; font-variant-numeric: tabular-nums; }
    .py-money-table { width: 100%; border-collapse: collapse; font-variant-numeric: tabular-nums; }
    .py-money-table th, .py-money-table td { padding: 4px 8px; text-align: right; }
    .py-money-table th:first-child, .py-money-table td:first-child { text-align: left; }
  `,
  template: `
    <section class="py-dash-card" [attr.aria-labelledby]="headingId()">
      <h3 class="py-dash-card__title" [id]="headingId()">
        <button type="button" class="py-money-tile__toggle" [attr.aria-expanded]="open()" [attr.aria-controls]="bodyId()"
          [attr.aria-label]="m.t('dashboard.money.expandLabel', { currency: tile().currency })" (click)="open.set(!open())">
          <span aria-hidden="true">{{ m.t('dashboard.money.tile', { currency: tile().currency }) }}</span>
        </button>
      </h3>
      <p class="py-money-tile__headline">
        <span>{{ headlineLabel() }}</span> <app-money [money]="headline()" />
      </p>
      @if (open()) {
        <div [id]="bodyId()">
          @if (rows().length === 0) {
            <p class="py-dash-note">{{ m.t('dashboard.money.noLines') }}</p>
          } @else {
            <table class="py-money-table">
              <caption class="py-visually-hidden">{{ measureLabel() }}</caption>
              <thead>
                <tr>
                  <th scope="col">{{ m.t('dashboard.money.marketLineHeading') }}</th>
                  <th scope="col">{{ m.enumLabel('costType', 'Indemnity') }}</th>
                  <th scope="col">{{ m.enumLabel('costType', 'Expense') }}</th>
                  <th scope="col">{{ m.t('dashboard.money.total') }}</th>
                </tr>
              </thead>
              <tbody>
                @for (row of rows(); track row.market + row.line) {
                  <tr>
                    <th scope="row">{{ m.t('dashboard.money.marketLine', { market: row.market, line: m.enumLabel('line', row.line) }) }}</th>
                    <td><app-money [money]="row.indemnity" /></td>
                    <td><app-money [money]="row.expense" /></td>
                    <td><app-money [money]="row.total" /></td>
                  </tr>
                }
              </tbody>
            </table>
          }
          <dl class="py-dash-list">
            <dt>{{ m.t('dashboard.money.waiting') }}</dt>
            <dd>{{ m.plural('dashboard.money.waitingCount', tile().waitingCount) }}</dd>
            <dt>{{ m.t('dashboard.money.waitingAmount') }}</dt>
            <dd><app-money [money]="tile().waitingAmount" /></dd>
            <dt>
              {{ m.t('dashboard.money.failed', { range: periodRange() }) }}
              <span class="py-dash-marker" [attr.title]="m.t('dashboard.markers.periodHelp')">{{ m.t('dashboard.markers.period') }}</span>
            </dt>
            <dd>{{ tile().failed.count }}</dd>
          </dl>
        </div>
      }
    </section>
  `,
})
export class MoneyTileComponent {
  protected readonly m = inject(MessageService);

  readonly tile = input.required<MoneyTile>();
  readonly measure = input<MoneyMeasure>('outstanding');
  readonly periodRange = input.required<string>();
  /** The first two currencies start open (ui-spec §7.3). */
  readonly startOpen = input(false);

  protected readonly open = linkedSignal(() => this.startOpen());
  protected readonly measureLabel = computed(() => ({
    outstanding: this.m.t('dashboard.money.outstanding'),
    paid: this.m.t('dashboard.money.paid'),
    incurred: this.m.t('dashboard.money.incurred'),
  })[this.measure()]);
  protected readonly headingId = computed(() => `py-dash-money-${this.tile().currency}`);
  protected readonly bodyId = computed(() => `py-dash-money-body-${this.tile().currency}`);

  /** The tile's headline total of the chosen measure, from the server (LD-33). */
  protected readonly headline = computed<Money>(() => this.tile()[this.measure()]);
  protected readonly headlineLabel = this.measureLabel;

  protected readonly rows = computed<readonly MoneyRow[]>(() => {
    const measure = this.measure();
    const rows: { market: string; line: Line; indemnity: Money | null; expense: Money | null; total: Money | null }[] = [];
    for (const line of this.tile().lines) {
      let row = rows.find((r) => r.market === line.market && r.line === line.line);
      if (!row) {
        row = { market: line.market, line: line.line, indemnity: null, expense: null, total: totalOf(this.tile().lineTotals, line, measure) };
        rows.push(row);
      }
      const amount = (line as MoneyLine)[measure];
      if (line.costType === 'Indemnity') row.indemnity = amount;
      else row.expense = amount;
    }
    return rows;
  });
}
