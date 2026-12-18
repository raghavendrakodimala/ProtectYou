import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Session } from '../models/api.models';
import { TabCountsStore } from '../shell/tab-counts.store';
import { SESSION_STORAGE_KEY, SessionStore } from './session.store';

const NOW = Date.parse('2026-12-16T10:00:00Z');

const session = (overrides: Partial<Session> = {}): Session => ({
  accessToken: 'token-a',
  expiresAt: '2026-12-16T18:00:00Z',
  user: { id: '11111111-1111-1111-1111-111111111111', username: 'adjuster.a', displayName: 'Adjuster A', role: 'Adjuster' },
  ...overrides,
});

describe('SessionStore', () => {
  const create = () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    return TestBed.inject(SessionStore);
  };

  beforeEach(() => {
    vi.useFakeTimers({ now: NOW });
    sessionStorage.clear();
    localStorage.clear();
  });

  afterEach(() => {
    vi.useRealTimers();
    sessionStorage.clear();
  });

  it('starts signed out with empty storage', () => {
    const store = create();
    expect(store.session()).toBeNull();
    expect(store.isAuthenticated()).toBe(false);
    expect(store.role()).toBeNull();
  });

  it('signIn writes only sessionStorage[py.session] of this tab, never localStorage or cookies', () => {
    const store = create();
    store.signIn(session());
    expect(JSON.parse(sessionStorage.getItem(SESSION_STORAGE_KEY)!)).toEqual(session());
    expect(sessionStorage.length).toBe(1);
    expect(localStorage.length).toBe(0);
    expect(document.cookie).not.toContain('token-a');
    expect(store.isAuthenticated()).toBe(true);
    expect(store.user()?.displayName).toBe('Adjuster A');
    expect(store.role()).toBe('Adjuster');
  });

  it('restores the session of this tab from sessionStorage', () => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session({ user: { ...session().user, role: 'Manager' } })));
    const store = create();
    expect(store.role()).toBe('Manager');
    expect(store.isAuthenticated()).toBe(true);
  });

  it.each([
    ['not JSON', '{nope'],
    ['no token', JSON.stringify({ ...session(), accessToken: '' })],
    ['bad expiry', JSON.stringify({ ...session(), expiresAt: 'soon' })],
    ['unknown role', JSON.stringify({ ...session(), user: { ...session().user, role: 'Admin' } })],
  ])('discards an unreadable stored value (%s)', (_name, raw) => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, raw);
    const store = create();
    expect(store.session()).toBeNull();
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });

  it('isExpired turns true when expiresAt passes, so isAuthenticated turns false', () => {
    const store = create();
    store.signIn(session({ expiresAt: new Date(NOW + 60_000).toISOString() }));
    expect(store.isExpired()).toBe(false);
    vi.advanceTimersByTime(60_000);
    expect(store.isExpired()).toBe(true);
    expect(store.isAuthenticated()).toBe(false);
  });

  it('a stored session already past expiresAt is expired', () => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session({ expiresAt: '2026-12-16T09:00:00Z' })));
    const store = create();
    expect(store.isExpired()).toBe(true);
    expect(store.isAuthenticated()).toBe(false);
  });

  it('signOut clears this tab and navigates to /sign-in', async () => {
    const store = create();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    store.signIn(session());
    await store.signOut();
    expect(store.session()).toBeNull();
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(navigate).toHaveBeenCalledWith('/sign-in');
  });

  it('clear discards the token without navigating', () => {
    const store = create();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl');
    store.signIn(session());
    store.clear();
    expect(store.session()).toBeNull();
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('signOut clears the tab counts (code audit T9.06 G3)', async () => {
    const store = create();
    vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const counts = TestBed.inject(TabCountsStore);
    store.signIn(session());
    counts.set('mine', 12);
    counts.set('closed', 3);
    await store.signOut();
    expect(counts.counts()).toEqual({});
  });

  it('clear (global 401) also clears the tab counts', () => {
    const store = create();
    const counts = TestBed.inject(TabCountsStore);
    store.signIn(session());
    counts.set('open', 40);
    store.clear();
    expect(counts.counts()).toEqual({});
  });
});
