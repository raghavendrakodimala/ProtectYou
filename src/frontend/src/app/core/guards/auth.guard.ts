import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { sessionEndedRedirect, signInUrl } from '../session/session-navigation';
import { SessionStore } from '../session/session.store';

/**
 * Lets a signed-in tab through (design: Angular "Routes and guards"; convenience only, the server
 * enforces authentication). No session → `/sign-in?returnUrl=…`; an expired session is cleared and
 * redirected the same way with "Your session has ended. Sign in again." (AC-01.5).
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);
  if (session.isAuthenticated()) return true;
  if (session.session() !== null) {
    session.clear();
    return sessionEndedRedirect(router, state.url);
  }
  return signInUrl(router, state.url);
};
