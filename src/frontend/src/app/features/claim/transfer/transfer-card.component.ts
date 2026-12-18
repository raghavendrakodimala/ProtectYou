import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, output, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { formatUtcDateTime } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { PaymentAction, PaymentSummary } from '../../../core/models/api.models';
import { PaymentStatusChipComponent } from '../../../shared/chips/payment-status-chip.component';
import { MoneyComponent } from '../../../shared/money/money.component';

/** The payment steps a transfer card offers, each opening its dialog on the page. */
export type TransferCardAction = Extract<PaymentAction, 'Send' | 'SimulateBankRejection' | 'Cancel' | 'Retry'>;

/**
 * One payment on S-09 (design: Angular "Components" `TransferCardComponent`, presentational; ui-spec S-09
 * wireframe, "Payee and cost type", "Send payment", "Simulate bank rejection"; US-38, US-39, US-63;
 * FR-63, FR-65; AC-38.1, AC-39.1).
 *
 * - Title "Payment #{n} · {cost type}" (with " · {expense label}" for Expense) and the status chip.
 * - Payee "{name} ({payee type})"; the account line is the server's masked label as sent; gross,
 *   excess applied and net to pay are the server's figures; "Requested {date-time}"; the retry link.
 * - Buttons only for the steps the server allows on the payment (`allowedActions`) and only when the
 *   page is not read-only: "Send payment", "Cancel payment…", and inside the dashed DEMO CONTROL strip
 *   the outlined "Simulate bank rejection (demo)". Each emits `action`; the page opens the dialog.
 * - After a send: "Confirmed · {reference} · {date-time}" (plus "payment advice recorded" when a letter
 *   is produced, not for a vendor, AC-49.7); after a simulated rejection: "Failed · Simulated rejection".
 * - A Failed payment with no linked retry offers "Retry…" (T9.16.2; code audit T9.17 item 8, as S-08c):
 *   enabled when the server allows `Retry` and sends no `retryUnavailableReason`, otherwise shown disabled
 *   with that reason as sent (DQ-3). It emits `action`; the page opens D-10 in retry mode.
 */
/** One part of the confirmed summary; a `code` part (reference, date-time) never breaks inside. */
interface SummaryPart {
  readonly text: string;
  readonly code: boolean;
}

/** Stand-ins for the placeholder values while the message is split (control characters, never in a message). */
const REFERENCE_MARK = '\u0001';
const DATE_TIME_MARK = '\u0002';
const MARKS = /(\u0001|\u0002)/;

@Component({
  selector: 'app-transfer-card',
  standalone: true,
  imports: [MatButton, MatIconModule, MoneyComponent, PaymentStatusChipComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <article class="py-transfer-card" [attr.aria-labelledby]="titleId()">
      <header class="py-transfer-card__head">
        <h2 #titleElement class="py-transfer-card__title" [id]="titleId()" tabindex="-1">{{ title() }}</h2>
        <app-payment-status-chip [status]="payment().status" [awaitingApproval]="payment().awaitingApproval" />
      </header>
      <dl class="py-transfer-card__facts">
        <dt>{{ m.t('transfer.card.payee') }}</dt>
        <dd class="py-transfer-card__payee">{{ payee() }}</dd>
        @if (payment().payeeMaskedLabel; as masked) {
          <dt class="py-visually-hidden">{{ m.t('transfer.card.account') }}</dt>
          <dd class="py-transfer-card__account">{{ masked }}</dd>
        }
        <dt>{{ m.t('transfer.card.gross') }}</dt>
        <dd class="py-num"><app-money [money]="payment().gross" /></dd>
        <dt>{{ m.t('transfer.card.excess') }}</dt>
        <dd class="py-num"><app-money [money]="payment().excessApplied" /></dd>
        <dt>{{ m.t('transfer.card.net') }}</dt>
        <dd class="py-num py-transfer-card__net"><app-money [money]="payment().net" /></dd>
      </dl>
      <p class="py-transfer-card__requested">{{ requested() }}</p>
      @if (payment().retryOfPaymentNumber; as retryOf) {
        <p class="py-transfer-card__retry-of">{{ m.t('transfer.card.retryOf', { number: retryOf }) }}</p>
      }
      @switch (payment().status) {
        @case ('Confirmed') {
          <p class="py-transfer-card__result py-transfer-card__result--confirmed">
            <mat-icon aria-hidden="true">check_circle</mat-icon>
            <span>@for (part of confirmed(); track $index) {@if (part.code) {<span class="py-transfer-card__code">{{ part.text }}</span>} @else {<ng-container>{{ part.text }}</ng-container>}}</span>
          </p>
        }
        @case ('Failed') {
          <p class="py-transfer-card__result py-transfer-card__result--failed">
            <mat-icon aria-hidden="true">cancel</mat-icon>
            <span>{{ m.t('transfer.card.failed') }}</span>
          </p>
        }
      }
      @if (retry(); as retry) {
        <div class="py-transfer-card__actions">
          @if (retry.reason; as reason) {
            <span class="py-transfer-card__retry-reason" [id]="retryReasonId()">{{ reason }}</span>
          }
          <button
            mat-flat-button
            type="button"
            class="py-transfer-card__retry"
            [disabled]="retry.reason !== null"
            [attr.aria-describedby]="retry.reason !== null ? retryReasonId() : null"
            (click)="action.emit('Retry')"
          >
            {{ m.t('transfer.card.retry') }}
          </button>
        </div>
      }
      @if (canSend() || canCancel()) {
        <div class="py-transfer-card__actions">
          @if (canCancel()) {
            <button mat-button type="button" class="py-transfer-card__cancel" (click)="action.emit('Cancel')">
              {{ m.t('transfer.card.cancel') }}
            </button>
          }
          @if (canSend()) {
            <button mat-flat-button type="button" class="py-transfer-card__send" (click)="action.emit('Send')">
              {{ m.t('transfer.card.send') }}
            </button>
          }
        </div>
      }
      @if (canReject()) {
        <div class="py-transfer-card__demo">
          <span class="py-transfer-card__demo-label">{{ m.t('transfer.card.demoControl') }}</span>
          <button mat-stroked-button type="button" class="py-transfer-card__reject" (click)="action.emit('SimulateBankRejection')">
            {{ m.t('transfer.card.simulateRejection') }}
          </button>
        </div>
      }
    </article>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-transfer-card {
      display: flex;
      flex-direction: column;
      gap: 8px;
      height: 100%;
      box-sizing: border-box;
      padding: 16px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 12px;
      background: var(--mat-sys-surface-container-low);

      p {
        margin: 0;
      }
    }

    .py-transfer-card__head {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }

    .py-transfer-card__title {
      font: var(--mat-sys-title-medium);
      margin: 0;
    }

    .py-transfer-card__facts {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 16px;
      margin: 0;

      dt {
        color: var(--mat-sys-on-surface-variant);
      }

      dd {
        margin: 0;
        overflow-wrap: anywhere;
      }

      dt.py-visually-hidden + dd {
        grid-column: 2;
      }
    }

    .py-num {
      font-variant-numeric: tabular-nums;
    }

    .py-transfer-card__net {
      font-weight: 500;
    }

    .py-transfer-card__account,
    .py-transfer-card__requested,
    .py-transfer-card__retry-of {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-transfer-card__result {
      display: flex;
      gap: 8px;
      align-items: center;
    }

    /* The reference and the date-time never break inside; the line wraps around them (ui-spec S-09, §9.6). */
    .py-transfer-card__code {
      white-space: nowrap;
    }

    .py-transfer-card__actions {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      justify-content: flex-end;
      margin-top: auto;
    }

    .py-transfer-card__demo {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      justify-content: space-between;
      padding: 8px;
      border: 1px dashed var(--mat-sys-outline);
      border-radius: 8px;
    }

    .py-transfer-card__demo-label {
      font: var(--mat-sys-label-small);
      letter-spacing: 0.08em;
      color: var(--mat-sys-on-surface-variant);
    }
  `,
})
export class TransferCardComponent {
  protected readonly m = inject(MessageService);

  readonly payment = input.required<PaymentSummary>();
  /** The page shows the payments read-only (not the assignee): no buttons. */
  readonly readOnly = input(false);

  /** A step was chosen; the page opens its dialog. */
  readonly action = output<TransferCardAction>();

  private readonly titleElement = viewChild.required<ElementRef<HTMLElement>>('titleElement');

  protected readonly titleId = computed(() => `py-transfer-card-${this.payment().paymentNumber}`);

  protected readonly title = computed(() => {
    const payment = this.payment();
    const costTypeLabel = this.m.enumLabel('costType', payment.costType);
    const costType = payment.expenseLabel
      ? this.m.t('claim.sections.payments.costTypeWithLabel', {
        costType: costTypeLabel, expenseLabel: this.m.enumLabel('expenseLabel', payment.expenseLabel),
      })
      : costTypeLabel;
    return this.m.t('transfer.card.title', { number: payment.paymentNumber, costType });
  });

  protected readonly payee = computed(() => this.m.t('claim.sections.payments.payeeWithType', {
    name: this.payment().payeeName, payeeType: this.m.enumLabel('payeeType', this.payment().payeeType),
  }));

  protected readonly requested = computed(() => this.m.t('transfer.card.requested', {
    dateTime: formatUtcDateTime(this.payment().requestedAt, this.m.t('format.utc')),
  }));

  /**
   * The confirmed summary in parts: the reference and the date-time each in their own `white-space: nowrap`
   * element, so the line wraps only around them, at the spaces of ' · ' (T3.08 B-4; ui-spec S-09 'Send
   * payment', §9.6). The words come from the message; the values are put in where its placeholders are.
   */
  protected readonly confirmed = computed<readonly SummaryPart[]>(() => {
    const payment = this.payment();
    const values: Readonly<Record<string, string>> = {
      [REFERENCE_MARK]: payment.reference ?? '',
      [DATE_TIME_MARK]: payment.confirmedAt ? formatUtcDateTime(payment.confirmedAt, this.m.t('format.utc')) : '',
    };
    const params = { reference: REFERENCE_MARK, dateTime: DATE_TIME_MARK };
    // A payment advice letter is produced for the claimant or a repairer, never for a vendor (AC-49.7).
    const text = payment.payeeType === 'Vendor'
      ? this.m.t('transfer.card.confirmed', params)
      : this.m.t('transfer.card.confirmedWithAdvice', params);
    return text.split(MARKS).filter((part) => part !== '')
      .map((part) => (Object.hasOwn(values, part) ? { text: values[part], code: true } : { text: part, code: false }));
  });

  private readonly allows = (action: TransferCardAction) => !this.readOnly() && this.payment().allowedActions.includes(action);
  protected readonly canSend = computed(() => this.allows('Send'));
  protected readonly canCancel = computed(() => this.allows('Cancel'));
  protected readonly canReject = computed(() => this.allows('SimulateBankRejection'));

  protected readonly retryReasonId = computed(() => `py-transfer-card-retry-reason-${this.payment().paymentNumber}`);

  /**
   * "Retry…" on a Failed payment with no linked retry (not when read-only): `reason` is `null` when the
   * server allows `Retry` with no `retryUnavailableReason`, else the server's reason (the button is
   * disabled). `null` when there is no Retry to show.
   */
  protected readonly retry = computed<{ readonly reason: string | null } | null>(() => {
    const payment = this.payment();
    if (this.readOnly() || payment.status !== 'Failed' || payment.retriedByPaymentNumber !== null) return null;
    if (payment.retryUnavailableReason !== null) return { reason: payment.retryUnavailableReason };
    return payment.allowedActions.includes('Retry') ? { reason: null } : null;
  });

  /** Moves focus to the card title (after a step changed the card and its button went away); true when it took focus. */
  focus(): boolean {
    const title = this.titleElement().nativeElement;
    title.focus();
    return title.ownerDocument.activeElement === title;
  }
}
