import { DOCUMENT } from '@angular/common';
import { HttpContext, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, afterRenderEffect, computed, inject,
  signal,
} from '@angular/core';
import { MatAnchor, MatButton, MatIconButton } from '@angular/material/button';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { UtcDateTimePipe, formatUtcDateTime } from '../../../core/format/date.pipes';
import { MessageKey } from '../../../core/i18n/message-key';
import { MessageService } from '../../../core/i18n/message.service';
import { CostType, PaymentDetail, PaymentStateChange, PaymentSummary } from '../../../core/models/api.models';
import { PaymentStatusChipComponent } from '../../../shared/chips/payment-status-chip.component';
import { MoneyComponent } from '../../../shared/money/money.component';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { CancelPaymentDialogComponent } from '../dialogs/cancel-payment-dialog.component';
import { ClaimDialogResult, focusAfterDialogClose, isDialogNextStep } from '../dialogs/claim-command-dialog';
import { openNextStep } from '../dialogs/dialog-next-step';
import { ApprovalDecisionDialogData, ApprovalDecisionResult } from '../../approvals/approval-decision-dialog';
import { ApprovePaymentDialogComponent } from '../../approvals/approve-payment-dialog.component';
import { RejectPaymentDialogComponent } from '../../approvals/reject-payment-dialog.component';
import { FileNoteDialogComponent } from '../dialogs/file-note-dialog.component';
import { RequestPaymentDialogComponent } from '../dialogs/request-payment-dialog.component';
import { focusSectionItem, sectionFocusHint } from './section-focus';

/** The section header actions, in the action-bar order (ui-spec S-08 "Action bar", S-08c), and the cost type each requests. */
type RequestPaymentAction = 'RequestIndemnityPayment' | 'RequestExpensePayment';
const HEADER_ACTIONS: readonly RequestPaymentAction[] = ['RequestIndemnityPayment', 'RequestExpensePayment'];
const REQUESTED_COST_TYPE: Readonly<Record<RequestPaymentAction, CostType>> = {
  RequestIndemnityPayment: 'Indemnity',
  RequestExpensePayment: 'Expense',
};

/** Labels of the server's failure codes (`PaymentDetailDto.failureReason`); an unknown code is shown raw. */
const FAILURE_REASONS: Readonly<Record<string, MessageKey>> = {
  SimulatedRejection: 'claim.sections.payments.failureReason.SimulatedRejection',
};

interface PaymentRow {
  readonly payment: PaymentSummary;
  readonly costType: string;
  readonly payee: string;
  /** The sub-row parts: linked retry, failure reason, cancel reason (FR-68, AC-41.1). */
  readonly notes: readonly string[];
  /** The state history lines from E14, or `null` until E14 has answered. */
  readonly history: readonly StateLine[] | null;
  readonly canCancel: boolean;
  /** Stretch 2: the Claims Manager may decide a payment awaiting approval (`allowedActions` Approve, Reject). */
  readonly canApprove: boolean;
  readonly canReject: boolean;
  readonly canRetry: boolean;
  readonly retryUnavailableReason: string | null;
  readonly canRecordAsMadeInError: boolean;
}

interface StateLine {
  readonly text: string;
  readonly reason: string | null;
  /** The "Reference: {reference}" line split around the reference, which sits in a nowrap element. */
  readonly reference: ReferenceLine | null;
}

/** A line of text around one reference (T3.08 B-4; ui-spec S-08c "Reference", §9.6). */
interface ReferenceLine {
  readonly before: string;
  readonly reference: string;
  readonly after: string;
}

/** Stands in for the reference while its message is split (a control character, never in a message). */
const REFERENCE_MARK = '\u0001';

/**
 * S-08c Payments section (design: Angular "Components" `PaymentsSectionComponent`, "Signal state tree"
 * section resources; ui-spec S-08c, M-03; US-41, US-42, US-67; FR-68, AC-41.1, AC-41.2, AC-38.4; DQ-3).
 *
 * - Rows from the claim summary's payments (E11, fresh after every command), in the server's order;
 *   each row joins E14 (`PaymentDetailDto`, an `httpResource` enabled once the section is opened and
 *   read again after each versioned command) for its failure or cancel reason and its state history.
 * - Every figure is the server's (P4). `payeeMaskedLabel` and `retryUnavailableReason` are shown as the
 *   server sends them.
 * - Sub-row: "Retry of #n" / "Retried as #n", failure reason, cancel reason. The state history is an
 *   expandable region (M-03: rows grow from 0fr to 1fr with the `--py-duration-expand` token, which the
 *   global reduced-motion rule sets to 0 ms, so it is instant under reduced motion).
 * - Row menu (not for the Manager, AC-38.4): Cancel payment…, Retry… (disabled with the server's reason
 *   when `retryUnavailableReason` is set), Record as made in error…, each from the payment's
 *   `allowedActions`. Cancel payment… opens D-12 through `CancelPaymentDialogComponent.open` with this
 *   section's injector, which resolves the page's store (T9.17, T9.17a; code audit T9.12 item 2, R5-2);
 *   Record as made in error… opens D-17 pre-filled with the payment reference through
 *   `FileNoteDialogComponent.open` with the same injector (T9.18; FR-72, US-42); Retry… opens D-10 in retry
 *   mode (`RequestPaymentDialogComponent.open` with `retryOfPaymentNumber`, T9.16.2). Every Payments opener
 *   goes through `openWithFocus` (code audit T9.16 item 2 (10), T9.18b): the trigger is captured, the shared
 *   `focusAfterDialogClose` (trigger, then the row ⋮ for a row action, then the claim `h1`) is applied and
 *   passed as `onOpened`, and a next-step result goes to `openNextStep`, all ending with this section's
 *   `DestroyRef` ("Lifetime"); View history links to the History section. No row action is emitted (code
 *   audit T9.12 item 2). No edit, no delete (AC-41.2).
 * - Header buttons from the claim's allowed actions: "Request payment (Indemnity)" / "(Expense)" open D-10
 *   on that cost type (T9.16.2; focus back to the button, else the claim `h1`: no menu fallback); "Open transfer page" is a
 *   link to the transfer route, S-09 (T9.17).
 * - A failed E14 read shows `RefusalAlertComponent` (QH54-05) above the table; "Check again" re-reads E14.
 * - Focus from History (AC-15.3; design.md "History focus hint", AC-15.3 review R1-1): a `Payment` hint in
 *   the navigation state (ref = payment number) focuses that payment's main row (`py-payment-{n}`,
 *   `tabindex="-1"`) as soon as `ClaimStore.payments()` holds a value, whatever the E14 state (an E14
 *   failure keeps the hint and shows its alert), at most once. The row is not expanded. A failed E11 read
 *   drops the hint. The row shows the focused-row style (ui-spec §9.2).
 */
@Component({
  selector: 'app-payments-section',
  standalone: true,
  imports: [
    MoneyComponent, PaymentStatusChipComponent, RefusalAlertComponent, SkeletonComponent, MatAnchor, MatButton, MatIconButton,
    MatIconModule, MatMenu, MatMenuItem, MatMenuTrigger, RouterLink, UtcDateTimePipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-payments" aria-labelledby="py-payments-title">
      <div class="py-payments__head">
        <h2 id="py-payments-title">{{ m.t('claim.sections.payments.title') }}</h2>
        @if (!viewOnly()) {
          <div class="py-payments__actions">
            @for (a of headerActions(); track a) {
              <button mat-flat-button type="button" [class]="'py-action-' + a" (click)="requestPayment(a)">
                {{ m.enumLabel('claimAction', a) }}
              </button>
            }
            @if (canOpenTransferPage()) {
              <a mat-stroked-button class="py-action-OpenTransferPage" routerLink="../transfer">
                {{ m.t('claim.sections.payments.openTransferPage', { count: waitingCount() }) }}
              </a>
            }
          </div>
        }
      </div>
      @if (loadFailure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="claim.sections.payments.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      }
      @if (rows().length) {
        <div
          class="py-payments__scroll"
          role="region"
          tabindex="0"
          [attr.aria-label]="m.t('claim.sections.payments.caption')"
          [attr.aria-busy]="detailsLoading() ? 'true' : null"
        >
          @if (detailsLoading()) {
            <span class="py-visually-hidden">{{ m.t('claim.sections.payments.loading') }}</span>
          }
          <table class="py-payments__table">
            <caption class="py-visually-hidden">{{ m.t('claim.sections.payments.caption') }}</caption>
            <thead>
              <tr>
                <td class="py-payments__toggle-cell"></td>
                <th scope="col">
                  <span aria-hidden="true">{{ m.t('claim.sections.payments.numberShort') }}</span>
                  <span class="py-visually-hidden">{{ m.t('claim.sections.payments.number') }}</span>
                </th>
                <th scope="col">{{ m.t('claim.sections.payments.status') }}</th>
                <th scope="col">{{ m.t('claim.sections.payments.costType') }}</th>
                <th scope="col">{{ m.t('claim.sections.payments.payee') }}</th>
                <th scope="col" class="py-num">{{ m.t('claim.sections.payments.gross') }}</th>
                <th scope="col" class="py-num">{{ m.t('claim.sections.payments.excess') }}</th>
                <th scope="col" class="py-num">{{ m.t('claim.sections.payments.net') }}</th>
                <th scope="col">{{ m.t('claim.sections.payments.requested') }}</th>
                <th scope="col">{{ m.t('claim.sections.payments.confirmed') }}</th>
                <th scope="col">{{ m.t('claim.sections.payments.reference') }}</th>
                @if (!viewOnly()) {
                  <th scope="col"><span class="py-visually-hidden">{{ m.t('claim.sections.payments.actions') }}</span></th>
                }
              </tr>
            </thead>
            @for (row of rows(); track row.payment.paymentNumber) {
              <tbody
                class="py-payments__payment"
                [attr.data-payment-number]="row.payment.paymentNumber"
              >
                <tr class="py-payments__row" [id]="'py-payment-' + row.payment.paymentNumber" tabindex="-1">
                  <td class="py-payments__toggle-cell">
                    @if (row.history) {
                      <button
                        mat-icon-button
                        type="button"
                        class="py-payments__toggle"
                        [class.py-payments__toggle--open]="isExpanded(row.payment)"
                        [attr.aria-expanded]="isExpanded(row.payment)"
                        [attr.aria-controls]="'py-payment-history-' + row.payment.paymentNumber"
                        [attr.aria-label]="m.t('claim.sections.payments.stateHistory.toggle', { number: row.payment.paymentNumber })"
                        (click)="toggle(row.payment)"
                      >
                        <mat-icon aria-hidden="true">chevron_right</mat-icon>
                      </button>
                    }
                  </td>
                  <th scope="row" class="py-payments__number">{{ row.payment.paymentNumber }}</th>
                  <td>
                    <app-payment-status-chip [status]="row.payment.status" [awaitingApproval]="row.payment.awaitingApproval" />
                    @if (row.canApprove || row.canReject) {
                      <span class="py-payments__decision">
                        @if (row.canApprove) {
                          <button mat-flat-button type="button" class="py-payment-action-Approve" (click)="approve(row.payment, $event)">
                            {{ m.t('claim.sections.payments.approve') }}
                          </button>
                        }
                        @if (row.canReject) {
                          <button mat-stroked-button type="button" class="py-payment-action-Reject" (click)="reject(row.payment, $event)">
                            {{ m.t('claim.sections.payments.reject') }}
                          </button>
                        }
                      </span>
                    }
                  </td>
                  <td>{{ row.costType }}</td>
                  <td class="py-payments__payee">
                    <span>{{ row.payee }}</span>
                    @if (row.payment.payeeMaskedLabel; as masked) {
                      <span class="py-payments__masked"> {{ masked }}</span>
                    }
                  </td>
                  <td class="py-num"><app-money [money]="row.payment.gross" /></td>
                  <td class="py-num"><app-money [money]="row.payment.excessApplied" /></td>
                  <td class="py-num"><app-money [money]="row.payment.net" /></td>
                  <td class="py-date">{{ row.payment.requestedAt | utcDateTime }}</td>
                  <td class="py-date">
                    @if (row.payment.confirmedAt; as confirmedAt) {
                      {{ confirmedAt | utcDateTime }}
                    } @else {
                      <span aria-hidden="true">—</span>
                      <span class="py-visually-hidden">{{ m.t('common.notApplicable') }}</span>
                    }
                  </td>
                  <td>
                    @if (row.payment.reference; as reference) {
                      <span class="py-payments__reference">{{ reference }}</span>
                    } @else {
                      <span aria-hidden="true">—</span>
                      <span class="py-visually-hidden">{{ m.t('common.notApplicable') }}</span>
                    }
                  </td>
                  @if (!viewOnly()) {
                    <td #menuCell class="py-payments__menu-cell">
                      <button
                        mat-icon-button
                        type="button"
                        class="py-payments__menu"
                        [attr.aria-label]="m.t('claim.sections.payments.rowMenu', { number: row.payment.paymentNumber })"
                        [matMenuTriggerFor]="rowMenu"
                      >
                        <mat-icon aria-hidden="true">more_vert</mat-icon>
                      </button>
                      <mat-menu #rowMenu="matMenu">
                        @if (row.canCancel) {
                          <button mat-menu-item type="button" class="py-payment-action-Cancel" (click)="cancel(row.payment, menuCell)">
                            {{ m.t('claim.sections.payments.cancel') }}
                          </button>
                        }
                        @if (row.canRetry) {
                          <button mat-menu-item type="button" class="py-payment-action-Retry" (click)="retry(row.payment, menuCell)">
                            {{ m.t('claim.sections.payments.retry') }}
                          </button>
                        } @else if (row.retryUnavailableReason; as reason) {
                          <button
                            mat-menu-item
                            type="button"
                            class="py-payment-action-Retry py-payments__retry-unavailable"
                            disabled
                          >
                            <span class="py-payments__item-text">
                              <span>{{ m.t('claim.sections.payments.retry') }}</span>
                              <span class="py-payments__item-reason"> {{ reason }}</span>
                            </span>
                          </button>
                        }
                        @if (row.canRecordAsMadeInError) {
                          <button
                            mat-menu-item
                            type="button"
                            class="py-payment-action-RecordAsMadeInError"
                            (click)="recordAsMadeInError(row.payment, menuCell)"
                          >
                            {{ m.t('claim.sections.payments.recordAsMadeInError') }}
                          </button>
                        }
                        <a
                          mat-menu-item
                          class="py-payments__view-history"
                          routerLink="../history"
                        >
                          {{ m.t('claim.sections.payments.viewHistory') }}
                        </a>
                      </mat-menu>
                    </td>
                  }
                </tr>
                @if (row.notes.length) {
                  <tr class="py-payments__sub-row">
                    <td></td>
                    <td [attr.colspan]="columnCount() - 1">
                      <ul class="py-payments__notes">
                        @for (note of row.notes; track $index) {
                          <li>{{ note }}</li>
                        }
                      </ul>
                    </td>
                  </tr>
                }
                @if (row.history; as history) {
                  <tr class="py-payments__history-row">
                    <td class="py-payments__history-cell" [attr.colspan]="columnCount()">
                      <div
                        class="py-expand"
                        [class.py-expand--open]="isExpanded(row.payment)"
                        [id]="'py-payment-history-' + row.payment.paymentNumber"
                        [attr.inert]="isExpanded(row.payment) ? null : ''"
                      >
                        <div class="py-expand__inner">
                          <ol class="py-payments__history">
                            @for (line of history; track $index) {
                              <li>
                                <span>{{ line.text }}</span>
                                @if (line.reason) {
                                  <span class="py-payments__history-extra">
                                    {{ m.t('claim.sections.payments.stateHistory.reason', { reason: line.reason }) }}
                                  </span>
                                }
                                @if (line.reference; as ref) {
                                  <span class="py-payments__history-extra">
                                    {{ ref.before }}<span class="py-payments__reference">{{ ref.reference }}</span>{{ ref.after }}
                                  </span>
                                }
                              </li>
                            }
                          </ol>
                        </div>
                      </div>
                    </td>
                  </tr>
                }
              </tbody>
            }
          </table>
        </div>
      } @else if (summary()) {
        <p class="py-payments__empty">{{ m.t('claim.sections.payments.empty') }}</p>
      } @else {
        <app-skeleton shape="rows" [rows]="3" />
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-payments {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding-top: 16px;

      h2 {
        font: var(--mat-sys-title-small);
        margin: 0;
      }
    }

    .py-payments__head {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      justify-content: space-between;
    }

    .py-payments__actions {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
    }

    .py-payments__scroll {
      overflow-x: auto;
    }

    .py-payments__table {
      width: 100%;
      border-collapse: collapse;

      th,
      td {
        padding: 6px 8px;
        text-align: start;
        vertical-align: middle;
      }

      thead th {
        font: var(--mat-sys-label-large);
        color: var(--mat-sys-on-surface-variant);
        border-bottom: 1px solid var(--mat-sys-outline-variant);
      }

      .py-num {
        text-align: end;
        font-variant-numeric: tabular-nums;
        white-space: nowrap;
      }

      .py-date {
        white-space: nowrap;
      }
    }

    .py-payments__payment {
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    /* ui-spec §9.2 "Focused row": on :focus (not :focus-visible alone), gone when focus leaves. */
    .py-payments__row:focus {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: -2px;
      background: var(--py-row-highlight);
    }

    .py-payments__number {
      font-weight: 500;
    }

    .py-payments__payee {
      display: flex;
      flex-direction: column;
    }

    .py-payments__masked,
    .py-payments__item-reason,
    .py-payments__history-extra {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    /*
     * A payment reference is shown in full on one line, never truncated and never broken at its hyphens;
     * a table too wide for its card scrolls inside its labelled region (T3.08 B-4; ui-spec S-08c, §9.6).
     */
    .py-payments__reference {
      white-space: nowrap;
    }

    .py-payments__toggle-cell {
      width: 40px;
      padding: 0;
    }

    .py-payments__toggle mat-icon {
      transition: transform var(--py-duration-expand) var(--py-ease-standard);
    }

    .py-payments__toggle--open mat-icon {
      transform: rotate(90deg);
    }

    .py-payments__notes {
      display: flex;
      flex-wrap: wrap;
      margin: 0;
      padding: 0;
      list-style: none;
      font: var(--mat-sys-body-small);

      li + li::before {
        content: ' · ';
        white-space: pre;
      }
    }

    .py-payments__history-cell {
      padding: 0;
    }

    .py-expand {
      display: grid;
      grid-template-rows: 0fr;
      visibility: hidden;
      transition:
        grid-template-rows var(--py-duration-expand) var(--py-ease-standard),
        visibility 0s linear var(--py-duration-expand);
    }

    .py-expand--open {
      grid-template-rows: 1fr;
      visibility: visible;
      transition:
        grid-template-rows var(--py-duration-expand) var(--py-ease-standard),
        visibility 0s linear 0s;
    }

    .py-expand__inner {
      min-height: 0;
      overflow: hidden;
    }

    .py-payments__history {
      margin: 0;
      padding: 4px 8px 8px 56px;

      li {
        display: flex;
        flex-wrap: wrap;
        gap: 4px 12px;
      }
    }

    .py-payments__item-text {
      display: flex;
      flex-direction: column;
      white-space: normal;
    }

    .py-payments__empty {
      margin: 0;
    }
  `,
})
export class PaymentsSectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly document = inject(DOCUMENT);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The History focus hint (AC-15.3), read once from the current navigation; used at most once. */
  private readonly pendingFocus = signal(sectionFocusHint('Payment'));

  protected readonly summary = this.store.summary;
  protected readonly viewOnly = this.store.isViewOnly;

  /** E14 `GET /api/claims/{claimNumber}/payments`, once the section is opened. */
  readonly detailsResource = httpResource<PaymentDetail[]>(() => {
    const claimNumber = this.store.claimNumber();
    const opened = this.store.openedSections().has('payments');
    // Read once the claim is loaded, and again after each versioned command (a new version, ui-spec §10.2).
    const version = this.store.baseVersion();
    if (!claimNumber || !opened || version === null) return undefined;
    return { url: apiPaths.payments(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.detailsResource.status() === 'error' ? classifyReadFailure(this.detailsResource.error()) : null);
  protected readonly detailsLoading = computed(() => this.detailsResource.isLoading());
  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.detailsResource.reload());

  private readonly expanded = signal<ReadonlySet<number>>(new Set());

  protected readonly headerActions = computed(() => HEADER_ACTIONS.filter((a) => this.store.canDo(a)));
  protected readonly canOpenTransferPage = computed(() => this.store.canDo('OpenTransferPage'));
  protected readonly waitingCount = computed(() => this.store.waitingPayments().length);
  protected readonly columnCount = computed(() => (this.viewOnly() ? 11 : 12));

  private readonly details = computed(() => {
    const value = this.detailsResource.hasValue() ? this.detailsResource.value() : [];
    return new Map(value.map((d) => [d.payment.paymentNumber, d] as const));
  });

  protected readonly rows = computed<readonly PaymentRow[]>(() => {
    const details = this.details();
    return this.store.payments().map((payment) => this.toRow(payment, details.get(payment.paymentNumber)));
  });

  constructor() {
    this.store.openSection('payments');
    // R1-1: the rows come from `ClaimStore.payments()` (E11), so the hinted row is focused once the summary
    // has a value, whatever E14 is doing; only a failed E11 read drops the hint without focusing. A later
    // re-read never moves focus again. The row is not expanded.
    afterRenderEffect(() => {
      const hint = this.pendingFocus();
      if (hint === null) return;
      if (this.store.summary() !== undefined) {
        focusSectionItem(this.host.nativeElement, 'py-payment-' + hint.ref);
        this.pendingFocus.set(null);
      } else if (this.store.loadFailure() !== null) {
        this.pendingFocus.set(null);
      }
    });
  }

  protected isExpanded(payment: PaymentSummary): boolean {
    return this.expanded().has(payment.paymentNumber);
  }

  protected toggle(payment: PaymentSummary): void {
    this.expanded.update((open) => {
      const next = new Set(open);
      if (!next.delete(payment.paymentNumber)) next.add(payment.paymentNumber);
      return next;
    });
  }

  /** Row "Cancel payment…": D-12 through its helper, acting on this page's store (R5-2); row ⋮ fallback. */
  protected cancel(payment: PaymentSummary, menuCell: HTMLElement): void {
    this.openWithFocus(
      () => CancelPaymentDialogComponent.open(this.dialog, { injector: this.injector, paymentNumber: payment.paymentNumber }),
      menuCell,
    );
  }

  /**
   * Row "Approve" and "Reject…" (the Claims Manager, a payment awaiting approval; Stretch 2, F-09): D-20 and D-21
   * on this claim's version. The returned summary is applied like any command's (CP-7); a stale or unknown
   * outcome reads the claim again. Focus goes back to the button, else the claim `h1`.
   */
  protected approve(payment: PaymentSummary, event: Event): void {
    this.decide(payment, event, (data) => ApprovePaymentDialogComponent.open(this.dialog, data).afterClosed());
  }

  protected reject(payment: PaymentSummary, event: Event): void {
    this.decide(payment, event, (data) => RejectPaymentDialogComponent.open(this.dialog, data).afterClosed());
  }

  private decide(
    payment: PaymentSummary, event: Event, open: (data: ApprovalDecisionDialogData) => Observable<ApprovalDecisionResult>,
  ): void {
    const claim = this.store.summary();
    const claimVersion = this.store.baseVersion();
    if (!claim || claimVersion === null) return;
    const trigger = event.currentTarget instanceof HTMLElement ? event.currentTarget : null;
    open({
      claimNumber: claim.claimNumber,
      paymentNumber: payment.paymentNumber,
      claimVersion,
      payeeName: payment.payeeName,
      net: payment.net,
      threshold: null,
      excess: payment.excessApplied,
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (result?.kind === 'decided') this.store.applyCommandResult(result.summary);
      else if (result?.kind === 'stale') this.store.reload();
      afterNextRender({
        write: () => {
          if (trigger?.isConnected) trigger.focus();
          else this.document.querySelector<HTMLElement>('h1')?.focus();
        },
      }, { injector: this.injector });
    });
  }

  /**
   * Row "Record as made in error…" (a Confirmed payment): D-17 through its helper, pre-filled with
   * "payment {reference} recorded in error; finance to recover" (FR-72, AC-42.1; R5-2); row ⋮ fallback.
   */
  protected recordAsMadeInError(payment: PaymentSummary, menuCell: HTMLElement): void {
    this.openWithFocus(
      () => FileNoteDialogComponent.open(this.dialog, {
        injector: this.injector, madeInErrorReference: payment.reference ?? undefined,
      }),
      menuCell,
    );
  }

  /**
   * "Request payment (Indemnity)" / "(Expense)": D-10 on that cost type (T9.16.2; R5-2). The button stays
   * in the section header, not in a menu, so there is no fallback (the claim `h1` if it has gone).
   */
  protected requestPayment(action: RequestPaymentAction): void {
    this.openWithFocus(
      () => RequestPaymentDialogComponent.open(this.dialog, { injector: this.injector, costType: REQUESTED_COST_TYPE[action] }),
      null,
    );
  }

  /**
   * Row "Retry…" (a Failed payment with no linked retry): D-10 in retry mode, pre-filled from the payment
   * and linked to it (`retryOfPaymentNumber`; FR-65, AC-39.4; T9.16.2); row ⋮ fallback.
   */
  protected retry(payment: PaymentSummary, menuCell: HTMLElement): void {
    this.openWithFocus(
      () => RequestPaymentDialogComponent.open(this.dialog, { injector: this.injector, retryOfPaymentNumber: payment.paymentNumber }),
      menuCell,
    );
  }

  /**
   * The single opener wrapper of every Payments opener (design "Focus on chained dialogs", "Shared handler
   * for openers outside the header", "Lifetime"; code audit T9.16 item 2 (10), T9.18 item 1). The trigger
   * (`document.activeElement`) is captured before the dialog opens; `focusAfterDialogClose` is applied to
   * it and passed to `openNextStep` as `onOpened`, with the payment's row menu button as the fallback for a
   * row action (design "Menu fallback": the menu item has gone with the menu) and none for a header button.
   * The next-step dispatch ends with this section's `DestroyRef`.
   */
  private openWithFocus(open: () => MatDialogRef<unknown, ClaimDialogResult>, menuCell: HTMLElement | null): void {
    const trigger = this.document.activeElement;
    const fallback = (): HTMLElement | null => menuCell?.querySelector('button') ?? null;
    const onOpened = (ref: MatDialogRef<unknown, ClaimDialogResult>) =>
      focusAfterDialogClose(ref, trigger, this.injector, fallback);
    const ref = open();
    onOpened(ref);
    ref.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (isDialogNextStep(result)) openNextStep(this.dialog, this.injector, result, onOpened);
    });
  }

  private toRow(payment: PaymentSummary, detail: PaymentDetail | undefined): PaymentRow {
    const costType = this.m.enumLabel('costType', payment.costType);
    const notes: string[] = [];
    if (payment.retryOfPaymentNumber !== null) {
      notes.push(this.m.t('claim.sections.payments.retryOf', { number: payment.retryOfPaymentNumber }));
    }
    if (detail?.failureReason) {
      const key = Object.hasOwn(FAILURE_REASONS, detail.failureReason) ? FAILURE_REASONS[detail.failureReason] : null;
      notes.push(key ? this.m.t(key) : detail.failureReason);
    }
    if (payment.retriedByPaymentNumber !== null) {
      notes.push(this.m.t('claim.sections.payments.retriedAs', { number: payment.retriedByPaymentNumber }));
    }
    const rejection = detail?.history.find((change) => change.to === 'Rejected');
    if (rejection) {
      notes.push(this.m.t('claim.sections.payments.rejectedNote', {
        dateTime: formatUtcDateTime(rejection.occurredAt, this.m.t('format.utc')), reason: rejection.reason ?? '',
      }));
    }
    if (detail?.cancelReason) {
      notes.push(this.m.t('claim.sections.payments.cancelReason', { reason: detail.cancelReason }));
    }
    const actions = new Set(payment.allowedActions);
    return {
      payment,
      costType: payment.expenseLabel
        ? this.m.t('claim.sections.payments.costTypeWithLabel', {
          costType, expenseLabel: this.m.enumLabel('expenseLabel', payment.expenseLabel),
        })
        : costType,
      payee: this.m.t('claim.sections.payments.payeeWithType', {
        name: payment.payeeName, payeeType: this.m.enumLabel('payeeType', payment.payeeType),
      }),
      notes,
      history: detail ? detail.history.map((change) => this.stateLine(change)) : null,
      canCancel: actions.has('Cancel'),
      canApprove: actions.has('Approve'),
      canReject: actions.has('Reject'),
      canRetry: actions.has('Retry'),
      retryUnavailableReason: actions.has('Retry') ? null : payment.retryUnavailableReason,
      canRecordAsMadeInError: actions.has('RecordAsMadeInError'),
    };
  }

  /** "Reference: {reference}" with the words from the message and the reference in its own element. */
  private referenceLine(reference: string): ReferenceLine {
    const text = this.m.t('claim.sections.payments.stateHistory.reference', { reference: REFERENCE_MARK });
    const at = text.indexOf(REFERENCE_MARK);
    return at < 0
      ? { before: text, reference, after: '' }
      : { before: text.slice(0, at), reference, after: text.slice(at + REFERENCE_MARK.length) };
  }

  private stateLine(change: PaymentStateChange): StateLine {
    const to = this.m.enumLabel('paymentStatus', change.to);
    const actor = change.actor.displayName;
    const dateTime = formatUtcDateTime(change.occurredAt, this.m.t('format.utc'));
    return {
      text: change.from === null
        ? this.m.t('claim.sections.payments.stateHistory.created', { to, actor, dateTime })
        : this.m.t('claim.sections.payments.stateHistory.change', {
          from: this.m.enumLabel('paymentStatus', change.from), to, actor, dateTime,
        }),
      reason: change.reason,
      reference: change.reference === null ? null : this.referenceLine(change.reference),
    };
  }
}
