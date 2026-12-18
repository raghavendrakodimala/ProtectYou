import { Component, signal } from '@angular/core';
import { HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../core/api/api-paths';
import { CommandOutcome, CommandState, CommandSubmission } from '../../core/command/command-submission';
import { IDEMPOTENCY_KEY_HEADER } from '../../core/command/idempotency';
import { FileNoteRequest } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';
import { problemInterceptor } from '../../core/session/problem.interceptor';
import { UnknownOutcomeComponent, UnknownOutcomeSource } from './unknown-outcome.component';

const TIMEOUT: Refusal = {
  code: 'REQUEST_TIMEOUT', status: 504, traceId: '00-4bf92f3577b34da6-01', extensions: {},
  detail: 'The request took too long. It may or may not have been completed; use Check again to see the current state.',
};

/** A submission whose state the spec sets directly (the display reads only these members). */
class FakeSubmission implements UnknownOutcomeSource {
  readonly stateSignal = signal<CommandState>('unknownOutcome');
  readonly outcomeTraceIdSignal = signal<string | null>(null);
  readonly state = this.stateSignal.asReadonly();
  readonly outcomeTraceId = this.outcomeTraceIdSignal.asReadonly();
  resolve: (outcome: CommandOutcome<unknown>) => void = () => undefined;
  retries = 0;
  retry<T>(): Promise<CommandOutcome<T>> {
    this.retries++;
    this.stateSignal.set('inFlight');
    return new Promise<CommandOutcome<T>>((resolve) => {
      this.resolve = (outcome) => resolve(outcome as CommandOutcome<T>);
    });
  }
}

@Component({
  standalone: true,
  imports: [UnknownOutcomeComponent],
  template: '<app-unknown-outcome [submission]="submission" [traceId]="traceId()" (checked)="outcomes.push($event)" />',
})
class Host {
  submission: UnknownOutcomeSource = new FakeSubmission();
  readonly traceId = signal<string | null>(null);
  readonly outcomes: CommandOutcome<unknown>[] = [];
}

describe('UnknownOutcomeComponent (SQ-11, R1-9, R1-12, R1-14, R2-3)', () => {
  const render = async (setup: (host: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      host: fixture.componentInstance,
      root,
      status: () => root.querySelector('[role="status"]') as HTMLElement | null,
      button: () => root.querySelector('.py-unknown-outcome__check') as HTMLButtonElement | null,
    };
  };

  it('shows "Outcome not known yet." in a role="status" block with a "Check status" button, never the 504 detail', async () => {
    const fake = new FakeSubmission();
    fake.outcomeTraceIdSignal.set(TIMEOUT.traceId);
    const { root, status, button } = await render((h) => (h.submission = fake));
    expect(status()!.querySelector('.py-unknown-outcome__message')?.textContent).toBe('Outcome not known yet.');
    expect(button()!.textContent?.trim()).toBe('Check status');
    expect(root.textContent).not.toContain(TIMEOUT.detail);
    expect(root.textContent).not.toContain('Check again');
  });

  it('never shows a 500 INTERNAL_ERROR detail as its message either', async () => {
    const fake = new FakeSubmission();
    fake.outcomeTraceIdSignal.set(TIMEOUT.traceId);
    const { root, status } = await render((h) => (h.submission = fake));
    expect(status()!.querySelector('.py-unknown-outcome__message')?.textContent).toBe('Outcome not known yet.');
    expect(root.textContent).not.toContain('Something went wrong.');
  });

  it('shows the reference line only when a trace id exists (input, else the submission outcomeTraceId)', async () => {
    const withInput = await render((h) => h.traceId.set('00-trace-input-01'));
    expect(withInput.status()!.querySelector('.py-unknown-outcome__reference')?.textContent)
      .toBe('Reference: 00-trace-input-01');
    withInput.fixture.destroy();

    const fake = new FakeSubmission();
    fake.outcomeTraceIdSignal.set(TIMEOUT.traceId);
    const fromSubmission = await render((h) => (h.submission = fake));
    expect(fromSubmission.status()!.querySelector('.py-unknown-outcome__reference')?.textContent)
      .toBe(`Reference: ${TIMEOUT.traceId}`);
    fromSubmission.fixture.destroy();

    const both = new FakeSubmission();
    both.outcomeTraceIdSignal.set(TIMEOUT.traceId);
    const inputFirst = await render((h) => {
      h.submission = both;
      h.traceId.set('00-trace-input-01');
    });
    expect(inputFirst.status()!.querySelector('.py-unknown-outcome__reference')?.textContent)
      .toBe('Reference: 00-trace-input-01');
    inputFirst.fixture.destroy();

    const none = await render();
    expect(none.status()!.querySelector('.py-unknown-outcome__reference')).toBeNull();
  });

  it('Check status calls retry(); while it runs the button is disabled and reads "Checking…" outside the status message', async () => {
    const fake = new FakeSubmission();
    const { fixture, host, status, button } = await render((h) => (h.submission = fake));
    button()!.click();
    button()!.click(); // a second press while checking is ignored
    await fixture.whenStable();
    expect(fake.retries).toBe(1);
    expect(button()!.disabled).toBe(true);
    expect(button()!.getAttribute('aria-busy')).toBe('true');
    expect(button()!.textContent?.trim()).toBe('Checking…');
    expect(button()!.querySelector('mat-progress-spinner')?.getAttribute('aria-hidden')).toBe('true');
    expect(status()!.textContent).not.toContain('Checking…');
    expect(status()!.textContent).toContain('Outcome not known yet.');

    fake.stateSignal.set('succeeded');
    fake.resolve({ state: 'succeeded', body: null, response: null as never });
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
    expect(host.outcomes.map((o) => o.state)).toEqual(['succeeded']);
    expect(status()).toBeNull(); // the outcome is known: the display is gone
  });

  it('renders nothing while the outcome is known', async () => {
    const fake = new FakeSubmission();
    fake.stateSignal.set('idle');
    const { status, button } = await render((h) => (h.submission = fake));
    expect(status()).toBeNull();
    expect(button()).toBeNull();
  });

  describe('bound to a real CommandSubmission', () => {
    let controller: HttpTestingController;

    beforeEach(() => {
      TestBed.configureTestingModule({
        providers: [
          provideHttpClient(withInterceptors([problemInterceptor])),
          provideHttpClientTesting(),
          provideRouter([]),
          CommandSubmission,
        ],
      });
      controller = TestBed.inject(HttpTestingController);
    });

    afterEach(() => controller.verify());

    const fail = async (respond: (req: ReturnType<HttpTestingController['expectOne']>) => void) => {
      const submission = TestBed.inject(CommandSubmission);
      const url = apiPaths.notes('UK-MOT-000123');
      const done = submission.submit({ kind: 'append', url, body: { text: 'Called the repairer.' } });
      respond(controller.expectOne(url));
      expect((await done).state).toBe('unknownOutcome');
      return render((h) => (h.submission = submission));
    };

    it('a 504 with a problem body shows "Reference: {traceId}" from the response', async () => {
      const { status } = await fail((req) =>
        req.flush({ type: 'about:blank', title: 'Request timeout', ...TIMEOUT },
          { status: 504, statusText: 'Gateway Timeout', headers: { 'Content-Type': 'application/problem+json' } }));
      expect(status()!.querySelector('.py-unknown-outcome__message')?.textContent).toBe('Outcome not known yet.');
      expect(status()!.querySelector('.py-unknown-outcome__reference')?.textContent).toBe(`Reference: ${TIMEOUT.traceId}`);
      expect(status()!.textContent).not.toContain(TIMEOUT.detail);
    });

    it('status 0 (no response) shows no reference line', async () => {
      const { status } = await fail((req) =>
        req.error(new ProgressEvent('error'), { status: 0, statusText: '' } as Partial<HttpErrorResponse>));
      expect(status()!.querySelector('.py-unknown-outcome__message')?.textContent).toBe('Outcome not known yet.');
      expect(status()!.querySelector('.py-unknown-outcome__reference')).toBeNull();
    });

    it('Check status sends the same instruction again with the same idempotency key', async () => {
      const submission = TestBed.inject(CommandSubmission);
      const url = apiPaths.notes('UK-MOT-000123');
      const body: FileNoteRequest = { text: 'Called the repairer.' };
      const first = submission.submit({ kind: 'append', url, body });
      const sent = controller.expectOne(url);
      const key = sent.request.headers.get(IDEMPOTENCY_KEY_HEADER);
      sent.error(new ProgressEvent('error'), { status: 0, statusText: '' } as Partial<HttpErrorResponse>);
      expect((await first).state).toBe('unknownOutcome');

      const { fixture, host, button } = await render((h) => (h.submission = submission));
      button()!.click();
      const again = controller.expectOne(url);
      expect(again.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
      expect(again.request.body).toEqual(body);
      again.flush({}, { status: 201, statusText: 'Created' });
      await fixture.whenStable();
      await fixture.whenStable();
      expect(host.outcomes.map((o) => o.state)).toEqual(['succeeded']);
      expect(submission.state()).toBe('succeeded');
    });

    it('a 500 INTERNAL_ERROR shows the display with its reference, no detail, no snackbar; Check status resends with the same key (T9.05c)', async () => {
      const INTERNAL: Refusal = {
        code: 'INTERNAL_ERROR', status: 500, traceId: 't-500', extensions: {},
        detail: 'Something went wrong. Try again.',
      };
      const open = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
      const submission = TestBed.inject(CommandSubmission);
      const url = apiPaths.notes('UK-MOT-000123');
      const body: FileNoteRequest = { text: 'Called the repairer.' };
      const first = submission.submit({ kind: 'append', url, body });
      const sent = controller.expectOne(url);
      const key = sent.request.headers.get(IDEMPOTENCY_KEY_HEADER);
      sent.flush({ type: 'about:blank', title: 'Internal error', ...INTERNAL },
        { status: 500, statusText: 'Internal Server Error', headers: { 'Content-Type': 'application/problem+json' } });
      expect((await first).state).toBe('unknownOutcome');

      const { fixture, host, root, status, button } = await render((h) => (h.submission = submission));
      expect(status()!.querySelector('.py-unknown-outcome__message')?.textContent).toBe('Outcome not known yet.');
      expect(status()!.querySelector('.py-unknown-outcome__reference')?.textContent).toBe('Reference: t-500');
      expect(root.textContent).not.toContain(INTERNAL.detail);
      expect(open).not.toHaveBeenCalled();
      expect(document.querySelector('mat-snack-bar-container, .mat-mdc-snack-bar-container')).toBeNull();

      button()!.click();
      const again = controller.expectOne(url);
      expect(again.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
      expect(again.request.body).toEqual(body);
      again.flush({}, { status: 201, statusText: 'Created' });
      await fixture.whenStable();
      await fixture.whenStable();
      expect(host.outcomes.map((o) => o.state)).toEqual(['succeeded']);
      expect(open).not.toHaveBeenCalled();
    });
  });
});
