import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, input, signal,
  viewChild, viewChildren,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatAnchor } from '@angular/material/button';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { MessageService } from '../../../core/i18n/message.service';
import { PaymentSummary } from '../../../core/models/api.models';
import { AsOfComponent } from '../../../shared/as-of/as-of.component';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { CancelPaymentDialogComponent } from '../dialogs/cancel-payment-dialog.component';
import { ClaimDialogResult, focusIfPossible, isDialogNextStep } from '../dialogs/claim-command-dialog';
import { openNextStep } from '../dialogs/dialog-next-step';
import { SendPaymentDialogComponent } from '../dialogs/send-payment-dialog.component';
import { RequestPaymentDialogComponent } from '../dialogs/request-payment-dialog.component';
import { SimulateRejectionDialogComponent } from '../dialogs/simulate-rejection-dialog.component';
import { TransferCardAction, TransferCardComponent } from './transfer-card.component';

/**
 * S-09 Simulated transfer page (design: Angular "Components" `TransferPageComponent`, smart; "Signal state
 * tree" Transfer node: its own `ClaimStore` instance; "Routes and guards" `/claims/:claimNumber/transfer`;
 * ui-spec S-09; US-37, US-38, US-39, US-40, US-63; FR-63…FR-67; AC-38.x…AC-40.x).
 *
 * - Provides its own `ClaimStore` and loads E11 on entry; S-09 has no endpoint of its own. The cards are
 *   the waiting payments (`ClaimStore.waitingPayments`), plus every payment a step was taken on during
 *   this visit, so a sent card turns into its confirmed summary and a rejected one shows Failed.
 * - Each step opens its dialog through the dialog's `open` helper (D-11 Send, D-12 Cancel, D-13 Simulate
 *   bank rejection), passing this page's injector, which resolves this page's store (R5-2; T9.17a). The
 *   dialog posts the command (E34, E36, E35) and applies the returned claim to the store; a dialog closed
 *   with the outcome unknown reads E11 again itself (the dialog base). The card stays after any close, so
 *   a payment sent while the outcome was unknown keeps its card. A next-step result goes to `openNextStep`.
 * - Focus after a dialog (ui-spec §5; the header's rule, code audit T9.14a item 10, T9.15b): to the step's
 *   button if it is still there, else to that card's title (the button goes after a success), else to
 *   the page `h1`; nothing while a next dialog of a chain opens.
 * - SIMULATED banner; "Loaded {time} UTC" with refresh; back link to the claim's Payments section.
 * - Closed claim: "This claim is closed. Reopen it first." (FR-69). Not the assignee: the payments
 *   read-only with "Only {assignee} can send payments on this claim." (the Manager never reaches the
 *   route: `roleGuard('Adjuster')`). None waiting: "No payments are waiting to be sent." and the back link.
 * - A failed read: the server's `detail` (or `transfer.loadFailed`) with "Check again" when allowed.
 */
@Component({
  selector: 'app-transfer-page',
  standalone: true,
  imports: [
    AsOfComponent, MatAnchor, MatIconModule, RefusalAlertComponent, RouterLink, SkeletonComponent, TransferCardComponent,
  ],
  providers: [ClaimStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="py-transfer">
      <a mat-button class="py-transfer__back" [routerLink]="paymentsLink()">
        <mat-icon aria-hidden="true">chevron_left</mat-icon>
        {{ backLabel() }}
      </a>
      <div class="py-transfer__head">
        <h1 #heading class="py-transfer__title" tabindex="-1">{{ m.t('transfer.title', { claimNumber: claimNumber() }) }}</h1>
        @if (store.loadedAt(); as loadedAt) {
          <app-as-of [asOf]="loadedAt" textKey="common.asOf.loaded" (refresh)="store.reload()" />
        }
      </div>
      <div class="py-transfer__banner" role="note">
        <mat-icon aria-hidden="true">info</mat-icon>
        <p>{{ m.t('transfer.banner') }}</p>
      </div>
      @if (store.summary(); as summary) {
        @if (store.isClosed()) {
          <p class="py-transfer__closed">{{ m.t('transfer.closed') }}</p>
        } @else {
          @if (notAssigneeText(); as notAssignee) {
            <p class="py-transfer__not-assignee">{{ notAssignee }}</p>
          }
          @if (cards().length) {
            <div class="py-transfer__cards">
              @for (payment of cards(); track payment.paymentNumber) {
                <app-transfer-card
                  [payment]="payment"
                  [readOnly]="readOnly()"
                  (action)="openStep($event, payment)"
                />
              }
            </div>
          } @else {
            <div class="py-transfer__empty">
              <p>{{ m.t('transfer.empty') }}</p>
              <a mat-button class="py-transfer__empty-back" [routerLink]="paymentsLink()">{{ backLabel() }}</a>
            </div>
          }
        }
      } @else if (store.loadFailure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="transfer.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      } @else {
        <div class="py-transfer__loading" aria-busy="true">
          <span class="py-visually-hidden">{{ m.t('transfer.loading') }}</span>
          <app-skeleton shape="block" />
        </div>
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-transfer {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding: 16px 24px;

      p {
        margin: 0;
      }
    }

    .py-transfer__back {
      align-self: flex-start;
    }

    .py-transfer__head {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      justify-content: space-between;
    }

    .py-transfer__title {
      font: var(--mat-sys-headline-small);
      margin: 0;
    }

    .py-transfer__banner {
      display: flex;
      gap: 8px;
      align-items: flex-start;
      padding: 12px;
      border: 1px solid var(--mat-sys-outline);
      border-radius: 8px;
      background: var(--mat-sys-secondary-container);
      color: var(--mat-sys-on-secondary-container);
    }

    .py-transfer__cards {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(100%, 360px), 1fr));
      gap: 16px;
    }

    .py-transfer__empty {
      display: flex;
      flex-direction: column;
      gap: 8px;
      align-items: flex-start;
    }
  `,
})
export class TransferPageComponent {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(ClaimStore);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  /** The routed claim number (`withComponentInputBinding`). */
  readonly claimNumber = input.required<string>();

  /** Payments a step was taken on during this visit: their cards stay to show the result (S-09). */
  private readonly handled = signal<ReadonlySet<number>>(new Set());

  private readonly cardComponents = viewChildren(TransferCardComponent);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private readonly document = inject(DOCUMENT);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.store.reload());

  protected readonly paymentsLink = computed(() => ['/claims', this.claimNumber(), 'payments']);
  protected readonly backLabel = computed(() => this.m.t('transfer.back', { claimNumber: this.claimNumber() }));

  /** The waiting payments and the ones handled here, in the server's order. */
  protected readonly cards = computed<readonly PaymentSummary[]>(() => {
    const handled = this.handled();
    return this.store.payments().filter((p) => p.status === 'Requested' || handled.has(p.paymentNumber));
  });

  /** Only the assignee works this page; the server's allowed actions say who that is (FR-63). */
  protected readonly readOnly = computed(() => !this.store.canDo('OpenTransferPage'));

  protected readonly notAssigneeText = computed<string | null>(() => {
    const assignee = this.store.summary()?.assignee;
    return this.readOnly() && assignee ? this.m.t('transfer.notAssignee', { assignee: assignee.displayName }) : null;
  });

  constructor() {
    effect(() => this.store.claimNumber.set(this.claimNumber()));
  }

  /**
   * Opens a step's dialog (D-11, D-12, D-13; D-10 in retry mode for "Retry…", T9.16.2). The trigger
   * (`document.activeElement`) is captured before the dialog opens, and the focus-only handler is applied
   * to it and passed to `openNextStep` as `onOpened`, so every dialog of a chain returns focus the same way
   * (code audit T9.14a item 10, T9.15b). The close subscription ends with this page's `DestroyRef`
   * (design "Lifetime"; code audit T9.18 F1): after browser Back destroys S-09, nothing runs.
   */
  protected openStep(action: TransferCardAction, payment: PaymentSummary): void {
    const paymentNumber = payment.paymentNumber;
    const trigger = this.document.activeElement;
    const onOpened = (ref: MatDialogRef<unknown, ClaimDialogResult>) => this.focusAfterClose(ref, trigger, paymentNumber);
    const data = { injector: this.injector, paymentNumber };
    let ref: MatDialogRef<unknown, ClaimDialogResult>;
    switch (action) {
      case 'Send':
        ref = SendPaymentDialogComponent.open(this.dialog, data);
        break;
      case 'Cancel':
        ref = CancelPaymentDialogComponent.open(this.dialog, data);
        break;
      case 'SimulateBankRejection':
        ref = SimulateRejectionDialogComponent.open(this.dialog, data);
        break;
      case 'Retry':
        // D-10 in retry mode with this page's injector, so the success lands in the page's store (T9.16.2).
        ref = RequestPaymentDialogComponent.open(this.dialog, { injector: this.injector, retryOfPaymentNumber: paymentNumber });
        break;
    }
    onOpened(ref);
    ref.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (isDialogNextStep(result)) {
        openNextStep(this.dialog, this.injector, result, onOpened);
        return;
      }
      // Closed with the outcome unknown, the dialog has read the claim again (SQ-11; code audit T9.17
      // item 3): the card stays, whatever that read shows.
      this.handled.update((handled) => new Set([...handled, paymentNumber]));
    });
  }

  /**
   * Focus only (ui-spec §5; code audit T9.14a item 10, the header's rule). Runs in `afterClosed()`, after
   * the CDK restore. A next-step result does nothing: the next dialog takes focus and its own `onOpened`
   * covers its close. Otherwise focus goes to the captured trigger if it is still connected and focusable
   * (a step's button is gone after its success), else to the payment's card title, else to the page `h1`.
   * It ends with this page's `DestroyRef` (design "Lifetime"), so no render hook is registered on a
   * destroyed injector (NG0911).
   */
  private focusAfterClose(ref: MatDialogRef<unknown, ClaimDialogResult>, trigger: Element | null, paymentNumber: number): void {
    ref.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (isDialogNextStep(result)) return;
      afterNextRender({
        write: () => {
          if (focusIfPossible(trigger)) return;
          if (this.cardComponents().find((c) => c.payment().paymentNumber === paymentNumber)?.focus()) return;
          this.heading().nativeElement.focus();
        },
      }, { injector: this.injector });
    });
  }
}
