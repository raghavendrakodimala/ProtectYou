import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { MessageService } from '../../../core/i18n/message.service';
import { Rate, ServiceLevels } from '../../../core/models/api.models';

/**
 * The Service levels card of S-10 (ui-spec §7.1; US-65, AC-65.7, AC-65.8; FR-136, H40, H48). The pick-up rate
 * always shows its counts and, as the only period figure here, the period marker and the label "claims
 * reported in {period}". The IN tile is the approximate count of days since report; it is absent (not zero)
 * when the filters leave out India, and always carries its approximation note.
 */
@Component({
  selector: 'app-service-levels-tile',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './dashboard-tile.scss',
  styles: `
    :host { display: contents; }
    .py-service { order: 3; }
  `,
  template: `
    <section class="py-dash-card py-service" aria-labelledby="py-dash-service">
      <h2 id="py-dash-service" class="py-dash-card__title">{{ m.t('dashboard.serviceLevels.title') }}</h2>
      <dl class="py-dash-list">
        <dt>
          {{ m.t('dashboard.serviceLevels.pickUp') }}
          <span class="py-dash-marker" [attr.title]="m.t('dashboard.markers.periodHelp')">{{ m.t('dashboard.markers.period') }}</span>
        </dt>
        <dd>{{ rateText(levels().pickUpWithin48h) }}</dd>
        <dt class="py-dash-note">{{ m.t('dashboard.period.reportedIn', { range: periodRange() }) }}</dt>
        <dd></dd>
        <dt>{{ m.t('dashboard.serviceLevels.pastDeadline') }}</dt>
        <dd>{{ levels().pastPickUpDeadline }}</dd>
        <dt>{{ m.t('dashboard.serviceLevels.followUpsOverdue') }}</dt>
        <dd>{{ levels().followUpsOverdue }}</dd>
        @if (levels().inOpenBeyondSettlementDays; as inTile) {
          <dt>
            {{ m.t('dashboard.serviceLevels.inOpen', { days: inTile.settlementDays }) }}
            <span class="py-dash-marker" [attr.title]="m.t('dashboard.serviceLevels.inNote')">{{ m.t('dashboard.markers.approximate') }}</span>
          </dt>
          <dd>{{ inTile.count }}</dd>
        }
      </dl>
      @if (levels().inOpenBeyondSettlementDays) {
        <p class="py-dash-note">{{ m.t('dashboard.serviceLevels.inNote') }}</p>
      }
    </section>
  `,
})
export class ServiceLevelsTileComponent {
  protected readonly m = inject(MessageService);

  readonly levels = input.required<ServiceLevels>();
  /** "1 Dec 2026 – 31 Dec 2026", the reported-date period of the answer. */
  readonly periodRange = input.required<string>();

  protected rateText(rate: Rate): string {
    return rate.ratePercent === null
      ? this.m.t('dashboard.rate.none', { numerator: rate.numerator, denominator: rate.denominator })
      : this.m.t('dashboard.rate.value', {
        percent: rate.ratePercent, numerator: rate.numerator, denominator: rate.denominator,
      });
  }
}
