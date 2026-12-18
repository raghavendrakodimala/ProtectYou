import { LiveAnnouncer } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Params, Router, RouterLink } from '@angular/router';
import { filter, map } from 'rxjs';
import { MatButton } from '@angular/material/button';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService, PluralKey } from '../../core/i18n/message.service';
import { ClaimStatus } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { CaseloadView } from '../../core/shell/tab-counts.store';
import { AsOfComponent } from '../../shared/as-of/as-of.component';
import { ClaimTableColumn, ClaimTableComponent, ClaimTablePage } from '../../shared/claim-table/claim-table.component';
import { CurrencyTotalsComponent } from '../../shared/currency-totals/currency-totals.component';
import { ListFiltersComponent, ListFilterValue } from '../../shared/list-filters/list-filters.component';
import { RefusalAlertComponent, checkAgainAction } from '../../shared/refusal-alert/refusal-alert.component';
import { CASELOAD_FILTERS, CaseloadStore } from './caseload.store';

/** The caseload views this page shows (S-03, S-04, S-06); `open` (S-05a) has its own page (T9.10). */
export type CaseloadPageView = Exclude<CaseloadView, 'open'>;

/**
 * Router state carried by every link to a claim, read by the claim page's back link (A-T9.11 G3).
 * A type alias, so it fits the table's `linkState: Record<string, unknown>` input (B2).
 */
export type ReturnToState = { readonly returnTo: string };

/** Texts and columns of one list (ui-spec S-03, S-04, S-06 after H55). */
interface CaseloadViewConfig {
  readonly heading: MessageKey;
  readonly sorted: MessageKey;
  readonly caption: PluralKey;
  readonly loading: MessageKey;
  readonly loadFailed: MessageKey;
  readonly columns: readonly ClaimTableColumn[];
}

const VIEWS: { readonly [V in CaseloadPageView]: CaseloadViewConfig } = {
  // S-03: exactly FR-14; a closed claim with a reply owed shows status "Closed" (H55 G3).
  mine: {
    heading: 'shell.tabs.mine',
    sorted: 'caseload.mine.sorted',
    caption: 'caseload.mine.caption',
    loading: 'caseload.mine.loading',
    loadFailed: 'caseload.loadFailed',
    columns: ['claimNumber', 'claimant', 'status', 'market', 'line', 'flags', 'age', 'followUp', 'outstanding'],
  },
  // S-04: no status, no outstanding, no "Reported (UTC)" (H55 G1).
  unassigned: {
    heading: 'shell.tabs.unassigned',
    sorted: 'caseload.unassigned.sorted',
    caption: 'caseload.unassigned.caption',
    loading: 'caseload.unassigned.loading',
    // ui-spec S-04 (T9.09/T9.11 follow-up): these claims are not the user's, so no "your".
    loadFailed: 'caseload.loadFailedAll',
    columns: ['claimNumber', 'claimant', 'market', 'line', 'flags', 'age'],
  },
  // S-06: outcome and "Closed (UTC)", final paid per cost type, no "Last assignee" (H55 G2).
  closed: {
    heading: 'shell.tabs.closed',
    sorted: 'caseload.closed.sorted',
    caption: 'caseload.closed.caption',
    loading: 'caseload.closed.loading',
    loadFailed: 'caseload.loadFailedAll',
    columns: ['claimNumber', 'claimant', 'market', 'line', 'outcome', 'closed', 'indemnityPaid', 'expensePaid', 'flags'],
  },
};

/** Statuses offered by the S-03 status filter ("All" or one status, FR-12); S-03 lists closed claims with a reply owed. */
const STATUS_OPTIONS: readonly ClaimStatus[] = ['Lodged', 'InAssessment', 'AwaitingInformation', 'Approved', 'Closed'];

const isStatus = (value: string | undefined): value is ClaimStatus =>
  value !== undefined && (STATUS_OPTIONS as readonly string[]).includes(value);

/** A positive whole page number from the query, else page 1. */
function pageFrom(value: string | undefined): number {
  const page = Number(value);
  return Number.isInteger(page) && page > 0 ? page : 1;
}

const textOrNull = (value: string | undefined): string | null => (value ? value : null);

/**
 * Caseload list page (design: Angular "Components" `CaseloadPageComponent`, "Routes and guards",
 * `data.view`; ui-spec S-03, S-04, S-06 after H55; US-06…US-11, FR-08…FR-17).
 *
 * - The view comes from the route's `data.view`; the filters (`status`, `market`, `assigneeId`)
 *   and `page` from the URL query, read through component input binding, so `router.url` carries
 *   them (A-T9.11 G3). A filter or page change rewrites the query with `replaceUrl: true` (no new
 *   history entry); a filter change goes back to page 1.
 * - Heading, "as of" with Refresh, filters, the order line, the claim table (server order and
 *   paging, `pageSize=25`), and the footer: S-03 outstanding per currency (all pages), S-04 the
 *   count line, S-06 none.
 * - A failed read shows `RefusalAlertComponent` with the typed `detail` or the fallback text
 *   (`caseload.loadFailed` on S-03, `caseload.loadFailedAll` on S-04 and S-06); when
 *   `classifyReadFailure` allows it, "Check again" reloads this list. The last good data stay,
 *   greyed, with their old "as of".
 * - Every way of opening a claim (the claim-number link and a row click) carries router state
 *   `{ returnTo }`, the list URL with its query, from a signal set on each `NavigationEnd`, so it
 *   follows the `replaceUrl` filter and page changes under zoneless change detection (B2).
 */
@Component({
  selector: 'app-caseload-page',
  standalone: true,
  imports: [
    AsOfComponent, ClaimTableComponent, CurrencyTotalsComponent, ListFiltersComponent, MatButton, RefusalAlertComponent,
    RouterLink,
  ],
  providers: [CaseloadStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let cfg = config();
    <section class="py-caseload">
      <header class="py-caseload__header">
        <h1 class="py-caseload__title" tabindex="-1">{{ m.t(cfg.heading) }}</h1>
        @if (store.asOf(); as asOf) {
          <app-as-of [asOf]="asOf" (refresh)="store.refresh()" />
        }
      </header>

      <div class="py-caseload__toolbar">
        <app-list-filters
          [fields]="filterFields()"
          [value]="filterValue()"
          [statusOptions]="statusOptions"
          [marketOptions]="marketOptions()"
          (filtersChange)="changeFilters($event)"
        />
        <p class="py-caseload__sorted">{{ m.t(cfg.sorted) }}</p>
      </div>

      @if (store.failure(); as failure) {
        <app-refusal-alert
          class="py-caseload__alert"
          [refusal]="failure.refusal"
          [fallback]="cfg.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      }

      <app-claim-table
        [class.py-caseload__table--stale]="store.isStale()"
        [rows]="store.items()"
        [columns]="cfg.columns"
        [caption]="m.plural(cfg.caption, store.totalCount())"
        [loading]="store.isLoading()"
        [page]="store.page()"
        [pageSize]="store.pageSize()"
        [totalCount]="store.totalCount()"
        [linkState]="linkState()"
        (openClaim)="openClaim($event)"
        (pageChange)="changePage($event)"
      >
        @if (store.hasLoaded()) {
          <div class="py-caseload__empty">
            @if (store.isFiltered()) {
              <p>{{ m.t('caseload.filteredEmpty') }}</p>
              <button mat-button type="button" (click)="clearFilters()">{{ m.t('common.listFilters.clear') }}</button>
            } @else {
              @switch (view()) {
                @case ('mine') {
                  <p>
                    {{ m.t('caseload.mine.empty.before') }}<a routerLink="/caseload/unassigned">{{ m.t('caseload.mine.empty.link') }}</a>{{ m.t('caseload.mine.empty.after') }}
                  </p>
                }
                @case ('unassigned') {
                  <p>{{ m.t('caseload.unassigned.empty') }}</p>
                }
                @case ('closed') {
                  <p>{{ m.t('caseload.closed.empty') }}</p>
                }
              }
            }
          </div>
        }
      </app-claim-table>

      @if (store.hasLoaded() && store.totalCount() > 0) {
        @switch (view()) {
          @case ('mine') {
            <app-currency-totals class="py-caseload__footer" [totals]="store.totals()" />
          }
          @case ('unassigned') {
            <p class="py-caseload__footer">{{ m.plural('caseload.unassigned.footer', store.totalCount()) }}</p>
          }
        }
      }
    </section>
  `,
  styles: `
    .py-caseload {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding: 16px 24px;
    }

    .py-caseload__header,
    .py-caseload__toolbar {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 8px 16px;
    }

    .py-caseload__title {
      font: var(--mat-sys-headline-small);
      margin: 0;
    }

    .py-caseload__sorted {
      margin: 0;
      font: var(--mat-sys-body-medium);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-caseload__table--stale {
      opacity: 0.6;
    }

    .py-caseload__empty {
      padding: 24px 0;
    }

    .py-caseload__empty p {
      margin: 0 0 8px;
    }

    .py-caseload__footer {
      margin: 0;
      font: var(--mat-sys-body-medium);
    }
  `,
})
export class CaseloadPageComponent {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(CaseloadStore);
  private readonly reference = inject(ReferenceStore);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly announcer = inject(LiveAnnouncer);

  /** Route `data.view` (fixed for the route, so read once). */
  protected readonly view = signal<CaseloadPageView>(this.route.snapshot.data['view'] as CaseloadPageView);
  /** Query parameters (component input binding); missing or invalid values mean "All" and page 1. */
  readonly status = input<string | undefined>(undefined);
  readonly market = input<string | undefined>(undefined);
  readonly assigneeId = input<string | undefined>(undefined);
  readonly page = input<string | undefined>(undefined);

  protected readonly config = computed(() => VIEWS[this.view()]);
  protected readonly filterFields = computed(() => CASELOAD_FILTERS[this.view()]);
  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly marketOptions = computed(() => this.reference.markets().map((market) => market.code));
  protected readonly filterValue = computed<ListFilterValue>(() => this.store.filters());
  protected readonly checkAgain = checkAgainAction(() => this.store.refresh());
  /**
   * The list URL, filters and page included, as of the last completed navigation (code audit T9.09 and
   * T9.11, B2). A one-off read of `router.url` in the template would not update under zoneless change
   * detection after a `replaceUrl` query change.
   */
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
      const view = this.view();
      const status = this.status();
      const filters: ListFilterValue = {
        status: isStatus(status) ? status : null,
        market: textOrNull(this.market()),
        assigneeId: textOrNull(this.assigneeId()),
      };
      const page = pageFrom(this.page());
      untracked(() => {
        this.store.view.set(view);
        this.store.filters.set(filters);
        this.store.page.set(page);
      });
    });
    // ui-spec S-03 "Loading": announce the load (once per load).
    effect(() => {
      if (!this.store.isLoading()) return;
      const message = this.m.t(untracked(this.config).loading);
      untracked(() => void this.announcer.announce(message));
    });
  }

  protected changeFilters(value: ListFilterValue): void {
    this.navigate({
      status: value.status,
      market: value.market,
      assigneeId: value.assigneeId,
      page: null,
    });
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
