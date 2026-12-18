import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { ClosureOutcome, Quality } from '../../../core/models/api.models';

/** How many of the newest reopens show before "Show all {n} reopens" (ui-spec §7.1). */
export const REOPENS_SHOWN = 5;

const OUTCOMES: readonly { readonly outcome: ClosureOutcome; readonly field: 'settled' | 'declined' | 'withdrawn' | 'duplicate' }[] = [
  { outcome: 'Settled', field: 'settled' }, { outcome: 'Declined', field: 'declined' },
  { outcome: 'Withdrawn', field: 'withdrawn' }, { outcome: 'Duplicate', field: 'duplicate' },
];

/**
 * The Quality card of S-10 (ui-spec §7.1; US-65, AC-65.9…AC-65.12; FR-137, H47, H48), every figure for claims
 * reported in the period. Reopen rate with its counts; the total of reopens; each reopen as its own entry
 * (claim link, date, reason on the next line, as typed); the 5 newest, with "Show all {n} reopens"
 * (`aria-expanded`) opening the rest in place; the note; the outcome mix; the average days to close.
 */
@Component({
  selector: 'app-quality-tile',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './dashboard-tile.scss',
  styles: `
    :host { display: contents; }
    .py-quality { order: 4; }
    .py-reopens { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
    .py-reopens__reason { display: block; margin-top: 2px; overflow-wrap: anywhere; }
  `,
  template: `
    <section class="py-dash-card py-quality" aria-labelledby="py-dash-quality">
      <h2 id="py-dash-quality" class="py-dash-card__title">
        {{ m.t('dashboard.quality.title', { range: periodRange() }) }}
        <span class="py-dash-marker" [attr.title]="m.t('dashboard.markers.periodHelp')">{{ m.t('dashboard.markers.period') }}</span>
      </h2>
      <dl class="py-dash-list">
        <dt>{{ m.t('dashboard.quality.reopenRate') }}</dt>
        <dd>{{ reopenRateText() }}</dd>
        <dt>{{ m.t('dashboard.quality.reopens', { count: quality().reopenTotal }) }}</dt>
        <dd></dd>
      </dl>
      @if (quality().reopens.length > 0) {
        <ul class="py-reopens" [attr.aria-label]="m.t('dashboard.quality.reopenList')">
          @for (entry of shown(); track entry.claimNumber + entry.reopenedAt) {
            <li>
              <a class="py-dash-link" [routerLink]="['/claims', entry.claimNumber]">
                {{ m.t('dashboard.quality.reopenOn', { claimNumber: entry.claimNumber, date: dateOf(entry.reopenedAt) }) }}
              </a>
              <span class="py-reopens__reason">{{ entry.reason }}</span>
            </li>
          }
        </ul>
        @if (quality().reopens.length > shownCount) {
          <button type="button" class="py-dash-link" [attr.aria-expanded]="expanded()" (click)="expanded.set(!expanded())">
            {{ expanded() ? m.t('dashboard.quality.showFewer') : m.t('dashboard.quality.showAll', { count: quality().reopens.length }) }}
          </button>
        }
      }
      <p class="py-dash-note">{{ m.t('dashboard.quality.note') }}</p>
      <h3 class="py-dash-card__title">{{ m.t('dashboard.quality.outcomes') }}</h3>
      <dl class="py-dash-list">
        @for (item of outcomes(); track item.outcome) {
          <dt>{{ m.enumLabel('closureOutcome', item.outcome) }}</dt>
          <dd>{{ item.count }}</dd>
        }
        <dt>{{ m.t('dashboard.quality.average') }}</dt>
        <dd>{{ averageText() }}</dd>
      </dl>
    </section>
  `,
})
export class QualityTileComponent {
  protected readonly m = inject(MessageService);

  readonly quality = input.required<Quality>();
  readonly periodRange = input.required<string>();

  protected readonly shownCount = REOPENS_SHOWN;
  protected readonly expanded = signal(false);

  protected readonly shown = computed(() =>
    this.expanded() ? this.quality().reopens : this.quality().reopens.slice(0, REOPENS_SHOWN));

  protected readonly outcomes = computed(() =>
    OUTCOMES.map(({ outcome, field }) => ({ outcome, count: this.quality().outcomeMix[field] })));

  protected readonly reopenRateText = computed(() => {
    const rate = this.quality().reopenRate;
    return rate.ratePercent === null
      ? this.m.t('dashboard.rate.none', { numerator: rate.numerator, denominator: rate.denominator })
      : this.m.t('dashboard.quality.reopenRateValue', {
        percent: rate.ratePercent, numerator: rate.numerator, denominator: rate.denominator,
      });
  });

  protected readonly averageText = computed(() => {
    const average = this.quality().averageDaysToClose;
    return average.days === null
      ? this.m.t('dashboard.quality.averageNone')
      : this.m.plural('dashboard.quality.averageValue', average.count, { days: average.days });
  });

  /** The UTC calendar date of the reopen instant (`2026-12-12T09:00:00Z` → `12 Dec 2026`). */
  protected dateOf(instant: string): string {
    return formatCalendarDate(instant.slice(0, 10));
  }
}
