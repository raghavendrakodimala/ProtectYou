import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { formatUtcDateTime } from '../../core/format/date.pipes';
import { MessageService } from '../../core/i18n/message.service';

/** The text keys `AsOfComponent` can show. */
export type AsOfTextKey = 'common.asOf.text' | 'common.asOf.loaded';

/**
 * "As of" time and Refresh (design: Angular "Components" `AsOfComponent`; ui-spec §3.4; US-10, FR-17).
 * Shows "As of 15 Dec 2026, 10:42 UTC" next to a Refresh icon button whose accessible name is
 * "Refresh, last refreshed 15 Dec 2026, 10:42 UTC". The page reloads on `refresh`; nothing polls.
 * `textKey` selects the text (A-T9.11 G4): the default "As of …" (`common.asOf.text`), or
 * "Loaded 15 Dec 2026, 10:42 UTC" (`common.asOf.loaded`, the claim page, whose time is the client's).
 */
@Component({
  selector: 'app-as-of',
  standalone: true,
  imports: [MatIconModule, MatIconButton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="py-as-of__text">{{ text() }}</span>
    <button
      mat-icon-button
      type="button"
      [attr.aria-label]="m.t('common.asOf.refresh', { dateTime: dateTime() })"
      (click)="refresh.emit()"
    >
      <mat-icon aria-hidden="true">refresh</mat-icon>
    </button>
  `,
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: 4px;
    }

    .py-as-of__text {
      font: var(--mat-sys-body-medium);
      color: var(--mat-sys-on-surface-variant);
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
    }
  `,
})
export class AsOfComponent {
  protected readonly m = inject(MessageService);

  /** The instant the data were read (`asOf` of the response, ISO-8601 UTC). */
  readonly asOf = input.required<string>();
  /** The text key: "As of {dateTime}" (default) or "Loaded {time} UTC" (`common.asOf.loaded`). */
  readonly textKey = input<AsOfTextKey>('common.asOf.text');
  /** The user asked to reload the data. */
  readonly refresh = output<void>();

  protected readonly dateTime = computed(() => formatUtcDateTime(this.asOf(), this.m.t('format.utc')));

  protected readonly text = computed(() => {
    if (this.textKey() === 'common.asOf.text') return this.m.t('common.asOf.text', { dateTime: this.dateTime() });
    // "Loaded {time} UTC" carries the UTC label itself, so {time} is the date and time without it.
    return this.m.t('common.asOf.loaded', { time: formatUtcDateTime(this.asOf(), '').trimEnd() });
  });
}
