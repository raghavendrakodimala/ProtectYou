import { Routes } from '@angular/router';
import { anonymousOnlyGuard } from './core/guards/anonymous-only.guard';
import { authGuard } from './core/guards/auth.guard';
import { roleGuard } from './core/guards/role.guard';
import { startRedirectGuard } from './core/guards/start-redirect.guard';
import { pageTitle } from './core/shell/message-title.strategy';
import type { CaseloadPageView } from './features/caseload/caseload-page.component';

const caseloadPage = () =>
  import('./features/caseload/caseload-page.component').then((c) => c.CaseloadPageComponent);

/** `data.view` of a caseload list route, bound to `CaseloadPageComponent.view`. */
const caseloadData = (view: CaseloadPageView) => ({ view });

/**
 * Lazy route table (HLD-6.14; design: Angular "Routes and guards"). The shell and feature tasks add
 * their routes with `loadComponent` and the functional guards in `core/guards` (`authGuard`,
 * `roleGuard`, `anonymousOnlyGuard`). Each route's `title` is a `MessageKey` (`pageTitle`), turned
 * into the document title by `MessageTitleStrategy`.
 */
export const routes: Routes = [
  // S-01, outside the shell; a signed-in tab goes to its start page.
  {
    path: 'sign-in',
    canActivate: [anonymousOnlyGuard],
    title: pageTitle('auth.signIn'),
    loadComponent: () => import('./features/auth/login-page.component').then((c) => c.LoginPageComponent),
  },
  // '' → the role's start page (FR-107); the guard always redirects, so the route renders nothing.
  { path: '', pathMatch: 'full', canActivate: [startRedirectGuard], children: [] },
  // S-02: every other page is shown inside the shell. Feature routes go before the '**' child.
  {
    path: '',
    loadComponent: () => import('./core/shell/shell.component').then((c) => c.ShellComponent),
    children: [
      // S-03, S-04, S-06 (T9.09): one page component, the list chosen by `data.view`.
      {
        path: 'caseload/mine',
        canActivate: [authGuard, roleGuard('Adjuster')],
        title: pageTitle('shell.tabs.mine'),
        data: caseloadData('mine'),
        loadComponent: caseloadPage,
      },
      {
        path: 'caseload/unassigned',
        canActivate: [authGuard, roleGuard('Adjuster')],
        title: pageTitle('shell.tabs.unassigned'),
        data: caseloadData('unassigned'),
        loadComponent: caseloadPage,
      },
      // S-05a, S-05b (T9.10): every role; the Manager's start page (FR-107).
      {
        path: 'caseload/open',
        canActivate: [authGuard],
        title: pageTitle('shell.tabs.open'),
        loadComponent: () =>
          import('./features/caseload/open-claims-page.component').then((c) => c.OpenClaimsPageComponent),
      },
      {
        path: 'caseload/closed',
        canActivate: [authGuard],
        title: pageTitle('shell.tabs.closed'),
        data: caseloadData('closed'),
        loadComponent: caseloadPage,
      },
      // S-10 (TS1.03, S1): the Manager dashboard; an Adjuster is sent to /forbidden by `roleGuard`.
      {
        path: 'dashboard',
        canActivate: [authGuard, roleGuard('Manager')],
        title: pageTitle('shell.tabs.dashboard'),
        loadComponent: () =>
          import('./features/dashboard/dashboard-page.component').then((c) => c.DashboardPageComponent),
      },
      // S-11 (Stretch 2): payments awaiting approval, Manager only.
      {
        path: 'approvals',
        canActivate: [authGuard, roleGuard('Manager')],
        title: pageTitle('shell.tabs.approvals'),
        loadComponent: () =>
          import('./features/approvals/approval-queue-page.component').then((c) => c.ApprovalQueuePageComponent),
      },
      {
        path: 'forbidden',
        title: pageTitle('system.forbiddenTitle'),
        loadComponent: () => import('./features/system/forbidden-page.component').then((c) => c.ForbiddenPageComponent),
      },
      // S-09 (T9.17): the simulated transfer page, Adjuster only, with its own `ClaimStore` (not a child of
      // the claim page frame). The title names the claim number (`transfer.title`, from the route parameter).
      {
        path: 'claims/:claimNumber/transfer',
        canActivate: [authGuard, roleGuard('Adjuster')],
        title: pageTitle('transfer.title'),
        loadComponent: () =>
          import('./features/claim/transfer/transfer-page.component').then((c) => c.TransferPageComponent),
      },
      // S-08: the claim page frame and its sections, every role (Manager view-only). The title is the
      // claim number (`claim.title`, filled from the route parameter).
      {
        path: 'claims/:claimNumber',
        canActivate: [authGuard],
        title: pageTitle('claim.title'),
        loadComponent: () => import('./features/claim/claim-page.component').then((c) => c.ClaimPageComponent),
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'summary' },
          {
            path: 'summary',
            loadComponent: () =>
              import('./features/claim/sections/summary-section.component').then((c) => c.SummarySectionComponent),
          },
          // S-08b, S-08c, S-08h (T9.12).
          {
            path: 'financials',
            loadComponent: () =>
              import('./features/claim/sections/financials-section.component').then((c) => c.FinancialsSectionComponent),
          },
          {
            path: 'payments',
            loadComponent: () =>
              import('./features/claim/sections/payments-section.component').then((c) => c.PaymentsSectionComponent),
          },
          {
            path: 'history',
            loadComponent: () =>
              import('./features/claim/sections/history-section.component').then((c) => c.HistorySectionComponent),
          },
          // S-08d…S-08g (T9.13).
          {
            path: 'documents',
            loadComponent: () =>
              import('./features/claim/sections/documents-section.component').then((c) => c.DocumentsSectionComponent),
          },
          {
            path: 'messages',
            loadComponent: () =>
              import('./features/claim/sections/messages-section.component').then((c) => c.MessagesSectionComponent),
          },
          {
            path: 'notes',
            loadComponent: () =>
              import('./features/claim/sections/notes-section.component').then((c) => c.NotesSectionComponent),
          },
          {
            path: 'letters',
            loadComponent: () =>
              import('./features/claim/sections/letters-section.component').then((c) => c.LettersSectionComponent),
          },
        ],
      },
      {
        path: '**',
        title: pageTitle('system.pageNotFoundTitle'),
        loadComponent: () => import('./features/system/not-found-page.component').then((c) => c.NotFoundPageComponent),
      },
    ],
  },
];
