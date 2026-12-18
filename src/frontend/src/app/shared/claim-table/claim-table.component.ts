import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { MatPaginator, MatPaginatorIntl, PageEvent } from '@angular/material/paginator';
import { MatProgressBar } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { formatCalendarDate } from '../../core/format/date.pipes';
import { MessageService } from '../../core/i18n/message.service';
import { ReferenceStore } from '../../core/reference/reference.store';
import {
  CaseloadRow, ClaimStatus, ClosedClaimRow, ClosureOutcome, Line, Money, NeedsAttentionFlag, OpenClaimRow, UserRef,
} from '../../core/models/api.models';
import { FlagChipsComponent } from '../chips/flag-chips.component';
import { StatusChipComponent } from '../chips/status-chip.component';
import { MoneyComponent } from '../money/money.component';
import { SkeletonComponent } from '../skeleton/skeleton.component';
import { MessagePaginatorIntl } from './message-paginator-intl';

/** A row of any claim list: E06/E07 (`CaseloadRow`), E08 (`OpenClaimRow`) or E10 (`ClosedClaimRow`). */
export type ClaimTableRow = CaseloadRow | OpenClaimRow | ClosedClaimRow;

/**
 * The columns a list can show (ui-spec S-03, S-04, S-05a, S-06), each backed by a field of the row
 * types above. The page passes the set and order for its view.
 */
export type ClaimTableColumn =
  | 'claimNumber' | 'claimant' | 'status' | 'market' | 'line' | 'assignee' | 'flags' | 'age' | 'followUp'
  | 'outstanding' | 'indemnityOutstanding' | 'expenseOutstanding' | 'outcome' | 'closed' | 'indemnityPaid'
  | 'expensePaid';

/** Paging as the API counts it: `page` is 1-based (E06–E10). */
export interface ClaimTablePage {
  readonly page: number;
  readonly pageSize: number;
}

/** Number of skeleton rows while a list loads (ui-spec S-03 "Loading": 8 skeleton rows). */
const SKELETON_ROWS = 8;

/** One row's cells, read from whichever row type the list returned. */
interface ClaimTableCells {
  readonly claimNumber: string;
  readonly claimantName: string;
  readonly status: ClaimStatus | null;
  readonly market: string;
  readonly line: Line;
  readonly flags: readonly NeedsAttentionFlag[];
  readonly assignee: UserRef | null | undefined;
  readonly ageDays: number | null;
  readonly followUpDate: string | null;
  readonly outcome: ClosureOutcome | null;
  /** The decline reason code of a Declined closure (E10), else `null`. */
  readonly declineReason: string | null;
  readonly closedDate: string | null;
  readonly money: Readonly<Partial<Record<ClaimTableColumn, Money>>>;
}

function cellsOf(row: ClaimTableRow): ClaimTableCells {
  const common = {
    claimNumber: row.claimNumber,
    claimantName: row.claimantName,
    market: row.market,
    line: row.line,
    flags: row.flags,
  };
  if ('outcome' in row) {
    return {
      ...common,
      status: 'Closed',
      assignee: undefined,
      ageDays: null,
      followUpDate: null,
      outcome: row.outcome,
      declineReason: row.outcome === 'Declined' ? row.declineReason : null,
      // `closedAt` is an ISO-8601 UTC instant: its first ten characters are the UTC calendar date,
      // shown as a calendar date (ui-spec §8.5 "closed date") without a `Date` object.
      closedDate: formatCalendarDate(row.closedAt.slice(0, 10)),
      money: { indemnityPaid: row.indemnityPaid, expensePaid: row.expensePaid },
    };
  }
  const shared = {
    ...common,
    status: row.status,
    ageDays: row.ageDays,
    followUpDate: row.followUpDate === null ? null : formatCalendarDate(row.followUpDate),
    outcome: null,
    declineReason: null,
    closedDate: null,
  };
  if ('assignee' in row) {
    return {
      ...shared,
      assignee: row.assignee,
      money: { indemnityOutstanding: row.indemnityOutstanding, expenseOutstanding: row.expenseOutstanding },
    };
  }
  return { ...shared, assignee: undefined, money: { outstanding: row.outstanding } };
}

/**
 * Claim list table (design: Angular "Components" `ClaimTableComponent`; ui-spec S-03…S-06, §9.2, §9.3,
 * §9.6; US-08, US-09, US-10).
 *
 * A native `<table mat-table>` with a visually hidden caption and `scope="col"` headers, inside a
 * labelled, focusable horizontal-scroll region with the claim-number column sticky. Rows are shown in
 * the server's business order (headers are not sortable). The claim number is the real link (keyboard
 * and screen-reader target); a click elsewhere on the row emits `openClaim` as a mouse convenience.
 * Amounts are right-aligned with tabular numerals (`MoneyComponent`); status and flags are chips with
 * text. While loading the table is `aria-busy`, an indeterminate progress bar shows, and skeleton rows
 * appear after 300 ms when there are no rows yet. Projected content is shown when the list is empty.
 */
@Component({
  selector: 'app-claim-table',
  standalone: true,
  imports: [
    MatTableModule, MatPaginator, MatProgressBar, RouterLink, FlagChipsComponent, StatusChipComponent,
    MoneyComponent, SkeletonComponent,
  ],
  providers: [{ provide: MatPaginatorIntl, useClass: MessagePaginatorIntl }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (loading()) {
      <mat-progress-bar mode="indeterminate" [attr.aria-label]="m.t('common.loading')" />
    }
    <div class="py-claim-table__scroll" role="region" tabindex="0" [attr.aria-label]="caption()">
      <table mat-table [dataSource]="cells()" [attr.aria-busy]="loading()" class="py-claim-table">
        <caption class="py-visually-hidden">{{ caption() }}</caption>

        <ng-container matColumnDef="claimNumber" sticky>
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.claimNumber') }}</th>
          <td mat-cell *matCellDef="let row">
            <a [routerLink]="['/claims', row.claimNumber]" [state]="linkState()" (click)="$event.stopPropagation()">{{ row.claimNumber }}</a>
          </td>
        </ng-container>

        <ng-container matColumnDef="claimant">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.claimant') }}</th>
          <td mat-cell *matCellDef="let row">{{ row.claimantName }}</td>
        </ng-container>

        <ng-container matColumnDef="status">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.status') }}</th>
          <td mat-cell *matCellDef="let row">
            @if (row.status) {
              <app-status-chip [status]="row.status" [outcome]="row.outcome" />
            }
          </td>
        </ng-container>

        <ng-container matColumnDef="market">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.market') }}</th>
          <td mat-cell *matCellDef="let row">{{ row.market }}</td>
        </ng-container>

        <ng-container matColumnDef="line">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.line') }}</th>
          <td mat-cell *matCellDef="let row">{{ lineLabel(row) }}</td>
        </ng-container>

        <ng-container matColumnDef="assignee">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.assignee') }}</th>
          <td mat-cell *matCellDef="let row">
            @if (row.assignee) {
              {{ row.assignee.displayName }}
            } @else {
              {{ m.t('common.claimTable.unassigned') }}
            }
          </td>
        </ng-container>

        <ng-container matColumnDef="flags">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.flags') }}</th>
          <td mat-cell *matCellDef="let row"><app-flag-chips [flags]="row.flags" /></td>
        </ng-container>

        <ng-container matColumnDef="age">
          <th mat-header-cell *matHeaderCellDef scope="col" class="py-num">{{ m.t('common.claimTable.age') }}</th>
          <td mat-cell *matCellDef="let row" class="py-num">{{ row.ageDays }}</td>
        </ng-container>

        <ng-container matColumnDef="followUp">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.followUp') }}</th>
          <td mat-cell *matCellDef="let row" class="py-date">
            @if (row.followUpDate) {
              {{ row.followUpDate }}
            } @else {
              <span aria-hidden="true">—</span><span class="py-visually-hidden">{{ m.t('common.notApplicable') }}</span>
            }
          </td>
        </ng-container>

        <ng-container matColumnDef="outcome">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.outcome') }}</th>
          <td mat-cell *matCellDef="let row">{{ outcomeLabel(row) }}</td>
        </ng-container>

        <ng-container matColumnDef="closed">
          <th mat-header-cell *matHeaderCellDef scope="col">{{ m.t('common.claimTable.closed') }}</th>
          <td mat-cell *matCellDef="let row" class="py-date">{{ row.closedDate }}</td>
        </ng-container>

        @for (column of moneyColumns; track column.id) {
          <ng-container [matColumnDef]="column.id">
            <th mat-header-cell *matHeaderCellDef scope="col" class="py-num">{{ m.t(column.header) }}</th>
            <td mat-cell *matCellDef="let row" class="py-num">
              <app-money [money]="row.money[column.id] ?? null" />
            </td>
          </ng-container>
        }

        <tr mat-header-row *matHeaderRowDef="columns()"></tr>
        <tr mat-row *matRowDef="let row; columns: columns()" class="py-claim-table__row" (click)="openClaim.emit(row.claimNumber)"></tr>
      </table>
    </div>
    @if (loading() && !cells().length) {
      <app-skeleton shape="rows" [rows]="skeletonRows" />
    }
    @if (!loading() && !cells().length) {
      <ng-content />
    }
    @if (totalCount() > 0) {
      <mat-paginator
        [length]="totalCount()"
        [pageIndex]="page() - 1"
        [pageSize]="pageSize()"
        [pageSizeOptions]="pageSizeOptions()"
        [hidePageSize]="!pageSizeOptions().length"
        (page)="onPage($event)"
      />
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-claim-table__scroll {
      overflow-x: auto;
    }

    .py-claim-table {
      width: 100%;
    }

    .py-claim-table__row {
      cursor: pointer;
    }

    .py-num {
      text-align: end;
      font-variant-numeric: tabular-nums;
    }

    .py-date {
      text-align: start;
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
    }
  `,
})
export class ClaimTableComponent {
  protected readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);

  readonly rows = input.required<readonly ClaimTableRow[]>();
  /** The columns to show, in order. */
  readonly columns = input.required<readonly ClaimTableColumn[]>();
  /** Already-translated caption, e.g. "My open claims, 6 claims, sorted flagged first then by follow-up date". */
  readonly caption = input.required<string>();
  readonly loading = input(false);
  /** Current page, 1-based. */
  readonly page = input(1);
  readonly pageSize = input.required<number>();
  readonly totalCount = input(0);
  /** Rows-per-page choices; none hides the selector. */
  readonly pageSizeOptions = input<readonly number[]>([]);
  /**
   * Router state carried by each claim-number link, mouse and keyboard alike (code audit T9.09 and
   * T9.11, B2): the list pages pass `{ returnTo }` for the claim page's back link (A-T9.11 G3).
   */
  readonly linkState = input<Record<string, unknown> | undefined>(undefined);

  /** A row other than its claim-number link was clicked (mouse convenience; the link is the real target). */
  readonly openClaim = output<string>();
  readonly pageChange = output<ClaimTablePage>();

  protected readonly skeletonRows = SKELETON_ROWS;

  protected readonly moneyColumns = [
    { id: 'outstanding', header: 'common.claimTable.outstanding' },
    { id: 'indemnityOutstanding', header: 'common.claimTable.indemnityOutstanding' },
    { id: 'expenseOutstanding', header: 'common.claimTable.expenseOutstanding' },
    { id: 'indemnityPaid', header: 'common.claimTable.indemnityPaid' },
    { id: 'expensePaid', header: 'common.claimTable.expensePaid' },
  ] as const;

  protected readonly cells = computed(() => this.rows().map(cellsOf));

  protected lineLabel(row: ClaimTableCells): string {
    return this.m.enumLabel('line', row.line);
  }

  /** "{Outcome}", or "{Outcome} ({decline reason label})" for Declined (ui-spec S-06; code audit T9.09 and T9.11, B3). */
  protected outcomeLabel(row: ClaimTableCells): string {
    if (row.outcome === null) return '';
    const outcome = this.m.enumLabel('closureOutcome', row.outcome);
    return row.declineReason === null
      ? outcome
      : this.m.t('common.claimTable.outcomeWithReason', {
        outcome, reason: this.reference.declineReasonLabel(row.declineReason),
      });
  }

  protected onPage(event: PageEvent): void {
    this.pageChange.emit({ page: event.pageIndex + 1, pageSize: event.pageSize });
  }
}
