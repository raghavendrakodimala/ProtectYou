import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { Params, RouterLink } from '@angular/router';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimStatus } from '../../core/models/api.models';

/** The statuses of an open claim, in workflow order (S-05a status filter and count strip; AC-53.4: no `Closed`). */
export const OPEN_STATUSES: readonly ClaimStatus[] = ['Lodged', 'InAssessment', 'AwaitingInformation', 'Approved'];

/** One count of the strip and the list query it applies. */
interface CountLink {
  readonly id: string;
  readonly text: string;
  readonly queryParams: Params;
}

/**
 * Count strip of S-05a (design: Angular "Components" `CountStripComponent`; ui-spec S-05a "Count strip";
 * US-55, FR-105, FR-106, AC-55.1).
 *
 * Presentational: shows the E09 counts by status ("Open 10 · Lodged 3 · In assessment 3 · …") and, after
 * a divider, "Unassigned Lodged: N", away from every money figure. Each count is a link that applies its
 * status filter to the list (the URL query, rewritten in place with `replaceUrl`, back to page 1): "Open"
 * clears the status filter, "Unassigned Lodged" filters `Lodged` with no assignee (every claim past
 * `Lodged` has one, FR-40; H55 G4). A status missing from `countsByStatus` shows 0. "Open" is the server's `openCount` (T9.10a), not a sum
 * made here.
 */
@Component({
  selector: 'app-count-strip',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="py-count-strip">
      <ul class="py-count-strip__list">
        @for (count of statusLinks(); track count.id; let last = $last) {
          <li>
            <a [routerLink]="[]" [queryParams]="count.queryParams" queryParamsHandling="merge" [replaceUrl]="true">{{ count.text }}</a>
            @if (!last) {
              <span class="py-count-strip__separator" aria-hidden="true"> · </span>
            }
          </li>
        }
      </ul>
      <span class="py-count-strip__divider" aria-hidden="true"></span>
      <a
        class="py-count-strip__unassigned"
        [routerLink]="[]"
        [queryParams]="unassignedQuery"
        queryParamsHandling="merge"
        [replaceUrl]="true"
      >{{ m.t('caseload.open.counts.unassignedLodged', { count: unassignedLodged() }) }}</a>
    </div>
  `,
  styles: `
    .py-count-strip {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 4px 16px;
      font: var(--mat-sys-body-medium);
      font-variant-numeric: tabular-nums;
    }

    .py-count-strip__list {
      display: flex;
      flex-wrap: wrap;
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .py-count-strip__list li {
      white-space: nowrap;
    }

    .py-count-strip__divider {
      align-self: stretch;
      min-height: 1.25em;
      border-inline-start: 1px solid var(--mat-sys-outline-variant);
    }
  `,
})
export class CountStripComponent {
  protected readonly m = inject(MessageService);

  /** E09 `countsByStatus`: open claims per status name. */
  readonly countsByStatus = input.required<Readonly<Record<string, number>>>();
  /** E09 `unassignedLodged`. */
  readonly unassignedLodged = input.required<number>();
  /** E09 `openCount`: open claims in the filtered set, shown as sent (never a sum made here, HLD-6.7). */
  readonly openCount = input.required<number>();

  protected readonly unassignedQuery: Params = { status: 'Lodged', assigneeId: null, page: null };

  private readonly countOf = (status: ClaimStatus): number => this.countsByStatus()[status] ?? 0;

  protected readonly statusLinks = computed<readonly CountLink[]>(() => {
    return [
      { id: 'open', text: this.m.t('caseload.open.counts.open', { count: this.openCount() }), queryParams: { status: null, page: null } },
      ...OPEN_STATUSES.map((status) => ({
        id: status,
        text: this.m.t('caseload.open.counts.item', { label: this.m.enumLabel('claimStatus', status), count: this.countOf(status) }),
        queryParams: { status, page: null },
      })),
    ];
  });
}
