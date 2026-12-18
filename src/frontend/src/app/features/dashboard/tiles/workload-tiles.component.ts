import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MessageService } from '../../../core/i18n/message.service';
import { Workload } from '../../../core/models/api.models';

/**
 * The Workload, Flags and Per adjuster cards of S-10 (ui-spec §7.1, §7.3; US-65, AC-65.5; FR-134). They show
 * the current open book, so the period filter does not apply (H46). Counts come straight from E41; `open` is the
 * server's `openTotal` (LD-33); the SPA adds nothing.
 *
 * Drill-down links go only where an existing list supports the filter (S-05a: status, market, assignee).
 * With a line filter active the open list cannot reproduce the figures, so no link is offered (`links`).
 * The flag counts are not links (no flag filter exists).
 */
@Component({
  selector: 'app-workload-tiles',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './dashboard-tile.scss',
  styles: `
    :host { display: contents; }
    .py-workload { order: 1; }
    .py-flags { order: 5; grid-column: 1 / -1; }
    .py-adjusters { order: 6; grid-column: 1 / -1; }
    .py-dash-list--adjusters { grid-template-columns: 1fr auto; }
  `,
  template: `
    <section class="py-dash-card py-workload" aria-labelledby="py-dash-workload">
      <h2 id="py-dash-workload" class="py-dash-card__title">{{ m.t('dashboard.workload.title') }}</h2>
      <dl class="py-dash-list">
        <dt>{{ m.t('dashboard.workload.open') }}</dt>
        <dd>{{ workload().openTotal }}</dd>
        @for (item of workload().openByStatus; track item.status) {
          <dt>
            @if (links()) {
              <a class="py-dash-link" routerLink="/caseload/open" [queryParams]="statusQuery(item.status)">
                {{ m.enumLabel('claimStatus', item.status) }}
              </a>
            } @else {
              {{ m.enumLabel('claimStatus', item.status) }}
            }
          </dt>
          <dd>{{ item.count }}</dd>
        }
        <dt>{{ m.t('dashboard.workload.unassignedLodged') }}</dt>
        <dd>{{ workload().unassignedLodged }}</dd>
      </dl>
    </section>

    <section class="py-dash-card py-flags" aria-labelledby="py-dash-flags">
      <h2 id="py-dash-flags" class="py-dash-card__title">{{ m.t('dashboard.workload.flagsTitle') }}</h2>
      <dl class="py-dash-list">
        @for (item of workload().flagCounts; track item.flag) {
          <dt>{{ m.enumLabel('flag', item.flag) }}</dt>
          <dd>{{ item.count }}</dd>
        }
      </dl>
    </section>

    <section class="py-dash-card py-adjusters" aria-labelledby="py-dash-adjusters">
      <h2 id="py-dash-adjusters" class="py-dash-card__title">{{ m.t('dashboard.workload.perAdjusterTitle') }}</h2>
      @if (workload().perAdjuster.length === 0) {
        <p class="py-dash-note">{{ m.t('dashboard.workload.noAdjusters') }}</p>
      } @else {
        <dl class="py-dash-list py-dash-list--adjusters">
          @for (item of workload().perAdjuster; track item.adjuster.id) {
            <dt>
              @if (links()) {
                <a class="py-dash-link" routerLink="/caseload/open" [queryParams]="adjusterQuery(item.adjuster.id)">
                  {{ item.adjuster.displayName }}
                </a>
              } @else {
                {{ item.adjuster.displayName }}
              }
            </dt>
            <dd>{{ m.t('dashboard.workload.perAdjuster', { open: item.open, flagged: item.flagged }) }}</dd>
          }
        </dl>
      }
    </section>
  `,
})
export class WorkloadTilesComponent {
  protected readonly m = inject(MessageService);

  readonly workload = input.required<Workload>();
  /** The market filter, carried into the drill-down links. */
  readonly market = input<string | null>(null);
  /** False while a line filter is active: the open list has no line filter, so no link would match. */
  readonly links = input(true);

  protected statusQuery(status: string): Record<string, string> {
    const query: Record<string, string> = { status };
    const market = this.market();
    if (market !== null) query['market'] = market;
    return query;
  }

  protected adjusterQuery(assigneeId: string): Record<string, string> {
    const query: Record<string, string> = { assigneeId };
    const market = this.market();
    if (market !== null) query['market'] = market;
    return query;
  }
}
