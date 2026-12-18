import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatAnchor } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { UtcDateTimePipe, formatCalendarDate } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { ClaimSummary, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { MoneyTableComponent } from '../../../shared/money-table/money-table.component';
import { MoneyComponent } from '../../../shared/money/money.component';
import { closedBannerSentences } from '../claim-header.component';
import { ClaimStore } from '../claim.store';

/**
 * S-08a Summary section (design: Angular "Components" `SummarySectionComponent`; ui-spec S-08a; US-13,
 * US-14, US-30, US-31, US-33; FR-18…FR-20, FR-22, FR-45; AC-13.x, AC-30.x, AC-31.2).
 *
 * The routed child of the claim page reads the claim from the page's `ClaimStore`; it changes nothing
 * and has no edit control. Blocks: closure (outcome, close reason, final paid; closed claims only),
 * claim and loss event with the coverage alert, policy (reference only), claimant (read-only), risk
 * object, and the money table.
 *
 * Coverage alert (A-T9.11 B2(b), B3; H55): one fixed sentence with the date of loss and the policy
 * period, then "Policy cancelled on …" only when the policy has a cancellation date; the SPA compares
 * no dates. The second line is "Approved with override reason." when `coverageOverridden` is true, else
 * "Approving needs an override reason." while Approve is allowed; never both.
 */
@Component({
  selector: 'app-summary-section',
  standalone: true,
  imports: [MoneyComponent, MoneyTableComponent, MatAnchor, MatIconModule, RouterLink, UtcDateTimePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (summary(); as s) {
      <div class="py-summary">
        @if (closure(); as sentences) {
          <section class="py-summary__closure">
            <p>
              {{ sentences.join(' ') }}
            </p>
          </section>
        }
        <div class="py-summary__grid">
          <section class="py-summary__block" aria-labelledby="py-summary-loss">
            <h2 id="py-summary-loss">{{ m.t('claim.sections.summary.lossTitle') }}</h2>
            <dl>
              <dt>{{ m.t('claim.sections.summary.what') }}</dt>
              <dd>{{ s.loss.description }}</dd>
              <dt>{{ m.t('claim.sections.summary.dateOfLoss') }}</dt>
              <dd>{{ date(s.loss.dateOfLoss) }}</dd>
              <dt>{{ m.t('claim.sections.summary.where') }}</dt>
              <dd>{{ s.loss.location }}</dd>
              <dt>{{ m.t('claim.sections.summary.reported') }}</dt>
              <dd>{{ s.reportedAt | utcDateTime }}</dd>
              <dt>{{ m.t('claim.sections.summary.claimAge') }}</dt>
              <dd>{{ m.plural('claim.sections.summary.ageDays', s.ageDays, { days: s.ageDays }) }}</dd>
              <dt>{{ m.t('claim.sections.summary.reopened') }}</dt>
              <dd>{{ m.plural('claim.sections.summary.reopenedTimes', s.reopenCount) }}</dd>
            </dl>
            @if (coverageAlert(); as alert) {
              <div class="py-summary__coverage" role="note" aria-labelledby="py-summary-coverage">
                <h3 id="py-summary-coverage">
                  <mat-icon aria-hidden="true">warning</mat-icon>
                  {{ m.t('claim.summary.coverageAlert.title') }}
                </h3>
                @for (line of alert; track $index) {
                  <p>{{ line }}</p>
                }
              </div>
            }
          </section>
          <section class="py-summary__block" aria-labelledby="py-summary-policy">
            <h2 id="py-summary-policy">{{ m.t('claim.sections.summary.policyTitle') }}</h2>
            <p class="py-summary__name">{{ m.t('claim.sections.summary.lineMarketCurrency', policyLineParams()) }}</p>
            <dl>
              <dt>{{ m.t('claim.sections.summary.policy') }}</dt>
              <dd>{{ s.policy.policyNumber }}</dd>
              <dt>{{ m.t('claim.sections.summary.cover') }}</dt>
              <dd>{{ m.t('claim.sections.summary.coverPeriod', { from: date(s.policy.inceptionDate), to: date(s.policy.expiryDate) }) }}</dd>
              @if (s.policy.cancellationDate; as cancellationDate) {
                <dt>{{ m.t('claim.sections.summary.cancellation') }}</dt>
                <dd>{{ date(cancellationDate) }}</dd>
              }
              <dt>{{ m.t('claim.sections.summary.excess') }}</dt>
              <dd><app-money [money]="s.policy.excess" /></dd>
              <dt>{{ m.t('claim.sections.summary.remainingExcess') }}</dt>
              <dd><app-money [money]="s.policy.remainingExcess" /></dd>
              <dt>{{ m.t('claim.sections.summary.sumInsured') }}</dt>
              <dd><app-money [money]="s.policy.sumInsured" /></dd>
              <dt>{{ m.t('claim.sections.summary.policyholder') }}</dt>
              <dd>{{ s.policy.policyholderName }}</dd>
            </dl>
          </section>
          <div class="py-summary__column">
            <section class="py-summary__block" aria-labelledby="py-summary-claimant">
              <h2 id="py-summary-claimant">{{ m.t('claim.sections.summary.claimantTitle') }}</h2>
              <p class="py-summary__name">{{ s.claimant.name }}</p>
              <dl>
                <dt>{{ m.t('claim.sections.summary.phone') }}</dt>
                <dd>{{ s.claimant.phone }}</dd>
                <dt>{{ m.t('claim.sections.summary.email') }}</dt>
                <dd>{{ s.claimant.email }}</dd>
                <dt>{{ m.t('claim.sections.summary.address') }}</dt>
                <dd>{{ s.claimant.address }}</dd>
              </dl>
              <p class="py-summary__note">{{ m.t('claim.sections.summary.contactReadOnly') }}</p>
            </section>
            <section class="py-summary__block" aria-labelledby="py-summary-risk">
              @if (s.riskObject.kind === 'Vehicle') {
                <h2 id="py-summary-risk">{{ m.t('claim.sections.summary.riskObjectVehicle') }}</h2>
                <dl>
                  <dt>{{ m.t('claim.sections.summary.registration') }}</dt>
                  <dd>{{ s.riskObject.registration }}</dd>
                  <dt>{{ m.t('claim.sections.summary.makeAndModel') }}</dt>
                  <dd>{{ s.riskObject.make }} {{ s.riskObject.model }}</dd>
                </dl>
              } @else {
                <h2 id="py-summary-risk">{{ m.t('claim.sections.summary.riskObjectProperty') }}</h2>
                <dl>
                  <dt>{{ m.t('claim.sections.summary.address') }}</dt>
                  <dd>{{ s.riskObject.address }}</dd>
                </dl>
              }
            </section>
          </div>
        </div>
        <section class="py-summary__block" aria-labelledby="py-summary-money">
          <h2 id="py-summary-money">{{ m.t('claim.sections.summary.moneyTitle', { currency: s.policy.currency }) }}</h2>
          <app-money-table [financials]="s.financials" [currency]="s.policy.currency" />
          <a mat-button class="py-summary__financials" routerLink="../financials">
            {{ m.t('claim.sections.summary.openFinancials') }}
          </a>
        </section>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-summary {
      display: flex;
      flex-direction: column;
      gap: 16px;
    }

    .py-summary__grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
      gap: 16px;
    }

    .py-summary__column {
      display: flex;
      flex-direction: column;
      gap: 16px;
    }

    .py-summary__block {
      padding: 12px 16px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;

      h2 {
        font: var(--mat-sys-title-small);
        margin: 0 0 8px;
      }

      dl {
        display: grid;
        grid-template-columns: max-content 1fr;
        gap: 4px 12px;
        margin: 0;
      }

      dt {
        color: var(--mat-sys-on-surface-variant);
      }

      dd {
        margin: 0;
        font-variant-numeric: var(--py-numeric);
      }
    }

    .py-summary__name,
    .py-summary__note {
      margin: 0 0 8px;
    }

    .py-summary__note {
      margin: 8px 0 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-summary__closure,
    .py-summary__coverage {
      padding: 8px 12px;
      border-radius: 8px;

      p {
        margin: 0;
      }
    }

    .py-summary__closure {
      background: var(--mat-sys-surface-container);
    }

    .py-summary__coverage {
      margin-top: 12px;
      background: var(--py-warning-container);
      color: var(--py-warning-on-container);
      border: 1.5px solid var(--py-warning);

      h3 {
        display: flex;
        align-items: center;
        gap: 6px;
        font: var(--mat-sys-title-small);
        margin: 0 0 4px;
      }
    }

    .py-summary__financials {
      margin-top: 8px;
    }
  `,
})
export class SummarySectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  private readonly reference = inject(ReferenceStore);

  protected readonly summary = this.store.summary;

  constructor() {
    this.store.openSection('summary');
  }

  protected date(isoDate: string): string {
    return formatCalendarDate(isoDate);
  }

  protected readonly policyLineParams = computed(() => {
    const policy = this.summary()?.policy;
    return policy
      ? { line: this.m.enumLabel('line', policy.line), market: policy.market, currency: policy.currency }
      : { line: '', market: '', currency: '' };
  });

  /** The coverage alert lines, or `null` when the server raised no alert. */
  protected readonly coverageAlert = computed<readonly string[] | null>(() => {
    const s = this.summary();
    if (!s?.coverageAlert) return null;
    const lines = [this.m.t('claim.summary.coverageAlert.text', {
      dateOfLoss: formatCalendarDate(s.loss.dateOfLoss),
      inceptionDate: formatCalendarDate(s.policy.inceptionDate),
      expiryDate: formatCalendarDate(s.policy.expiryDate),
    })];
    if (s.policy.cancellationDate) {
      lines.push(this.m.t('claim.summary.coverageAlert.cancelled', {
        cancellationDate: formatCalendarDate(s.policy.cancellationDate),
      }));
    }
    if (s.coverageOverridden) {
      lines.push(this.m.t('claim.summary.coverageAlert.overridden'));
    } else if (this.store.canDo('Approve')) {
      lines.push(this.m.t('claim.summary.coverageAlert.overrideNeeded'));
    }
    return lines;
  });

  /** The closure sentences at the top of the section (FR-22, AC-11.3), closed claims only. */
  protected readonly closure = computed(() => {
    const s: ClaimSummary | undefined = this.summary();
    if (!s) return null;
    const money = (value: Money): string | null => this.reference.formatMoney(value) ?? null;
    if (money(s.financials.indemnity.paid) === null) return null; // E03 not loaded yet
    return closedBannerSentences(s, this.m, this.reference, (v) => money(v) ?? '');
  });
}
