import { HttpContext, httpResource } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../core/command/command-submission';
import { CurrencyTotal, Page } from '../../core/models/api.models';
import { CaseloadView, TabCountsStore } from '../../core/shell/tab-counts.store';
import { ClaimTableRow } from '../../shared/claim-table/claim-table.component';
import { ListFilterField, ListFilterValue, NO_FILTERS } from '../../shared/list-filters/list-filters.component';

/** Rows per list request (code audit T9.07 (2): every list sends `pageSize=25`; ui-spec S-03 "25 rows default"). */
export const CASELOAD_PAGE_SIZE = 25;

/** The filters each list's endpoint accepts (E06 `CaseloadQuery`, E07 market, E08 `OpenClaimsQuery`, E10 `ClosedClaimsQuery`). */
export const CASELOAD_FILTERS: { readonly [V in CaseloadView]: readonly ListFilterField[] } = {
  mine: ['status', 'market'],
  unassigned: ['market'],
  open: ['status', 'market', 'assignee'],
  closed: ['market'],
};

const ENDPOINT: { readonly [V in CaseloadView]: string } = {
  mine: apiPaths.caseloadMine,
  unassigned: apiPaths.caseloadUnassigned,
  open: apiPaths.caseloadOpen,
  closed: apiPaths.caseloadClosed,
};

/** One list request: what the URL asks for, limited to the filters the view's endpoint accepts. */
interface CaseloadRequest {
  readonly view: CaseloadView;
  readonly filters: ListFilterValue;
  readonly page: number;
  readonly pageSize: number;
}

/** The filters of `value` that `view` accepts; the others are dropped. */
function filtersFor(view: CaseloadView, value: ListFilterValue): ListFilterValue {
  const fields = CASELOAD_FILTERS[view];
  return {
    status: fields.includes('status') ? value.status : null,
    market: fields.includes('market') ? value.market : null,
    assigneeId: fields.includes('assignee') ? value.assigneeId : null,
  };
}

const isUnfiltered = (filters: ListFilterValue): boolean =>
  filters.status === null && filters.market === null && filters.assigneeId === null;

/**
 * One caseload list (design: Angular "Signal state tree" `CaseloadStore` row and node; ui-spec S-03,
 * S-04, S-06, §10.1; US-06…US-11, FR-08…FR-17). Provided by the list page.
 *
 * - State: `view`, `filters`, `page`, `pageSize`. The page sets them from its URL; nothing is
 *   requested until `view` is set.
 * - `rows` is an `httpResource` on E06 (`mine`), E07 (`unassigned`), E08 (`open`) or E10
 *   (`closed`), sending only the filters that endpoint accepts and always `pageSize`. The request is
 *   marked `ERRORS_SHOWN_IN_PLACE`: the page shows a failure itself (R1-12).
 * - `items`, `totalCount`, `totals` and `asOf` come from the last good page, so a failed reload
 *   keeps the old data and its old "as of" (ui-spec S-03 "Error").
 * - `failure` is the failed read classified by `classifyReadFailure` (QH54-05); the SPA never
 *   repeats a read by itself, only `refresh()` does (Refresh, "Check again").
 * - After a load **with no filter** (any page) it publishes `totalCount` to `TabCountsStore`
 *   (R5-2); a filtered load leaves the tab count as it was.
 */
@Injectable()
export class CaseloadStore {
  private readonly tabCounts = inject(TabCountsStore);

  readonly view = signal<CaseloadView | null>(null);
  readonly filters = signal<ListFilterValue>(NO_FILTERS);
  /** Current page, 1-based (E06–E10 `page`). */
  readonly page = signal(1);
  readonly pageSize = signal(CASELOAD_PAGE_SIZE);

  private readonly request = computed<CaseloadRequest | undefined>(() => {
    const view = this.view();
    if (view === null) return undefined;
    return { view, filters: filtersFor(view, this.filters()), page: this.page(), pageSize: this.pageSize() };
  });

  private readonly rows = httpResource<Page<ClaimTableRow>>(() => {
    const request = this.request();
    if (request === undefined) return undefined;
    const { status, market, assigneeId } = request.filters;
    const params: Record<string, string | number> = { page: request.page, pageSize: request.pageSize };
    if (status !== null) params['status'] = status;
    if (market !== null) params['market'] = market;
    if (assigneeId !== null) params['assigneeId'] = assigneeId;
    return {
      url: ENDPOINT[request.view],
      params,
      context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
    };
  });

  /** The page of the current request once it has loaded; `undefined` while loading or after a failure. */
  private readonly loaded = computed<Page<ClaimTableRow> | undefined>(() =>
    this.rows.status() === 'resolved' && this.rows.hasValue() ? this.rows.value() : undefined);

  /** The last page that loaded, kept through later loads and failures (set by the effect below). */
  private readonly lastGood = signal<Page<ClaimTableRow> | undefined>(undefined);

  readonly items = computed<readonly ClaimTableRow[]>(() => this.lastGood()?.items ?? []);
  readonly totalCount = computed(() => this.lastGood()?.totalCount ?? 0);
  readonly totals = computed<readonly CurrencyTotal[] | null>(() => this.lastGood()?.totals ?? null);
  /** The `asOf` of the shown data, or `null` before the first load. */
  readonly asOf = computed<string | null>(() => this.lastGood()?.asOf ?? null);
  readonly isLoading = computed(() => this.rows.isLoading());
  /** True once a page has loaded (the list shows rows or its empty state). */
  readonly hasLoaded = computed(() => this.lastGood() !== undefined);
  /** True when the shown rows are not the answer to the current request (loading again, or failed). */
  readonly isStale = computed(() => this.hasLoaded() && this.loaded() === undefined);
  /** True when the current request has a filter of its view applied. */
  readonly isFiltered = computed(() => {
    const request = this.request();
    return request !== undefined && !isUnfiltered(request.filters);
  });

  /** The failed read, classified (QH54-05), or `null`. */
  readonly failure = computed<ReadFailure | null>(() => {
    if (this.rows.status() !== 'error') return null;
    return classifyReadFailure(this.rows.error());
  });

  constructor() {
    // Keeps the loaded page, and publishes the tab count of an unfiltered load (R5-2).
    effect(() => {
      const page = this.loaded();
      if (page === undefined) return;
      this.lastGood.set(page);
      const request = untracked(this.request);
      if (request === undefined || !isUnfiltered(request.filters)) return;
      this.tabCounts.set(request.view, page.totalCount);
    });
  }

  /** Reads the list again with the same view, filters and page (FR-17 Refresh; "Check again"). */
  refresh(): void {
    this.rows.reload();
  }
}
