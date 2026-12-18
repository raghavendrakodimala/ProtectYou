import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { startPageFor } from '../session/session-navigation';
import { SessionStore } from '../session/session.store';

/**
 * `/sign-in` (design: Angular "Routes and guards"): a signed-in tab goes to its start page
 * (FR-107); an expired session is discarded and the sign-in page opens.
 */
export const anonymousOnlyGuard: CanActivateFn = () => {
  const session = inject(SessionStore);
  const role = session.role();
  if (session.isAuthenticated() && role !== null) return inject(Router).parseUrl(startPageFor(role));
  if (session.session() !== null) session.clear();
  return true;
};
