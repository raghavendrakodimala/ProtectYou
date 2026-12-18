import { Injectable, signal } from '@angular/core';

/** The caseload lists that have a shell tab (design: "Routes and guards"; ui-spec §2.3). MVP views; S2 adds `approvals` as a tab count (`TabCountKey`). */
export type CaseloadView = 'mine' | 'unassigned' | 'open' | 'closed';

/** A tab that has a count: a caseload view, or the Manager's Stretch 2 "Awaiting approval" tab. */
export type TabCountKey = CaseloadView | 'approvals';

/**
 * Tab counts (design: Angular "Signal state tree" `TabCountsStore` row, R5-3; code audit T9.06 G3,
 * R5-2; ui-spec §2.3 "counts come from the same load as the list"). No request of its own: each
 * caseload list publishes its `totalCount` with `set(view, n)` after a load with no filter applied
 * (T9.09 for `mine`, `unassigned`, `closed`; T9.10 for `open`). `ShellComponent` reads `counts`
 * and shows a count only for a tab whose list has loaded in this browser tab. `SessionStore` clears
 * the counts when the session ends, so the next person never sees them.
 */
@Injectable({ providedIn: 'root' })
export class TabCountsStore {
  private readonly current = signal<Partial<Record<TabCountKey, number>>>({});

  /** The last published count per view; a view never loaded in this tab has none. */
  readonly counts = this.current.asReadonly();

  /** Publishes the total of an unfiltered load of `view`. */
  set(view: TabCountKey, count: number): void {
    this.current.update((counts) => ({ ...counts, [view]: count }));
  }

  /** Forgets every count (sign-out). */
  clear(): void {
    this.current.set({});
  }
}
