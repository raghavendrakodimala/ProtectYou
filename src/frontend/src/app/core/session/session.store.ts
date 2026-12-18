import { DOCUMENT, DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Role, Session, User } from '../models/api.models';
import { TabCountsStore } from '../shell/tab-counts.store';
import { SIGN_IN_PATH } from './session-navigation';

/** The only place the token is kept: this tab's `sessionStorage` (FR-05, DOM-65). */
export const SESSION_STORAGE_KEY = 'py.session';

const ROLES: readonly Role[] = ['Adjuster', 'Manager'];

/** Longest delay `setTimeout` accepts; a longer wait is re-armed in steps. */
const MAX_TIMER_MS = 2_147_483_647;

const isString = (v: unknown): v is string => typeof v === 'string';

function isUser(v: unknown): v is User {
  if (typeof v !== 'object' || v === null) return false;
  const u = v as Record<string, unknown>;
  return isString(u['id']) && isString(u['username']) && isString(u['displayName']) &&
    ROLES.some((r) => r === u['role']);
}

function isSession(v: unknown): v is Session {
  if (typeof v !== 'object' || v === null) return false;
  const s = v as Record<string, unknown>;
  return isString(s['accessToken']) && s['accessToken'].length > 0 && isString(s['expiresAt']) &&
    !Number.isNaN(Date.parse(s['expiresAt'])) && isUser(s['user']);
}

/**
 * The tab's session (design: Angular "Signal state tree" `SessionStore` row; Security
 * "Per-tab session"). `session` is read from and written to `sessionStorage['py.session']` only,
 * so two tabs sign in as two people independently and sign-out discards only this tab's token.
 */
@Injectable({ providedIn: 'root' })
export class SessionStore {
  private readonly router = inject(Router);
  private readonly tabCounts = inject(TabCountsStore);
  private readonly storage: Storage | null = inject(DOCUMENT).defaultView?.sessionStorage ?? null;

  private readonly current = signal<Session | null>(this.read());

  /** Bumped when the token's expiry time passes, so `isExpired` is recomputed. */
  private readonly clock = signal(0);
  private expiryTimer: ReturnType<typeof setTimeout> | undefined;

  readonly session = this.current.asReadonly();
  readonly user = computed<User | null>(() => this.current()?.user ?? null);
  readonly role = computed<Role | null>(() => this.user()?.role ?? null);
  readonly isExpired = computed(() => {
    this.clock();
    const session = this.current();
    return session !== null && Date.parse(session.expiresAt) <= Date.now();
  });
  readonly isAuthenticated = computed(() => this.current() !== null && !this.isExpired());

  constructor() {
    this.armExpiryTimer();
    inject(DestroyRef).onDestroy(() => clearTimeout(this.expiryTimer));
  }

  /** Keeps the session E01 returned (`SignInResponse`) for this tab. */
  signIn(session: Session): void {
    this.storage?.setItem(SESSION_STORAGE_KEY, JSON.stringify(session));
    this.current.set(session);
    this.armExpiryTimer();
  }

  /** Discards this tab's token and goes to the sign-in page. */
  signOut(): Promise<boolean> {
    this.clear();
    return this.router.navigateByUrl(SIGN_IN_PATH);
  }

  /**
   * Discards this tab's token without navigating (global 401, expired session in a guard). The tab
   * counts go with it (code audit T9.06 G3), so the next person in this tab never sees them.
   */
  clear(): void {
    this.storage?.removeItem(SESSION_STORAGE_KEY);
    this.current.set(null);
    this.tabCounts.clear();
    this.armExpiryTimer();
  }

  private read(): Session | null {
    const raw = this.storage?.getItem(SESSION_STORAGE_KEY) ?? null;
    if (raw === null) return null;
    try {
      const parsed: unknown = JSON.parse(raw);
      if (isSession(parsed)) return parsed;
    } catch {
      // Unreadable value: discarded below.
    }
    this.storage?.removeItem(SESSION_STORAGE_KEY);
    return null;
  }

  private armExpiryTimer(): void {
    clearTimeout(this.expiryTimer);
    this.expiryTimer = undefined;
    const session = this.current();
    if (session === null) return;
    const remaining = Date.parse(session.expiresAt) - Date.now();
    if (remaining <= 0) return;
    this.expiryTimer = setTimeout(() => {
      this.clock.update((n) => n + 1);
      this.armExpiryTimer();
    }, Math.min(remaining, MAX_TIMER_MS));
  }
}
