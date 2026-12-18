import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MessageService } from '../../core/i18n/message.service';

/**
 * The S4 India motor surveyor advisory chip (ui-spec §8.2 "Stretch 4 advisory"; US-69, AC-69.6): an outlined info
 * chip with an icon and the text "Advisory: Surveyor required (IN motor)", never colour alone. It is not one of the
 * seven flags: it sits after the flag chips in the claim header and is informational only.
 */
@Component({
  selector: 'app-advisory-chip',
  standalone: true,
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="py-chip py-chip--advisory">
      <mat-icon aria-hidden="true">info</mat-icon>
      <span class="py-chip__text">{{ m.t('claim.header.surveyorAdvisory') }}</span>
    </span>
  `,
  styleUrl: './chip.scss',
})
export class AdvisoryChipComponent {
  protected readonly m = inject(MessageService);
}
