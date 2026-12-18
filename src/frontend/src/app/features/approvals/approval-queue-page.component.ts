import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatPaginator, MatPaginatorIntl, PageEvent } from '@angular/material/paginator';
import { RouterLink } from '@angular/router';
import { UtcDateTimePipe } from '../../core/format/date.pipes';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { ApprovalRow, ApprovalTrigger } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { AsOfComponent } from '../../shared/as-of/as-of.component';
import { MessagePaginatorIntl } from '../../shared/claim-table/message-paginator-intl';
import { MoneyComponent } from '../../shared/money/money.component';
import { RefusalAlertComponent, checkAgainAction } from '../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../shared/skeleton/skeleton.component';
import { ApprovalDecisionDialogData } from './approval-decision-dialog';
import { ApprovalQueueStore } from './approval-queue.store';
import { ApprovePaymentDialogComponent } from './approve-payment-dialog.component';
import { RejectPaymentDialogComponent } from './reject-payment-dialog.component';

/** Labels of the server's approval trigger codes (`ApprovalRowDto.trigger`), each with the threshold. */
const TRIGGER_KEYS: Readonly<Record<ApprovalTrigger, MessageKey>> = {
  PaymentAmount: 'approvals.trigger.PaymentAmount',
  ClaimTotal: 'approvals.trigger.ClaimTotal',
};

interface QueueRow {
  readonly row: ApprovalRow;
  readonly trigger: string;
  readonly label: string;
}

/**
 * S-11 Payments awaiting approval (design: Angular "Components" `ApprovalQueuePageComponent`; ui-spec S-11, F-09;
 * US-66, US-67; FR-139…FR-141). The Claims Manager's queue: one row per payment at or above the threshold for its
 * currency (on its own or with the claim's paid and committed total), oldest request first, from E42.
 *
 * - Every figure and the trigger are the server's; the trigger text names the threshold in force.
 * - "Approve" opens D-20 and "Reject…" opens D-21, each on that row's claim version (`If-Match`). After any
 *   decision (or a stale or unknown outcome) the queue is read again, so a decided payment leaves it.
 * - The claim number links to the claim's Payments section. The empty state is "No payments are awaiting
 *   approval."; a failed read shows `RefusalAlertComponent` with "Check again" and keeps the last rows.
 */
@Component({
  selector: 'app-approval-queue-page',
  standalone: true,
  imports: [
    AsOfComponent, MatButton, MatPaginator, MoneyComponent, RefusalAlertComponent, RouterLink, SkeletonComponent,
    UtcDateTimePipe,
  ],
  providers: [ApprovalQueueStore, { provide: MatPaginatorIntl, useClass: MessagePaginatorIntl }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-approvals">
      <header class="py-approvals__header">
        <h1 class="py-approvals__title" tabindex="-1">{{ m.t('approvals.title') }}</h1>
        @if (store.asOf(); as asOf) {
          <app-as-of [asOf]="asOf" (refresh)="store.refresh()" />
        }
      </header>
      <p class="py-approvals__intro">{{ m.t('approvals.intro') }}</p>

      @if (store.failure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="approvals.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      }

      @if (!store.hasLoaded() && store.isLoading()) {
        <app-skeleton />
      }

      @if (rows().length) {
        <div
          class="py-approvals__scroll"
          role="region"
          tabindex="0"
          [attr.aria-label]="m.t('approvals.caption')"
          [attr.aria-busy]="store.isLoading() ? 'true' : null"
        >
          <table class="py-approvals__table" [class.py-approvals__table--stale]="store.isStale()">
            <caption class="py-visually-hidden">{{ m.t('approvals.caption') }}</caption>
            <thead>
              <tr>
                <th scope="col">{{ m.t('approvals.column.claim') }}</th>
                <th scope="col">{{ m.t('approvals.column.payment') }}</th>
                <th scope="col">{{ m.t('approvals.column.market') }}</th>
                <th scope="col">{{ m.t('approvals.column.costType') }}</th>
                <th scope="col">{{ m.t('approvals.column.payee') }}</th>
                <th scope="col" class="py-num">{{ m.t('approvals.column.net') }}</th>
                <th scope="col">{{ m.t('approvals.column.trigger') }}</th>
                <th scope="col">{{ m.t('approvals.column.requestedBy') }}</th>
                <th scope="col">{{ m.t('approvals.column.requestedAt') }}</th>
                <th scope="col"><span class="py-visually-hidden">{{ m.t('approvals.column.actions') }}</span></th>
              </tr>
            </thead>
            <tbody>
              @for (item of rows(); track item.row.claimNumber + '/' + item.row.paymentNumber) {
                <tr class="py-approvals__row" [attr.data-claim]="item.row.claimNumber" [attr.data-payment]="item.row.paymentNumber">
                  <th scope="row">
                    <a [routerLink]="['/claims', item.row.claimNumber, 'payments']">{{ item.row.claimNumber }}</a>
                  </th>
                  <td>{{ m.t('approvals.paymentNumber', { number: item.row.paymentNumber }) }}</td>
                  <td>{{ item.row.market }}</td>
                  <td>{{ m.enumLabel('costType', item.row.costType) }}</td>
                  <td>{{ item.row.payeeName }}</td>
                  <td class="py-num"><app-money [money]="item.row.net" /></td>
                  <td>{{ item.trigger }}</td>
                  <td>{{ item.row.requestedBy.displayName }}</td>
                  <td class="py-date">{{ item.row.requestedAt | utcDateTime }}</td>
                  <td class="py-approvals__actions">
                    <button
                      mat-flat-button
                      type="button"
                      class="py-approvals__approve"
                      [attr.aria-label]="m.t('approvals.approve') + ' ' + item.label"
                      (click)="approve(item.row)"
                    >{{ m.t('approvals.approve') }}</button>
                    <button
                      mat-stroked-button
                      type="button"
                      class="py-approvals__reject"
                      [attr.aria-label]="m.t('approvals.reject') + ' ' + item.label"
                      (click)="reject(item.row)"
                    >{{ m.t('approvals.reject') }}</button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <mat-paginator
          [length]="store.totalCount()"
          [pageIndex]="store.page() - 1"
          [pageSize]="store.pageSize()"
          [hidePageSize]="true"
          (page)="changePage($event)"
        />
      } @else if (store.hasLoaded()) {
        <p class="py-approvals__empty">{{ m.t('approvals.empty') }}</p>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-approvals__header {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      justify-content: space-between;
      gap: 12px;
    }

    .py-approvals__scroll {
      overflow-x: auto;
    }

    .py-approvals__table {
      width: 100%;
      border-collapse: collapse;
    }

    .py-approvals__table th,
    .py-approvals__table td {
      padding: 8px 12px;
      text-align: start;
      vertical-align: middle;
    }

    .py-approvals__table--stale {
      opacity: 0.6;
    }

    .py-approvals__actions {
      display: flex;
      gap: 8px;
      white-space: nowrap;
    }

    .py-num {
      text-align: end;
      font-variant-numeric: tabular-nums;
    }

    .py-date {
      white-space: nowrap;
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class ApprovalQueuePageComponent {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(ApprovalQueueStore);
  private readonly reference = inject(ReferenceStore);
  private readonly dialog = inject(MatDialog);
  private readonly destroyRef = inject(DestroyRef);
  private readonly document = inject(DOCUMENT);

  protected readonly checkAgain = checkAgainAction(() => this.store.refresh());

  protected readonly rows = computed<readonly QueueRow[]>(() =>
    this.store.items().map((row) => ({
      row,
      trigger: this.m.t(TRIGGER_KEYS[row.trigger], { threshold: this.amount(row.threshold) }),
      label: this.m.t('approvals.rowLabel', { number: row.paymentNumber, claimNumber: row.claimNumber }),
    })));

  protected changePage(event: PageEvent): void {
    this.store.page.set(event.pageIndex + 1);
  }

  /** "Approve": D-20 on this row; the queue is read again after it closes. */
  protected approve(row: ApprovalRow): void {
    this.afterClose(ApprovePaymentDialogComponent.open(this.dialog, this.dataOf(row)).afterClosed());
  }

  /** "Reject…": D-21 on this row; the queue is read again after it closes. */
  protected reject(row: ApprovalRow): void {
    this.afterClose(RejectPaymentDialogComponent.open(this.dialog, this.dataOf(row)).afterClosed());
  }

  private afterClose(closed: ReturnType<ReturnType<typeof ApprovePaymentDialogComponent.open>['afterClosed']>): void {
    closed.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (result !== undefined) this.store.refresh();
      // The decided row has left the queue: focus returns to the page heading (design: "Focus after a dialog").
      this.document.querySelector<HTMLElement>('.py-approvals__title')?.focus();
    });
  }

  private dataOf(row: ApprovalRow): ApprovalDecisionDialogData {
    return {
      claimNumber: row.claimNumber,
      paymentNumber: row.paymentNumber,
      claimVersion: row.claimVersion,
      payeeName: row.payeeName,
      net: row.net,
      threshold: row.threshold,
      excess: null,
    };
  }

  private amount(money: ApprovalRow['net']): string {
    return this.reference.formatMoney(money) ?? '';
  }
}
