import { inject } from '@angular/core';
import { CanActivateFn, RedirectCommand, Router } from '@angular/router';
import { Role } from '../models/api.models';
import { FORBIDDEN_PATH, NoticeKey, NoticeState } from '../session/session-navigation';
import { SessionStore } from '../session/session.store';
import { authGuard } from './auth.guard';

/** The text shown on `/forbidden` per role the route requires (AC-04.2, AC-65.3). */
const WRONG_ROLE_NOTICE: { readonly [R in Role]: NoticeKey } = {
  Adjuster: 'mirror.ROLE_NOT_PERMITTED.Detail',
  Manager: 'mirror.MANAGER_ONLY.Detail',
};

/**
 * Lets only `role` through (design: Angular "Routes and guards"; convenience only, the server
 * enforces the same rule). A signed-out or expired tab is handled as by `authGuard`; the wrong role
 * goes to `/forbidden` carrying `mirror.ROLE_NOT_PERMITTED.Detail` (an Adjuster page) or
 * `mirror.MANAGER_ONLY.Detail` (a Manager page).
 */
export function roleGuard(role: Role): CanActivateFn {
  return (route, state) => {
    const signedIn = authGuard(route, state);
    if (signedIn !== true) return signedIn;
    if (inject(SessionStore).role() === role) return true;
    const router = inject(Router);
    const notice: NoticeState = { notice: WRONG_ROLE_NOTICE[role] };
    return new RedirectCommand(router.parseUrl(FORBIDDEN_PATH), { state: notice });
  };
}
