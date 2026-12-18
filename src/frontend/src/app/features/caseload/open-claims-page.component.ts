import { LiveAnnouncer } from '@angular/cdk/a11y';
import { HttpContext, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, Injectable, computed, effect, inject, input, linkedSignal, signal, untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { MatButtonToggle, MatButtonToggleGroup } from '@angular/material/button-toggle';
import { ActivatedRoute, NavigationEnd, Params, Router } from '@angular/router';
import { filter, map } from 'rxjs';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../core/command/command-submission';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimStatus, OpenSummary } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { AsOfComponent } from '../../shared/as-of/as-of.component';
import { ClaimTableColumn, ClaimTableComponent, ClaimTablePage } from '../../shared/claim-table/claim-table.component';
import { CurrencyTotalsComponent } from '../../shared/currency-totals/currency-totals.component';
import { ListFiltersComponent, ListFilterValue } from '../../shared/list-filters/list-filters.component';
import { RefusalAlertComponent, checkAgainAction } from '../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../shared/skeleton/skeleton.component';
import { ReturnToState } from './caseload-page.component';
import { CASELOAD_FILTERS, CaseloadStore } from './caseload.store';
import { CountStripComponent, OPEN_STATUSES } from './count-strip.component';
import { ExposureSummaryComponent } from './exposure-summary.component';

/**
 * The open book summary (design: Angular "Signal state tree" `OpenSummaryStore` node, `summary:
 * httpResource E09`; ui-spec S-05a count strip, S-05b; US-54, US-55). Provided by the open claims page.
 *
 * - `summary` is the last E09 answer that loaded, kept through later loads and failures, so a failed
 *   reload keeps the old figures and their old "as of" (ui-spec S-05b "Error").
 * - The request is marked `ERRORS_SHOWN_IN_PLACE`; `failure` is the failed read classified by
 *   `classifyReadFailure` (QH54-05). The SPA never repeats a read by itself, only `refresh()` does.
 * - E09 takes the list filters (`OpenSummaryQuery`, OQ-UI-11), so every figure covers the filtered set;
 *   a filter change reads it again.
 */
@Injectable()
export class OpenSummaryStore {
  /** The list filters (E09 `OpenSummaryQuery`); the page sets them from its URL, nothing is read before. */
  readonly filters = signal<ListFilterValue | null>(null, {
    // A page change rewrites the URL with the same filters; that must not read E09 again.
    equal: (a, b) => a === b || (a !== null && b !== null
      && a.status === b.status && a.market === b.market && a.assigneeId === b.assigneeId),
  });

  private readonly resource = httpResource<OpenSummary>(() => {
    const filters = this.filters();
    if (filters === null) return undefined;
    const params: Record<string, string> = {};
    if (filters.status !== null) params['status'] = filters.status;
    if (filters.market !== null) params['market'] = filters.market;
    if (filters.assigneeId !== null) params['assigneeId'] = filters.assigneeId;
    return {
      url: apiPaths.caseloadOpenSummary,
      params,
      context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
    };
  });

  /** The summary of the current request once it has loaded; `undefined` while loading or after a failure. */
  private readonly loaded = computed<OpenSummary | undefined>(() =>
    this.resource.status() === 'resolved' && this.resource.hasValue() ? this.resource.value() : undefined);

  /** The last summary that loaded, or `undefined` before the first. */
  readonly summary = linkedSignal<OpenSummary | undefined, OpenSummary | undefined>({
    source: this.loaded,
    computation: (next, previous) => next ?? previous?.value,
  });

  readonly asOf = computed<string | null>(() => this.summary()?.asOf ?? null);
  readonly isLoading = computed(() => this.resource.isLoading());
  /** True when the shown figures are not the answer to the current request (loading again, or failed). */
  readonly isStale = computed(() => this.summary() !== undefined && this.loaded() === undefined);

  /** The failed read, classified (QH54-05), or `null`. */
  readonly failure = computed<ReadFailure | null>(() =>
    this.resource.status() === 'error' ? classifyReadFailure(this.resource.error()) : null);

  /** Reads the summary again (Refresh; "Check again"). */
  refresh(): void {
    this.resource.reload();
  }
}

/** The two sub-views of S-05 (design: `OpenClaimsPageComponent` tabs `claims` / `summary`). */
export type OpenClaimsSubView = 'claims' | 'summary';

/** S-05a columns: the S-03 columns plus Assignee, outstanding split by cost type (FR-103, AC-53.1). */
const COLUMNS: readonly ClaimTableColumn[] = [
  'claimNumber', 'claimant', 'status', 'market', 'line', 'assignee', 'flags', 'age', 'followUp',
  'indemnityOutstanding', 'expenseOutstanding',
];

const isOpenStatus = (value: string | undefined): value is ClaimStatus =>
  value !== undefined && (OPEN_STATUSES as readonly string[]).includes(value);

/** A positive whole page number from the query, else page 1. */
function pageFrom(value: string | undefined): number {
  const page = Number(value);
  return Number.isInteger(page) && page > 0 ? page : 1;
}

const textOrNull = (value: string | undefined): string | null => (value ? value : null);

/**
 * All open claims (design: Angular "Components" `OpenClaimsPageComponent`, "Routes and guards"
 * `/caseload/open`; ui-spec S-05a, S-05b; US-53…US-55, FR-103…FR-107). The Manager's start page.
 *
 * - Two sub-views in a button toggle group: Claims (default) and Exposure summary.
 * - Claims (S-05a) is the `open` view of `CaseloadStore` (E08, `pageSize=25`): the filters (`status`,
 *   `market`, `assigneeId`) and `page` come from the URL query through component input binding and are
 *   rewritten with `replaceUrl: true`; the count strip (E09) links apply the status filter; the footer
 *   shows the outstanding per currency over all pages (the S-03 label, G5). After an unfiltered load
 *   the store publishes the `open` tab count (R5-2).
 * - Exposure summary (S-05b) shows `OpenSummaryStore` (E09) for the same filters; the filter bar shows
 *   on both sub-views.
 * - "As of" shows the time of the shown sub-view's data; Refresh reads both again.
 * - A failed read shows `RefusalAlertComponent` with the typed `detail` or the fallback text
 *   (`caseload.loadFailedAll` for the list, `exposure.loadFailed` for the summary); "Check again", when
 *   allowed, reloads that read. The last good data stay, greyed, with their old "as of".
 * - Every link to a claim carries router state `{ returnTo }`, the list URL with its query, from a
 *   signal set on each `NavigationEnd` (B2).
 */
@Component({
  selector: 'app-open-claims-page',
  standalone: true,
  imports: [
    AsOfComponent, ClaimTableComponent, CountStripComponent, CurrencyTotalsComponent, ExposureSummaryComponent,
    ListFiltersComponent, MatButton, MatButtonToggle, MatButtonToggleGroup, RefusalAlertComponent, SkeletonComponent,
  ],
  providers: [CaseloadStore, OpenSummaryStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-open">
      <header class="py-open__header">
        <div class="py-open__title-group">
          <h1 class="py-open__title" tabindex="-1">{{ m.t('shell.tabs.open') }}</h1>
          <mat-button-toggle-group
            [attr.aria-label]="m.t('caseload.open.subViews.label')"
            [value]="subView()"
            (change)="subView.set($event.value)"
          >
            <mat-button-toggle value="claims">{{ m.t('caseload.open.subViews.claims') }}</mat-button-toggle>
            <mat-button-toggle value="summary">{{ m.t('caseload.open.subViews.summary') }}</mat-button-toggle>
          </mat-button-toggle-group>
        </div>
        @if (shownAsOf(); as asOf) {
          <app-as-of [asOf]="asOf" (refresh)="refresh()" />
        }
      </header>

      <div class="py-open__toolbar">
        <app-list-filters
          [fields]="filterFields"
          [value]="store.filters()"
          [statusOptions]="statusOptions"
          [marketOptions]="marketOptions()"
          [assigneeOptions]="reference.adjusters()"
          (filtersChange)="changeFilters($event)"
        />
        @if (subView() === 'claims') {
          <p class="py-open__sorted">{{ m.t('caseload.open.sorted') }}</p>
        }
      </div>

      @if (subView() === 'claims') {
        @if (summaryStore.summary(); as summary) {
          <app-count-strip
            [class.py-open--stale]="summaryStore.isStale()"
            [countsByStatus]="summary.countsByStatus"
            [unassignedLodged]="summary.unassignedLodged"
            [openCount]="summary.openCount"
          />
        }
        @if (summaryStore.failure(); as failure) {
          <app-refusal-alert
            [refusal]="failure.refusal"
            [fallback]="summaryLoadFailed"
            [action]="failure.canCheckAgain ? checkAgainSummary : null"
            [showReference]="true"
          />
        }

        @if (store.failure(); as failure) {
          <app-refusal-alert
            [refusal]="failure.refusal"
            [fallback]="listLoadFailed"
            [action]="failure.canCheckAgain ? checkAgainList : null"
            [showReference]="true"
          />
        }

        <app-claim-table
          [class.py-open--stale]="store.isStale()"
          [rows]="store.items()"
          [columns]="columns"
          [caption]="m.plural('caseload.open.caption', store.totalCount())"
          [loading]="store.isLoading()"
          [page]="store.page()"
          [pageSize]="store.pageSize()"
          [totalCount]="store.totalCount()"
          [linkState]="linkState()"
          (openClaim)="openClaim($event)"
          (pageChange)="changePage($event)"
        >
          @if (store.hasLoaded()) {
            <div class="py-open__empty">
              @if (store.isFiltered()) {
                <p>{{ m.t('caseload.filteredEmpty') }}</p>
                <button mat-button type="button" (click)="clearFilters()">{{ m.t('common.listFilters.clear') }}</button>
              } @else {
                <p>{{ m.t('caseload.open.empty') }}</p>
              }
            </div>
          }
        </app-claim-table>

        @if (store.hasLoaded() && store.totalCount() > 0) {
          <app-currency-totals class="py-open__footer" [totals]="store.totals()" />
        }
      } @else {
        @if (summaryStore.failure(); as failure) {
          <app-refusal-alert
            [refusal]="failure.refusal"
            [fallback]="summaryLoadFailed"
            [action]="failure.canCheckAgain ? checkAgainSummary : null"
            [showReference]="true"
          />
        }
        @if (summaryStore.summary(); as summary) {
          <app-exposure-summary [class.py-open--stale]="summaryStore.isStale()" [summary]="summary" [filters]="store.filters()" />
        } @else if (summaryStore.isLoading()) {
          <app-skeleton shape="block" />
        }
      }
    </section>
  `,
  styles: `
    .py-open {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding: 16px 24px;
    }

    .py-open__header,
    .py-open__toolbar,
    .py-open__title-group {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 8px 16px;
    }

    .py-open__title-group {
      justify-content: flex-start;
      gap: 8px 24px;
    }

    .py-open__title {
      font: var(--mat-sys-headline-small);
      margin: 0;
    }

    .py-open__sorted {
      margin: 0;
      font: var(--mat-sys-body-medium);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-open--stale {
      opacity: 0.6;
    }

    .py-open__empty {
      padding: 24px 0;
    }

    .py-open__empty p {
      margin: 0 0 8px;
    }

    .py-open__footer {
      margin: 0;
      font: var(--mat-sys-body-medium);
    }
  `,
})
export class OpenClaimsPageComponent {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(CaseloadStore);
  protected readonly summaryStore = inject(OpenSummaryStore);
  protected readonly reference = inject(ReferenceStore);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly announcer = inject(LiveAnnouncer);

  /** Query parameters (component input binding); missing or invalid values mean "All" and page 1. */
  readonly status = input<string | undefined>(undefined);
  readonly market = input<string | undefined>(undefined);
  readonly assigneeId = input<string | undefined>(undefined);
  readonly page = input<string | undefined>(undefined);

  protected readonly subView = signal<OpenClaimsSubView>('claims');

  protected readonly columns = COLUMNS;
  protected readonly filterFields = CASELOAD_FILTERS.open;
  protected readonly statusOptions = OPEN_STATUSES;
  protected readonly listLoadFailed: MessageKey = 'caseload.loadFailedAll';
  protected readonly summaryLoadFailed: MessageKey = 'exposure.loadFailed';
  protected readonly marketOptions = computed(() => this.reference.markets().map((market) => market.code));
  protected readonly checkAgainList = checkAgainAction(() => this.store.refresh());
  protected readonly checkAgainSummary = checkAgainAction(() => this.summaryStore.refresh());

  /** The "as of" of the shown sub-view's data. */
  protected readonly shownAsOf = computed(() =>
    this.subView() === 'claims' ? this.store.asOf() : this.summaryStore.asOf());

  /** The list URL, filters and page included, as of the last completed navigation (B2). */
  private readonly returnTo = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );
  /** Router state for every link to a claim, read by the claim page's back link (A-T9.11 G3). */
  protected readonly linkState = computed<ReturnToState>(() => ({ returnTo: this.returnTo() }));

  constructor() {
    // The URL is the single source of the list state.
    effect(() => {
      const status = this.status();
      const filters: ListFilterValue = {
        status: isOpenStatus(status) ? status : null,
        market: textOrNull(this.market()),
        assigneeId: textOrNull(this.assigneeId()),
      };
      const page = pageFrom(this.page());
      untracked(() => {
        this.store.view.set('open');
        this.store.filters.set(filters);
        this.store.page.set(page);
        this.summaryStore.filters.set(filters);
      });
    });
    // ui-spec S-03 "Loading", as on every list: announce the load (once per load).
    effect(() => {
      if (!this.store.isLoading()) return;
      const message = this.m.t('caseload.open.loading');
      untracked(() => void this.announcer.announce(message));
    });
  }

  /** Refresh: reads the list and the summary again, so the count strip and the list agree. */
  protected refresh(): void {
    this.store.refresh();
    this.summaryStore.refresh();
  }

  protected changeFilters(value: ListFilterValue): void {
    this.navigate({ status: value.status, market: value.market, assigneeId: value.assigneeId, page: null });
  }

  protected clearFilters(): void {
    this.navigate({ status: null, market: null, assigneeId: null, page: null });
  }

  protected changePage(event: ClaimTablePage): void {
    this.navigate({ page: event.page === 1 ? null : event.page });
  }

  protected openClaim(claimNumber: string): void {
    void this.router.navigate(['/claims', claimNumber], { state: this.linkState() });
  }

  /** Rewrites the list's query parameters in place (no new history entry). */
  private navigate(queryParams: Params): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams,
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }
}
