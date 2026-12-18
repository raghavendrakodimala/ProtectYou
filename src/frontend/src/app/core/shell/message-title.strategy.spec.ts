import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { TitleStrategy, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { MessageKey } from '../i18n/message-key';
import { MessageService } from '../i18n/message.service';
import { Session } from '../models/api.models';
import { SessionStore } from '../session/session.store';
import { routes } from '../../app.routes';
import { MessageTitleStrategy, pageTitle } from './message-title.strategy';

@Component({ selector: 'app-blank', template: '' })
class Blank {}

const adjuster: Session = {
  accessToken: 'token',
  expiresAt: '2999-01-01T00:00:00Z',
  user: { id: '11111111-1111-1111-1111-111111111111', username: 'adjuster.a', displayName: 'Adjuster A', role: 'Adjuster' },
};

describe('MessageTitleStrategy (page title per route, ui-spec §3.1, §9.1)', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'sign-in', title: pageTitle('auth.signIn'), component: Blank },
          { path: 'forbidden', title: pageTitle('system.forbiddenTitle'), component: Blank },
          // A title whose template names a route parameter (the claim page passes its claim number).
          { path: 'claims/:claimNumber', title: pageTitle('mirror.CLAIM_NOT_FOUND.Detail'), component: Blank },
          { path: 'untitled', component: Blank },
        ]),
        { provide: TitleStrategy, useExisting: MessageTitleStrategy },
      ],
    });
  });

  afterEach(() => sessionStorage.clear());

  const title = () => TestBed.inject(Title).getTitle();

  it('pageTitle keeps the MessageKey as the route title', () => {
    const key: MessageKey = 'auth.signIn';
    expect(pageTitle(key)).toBe('auth.signIn');
  });

  it('writes "{Page} · ProtectYou Claims Workbench" when signed out', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/sign-in');
    expect(title()).toBe('Sign in · ProtectYou Claims Workbench');
  });

  it('never names the person when signed in, and updates on every route change (code audit T9.06 (b))', async () => {
    TestBed.inject(SessionStore).signIn(adjuster);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/forbidden');
    expect(title()).toBe('Page not for this role · ProtectYou Claims Workbench');
    await harness.navigateByUrl('/sign-in');
    expect(title()).toBe('Sign in · ProtectYou Claims Workbench');
    expect(title()).not.toContain('Adjuster A');
  });

  it('titles an unknown URL "Page not found · ProtectYou Claims Workbench" with the ** route title of the app table (G1)', async () => {
    const wildcard = routes.flatMap((r) => r.children ?? []).find((r) => r.path === '**');
    expect(wildcard?.title).toBe('system.pageNotFoundTitle');
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', title: wildcard?.title, component: Blank }]),
        { provide: TitleStrategy, useExisting: MessageTitleStrategy },
      ],
    });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/no/such/page');
    expect(TestBed.inject(Title).getTitle()).toBe('Page not found · ProtectYou Claims Workbench');
  });

  it('fills only the route parameters the title template names', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/claims/UK-MOT-000123');
    expect(title()).toBe('No claim has the number UK-MOT-000123. · ProtectYou Claims Workbench');
  });

  it('writes the product name alone for a route without a title', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/untitled');
    expect(title()).toBe(TestBed.inject(MessageService).t('shell.productName'));
  });
});

describe('app routes: titles are MessageKeys', () => {
  it('every titled route in the table names a key of en.json', () => {
    const m = TestBed.inject(MessageService);
    const titles: string[] = [];
    const visit = (list: typeof routes) => {
      for (const r of list) {
        if (typeof r.title === 'string') titles.push(r.title);
        if (r.children) visit(r.children);
      }
    };
    visit(routes);
    expect(titles.length).toBeGreaterThan(0);
    for (const t of titles) expect(m.catalogue().has(t)).toBe(true);
  });
});
