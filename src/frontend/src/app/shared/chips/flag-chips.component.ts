import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MessageService } from '../../core/i18n/message.service';
import { NeedsAttentionFlag } from '../../core/models/api.models';
import { FLAG_ICONS, FLAG_ORDER } from './chip-styles';

/**
 * Needs-attention flag chips (design: Angular "Components" `FlagChipsComponent`; ui-spec §8.2, §9.3;
 * US-52). One neutral tone for every flag (OQ-UI-08); flags differ only by icon and text. Chips keep
 * the fixed order of ui-spec §8.2 whatever order the server sends. The list's accessible name is
 * "Flags: Follow-up overdue, Reply owed", or "No flags" when there are none.
 */
@Component({
  selector: 'app-flag-chips',
  standalone: true,
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (chips().length) {
      <ul class="py-chip-list" role="list" [attr.aria-label]="accessibleName()">
        @for (chip of chips(); track chip.flag) {
          <li class="py-chip py-chip--flag" animate.enter="py-chip--enter">
            <mat-icon aria-hidden="true">{{ chip.icon }}</mat-icon>
            <span class="py-chip__text">{{ chip.text }}</span>
          </li>
        }
      </ul>
    } @else {
      <span class="py-visually-hidden">{{ m.t('common.flagChips.none') }}</span>
    }
  `,
  styleUrl: './chip.scss',
})
export class FlagChipsComponent {
  protected readonly m = inject(MessageService);

  readonly flags = input.required<readonly NeedsAttentionFlag[]>();

  protected readonly chips = computed(() => {
    const active = new Set(this.flags());
    return FLAG_ORDER.filter((flag) => active.has(flag)).map((flag) => ({
      flag,
      icon: FLAG_ICONS[flag],
      text: this.m.enumLabel('flag', flag),
    }));
  });

  protected readonly accessibleName = computed(() =>
    this.m.t('common.flagChips.label', { flags: this.chips().map((c) => c.text).join(', ') }));
}
