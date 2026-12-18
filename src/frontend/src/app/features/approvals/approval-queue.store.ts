import { HttpContext, httpResource } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../core/command/command-submission';
import { ApprovalRow, Page } from '../../core/models/api.models';
import { TabCountsStore } from '../../core/shell/tab-counts.store';

/** Rows per page of the approval queue (as the caseload lists). */
export const APPROVAL_PAGE_SIZE = 25;

/**
 * The approval queue (design: Angular "Signal state tree" `ApprovalQueueStore`, `httpResource` on E42; ui-spec
 * S-11; US-66). Provided by the page.
 *
 * - `rows` is the E42 page, oldest request first, marked `ERRORS_SHOWN_IN_PLACE` (the page shows a failure itself).
 * - `items`, `totalCount` and `asOf` come from the last good page, so a failed reload keeps the old data.
 * - A load publishes `totalCount` to `TabCountsStore` as the Manager's "Awaiting approval (n)" tab count.
 * - `refresh()` reads the queue again (the page calls it after every decision and on "Check again").
 */
@Injectable()
export class ApprovalQueueStore {
  private readonly tabCounts = inject(TabCountsStore);

  /** Current page, 1-based (E42 `page`). */
  readonly page = signal(1);
  readonly pageSize = signal(APPROVAL_PAGE_SIZE);

  private readonly rows = httpResource<Page<ApprovalRow>>(() => ({
    url: apiPaths.approvals,
    params: { page: this.page(), pageSize: this.pageSize() },
    context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
  }));

  private readonly loaded = computed<Page<ApprovalRow> | undefined>(() =>
    this.rows.status() === 'resolved' && this.rows.hasValue() ? this.rows.value() : undefined);

  private readonly lastGood = signal<Page<ApprovalRow> | undefined>(undefined);

  readonly items = computed<readonly ApprovalRow[]>(() => this.lastGood()?.items ?? []);
  readonly totalCount = computed(() => this.lastGood()?.totalCount ?? 0);
  readonly asOf = computed<string | null>(() => this.lastGood()?.asOf ?? null);
  readonly isLoading = computed(() => this.rows.isLoading());
  /** True once a page has loaded (the page shows rows or its empty state). */
  readonly hasLoaded = computed(() => this.lastGood() !== undefined);
  /** True when the shown rows are not the answer to the current request (loading again, or failed). */
  readonly isStale = computed(() => this.hasLoaded() && this.loaded() === undefined);

  /** The failed read, classified (QH54-05), or `null`. */
  readonly failure = computed<ReadFailure | null>(() =>
    this.rows.status() === 'error' ? classifyReadFailure(this.rows.error()) : null);

  constructor() {
    effect(() => {
      const page = this.loaded();
      if (page === undefined) return;
      this.lastGood.set(page);
      untracked(() => this.tabCounts.set('approvals', page.totalCount));
    });
  }

  /** Reads the queue again with the same page. */
  refresh(): void {
    this.rows.reload();
  }
}
