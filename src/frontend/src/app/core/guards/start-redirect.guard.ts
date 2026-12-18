import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { startPageFor } from '../session/session-navigation';
import { SessionStore } from '../session/session.store';
import { authGuard } from './auth.guard';

/**
 * The `''` route (design: Angular "Routes and guards"; FR-107): Adjuster → `/caseload/mine`,
 * Manager → `/caseload/open`; a signed-out or expired tab is handled as by `authGuard`.
 */
export const startRedirectGuard: CanActivateFn = (route, state) => {
  const signedIn = authGuard(route, state);
  if (signedIn !== true) return signedIn;
  const role = inject(SessionStore).role();
  return role === null ? true : inject(Router).parseUrl(startPageFor(role));
};
