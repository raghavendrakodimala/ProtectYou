import { Location } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input } from '@angular/core';
import { MatAnchor } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTabLink, MatTabNav, MatTabNavPanel } from '@angular/material/tabs';
import { Router, RouterLink, RouterLinkActive, RouterOutlet, UrlTree } from '@angular/router';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { startPageFor } from '../../core/session/session-navigation';
import { SessionStore } from '../../core/session/session.store';
import { NotFoundPageComponent } from '../system/not-found-page.component';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../shared/skeleton/skeleton.component';
import { ClaimHeaderComponent } from './claim-header.component';
import { CLAIM_SECTIONS, ClaimSection, ClaimStore, SectionCounts } from './claim.store';

/**
 * The lists a claim can be opened from, and the label of the link back to each (A-T9.11 G3; ui-spec
 * S-08 "Back link"). A literal map: a `returnTo` whose path is not one of these is not accepted.
 */
const BACK_LABELS: Readonly<Record<string, MessageKey>> = {
  '/caseload/mine': 'claim.back.mine',
  '/caseload/unassigned': 'claim.back.unassigned',
  '/caseload/open': 'claim.back.open',
  '/caseload/closed': 'claim.back.closed',
};

const TAB_LABELS: { readonly [S in ClaimSection]: MessageKey } = {
  summary: 'claim.tabs.summary',
  financials: 'claim.tabs.financials',
  payments: 'claim.tabs.payments',
  documents: 'claim.tabs.documents',
  messages: 'claim.tabs.messages',
  notes: 'claim.tabs.notes',
  letters: 'claim.tabs.letters',
  history: 'claim.tabs.history',
};

/** The tabs whose label carries a count (ui-spec S-08 "Section tabs"; LD-21). */
const TAB_COUNTS: { readonly [S in ClaimSection]?: keyof SectionCounts } = {
  payments: 'payments',
  documents: 'documents',
  messages: 'messages',
  notes: 'fileNotes',
  letters: 'letters',
};

/** The list a claim link came from: a path under `/caseload/` named in `BACK_LABELS`, with its query. */
export function acceptedReturnTo(state: unknown): string | null {
  if (typeof state !== 'object' || state === null) return null;
  const returnTo: unknown = (state as { returnTo?: unknown }).returnTo;
  if (typeof returnTo !== 'string' || !returnTo.startsWith('/caseload/')) return null;
  if (returnTo.includes('//') || returnTo.includes('\\')) return null;
  const path = returnTo.split(/[?#]/, 1)[0];
  return Object.hasOwn(BACK_LABELS, path) ? returnTo : null;
}

/**
 * S-08 claim page frame (design: Angular "Components" `ClaimPageComponent`, "Signal state tree"; ui-spec
 * S-08 frame; US-05, US-13, US-58; A-T9.11 G1–G4). Provides the page's `ClaimStore` and sets its claim
 * number from the routed input.
 *
 * - Back link: router state `returnTo` (set by the list pages) when it is one of the lists, with its
 *   filters; otherwise the role's start list (deep link, reload, search). Labels from `claim.back.*`.
 * - Loading: header and section skeletons with `aria-busy`.
 * - 404 `CLAIM_NOT_FOUND`: `NotFoundPageComponent` with the routed claim number (S-12, AC-12.3).
 * - Any other failed read: `RefusalAlertComponent` with the server's `detail`, or `claim.loadFailed`
 *   without a typed refusal; "Check again" re-reads E11 when the failure allows it (QH54-05). The page
 *   never retries by itself.
 * - Loaded: `ClaimHeaderComponent`, the section tabs bound to the URL with counts, and the section.
 */
@Component({
  selector: 'app-claim-page',
  standalone: true,
  imports: [
    ClaimHeaderComponent, NotFoundPageComponent, RefusalAlertComponent, SkeletonComponent, MatAnchor, MatIconModule,
    MatTabNav, MatTabLink, MatTabNavPanel, RouterLink, RouterLinkActive, RouterOutlet,
  ],
  providers: [ClaimStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="py-claim-page">
      <a mat-button class="py-claim-page__back" [routerLink]="back().link">
        <mat-icon aria-hidden="true">chevron_left</mat-icon>
        {{ m.t(back().label) }}
      </a>
      @if (store.notFound()) {
        <app-not-found-page [claimNumber]="claimNumber()" />
      } @else if (store.summary(); as summary) {
        <app-claim-header
          [summary]="summary"
          [allowedActions]="store.allowedActions()"
          [flags]="store.flags()"
          [viewOnly]="store.isViewOnly()"
          [loadedAt]="store.loadedAt()"
          (reload)="store.reload()"
        />
        <nav mat-tab-nav-bar [tabPanel]="panel" [attr.aria-label]="m.t('claim.tabs.label')">
          @for (tab of tabs(); track tab.section) {
            <a
              mat-tab-link
              [routerLink]="tab.section"
              routerLinkActive
              #active="routerLinkActive"
              [active]="active.isActive"
              [class]="'py-claim-page__tab-' + tab.section"
            >
              {{ tab.label }}
              @if (tab.replyOwed) {
                <mat-icon aria-hidden="true">mail</mat-icon>
                <span class="py-visually-hidden">{{ m.t('claim.tabs.replyOwed') }}</span>
              }
            </a>
          }
        </nav>
        <mat-tab-nav-panel #panel>
          <router-outlet />
        </mat-tab-nav-panel>
      } @else if (store.loadFailure(); as failure) {
        <h1 class="py-claim-page__number" tabindex="-1">{{ claimNumber() }}</h1>
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="claim.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      } @else {
        <div class="py-claim-page__loading" aria-busy="true">
          <h1 class="py-claim-page__number" tabindex="-1">{{ claimNumber() }}</h1>
          <app-skeleton shape="lines" [rows]="3" />
          <app-skeleton shape="block" />
        </div>
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-claim-page {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding: 16px 24px;
    }

    .py-claim-page__back {
      align-self: flex-start;
    }

    .py-claim-page__number {
      font: var(--mat-sys-headline-small);
      margin: 0;
    }

    .py-claim-page__loading {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }
  `,
})
export class ClaimPageComponent {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(ClaimStore);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);

  /** The claim number from the route (`/claims/:claimNumber`, component input binding). */
  readonly claimNumber = input.required<string>();

  /** `returnTo` from the navigation that opened the page (or the history entry after a reload). */
  private readonly returnTo = acceptedReturnTo(
    this.router.currentNavigation()?.extras.state ?? inject(Location).getState());

  protected readonly back = computed<{ readonly link: UrlTree | string; readonly label: MessageKey }>(() => {
    if (this.returnTo !== null) {
      return { link: this.router.parseUrl(this.returnTo), label: BACK_LABELS[this.returnTo.split(/[?#]/, 1)[0]] };
    }
    const role = this.session.role();
    const start = role === null ? '/' : startPageFor(role);
    return { link: start, label: BACK_LABELS[start] ?? 'claim.back.mine' };
  });

  protected readonly tabs = computed(() => {
    const counts = this.store.sectionCounts();
    const replyOwed = this.store.flags().includes('ReplyOwed');
    return CLAIM_SECTIONS.map((section) => {
      const label = this.m.t(TAB_LABELS[section]);
      const countOf = TAB_COUNTS[section];
      return {
        section,
        label: countOf && counts ? this.m.t('claim.tabs.withCount', { label, count: counts[countOf] }) : label,
        replyOwed: section === 'messages' && replyOwed,
      };
    });
  });

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.store.reload());

  constructor() {
    effect(() => this.store.claimNumber.set(this.claimNumber()));
  }
}
