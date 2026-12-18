import { LiveAnnouncer } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatButtonToggle, MatButtonToggleGroup } from '@angular/material/button-toggle';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { formatCalendarDate } from '../../core/format/date.pipes';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { Line } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { AsOfComponent } from '../../shared/as-of/as-of.component';
import { RefusalAlertComponent, checkAgainAction } from '../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../shared/skeleton/skeleton.component';
import { PERIOD_PRESET_IDS, PeriodPresetId, periodRange } from './dashboard-period';
import { DashboardStore } from './dashboard.store';
import { AgeingTileComponent } from './tiles/ageing-tile.component';
import { MoneyMeasure, MoneyTileComponent } from './tiles/money-tile.component';
import { QualityTileComponent } from './tiles/quality-tile.component';
import { ServiceLevelsTileComponent } from './tiles/service-levels-tile.component';
import { WorkloadTilesComponent } from './tiles/workload-tiles.component';

const LINES: readonly Line[] = ['Motor', 'Property'];

/** The first two currency tiles start open (ui-spec §7.3). */
const OPEN_TILES = 2;

/**
 * The Manager dashboard S-10, layout B (design: Angular "Components" `DashboardPageComponent`; ui-spec S-10,
 * §7.1, §7.3; US-65; FR-133…FR-138). Manager only (route guard; the server answers 403 MANAGER_ONLY). Read-only:
 * no claim action anywhere. Filters Market, Line, Adjuster and Period (reported date), defaulting to
 * All and the current month, with "Reset filters"; "As of" and Refresh. Operations on the left (Workload,
 * Ageing, Service levels, Quality, Flags, Per adjuster); Money on the right, one tile per currency in
 * currency-code order, never added together, with a "Show" toggle (Outstanding, Paid, Incurred).
 * A failed read keeps the last figures, greyed, with the typed refusal and, when allowed, "Check again".
 */
@Component({
  selector: 'app-dashboard-page',
  standalone: true,
  imports: [
    AgeingTileComponent, AsOfComponent, MatButton, MatButtonToggle, MatButtonToggleGroup, MatFormFieldModule,
    MatSelectModule, MoneyTileComponent, QualityTileComponent, RefusalAlertComponent, ServiceLevelsTileComponent,
    SkeletonComponent, WorkloadTilesComponent,
  ],
  providers: [DashboardStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-dashboard" [attr.aria-busy]="store.isLoading()">
      <header class="py-dashboard__header">
        <h1 class="py-dashboard__title" tabindex="-1">{{ m.t('dashboard.title') }}</h1>
        @if (store.asOf(); as asOf) {
          <app-as-of [asOf]="asOf" (refresh)="store.refresh()" />
        }
      </header>

      <div class="py-dashboard__filters py-density-compact" role="group" [attr.aria-label]="m.t('dashboard.filters.label')">
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('dashboard.filters.market') }}</mat-label>
          <mat-select canSelectNullableOptions [value]="store.filters().market" (valueChange)="store.patch({ market: $event })">
            <mat-option [value]="null">{{ m.t('common.listFilters.all') }}</mat-option>
            @for (market of markets(); track market) {
              <mat-option [value]="market">{{ market }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('dashboard.filters.line') }}</mat-label>
          <mat-select canSelectNullableOptions [value]="store.filters().line" (valueChange)="store.patch({ line: $event })">
            <mat-option [value]="null">{{ m.t('common.listFilters.all') }}</mat-option>
            @for (line of lines; track line) {
              <mat-option [value]="line">{{ m.enumLabel('line', line) }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('dashboard.filters.adjuster') }}</mat-label>
          <mat-select canSelectNullableOptions [value]="store.filters().adjusterId" (valueChange)="store.patch({ adjusterId: $event })">
            <mat-option [value]="null">{{ m.t('common.listFilters.all') }}</mat-option>
            @for (adjuster of reference.adjusters(); track adjuster.id) {
              <mat-option [value]="adjuster.id">{{ adjuster.displayName }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('dashboard.filters.period') }}</mat-label>
          <mat-select [value]="store.filters().period" (valueChange)="store.patch({ period: $event })">
            @for (option of periodOptions(); track option.id) {
              <mat-option [value]="option.id">{{ option.label }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <button mat-button type="button" (click)="store.reset()">{{ m.t('dashboard.filters.reset') }}</button>
      </div>

      @if (store.failure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          [fallback]="loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      }

      @if (store.dashboard(); as dashboard) {
        <div class="py-dashboard__columns" [class.py-dashboard--stale]="store.isStale()">
          <section class="py-dashboard__operations" aria-labelledby="py-dash-operations">
            <h2 id="py-dash-operations" class="py-dashboard__column-title">{{ m.t('dashboard.operations') }}</h2>
            <div class="py-dashboard__grid">
              <app-workload-tiles [workload]="dashboard.workload" [market]="dashboard.filters.market" [links]="dashboard.filters.line === null" />
              <app-ageing-tile [ageing]="dashboard.ageing" />
              <app-service-levels-tile [levels]="dashboard.serviceLevels" [periodRange]="periodRange()" />
              <app-quality-tile [quality]="dashboard.quality" [periodRange]="periodRange()" />
            </div>
          </section>
          <section class="py-dashboard__money" aria-labelledby="py-dash-money">
            <h2 id="py-dash-money" class="py-dashboard__column-title">{{ m.t('dashboard.money.title') }}</h2>
            <mat-button-toggle-group
              class="py-dashboard__measure"
              [attr.aria-label]="m.t('dashboard.money.show')"
              [value]="measure()"
              (change)="measure.set($event.value)"
            >
              <mat-button-toggle value="outstanding">{{ m.t('dashboard.money.outstanding') }}</mat-button-toggle>
              <mat-button-toggle value="paid">{{ m.t('dashboard.money.paid') }}</mat-button-toggle>
              <mat-button-toggle value="incurred">{{ m.t('dashboard.money.incurred') }}</mat-button-toggle>
            </mat-button-toggle-group>
            @for (tile of dashboard.money; track tile.currency; let i = $index) {
              <app-money-tile [tile]="tile" [measure]="measure()" [periodRange]="periodRange()" [startOpen]="i < openTiles" />
            }
          </section>
        </div>
      } @else if (store.isLoading()) {
        <app-skeleton shape="block" />
      }
    </section>
  `,
  styles: `
    .py-dashboard {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding: 16px 24px;
    }

    .py-dashboard__header,
    .py-dashboard__filters {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 8px 16px;
    }

    .py-dashboard__filters {
      justify-content: flex-start;
    }

    .py-dashboard__title {
      font: var(--mat-sys-headline-small);
      margin: 0;
    }

    mat-form-field {
      min-width: 160px;
    }

    .py-dashboard__columns {
      display: grid;
      grid-template-columns: minmax(0, 3fr) minmax(0, 2fr);
      gap: 16px;
      align-items: start;
    }

    @media (max-width: 899.98px) {
      .py-dashboard__columns {
        grid-template-columns: minmax(0, 1fr);
      }
    }

    .py-dashboard__operations,
    .py-dashboard__money {
      display: flex;
      flex-direction: column;
      gap: 12px;
      min-width: 0;
    }

    .py-dashboard__column-title {
      margin: 0;
      font: var(--mat-sys-title-medium);
    }

    .py-dashboard__grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(260px, 1fr));
      gap: 12px;
    }

    .py-dashboard--stale {
      opacity: 0.6;
    }
  `,
})
export class DashboardPageComponent {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(DashboardStore);
  protected readonly reference = inject(ReferenceStore);
  private readonly announcer = inject(LiveAnnouncer);

  protected readonly lines = LINES;
  protected readonly openTiles = OPEN_TILES;
  protected readonly loadFailed: MessageKey = 'dashboard.loadFailed';
  protected readonly checkAgain = checkAgainAction(() => this.store.refresh());
  protected readonly measure = signal<MoneyMeasure>('outstanding');
  protected readonly markets = computed(() => this.reference.markets().map((market) => market.code));

  /** "1 Dec 2026 – 31 Dec 2026": the reported-date period of the shown answer (H48), else of the filter. */
  protected readonly periodRange = computed(() => {
    const shown = this.store.dashboard()?.filters;
    const range = shown ? { from: shown.periodFrom, to: shown.periodTo } : this.store.range();
    return range === null ? '' : this.rangeText(range.from, range.to);
  });

  /** The presets with their dates, from the business date (empty until E03 has answered). */
  protected readonly periodOptions = computed<readonly { id: PeriodPresetId; label: string }[]>(() => {
    const today = this.reference.businessToday();
    if (today === undefined) return [];
    return PERIOD_PRESET_IDS.map((id) => {
      const range = periodRange(id, today);
      return { id, label: this.m.t('dashboard.period.option', { label: this.presetLabel(id), range: this.rangeText(range.from, range.to) }) };
    });
  });

  constructor() {
    // ui-spec S-10 "Loading": announce a load once.
    effect(() => {
      if (!this.store.isLoading()) return;
      const message = this.m.t('dashboard.loading');
      untracked(() => void this.announcer.announce(message));
    });
  }

  private rangeText(from: string, to: string): string {
    return this.m.t('dashboard.period.range', { from: formatCalendarDate(from), to: formatCalendarDate(to) });
  }

  private presetLabel(id: PeriodPresetId): string {
    switch (id) {
      case 'thisMonth': return this.m.t('dashboard.period.thisMonth');
      case 'lastMonth': return this.m.t('dashboard.period.lastMonth');
      case 'last3Months': return this.m.t('dashboard.period.last3Months');
      case 'thisYear': return this.m.t('dashboard.period.thisYear');
    }
  }
}
