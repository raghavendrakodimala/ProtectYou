import { Component } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { Router, RouterOutlet, provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { Letter } from '../../../core/models/api.models';
import { LetterDialogComponent, LetterDialogData } from './letter-dialog.component';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.letter(CLAIM, 'l-1');

const LETTER: Letter = {
  id: 'l-1', templateKey: 'PaymentAdviceRepairer', recipientType: 'Repairer', recipientName: 'Northside Motors',
  channel: 'EmailSimulated', subject: 'Payment advice UK-MOT-000123', status: 'SentSimulated',
  body: 'Dear Northside Motors,\n\nWe have paid GBP 800.00.\n<script>alert(1)</script>',
  createdAt: '2026-12-13T10:05:00Z', triggerAuditEventId: 'e-7',
};

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-9', extensions: {} });

/**
 * Stands in for the History section: only its heading, `h2#py-history-title`, with the `tabindex="-1"` the
 * real template carries (T9.12b; D-19 no longer adds one, code audit T9.12b call 1).
 */
@Component({ selector: 'app-history-stub', template: '<h2 id="py-history-title" tabindex="-1">History</h2>' })
class HistoryStub {}

/** The page outlet the History section renders into. */
@Component({ selector: 'app-outlet-host', imports: [RouterOutlet], template: '<router-outlet />' })
class OutletHost {}

describe('LetterDialogComponent (D-19)', () => {
  let controller: HttpTestingController;
  let ref: MatDialogRef<LetterDialogComponent>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'claims/:claimNumber/history', component: HistoryStub }]),
        provideHttpClient(), provideHttpClientTesting(),
      ],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
  });

  /**
   * Gate stability ruling (T9.14b): CDK autoFocus moves the dialog's initial focus after the open animation,
   * so the test acts only once that focus has landed inside this dialog (a user cannot act sooner).
   */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async () => {
    const data: LetterDialogData = { claimNumber: CLAIM, letterId: 'l-1' };
    ref = LetterDialogComponent.open(TestBed.inject(MatDialog), data);
    TestBed.tick();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-letter-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const stable = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };

  it('reads E20 and shows every fact read-only, with channel, template, event and status from the catalogue', async () => {
    await open();
    expect(pane().querySelector('[aria-busy="true"]')).not.toBeNull();
    controller.expectOne(URL).flush(LETTER);
    await stable();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('View letter');
    const facts = [...pane().querySelectorAll('dt')].map((dt) => `${text(dt)}: ${text(dt.nextElementSibling)}`);
    expect(facts).toEqual([
      'Recipient: Northside Motors (Repairer)',
      'Channel: Email (simulated)',
      'Template: Repairer payment advice',
      'Subject: Payment advice UK-MOT-000123',
      'Event: Payment confirmed',
      'Sent: 13 Dec 2026, 10:05 UTC',
      'Status: Sent (simulated)',
    ]);
    expect(pane().querySelectorAll('input, textarea, [contenteditable]')).toHaveLength(0);
    expect([...pane().querySelectorAll('button, a')].map((b) => text(b))).toEqual(['Open History', 'Close']);
  });

  it('shows the body as stored, as text only, in a named, focusable scroll region', async () => {
    await open();
    controller.expectOne(URL).flush(LETTER);
    await stable();
    const body = pane().querySelector('.py-letter__body')!;
    expect(body.getAttribute('role')).toBe('region');
    expect(body.getAttribute('aria-label')).toBe('Letter text');
    expect(body.getAttribute('tabindex')).toBe('0');
    expect(body.textContent).toBe(LETTER.body);
    expect(body.querySelector('script')).toBeNull();
    expect(body.children).toHaveLength(0);
  });

  it('open() holds the configuration: 720 px, max 95vw, labelled by its title, default restoreFocus (code audit T9.12b call 2)', async () => {
    const dialog = TestBed.inject(MatDialog);
    const spy = vi.spyOn(dialog, 'open');
    await open();
    const config = spy.mock.calls[0][1]!;
    expect(spy.mock.calls[0][0]).toBe(LetterDialogComponent);
    expect(config).toEqual({
      data: { claimNumber: CLAIM, letterId: 'l-1' }, width: '720px', maxWidth: '95vw', ariaLabelledBy: 'py-letter-title',
    });
    expect(document.getElementById(ref.id)!.getAttribute('aria-labelledby')).toBe('py-letter-title');
    expect(text(document.getElementById('py-letter-title'))).toBe('View letter');
    controller.expectOne(URL).flush(LETTER);
  });

  it('"Open History" closes the dialog, opens the claim History section and focuses its heading', async () => {
    TestBed.createComponent(OutletHost);
    await open();
    controller.expectOne(URL).flush(LETTER);
    await stable();
    const link = pane().querySelector('.py-letter__history') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe(`/claims/${CLAIM}/history`);
    link.click();
    await stable();
    expect(TestBed.inject(Router).url).toBe(`/claims/${CLAIM}/history`);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    await stable();
    const heading = document.getElementById('py-history-title')!;
    expect(heading.getAttribute('tabindex')).toBe('-1');
    expect(document.activeElement).toBe(heading);
  });

  it('a 404 LETTER_NOT_FOUND shows the server detail verbatim, without "Check again"', async () => {
    await open();
    controller.expectOne(URL).flush(problem(404, 'LETTER_NOT_FOUND', 'No letter with this id on the claim.'),
      { status: 404, statusText: 'Not Found' });
    await stable();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('No letter with this id on the claim.');
    expect(pane().querySelector('.py-refusal-alert__action')).toBeNull();
    expect(pane().querySelector('.py-letter__history')).toBeNull();
  });

  describe('load errors (QH54-05)', () => {
    const cases: [string, (req: TestRequest) => void, string][] = [
      ['429 RATE_LIMITED', (req) => req.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'),
        { status: 429, statusText: 'Too Many Requests' }), 'Too many requests. Wait a moment and try again.'],
      ['504 REQUEST_TIMEOUT', (req) => req.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
        { status: 504, statusText: 'Gateway Timeout' }), 'The request took too long. Use Check again.'],
      ['a network failure', (req) => req.error(new ProgressEvent('error')), "Couldn't load this letter."],
    ];
    for (const [name, respond, message] of cases) {
      it(`${name} shows its message with "Check again", which reads E20 again`, async () => {
        await open();
        respond(controller.expectOne(URL));
        await stable();
        expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe(message);
        const checkAgain = pane().querySelector('.py-refusal-alert__action') as HTMLButtonElement;
        expect(text(checkAgain)).toBe('Check again');
        checkAgain.click();
        TestBed.tick();
        controller.expectOne(URL).flush(LETTER);
        await stable();
        expect(pane().querySelector('app-refusal-alert .py-refusal-alert')).toBeNull();
        expect(text(pane().querySelector('.py-letter__subject'))).toBe('Payment advice UK-MOT-000123');
      });
    }
  });
});
