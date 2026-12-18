import {
  ChangeDetectionStrategy, Component, DOCUMENT, DestroyRef, ElementRef, Injector, afterNextRender, computed, inject,
  signal, viewChild,
} from '@angular/core';
import { BreakpointObserver } from '@angular/cdk/layout';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatTabsModule } from '@angular/material/tabs';
import {
  ActivatedRoute, ActivatedRouteSnapshot, NavigationEnd, Route, Router, RouterLink, RouterLinkActive, RouterOutlet,
} from '@angular/router';
import { filter, map } from 'rxjs';
import { formatCalendarDate } from '../format/date.pipes';
import { MessageKey } from '../i18n/message-key';
import { MessageService } from '../i18n/message.service';
import { Role } from '../models/api.models';
import { ReferenceStore } from '../reference/reference.store';
import { SessionStore } from '../session/session.store';
import { ClaimSearchComponent } from './claim-search.component';
import { TabCountKey, TabCountsStore } from './tab-counts.store';

interface CaseloadTab {
  /** The tab's count key (a caseload list, or the S2 approval queue); absent for a tab that has no count (S-10). */
  readonly view?: TabCountKey;
  readonly path: string;
  readonly label: MessageKey;
}

/** Caseload tabs per role, the first being the start page (ui-spec §2.3; FR-107). MVP tabs only. */
/** The routed page: its route, component and route params (query params excluded). */
interface PageIdentity {
  readonly route: Route | null;
  readonly component: unknown;
  readonly params: string;
}

/**
 * The page shown in the shell's outlet: the first route below the shell that has a component.
 * Its own children (the claim sections) are parts of that page, not pages (code audit T9.06 (h), R5-1).
 */
function pageOf(shellRoute: ActivatedRouteSnapshot): PageIdentity | null {
  let route = shellRoute.firstChild;
  while (route && !route.component) route = route.firstChild;
  if (!route) return null;
  const params = Object.entries(route.params).sort(([a], [b]) => a.localeCompare(b));
  return { route: route.routeConfig, component: route.component, params: JSON.stringify(params) };
}

const samePage = (a: PageIdentity | null, b: PageIdentity | null): boolean =>
  a !== null && b !== null && a.route === b.route && a.component === b.component && a.params === b.params;

const CASELOAD_TABS: { readonly [R in Role]: readonly CaseloadTab[] } = {
  Adjuster: [
    { view: 'mine', path: '/caseload/mine', label: 'shell.tabs.mine' },
    { view: 'unassigned', path: '/caseload/unassigned', label: 'shell.tabs.unassigned' },
    { view: 'open', path: '/caseload/open', label: 'shell.tabs.open' },
    { view: 'closed', path: '/caseload/closed', label: 'shell.tabs.closed' },
  ],
  Manager: [
    { view: 'open', path: '/caseload/open', label: 'shell.tabs.open' },
    { view: 'closed', path: '/caseload/closed', label: 'shell.tabs.closed' },
    { path: '/dashboard', label: 'shell.tabs.dashboard' }, // S1: Manager only
    // Stretch 2 (S-11): the Manager's queue of payments awaiting approval.
    { view: 'approvals', path: '/approvals', label: 'shell.tabs.approvals' },
  ],
};

/**
 * App shell S-02 (design: Angular "Components" `ShellComponent`; ui-spec §3.1, S-02, §9.1, §9.2;
 * US-01, US-02, US-62, FR-04, FR-123). Top bar (`header`): product name, the always-visible DEMO
 * chip, Find claim (S-07), the "Today {date} (UTC calendar date)" business date from
 * `ReferenceStore` and the user menu "{name} · {role}" with Sign out; caseload tabs (`nav`,
 * "Caseload"), each "{label} ({count})" once its list has loaded in this browser tab
 * (`TabCountsStore`, code audit T9.06 G3) and the bare label otherwise; `main` with the routed
 * page. Focus moves to the page's `h1` only when the routed page changes (code audit T9.06 (h),
 * R5-1; ui-spec §9.1). The tabs are `mat-tab-nav-bar` links with a `mat-tab-nav-panel` (ui-spec §9.3); Material 22
 * requires the panel and then marks the active link `aria-selected="true"` (role `tab`) instead of
 * `aria-current="page"`. The first focusable element is "Skip to main content". Sign out discards only this tab's
 * session (`SessionStore`, per-tab `sessionStorage`) and opens the sign-in page.
 */
@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [
    ClaimSearchComponent, MatButton, MatIconButton, MatIconModule, MatMenuModule, MatTabsModule, RouterLink, RouterLinkActive,
    RouterOutlet,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="py-skip-link" href="#py-main" (click)="skipToMain($event)">{{ m.t('shell.skipToMain') }}</a>
    <header class="py-top-bar">
      <span class="py-top-bar__mark" aria-hidden="true">◆</span>
      <span class="py-top-bar__product">{{ m.t('shell.productName') }}</span>
      <span class="py-top-bar__demo">{{ m.t('shell.demo') }}</span>
      @if (narrow()) {
        <button
          #searchToggle
          mat-icon-button
          type="button"
          class="py-top-bar__search-toggle"
          [attr.aria-label]="m.t('shell.search.open')"
          [attr.aria-expanded]="searchOpen()"
          aria-controls="py-top-bar-search"
          (click)="toggleSearch()"
        >
          <mat-icon aria-hidden="true">search</mat-icon>
        </button>
        @if (searchOpen()) {
          <app-claim-search
            id="py-top-bar-search"
            class="py-top-bar__search py-top-bar__search--narrow"
            (keydown.escape)="closeSearch()"
            (claimSearch)="openClaim($event)"
          />
        }
      } @else {
        <app-claim-search class="py-top-bar__search" (claimSearch)="openClaim($event)" />
      }
      @if (today(); as today) {
        <span class="py-top-bar__today">{{ today }}</span>
      }
      @if (user(); as user) {
        <button mat-button type="button" class="py-top-bar__user" [matMenuTriggerFor]="userMenu">
          {{ m.t('shell.userMenu', { name: user.displayName, role: m.enumLabel('role', user.role) }) }}
          <mat-icon aria-hidden="true" iconPositionEnd>arrow_drop_down</mat-icon>
        </button>
        <mat-menu #userMenu="matMenu">
          <div class="py-user-menu__who">
            <span class="py-user-menu__name">{{ user.displayName }}</span>
            <span class="py-user-menu__role">{{ m.enumLabel('role', user.role) }}</span>
          </div>
          <button mat-menu-item type="button" class="py-user-menu__sign-out" (click)="signOut()">
            {{ m.t('shell.signOut') }}
          </button>
        </mat-menu>
      }
    </header>
    @if (tabs().length > 0) {
      <nav mat-tab-nav-bar class="py-caseload-tabs" [tabPanel]="panel" [attr.aria-label]="m.t('shell.caseloadNav')">
        @for (tab of tabs(); track tab.path) {
          <a mat-tab-link [routerLink]="tab.path" routerLinkActive #rla="routerLinkActive" [active]="rla.isActive">
            {{ tabLabel(tab) }}
          </a>
        }
      </nav>
    }
    <mat-tab-nav-panel #panel>
      <main id="py-main" class="py-main" tabindex="-1">
        <router-outlet />
      </main>
    </mat-tab-nav-panel>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-skip-link {
      position: absolute;
      left: 8px;
      top: -48px;
      padding: 8px 12px;
      background: var(--mat-sys-surface);
      color: var(--mat-sys-primary);
      z-index: 10;
    }

    .py-skip-link:focus {
      top: 8px;
    }

    .py-top-bar {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 12px;
      min-height: 56px;
      padding: 0 16px;
      background: var(--mat-sys-surface-container);
      color: var(--mat-sys-on-surface);
    }

    .py-top-bar__product {
      font: var(--mat-sys-title-medium);
    }

    .py-top-bar__demo {
      font: var(--mat-sys-label-medium);
      padding: 2px 8px;
      border: 1px dashed var(--mat-sys-outline);
      border-radius: 8px;
    }

    .py-top-bar__search--narrow {
      flex: 1 1 100%;
      order: 1;
      padding-bottom: 8px;
    }

    .py-top-bar__today {
      margin-left: auto;
      font: var(--mat-sys-body-medium);
      color: var(--mat-sys-on-surface-variant);
      white-space: nowrap;
    }

    .py-user-menu__who {
      display: flex;
      flex-direction: column;
      padding: 8px 16px;
      font: var(--mat-sys-body-medium);
    }

    .py-user-menu__role {
      color: var(--mat-sys-on-surface-variant);
    }

    .py-main:focus {
      outline: none;
    }
  `,
})
export class ShellComponent {
  protected readonly m = inject(MessageService);
  private readonly session = inject(SessionStore);
  private readonly reference = inject(ReferenceStore);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly tabCounts = inject(TabCountsStore);
  private readonly dialog = inject(MatDialog);
  private readonly shellRoute = inject(ActivatedRoute);
  private readonly injector = inject(Injector);

  /** The page of the previous navigation; `null` until the first one has ended. */
  private previousPage: PageIdentity | null = null;
  private navigated = false;

  constructor() {
    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => this.afterNavigation());
  }

  protected readonly user = this.session.user;

  /** Below 600 px (ui-spec §9.6) the search sits behind a search icon button. */
  protected readonly narrow = toSignal(
    inject(BreakpointObserver).observe('(max-width:599.98px)').pipe(map((state) => state.matches)),
    { initialValue: false },
  );
  protected readonly searchOpen = signal(false);
  private readonly searchToggle = viewChild('searchToggle', { read: ElementRef<HTMLButtonElement> });

  /** "Today 15 Dec 2026 (UTC calendar date)" once E03 has answered (FR-123, AC-62.2; ui-spec §3.1). */
  protected readonly today = computed(() => {
    const businessToday = this.reference.businessToday();
    return businessToday === undefined ? null : this.m.t('format.today', { date: formatCalendarDate(businessToday) });
  });

  protected readonly tabs = computed<readonly CaseloadTab[]>(() => {
    const role = this.session.role();
    return role === null ? [] : CASELOAD_TABS[role];
  });

  /** "{label} ({count})" for a tab whose list has loaded in this browser tab, else the bare label. */
  protected tabLabel(tab: CaseloadTab): string {
    const label = this.m.t(tab.label);
    const count = tab.view === undefined ? undefined : this.tabCounts.counts()[tab.view];
    return count === undefined ? label : this.m.t('shell.tabWithCount', { label, count: String(count) });
  }

  /** Reveals the search field and moves focus into it, or hides it again. */
  protected toggleSearch(): void {
    if (this.searchOpen()) {
      this.closeSearch();
      return;
    }
    this.searchOpen.set(true);
    afterNextRender(() => {
      this.document.getElementById('py-top-bar-search')?.querySelector('input')?.focus();
    }, { injector: this.injector });
  }

  /** Hides the field and returns focus to the search button (Escape; ui-spec §9.6). */
  protected closeSearch(): void {
    this.searchOpen.set(false);
    this.searchToggle()?.nativeElement.focus();
  }

  protected openClaim(claimNumber: string): void {
    this.searchOpen.set(false);
    void this.router.navigate(['/claims', claimNumber]);
  }

  protected signOut(): void {
    void this.session.signOut();
  }

  /**
   * Moves focus to `main h1` after the next render when the routed page (component plus route
   * params) differs from the previous navigation's. Not for a query-parameter-only change, a claim
   * section change, a `replaceUrl` navigation, the first navigation, or while a dialog is open.
   */
  private afterNavigation(): void {
    const page = pageOf(this.shellRoute.snapshot);
    const first = !this.navigated;
    const changed = !samePage(page, this.previousPage);
    this.navigated = true;
    this.previousPage = page;
    if (first || !changed) return;
    if (this.router.currentNavigation()?.extras.replaceUrl) return;
    if (this.dialog.openDialogs.length > 0) return;
    afterNextRender(() => {
      const heading = this.document.getElementById('py-main')?.querySelector('h1');
      if (!heading) return;
      if (!heading.hasAttribute('tabindex')) heading.setAttribute('tabindex', '-1');
      heading.focus();
    }, { injector: this.injector });
  }

  protected skipToMain(event: Event): void {
    event.preventDefault();
    this.document.getElementById('py-main')?.focus();
  }
}
