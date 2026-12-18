import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimStatus, ClosureOutcome } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { CLAIM_STATUS_CHIPS } from './chip-styles';

/**
 * Claim status chip (design: Angular "Components" `StatusChipComponent`; ui-spec §8.1; US-52).
 * Icon + text + border; the tone is a secondary cue only. A closed claim reads
 * "Closed · {Outcome}", and "Closed · Declined ({reason label})" when the decline reason code is given
 * (label from `ReferenceStore`, R7.1-4).
 */
@Component({
  selector: 'app-status-chip',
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
export class StatusChipComponent {
  private readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);

  readonly status = input.required<ClaimStatus>();
  /** The closure outcome, shown after "Closed" when known. */
  readonly outcome = input<ClosureOutcome | null>(null);
  /** The decline reason code of a Declined closure, shown as its E03 label. */
  readonly declineReason = input<string | null>(null);

  protected readonly style = computed(() => CLAIM_STATUS_CHIPS[this.status()]);

  protected readonly text = computed(() => {
    const status = this.m.enumLabel('claimStatus', this.status());
    const outcome = this.outcome();
    if (this.status() !== 'Closed' || outcome === null) return status;
    const outcomeLabel = this.m.enumLabel('closureOutcome', outcome);
    const reason = this.declineReason();
    const outcomeText = outcome === 'Declined' && reason
      ? this.m.t('common.statusChip.outcomeWithReason', {
        outcome: outcomeLabel,
        reason: this.reference.declineReasonLabel(reason),
      })
      : outcomeLabel;
    return this.m.t('common.statusChip.withOutcome', { status, outcome: outcomeText });
  });
}
