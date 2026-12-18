import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MessageService } from '../../../core/i18n/message.service';
import { AgeBucket, Ageing } from '../../../core/models/api.models';

/**
 * The Ageing card of S-10 (ui-spec §7.1; US-65, AC-65.6; FR-135): open claims by age from the reported date in
 * the configured buckets (E41 returns them, so the SPA holds no bucket list), as plain CSS bars that always
 * carry their number as text; the oldest open claim links to its claim page (read-only for a Manager).
 * Not period-based (H46).
 */
@Component({
  selector: 'app-ageing-tile',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './dashboard-tile.scss',
  styles: `
    :host { display: contents; }
    .py-ageing { order: 2; }
    .py-bars { list-style: none; margin: 0; padding: 0; display: grid; gap: 6px; }
    .py-bar { display: grid; grid-template-columns: 7rem 1fr 3rem; align-items: center; gap: 8px; }
    .py-bar__track { height: 12px; border-radius: 6px; background: var(--mat-sys-surface-container-highest); }
    .py-bar__fill { display: block; height: 100%; border-radius: 6px; background: var(--mat-sys-primary); }
    .py-bar__count { text-align: right; font-variant-numeric: tabular-nums; }
  `,
  template: `
    <section class="py-dash-card py-ageing" aria-labelledby="py-dash-ageing">
      <h2 id="py-dash-ageing" class="py-dash-card__title">{{ m.t('dashboard.ageing.title') }}</h2>
      <ol class="py-bars">
        @for (bucket of ageing().buckets; track bucket.fromDays) {
          <li class="py-bar">
            <span>{{ label(bucket) }}</span>
            <span class="py-bar__track" aria-hidden="true">
              <span class="py-bar__fill" [style.width.%]="width(bucket)"></span>
            </span>
            <span class="py-bar__count">{{ bucket.count }}</span>
          </li>
        }
      </ol>
      @if (ageing().oldest; as oldest) {
        <p>
          <span>{{ m.t('dashboard.ageing.oldest') }}</span>
          <a class="py-dash-link" [routerLink]="['/claims', oldest.claimNumber]">
            {{ m.plural('dashboard.ageing.oldestAge', oldest.ageDays, { claimNumber: oldest.claimNumber }) }}
          </a>
        </p>
      } @else {
        <p class="py-dash-note">{{ m.t('dashboard.ageing.noOpen') }}</p>
      }
    </section>
  `,
})
export class AgeingTileComponent {
  protected readonly m = inject(MessageService);

  readonly ageing = input.required<Ageing>();

  private readonly highest = computed(() => Math.max(1, ...this.ageing().buckets.map((b) => b.count)));

  protected label(bucket: AgeBucket): string {
    return bucket.toDays === null
      ? this.m.t('dashboard.ageing.open', { from: bucket.fromDays })
      : this.m.t('dashboard.ageing.range', { from: bucket.fromDays, to: bucket.toDays });
  }

  /** Bar length as a share of the fullest bucket; a presentation scale only, the number is shown beside it. */
  protected width(bucket: AgeBucket): number {
    return Math.round((bucket.count / this.highest()) * 100);
  }
}
