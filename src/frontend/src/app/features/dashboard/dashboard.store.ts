import { HttpContext, httpResource } from '@angular/common/http';
import { Injectable, computed, inject, linkedSignal, signal } from '@angular/core';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../core/command/command-submission';
import { Dashboard, Line } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { PeriodPresetId, PeriodRange, periodRange } from './dashboard-period';

/** The dashboard filters (E41; FR-133): `null` means "All"; the period is a preset of reported-date months. */
export interface DashboardFilterValue {
  readonly market: string | null;
  readonly line: Line | null;
  readonly adjusterId: string | null;
  readonly period: PeriodPresetId;
}

/** Default filters: all markets, lines and adjusters, the current month (AC-65.1). */
export const DEFAULT_DASHBOARD_FILTERS: DashboardFilterValue = {
  market: null, line: null, adjusterId: null, period: 'thisMonth',
};

/**
 * The Manager dashboard state (design: Angular "Signal state tree" `DashboardStore`, `dashboard: httpResource
 * E41`; ui-spec S-10; US-65). Provided by the dashboard page.
 *
 * - Nothing is read until the business date is known (E03), because the default period is the current
 *   month of that date (FR-123). A filter change reads E41 again; nothing polls.
 * - `dashboard` is the last E41 answer that loaded, kept through later loads and failures, so a failed
 *   reload keeps the old figures and their old "as of". The request is marked `ERRORS_SHOWN_IN_PLACE`;
 *   `failure` is the failed read classified by `classifyReadFailure` (QH54-05).
 * - The SPA does no arithmetic on the figures; it shows what E41 returned.
 */
@Injectable()
export class DashboardStore {
  private readonly reference = inject(ReferenceStore);

  readonly filters = signal<DashboardFilterValue>(DEFAULT_DASHBOARD_FILTERS);

  /** The reported-date range of the chosen period, or `null` until the business date is known. */
  readonly range = computed<PeriodRange | null>(() => {
    const today = this.reference.businessToday();
    return today === undefined ? null : periodRange(this.filters().period, today);
  });

  private readonly resource = httpResource<Dashboard>(() => {
    const range = this.range();
    if (range === null) return undefined;
    const filters = this.filters();
    const params: Record<string, string> = { periodFrom: range.from, periodTo: range.to };
    if (filters.market !== null) params['market'] = filters.market;
    if (filters.line !== null) params['line'] = filters.line;
    if (filters.adjusterId !== null) params['adjusterId'] = filters.adjusterId;
    return { url: apiPaths.dashboard, params, context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  private readonly loaded = computed<Dashboard | undefined>(() =>
    this.resource.status() === 'resolved' && this.resource.hasValue() ? this.resource.value() : undefined);

  /** The last dashboard that loaded, or `undefined` before the first. */
  readonly dashboard = linkedSignal<Dashboard | undefined, Dashboard | undefined>({
    source: this.loaded,
    computation: (next, previous) => next ?? previous?.value,
  });

  readonly asOf = computed<string | null>(() => this.dashboard()?.asOf ?? null);
  readonly isLoading = computed(() => this.resource.isLoading());
  /** True when the shown figures are not the answer to the current request (loading again, or failed). */
  readonly isStale = computed(() => this.dashboard() !== undefined && this.loaded() === undefined);
  /** True when any filter differs from the default (shows "Reset filters" as relevant). */
  readonly isFiltered = computed(() => {
    const f = this.filters();
    const d = DEFAULT_DASHBOARD_FILTERS;
    return f.market !== d.market || f.line !== d.line || f.adjusterId !== d.adjusterId || f.period !== d.period;
  });

  /** The failed read, classified (QH54-05), or `null`. */
  readonly failure = computed<ReadFailure | null>(() =>
    this.resource.status() === 'error' ? classifyReadFailure(this.resource.error()) : null);

  patch(change: Partial<DashboardFilterValue>): void {
    this.filters.update((current) => ({ ...current, ...change }));
  }

  reset(): void {
    this.filters.set(DEFAULT_DASHBOARD_FILTERS);
  }

  /** Reads the dashboard again (Refresh; "Check again"). */
  refresh(): void {
    this.resource.reload();
  }
}
