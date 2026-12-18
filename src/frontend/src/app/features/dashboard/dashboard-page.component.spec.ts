import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ReferenceStore } from '../../core/reference/reference.store';
import { DashboardPageComponent } from './dashboard-page.component';
import { DASHBOARD } from '../../testing/dashboard-fixtures';

const reference = {
  businessToday: signal<string | undefined>('2026-12-15'),
  markets: signal([{ code: 'UK', currency: 'GBP', complaintsBody: 'x' }, { code: 'IN', currency: 'INR', complaintsBody: 'x' }]),
  adjusters: signal([{ id: 'adj-a', displayName: 'Adjuster A' }]),
  minorUnits: (currency: string) => ({ GBP: 2, INR: 2, USD: 2 } as Record<string, number>)[currency],
};

describe('DashboardPageComponent (S-10, layout B)', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let root: HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(),
        provideRouter([{ path: 'dashboard', component: DashboardPageComponent }]),
        { provide: ReferenceStore, useValue: reference },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard');
    TestBed.tick();
    http.expectOne((r) => r.url === '/api/dashboard').flush(DASHBOARD);
    await harness.fixture.whenStable();
    harness.detectChanges();
    root = harness.routeNativeElement as HTMLElement;
  });

  afterEach(() => http.verify());

  const text = (): string => (root.textContent ?? '').replace(/\s+/g, ' ');
  const cards = (): string[] => [...root.querySelectorAll('section.py-dash-card h2')].map((h) => h.textContent?.trim() ?? '');

  it('shows the title, the as-of and the four filters with Reset filters', () => {
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('Dashboard · read-only');
    expect(text()).toContain('As of 15 Dec 2026, 10:42 UTC');
    for (const label of ['Market', 'Line', 'Adjuster', 'Period (reported)', 'Reset filters']) expect(text()).toContain(label);
  });

  it('shows the operations cards, flags in rule order with zeros, and per-adjuster rows (AC-65.5)', () => {
    expect(cards()).toEqual(expect.arrayContaining(['Workload', 'Ageing (open)', 'Service levels', 'Flags (open)', 'Per adjuster']));
    expect(text()).toContain('Unassigned Lodged3');
    expect(text()).toContain('5 open · 5 flagged');
    expect(root.querySelector<HTMLAnchorElement>('a[href^="/caseload/open?status=Lodged"]')).not.toBeNull();
  });

  it('shows ageing bars with their numbers and the oldest claim as a link (AC-65.6)', () => {
    expect(text()).toContain('0–7 days');
    expect(text()).toContain('91+ days');
    const link = [...root.querySelectorAll<HTMLAnchorElement>('a')].find((a) => a.textContent?.includes('AU-PRP-000099'));
    expect(link?.getAttribute('href')).toBe('/claims/AU-PRP-000099');
  });

  it('labels the period figures with the reported period and shows counts beside rates (AC-65.7, H48)', () => {
    expect(text()).toContain('75% · 3 of 4');
    expect(text()).toContain('claims reported in 1 Dec 2026 – 31 Dec 2026');
    expect(text()).toContain('Quality · claims reported in 1 Dec 2026 – 31 Dec 2026');
    expect(text()).toContain('20% · 2 of 10 claims');
    expect(text()).toContain('Reopens: 2');
    expect(text()).toContain('15 days · 2 claims');
    expect(text()).toContain('Every reopen counts, including late invoice and closed in error.');
  });

  it('shows the IN tile with its approximation note (AC-65.8)', () => {
    expect(text()).toContain('IN open claims 30+ days since report (approximate)');
    expect(text()).toContain('The real 30-day clock starts at the final survey report');
  });

  it('shows one money tile per currency in order, the first two open, with no grand total (AC-65.13)', () => {
    const toggles = [...root.querySelectorAll<HTMLButtonElement>('.py-money-tile__toggle')];
    expect(toggles.map((b) => b.textContent?.trim())).toEqual(['GBP', 'INR', 'USD']);
    expect(toggles.map((b) => b.getAttribute('aria-expanded'))).toEqual(['true', 'true', 'false']);
    expect(text()).toContain('Outstanding GBP 5,400.00');
    expect(text()).toContain('GBP 5,000.00');
    // The Total column and the headline are the server's figures within one currency (LD-33).
    expect(text()).toContain('Total');
    expect(text()).not.toContain('Outstanding GBP 140,400.00');
  });

  it('switches the money measure without another request', async () => {
    const paid = [...root.querySelectorAll<HTMLElement>('mat-button-toggle button')].find((b) => b.textContent?.trim() === 'Paid');
    paid?.click();
    harness.detectChanges();
    expect(text()).toContain('Paid GBP 1,000.00');
    http.expectNone(() => true);
  });

  it('has no claim action buttons (AC-65.4)', () => {
    const labels = [...root.querySelectorAll('button')].map((b) => b.textContent?.trim());
    for (const action of ['Pick up', 'Approve', 'Reopen', 'Take over']) expect(labels).not.toContain(action);
  });
});
