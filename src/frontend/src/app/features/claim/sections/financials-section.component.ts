import { DOCUMENT } from '@angular/common';
import { HttpContext, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterRenderEffect, computed,
  inject, signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { UtcDateTimePipe } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { Money, ReserveMovement } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { MoneyTableComponent } from '../../../shared/money-table/money-table.component';
import { MoneyComponent } from '../../../shared/money/money.component';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult, focusAfterDialogClose, isDialogNextStep } from '../dialogs/claim-command-dialog';
import { openNextStep } from '../dialogs/dialog-next-step';
import { SetReserveDialogComponent } from '../dialogs/set-reserve-dialog.component';
import { focusSectionItem, sectionFocusHint } from './section-focus';

/**
 * S-08b Financials section (design: Angular "Components" `FinancialsSectionComponent`, "Signal state tree"
 * section resources; ui-spec S-08b; US-32, US-33; FR-49, FR-52, FR-53; AC-32.1, AC-32.2, AC-30.3).
 *
 * - Balances from the page's `ClaimStore` (E11): the shared money table, policy excess and remaining
 *   excess (with "⚠ not yet deducted" while the server sends `excessNotYetDeducted`, H51), waiting
 *   amounts per cost type and the reserve floor per cost type. Every figure is the server's (P4); the
 *   only thing counted here is the number of waiting payments per cost type.
 * - Reserve movements from E13, an `httpResource` enabled once the section is opened and read again
 *   after each versioned command (a new `baseVersion`, ui-spec §10.2). Shown in the server's order
 *   (newest first), never editable. The change is signed (`formatSignedMoney`, §8.4 "Change").
 * - A failed E13 read shows `RefusalAlertComponent` (`classifyReadFailure`, QH54-05); "Check again"
 *   re-reads E13 when the failure allows it. The SPA never retries by itself.
 * - "Set reserve" (both buttons) is shown when the server allows it and opens D-09 on Indemnity through
 *   `SetReserveDialogComponent.open` with this section's injector (T9.16.1; code audit T9.12 item 2, R5-2).
 *   Focus after the dialog follows the header's rule (code audit T9.14a item 10): the trigger is captured
 *   when D-09 opens, a next-step result goes to `openNextStep` with the same focus-only handler as
 *   `onOpened`, and only the close that ends the chain moves focus, to the trigger if it is still there
 *   and focusable, else to the claim `h1`.
 * - Focus from History (AC-15.2, AC-15.3; design.md "History focus hint"): a `ReserveMovement` hint in the
 *   navigation state focuses that movement row (`py-movement-{id}`, `tabindex="-1"`) once E13 has a value,
 *   at most once; a failed E13 read drops the hint. The row shows the focused-row style (ui-spec §9.2).
 */
@Component({
  selector: 'app-financials-section',
  standalone: true,
  imports: [MoneyComponent, MoneyTableComponent, MatButton, MatIconModule, RefusalAlertComponent, SkeletonComponent, UtcDateTimePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (summary(); as s) {
      <div class="py-financials">
        <section class="py-financials__block" aria-labelledby="py-financials-balances">
          <div class="py-financials__head">
            <h2 id="py-financials-balances">{{ m.t('claim.sections.financials.balancesTitle', { currency: s.policy.currency }) }}</h2>
            @if (canSetReserve()) {
              <button mat-flat-button type="button" class="py-action-SetReserve" (click)="openSetReserve()">
                {{ m.enumLabel('claimAction', 'SetReserve') }}
              </button>
            }
          </div>
          <app-money-table [financials]="s.financials" [currency]="s.policy.currency" />
          <ul class="py-financials__facts">
            <li class="py-financials__excess">{{ m.t('claim.sections.financials.policyExcess', { amount: money(s.policy.excess) }) }}</li>
            <li class="py-financials__remaining">
              {{ m.t('claim.sections.financials.remainingExcess', { amount: money(s.policy.remainingExcess) }) }}
              @if (s.excessNotYetDeducted !== null) {
                <span class="py-financials__not-deducted">
                  <mat-icon aria-hidden="true">warning</mat-icon>
                  {{ m.t('claim.sections.financials.notYetDeducted') }}
                </span>
              }
            </li>
            <li class="py-financials__waiting">{{ m.t('claim.sections.financials.waiting', waitingParams()) }}</li>
          </ul>
          <p class="py-financials__floor">
            {{ m.t('claim.sections.financials.floor', {
              indemnity: money(s.financials.indemnity.floor),
              expense: money(s.financials.expense.floor),
            }) }}
          </p>
        </section>
        <section class="py-financials__block" aria-labelledby="py-financials-movements">
          <h2 id="py-financials-movements">{{ m.t('claim.sections.financials.movementsTitle') }}</h2>
          @if (movements(); as rows) {
            @if (rows.length) {
              <div class="py-financials__scroll" role="region" tabindex="0" [attr.aria-label]="m.t('claim.sections.financials.caption')">
                <table class="py-financials__table">
                  <caption class="py-visually-hidden">{{ m.t('claim.sections.financials.caption') }}</caption>
                  <thead>
                    <tr>
                      <th scope="col">{{ m.t('claim.sections.financials.when') }}</th>
                      <th scope="col">{{ m.t('claim.sections.financials.costType') }}</th>
                      <th scope="col">{{ m.t('claim.sections.financials.movement') }}</th>
                      <th scope="col" class="py-num">{{ m.t('claim.sections.financials.change') }}</th>
                      <th scope="col" class="py-num">{{ m.t('claim.sections.financials.resultingTotal') }}</th>
                      <th scope="col">{{ m.t('claim.sections.financials.reason') }}</th>
                      <th scope="col">{{ m.t('claim.sections.financials.by') }}</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (row of rows; track row.id) {
                      <tr class="py-financials__row" [id]="'py-movement-' + row.id" tabindex="-1">
                        <td class="py-date">{{ row.occurredAt | utcDateTime }}</td>
                        <td>{{ m.enumLabel('costType', row.costType) }}</td>
                        <td>{{ m.enumLabel('reserveMovementKind', row.kind) }}</td>
                        <td class="py-num py-financials__change">{{ signed(row.delta) }}</td>
                        <td class="py-num"><app-money [money]="row.resultingTotal" /></td>
                        <td class="py-financials__reason">
                          @if (row.reason) {
                            {{ row.reason }}
                          } @else {
                            <span aria-hidden="true">—</span>
                            <span class="py-visually-hidden">{{ m.t('common.notApplicable') }}</span>
                          }
                        </td>
                        <td>{{ row.actor.displayName }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            } @else {
              <p class="py-financials__empty">{{ m.t('claim.sections.financials.empty') }}</p>
              @if (canSetReserve()) {
                <button mat-stroked-button type="button" class="py-action-SetReserve" (click)="openSetReserve()">
                  {{ m.enumLabel('claimAction', 'SetReserve') }}
                </button>
              }
            }
          } @else if (loadFailure(); as failure) {
            <app-refusal-alert
              [refusal]="failure.refusal"
              fallback="claim.sections.financials.loadFailed"
              [action]="failure.canCheckAgain ? checkAgain : null"
              [showReference]="true"
            />
          } @else {
            <div class="py-financials__loading" aria-busy="true">
              <span class="py-visually-hidden">{{ m.t('claim.sections.financials.loading') }}</span>
              <app-skeleton shape="rows" [rows]="3" />
            </div>
          }
        </section>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-financials {
      display: flex;
      flex-direction: column;
      gap: 16px;
      padding-top: 16px;
    }

    .py-financials__block {
      padding: 12px 16px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;

      h2 {
        font: var(--mat-sys-title-small);
        margin: 0 0 8px;
      }
    }

    .py-financials__head {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      justify-content: space-between;
    }

    .py-financials__facts {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 0;
      margin: 12px 0 4px;
      padding: 0;
      list-style: none;

      li + li::before {
        content: ' · ';
        white-space: pre;
      }
    }

    .py-financials__not-deducted {
      display: inline-flex;
      align-items: center;
      gap: 2px;
      color: var(--py-warning);

      mat-icon {
        width: 18px;
        height: 18px;
        font-size: 18px;
      }
    }

    .py-financials__floor {
      margin: 4px 0 0;
    }

    .py-financials__scroll {
      overflow-x: auto;
    }

    .py-financials__table {
      width: 100%;
      border-collapse: collapse;

      th,
      td {
        padding: 6px 8px;
        text-align: start;
        border-bottom: 1px solid var(--mat-sys-outline-variant);
      }

      th {
        font: var(--mat-sys-label-large);
        color: var(--mat-sys-on-surface-variant);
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

    /* ui-spec §9.2 "Focused row": on :focus (not :focus-visible alone), gone when focus leaves. */
    .py-financials__row:focus {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: -2px;
      background: var(--py-row-highlight);
    }

    .py-financials__empty {
      margin: 0 0 8px;
    }
  `,
})
export class FinancialsSectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  private readonly reference = inject(ReferenceStore);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly document = inject(DOCUMENT);
  /** The History focus hint (AC-15.3), read once from the current navigation; used at most once. */
  private readonly pendingFocus = signal(sectionFocusHint('ReserveMovement'));

  protected readonly summary = this.store.summary;

  /** E13 `GET /api/claims/{claimNumber}/reserve-movements`, once the section is opened. */
  readonly movementsResource = httpResource<ReserveMovement[]>(() => {
    const claimNumber = this.store.claimNumber();
    const opened = this.store.openedSections().has('financials');
    // Read once the claim is loaded, and again after each versioned command (a new version, ui-spec §10.2).
    const version = this.store.baseVersion();
    if (!claimNumber || !opened || version === null) return undefined;
    return { url: apiPaths.reserveMovements(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  protected readonly movements = computed<readonly ReserveMovement[] | undefined>(() =>
    this.movementsResource.hasValue() ? this.movementsResource.value() : undefined);

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.movementsResource.status() === 'error' ? classifyReadFailure(this.movementsResource.error()) : null);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.movementsResource.reload());

  protected readonly canSetReserve = computed(() => !this.store.isViewOnly() && this.store.canDo('SetReserve'));

  protected readonly waitingParams = computed(() => {
    const financials = this.summary()?.financials;
    const waiting = this.store.waitingPayments();
    return {
      indemnity: financials ? this.money(financials.indemnity.waiting) : '',
      indemnityCount: waiting.filter((p) => p.costType === 'Indemnity').length,
      expense: financials ? this.money(financials.expense.waiting) : '',
      expenseCount: waiting.filter((p) => p.costType === 'Expense').length,
    };
  });

  constructor() {
    this.store.openSection('financials');
    // Once E13 has a value, focus the hinted movement row (if it is there) and drop the hint; a failed
    // read drops it too. A later re-read never moves focus again.
    afterRenderEffect(() => {
      const hint = this.pendingFocus();
      if (hint === null) return;
      if (this.movementsResource.hasValue()) {
        focusSectionItem(this.host.nativeElement, 'py-movement-' + hint.ref);
        this.pendingFocus.set(null);
      } else if (this.movementsResource.status() === 'error') {
        this.pendingFocus.set(null);
      }
    });
  }

  /**
   * "Set reserve": D-09 on Indemnity (ui-spec F-03). The trigger is captured before the dialog opens and
   * every dialog of a possible chain (D-09 refused `NOT_ASSIGNEE` → D-08) gets the same focus handler.
   */
  protected openSetReserve(): void {
    const trigger = this.document.activeElement;
    const onOpened = (ref: MatDialogRef<unknown, ClaimDialogResult>) => focusAfterDialogClose(ref, trigger, this.injector);
    const ref = SetReserveDialogComponent.open(this.dialog, { injector: this.injector, costType: 'Indemnity' });
    onOpened(ref);
    ref.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (isDialogNextStep(result)) openNextStep(this.dialog, this.injector, result, onOpened);
    });
  }

  /** An amount in the claim's format; empty until E03 has supplied the minor units. */
  protected money(value: Money): string {
    return this.reference.formatMoney(value) ?? '';
  }

  /** A reserve change with its sign, `+GBP 500.00` / `−GBP 500.00` (ui-spec §8.4 "Change"). */
  protected signed(value: Money): string {
    return this.reference.formatSignedMoney(value) ?? '';
  }
}
