import { Component, inject } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { Subject, config, firstValueFrom } from 'rxjs';
import { Router, RouterOutlet, provideRouter, withComponentInputBinding } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { LetterSummary, LetterTemplateKey } from '../../../core/models/api.models';
import { ClaimStore } from '../claim.store';
import { LetterDialogComponent } from '../dialogs/letter-dialog.component';
import { LettersSectionComponent } from './letters-section.component';

const CLAIM = 'UK-MOT-000123';
const LIST_URL = apiPaths.letters(CLAIM);

const letter = (overrides: Partial<LetterSummary> = {}): LetterSummary => ({
  id: 'l-1', templateKey: 'PaymentAdviceClaimant', recipientType: 'Claimant', recipientName: 'Jane Doe',
  subject: 'Payment advice UK-MOT-000123', createdAt: '2026-12-13T10:05:00Z', triggerAuditEventId: 'e-1', ...overrides,
});

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-9', extensions: {} });

@Component({
  standalone: true,
  imports: [LettersSectionComponent],
  providers: [ClaimStore],
  template: '<app-letters-section />',
})
class Frame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

describe('LettersSectionComponent (S-08g)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    controller.verify();
    vi.restoreAllMocks();
  });

  const render = async () => {
    const fixture = TestBed.createComponent(Frame);
    fixture.detectChanges();
    TestBed.tick();
    // The frame's store also reads E11 for the claim number; the section does not use it.
    controller.expectOne(apiPaths.claim(CLAIM)).flush({});
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };
  const loaded = async (rows: LetterSummary[]) => {
    const r = await render();
    controller.expectOne(LIST_URL).flush(rows);
    await r.fixture.whenStable();
    return r;
  };
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const cells = (root: HTMLElement) =>
    [...root.querySelectorAll('tbody tr')].map((tr) => [...tr.querySelectorAll('td')].slice(0, 5).map((td) => text(td)));

  it('marks the section opened, reads E19 and lists event, recipient, subject, sent time and status, newest first', async () => {
    const { fixture, root } = await render();
    expect(fixture.componentInstance.store.openedSections().has('letters')).toBe(true);
    expect(root.querySelector('[aria-busy="true"]')).not.toBeNull();
    controller.expectOne(LIST_URL).flush([
      letter({ id: 'l-0', templateKey: 'Approved', subject: 'Your claim UK-MOT-000123 is approved', createdAt: '2026-12-11T14:22:00Z' }),
      letter(),
    ]);
    await fixture.whenStable();
    expect(text(root.querySelector('h2'))).toBe('Letters (simulated email)');
    expect([...root.querySelectorAll('th')].map((th) => text(th)))
      .toEqual(['Event', 'Recipient', 'Subject', 'Sent (UTC)', 'Status', 'Actions']);
    expect(cells(root)).toEqual([
      ['Payment confirmed', 'Jane Doe (Claimant)', 'Payment advice UK-MOT-000123', '13 Dec 2026, 10:05', 'Sent (simulated)'],
      ['Claim approved', 'Jane Doe (Claimant)', 'Your claim UK-MOT-000123 is approved', '11 Dec 2026, 14:22', 'Sent (simulated)'],
    ]);
  });

  it('reads the Event column from claim.sections.letters.event.<TemplateKey> for every template (E-T9.01a)', async () => {
    const expected: Record<LetterTemplateKey, string> = {
      Approved: 'Claim approved', Declined: 'Claim declined',
      PaymentAdviceClaimant: 'Payment confirmed', PaymentAdviceRepairer: 'Payment confirmed',
    };
    const keys = Object.keys(expected) as LetterTemplateKey[];
    const { root } = await loaded(keys.map((templateKey, i) =>
      letter({ id: `l-${i}`, templateKey, createdAt: `2026-12-1${9 - i}T10:00:00Z`,
        recipientType: templateKey === 'PaymentAdviceRepairer' ? 'Repairer' : 'Claimant' })));
    expect([...root.querySelectorAll('.py-letters__event')].map((td) => text(td))).toEqual(keys.map((k) => expected[k]));
    expect(text(root.querySelectorAll('.py-letters__recipient')[3])).toBe('Jane Doe (Repairer)');
  });

  it('View opens D-19 with only the claim number and letter id as data; no resend, edit or delete', async () => {
    const helper = vi.spyOn(LetterDialogComponent, 'open');
    const open = vi.spyOn(TestBed.inject(MatDialog), 'open').mockReturnValue({ afterClosed: () => new Subject() } as never);
    const { root } = await loaded([letter()]);
    const view = root.querySelector('.py-letters__view') as HTMLButtonElement;
    expect(text(view)).toBe('View');
    expect(view.getAttribute('aria-label')).toBe('View Payment advice UK-MOT-000123');
    expect(root.querySelectorAll('tbody button')).toHaveLength(1);
    view.click();
    expect(open).toHaveBeenCalledWith(LetterDialogComponent, expect.objectContaining({
      data: { claimNumber: CLAIM, letterId: 'l-1' },
    }));
    // Only through the D-19 helper (code audit T9.12b call 2).
    expect(helper).toHaveBeenCalledWith(TestBed.inject(MatDialog), { claimNumber: CLAIM, letterId: 'l-1' });
  });

  it('when D-19 closes, focus returns to the row\'s View button (code audit T9.12b, T9.14a item 10)', async () => {
    const { fixture, root } = await loaded([letter()]);
    const view = root.querySelector('.py-letters__view') as HTMLButtonElement;
    view.focus();
    view.click();
    TestBed.tick();
    const dialog = TestBed.inject(MatDialog);
    expect(dialog.openDialogs).toHaveLength(1);
    controller.expectOne(apiPaths.letter(CLAIM, 'l-1')).flush({
      ...letter(), channel: 'EmailSimulated', body: 'Dear Jane', status: 'SentSimulated',
    });
    await fixture.whenStable();
    const allClosed = firstValueFrom(dialog.afterAllClosed);
    dialog.openDialogs[0].close();
    await allClosed;
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(document.activeElement).toBe(view);
    });
  });

  it('shows the empty text when there are no letters', async () => {
    const { root } = await loaded([]);
    expect(text(root.querySelector('.py-letters__empty'))).toBe('No letters yet.');
  });

  describe('load errors (QH54-05)', () => {
    const cases: [string, (req: TestRequest) => void, string][] = [
      ['429 RATE_LIMITED', (req) => req.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'),
        { status: 429, statusText: 'Too Many Requests' }), 'Too many requests. Wait a moment and try again.'],
      ['504 REQUEST_TIMEOUT', (req) => req.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
        { status: 504, statusText: 'Gateway Timeout' }), 'The request took too long. Use Check again.'],
      ['a network failure', (req) => req.error(new ProgressEvent('error')), "Couldn't load the letters."],
    ];
    for (const [name, respond, message] of cases) {
      it(`${name} shows its message with "Check again", which reads E19 again`, async () => {
        const { fixture, root } = await render();
        respond(controller.expectOne(LIST_URL));
        await fixture.whenStable();
        const alert = root.querySelector('app-refusal-alert')!;
        expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe(message);
        const checkAgain = alert.querySelector('.py-refusal-alert__action') as HTMLButtonElement;
        expect(text(checkAgain)).toBe('Check again');
        checkAgain.click();
        TestBed.tick();
        controller.expectOne(LIST_URL).flush([letter()]);
        await fixture.whenStable();
        expect(root.querySelector('app-refusal-alert')).toBeNull();
        expect(cells(root)).toHaveLength(1);
      });
    }

    it('a refusal that cannot be checked again shows its detail without the action', async () => {
      const { fixture, root } = await render();
      controller.expectOne(LIST_URL).flush(problem(403, 'ROLE_NOT_PERMITTED', 'Not allowed.'), { status: 403, statusText: 'Forbidden' });
      await fixture.whenStable();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('Not allowed.');
      expect(root.querySelector('.py-refusal-alert__action')).toBeNull();
    });
  });
});

/** The Letters route: its own store, as the claim page gives one, and only the Letters section. */
@Component({
  standalone: true,
  imports: [LettersSectionComponent],
  providers: [ClaimStore],
  template: '<app-letters-section />',
})
class LettersRoute {
  constructor() {
    inject(ClaimStore).claimNumber.set(CLAIM);
  }
}

/** Stands in for the History section: only its heading, as the real template renders it. */
@Component({ selector: 'app-history-stub', template: '<h2 id="py-history-title" tabindex="-1">History</h2>' })
class HistoryStub {}

/** The page outlet. */
@Component({ selector: 'app-outlet-host', imports: [RouterOutlet], template: '<router-outlet />' })
class OutletHost {}

describe('LettersSectionComponent: D-19 focus lifetime (code audit T9.18 F1)', () => {
  let controller: HttpTestingController;
  let unhandled: unknown[];
  let previous: typeof config.onUnhandledError;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'claims/:claimNumber/letters', component: LettersRoute },
          { path: 'claims/:claimNumber/history', component: HistoryStub },
        ], withComponentInputBinding()),
        provideHttpClient(), provideHttpClientTesting(),
      ],
    });
    controller = TestBed.inject(HttpTestingController);
    // An error thrown in a subscriber (such as NG0911 from a render hook on a destroyed view) lands here.
    unhandled = [];
    previous = config.onUnhandledError;
    config.onUnhandledError = (error) => unhandled.push(error);
  });

  afterEach(() => {
    config.onUnhandledError = previous;
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
  });

  const stable = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };

  it('Letters → D-19 → "Open History" completes with no error and focus on the History heading', async () => {
    const host = TestBed.createComponent(OutletHost);
    const router = TestBed.inject(Router);
    await router.navigateByUrl(`/claims/${CLAIM}/letters`);
    host.detectChanges();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush({});
    controller.expectOne(LIST_URL).flush([letter()]);
    await host.whenStable();
    const view = (host.nativeElement as HTMLElement).querySelector('.py-letters__view') as HTMLButtonElement;
    view.focus();
    view.click();
    TestBed.tick();
    const dialog = TestBed.inject(MatDialog);
    const ref = dialog.openDialogs[0];
    controller.expectOne(apiPaths.letter(CLAIM, 'l-1')).flush({
      ...letter(), channel: 'EmailSimulated', body: 'Dear Jane', status: 'SentSimulated',
    });
    await stable();
    const closed = firstValueFrom(ref.afterClosed());
    (document.querySelector('.cdk-overlay-container .py-letter__history') as HTMLAnchorElement).click();
    await closed;
    await vi.waitFor(async () => {
      await stable();
      expect(router.url).toBe(`/claims/${CLAIM}/history`);
      expect((host.nativeElement as HTMLElement).querySelector('app-letters-section')).toBeNull();
      expect(document.activeElement).toBe(document.getElementById('py-history-title'));
    });
    await stable();
    expect(unhandled).toEqual([]);
  });
});
