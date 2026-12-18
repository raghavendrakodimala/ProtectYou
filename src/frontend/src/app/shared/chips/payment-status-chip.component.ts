import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MessageService } from '../../core/i18n/message.service';
import { PaymentStatus } from '../../core/models/api.models';
import { AWAITING_APPROVAL_CHIP, PAYMENT_STATUS_CHIPS } from './chip-styles';

/**
 * Payment status chip (design: Angular "Components" `PaymentStatusChipComponent`; ui-spec §8.1; US-41).
 * Icon + text (`enum.paymentStatus`) + border; the tone is a secondary cue only.
 */
@Component({
  selector: 'app-payment-status-chip',
  standalone: true,
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="py-chip" [class]="'py-chip--' + style().tone">
      <mat-icon aria-hidden="true">{{ style().icon }}</mat-icon>
      <span class="py-chip__text">{{ text() }}</span>
    </span>
  `,
  styleUrl: './chip.scss',
})
export class PaymentStatusChipComponent {
  private readonly m = inject(MessageService);

  readonly status = input.required<PaymentStatus>();
  /** Stretch 2: a `Requested` payment awaiting the Claims Manager (`PaymentSummaryDto.awaitingApproval`). */
  readonly awaitingApproval = input(false);

  protected readonly style = computed(() => this.awaitingApproval() ? AWAITING_APPROVAL_CHIP : PAYMENT_STATUS_CHIPS[this.status()]);
  protected readonly text = computed(() => this.awaitingApproval()
    ? this.m.t('claim.sections.payments.awaitingApproval')
    : this.m.enumLabel('paymentStatus', this.status()));
}
