import { HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../api/api-paths';
import { ClaimSummary, FileNoteRequest, PaymentRequest } from '../models/api.models';
import { problemInterceptor } from '../session/problem.interceptor';
import { CommandRequest, CommandSubmission, ERRORS_SHOWN_IN_PLACE, classifyFailure, classifyReadFailure } from './command-submission';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER, ifMatchValue, newIdempotencyKey } from './idempotency';

const CLAIM = 'UK-MOT-000123';
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;
const PROBLEM = { 'Content-Type': 'application/problem+json' };

/** Only the members these specs read; the rest of the summary is not under test here. */
const SUMMARY = { claimNumber: CLAIM, version: 11 } as ClaimSummary;

const PAYMENT: PaymentRequest = {
  costType: 'Indemnity', payeeType: 'Claimant', payeeId: '44444444-4444-4444-4444-444444444444',
  expenseLabel: null, grossAmount: '800.00', retryOfPaymentNumber: null,
};

const paymentRequest = (baseVersion = 10): CommandRequest<PaymentRequest> => ({
  kind: 'command',
  url: apiPaths.payments(CLAIM),
  body: PAYMENT,
  baseVersion,
});

const NOTE: FileNoteRequest = { text: 'Called the repairer about the estimate.' };
const noteRequest: CommandRequest<FileNoteRequest> = { kind: 'append', url: apiPaths.notes(CLAIM), body: NOTE };

describe('idempotency', () => {
  it('creates a new random UUID for each instruction', () => {
    const a = newIdempotencyKey();
    const b = newIdempotencyKey();
    expect(a).toMatch(UUID);
    expect(b).toMatch(UUID);
    expect(a).not.toBe(b);
  });

  it('writes the claim version as a quoted entity tag', () => {
    expect(ifMatchValue(12)).toBe('"12"');
  });
});

describe('CommandSubmission', () => {
  let cmd: CommandSubmission;
  let controller: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
        CommandSubmission,
      ],
    });
    cmd = TestBed.inject(CommandSubmission);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  const expectPost = (url: string): TestRequest => {
    const req = controller.expectOne(url);
    expect(req.request.method).toBe('POST');
    return req;
  };
  const keyOf = (req: TestRequest): string | null => req.request.headers.get(IDEMPOTENCY_KEY_HEADER);
  const networkError = (req: TestRequest) => req.error(new ProgressEvent('error'), { status: 0, statusText: '' });
  const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
    req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-1' },
      { status, statusText: 'Error', headers: PROBLEM });

  it('starts idle with no key', () => {
    expect(cmd.state()).toBe('idle');
    expect(cmd.idempotencyKey()).toBeNull();
    expect(cmd.outcomeTraceId()).toBeNull();
    expect(cmd.isBusy()).toBe(false);
    expect(cmd.canRetry()).toBe(false);
  });

  it('sends a versioned command with Idempotency-Key and If-Match "{baseVersion}", and returns the body', async () => {
    const done = cmd.submit<ClaimSummary>(paymentRequest(10));
    expect(cmd.state()).toBe('inFlight');
    expect(cmd.isBusy()).toBe(true);
    const req = expectPost(apiPaths.payments(CLAIM));
    expect(keyOf(req)).toMatch(UUID);
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"10"');
    expect(req.request.body).toEqual(paymentRequest().body);
    req.flush(SUMMARY, { status: 201, statusText: 'Created', headers: { ETag: '"11"' } });

    const outcome = await done;
    expect(outcome.state).toBe('succeeded');
    if (outcome.state !== 'succeeded') return;
    expect(outcome.body).toEqual(SUMMARY);
    expect(outcome.response.status).toBe(201);
    expect(outcome.response.headers.get('ETag')).toBe('"11"');
    expect(cmd.state()).toBe('succeeded');
    expect(cmd.isBusy()).toBe(false);
  });

  it('sends an append with Idempotency-Key and no If-Match', async () => {
    const done = cmd.submit(noteRequest);
    const req = expectPost(apiPaths.notes(CLAIM));
    expect(keyOf(req)).toMatch(UUID);
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    req.flush({}, { status: 201, statusText: 'Created' });
    expect((await done).state).toBe('succeeded');
  });

  it('after a network failure keeps the key, offers only Check again, and retries with the same key and body (SQ-11)', async () => {
    const first = cmd.submit(paymentRequest(10));
    const lost = expectPost(apiPaths.payments(CLAIM));
    const key = keyOf(lost);
    networkError(lost);

    expect(await first).toEqual({ state: 'unknownOutcome', traceId: null });
    expect(cmd.state()).toBe('unknownOutcome');
    expect(cmd.canRetry()).toBe(true);
    expect(cmd.idempotencyKey()).toBe(key);
    expect(cmd.refusal()).toBeNull();
    expect(cmd.outcomeTraceId()).toBeNull();

    const again = cmd.retry<ClaimSummary>();
    const replay = expectPost(apiPaths.payments(CLAIM));
    expect(keyOf(replay)).toBe(key);
    expect(replay.request.headers.get(IF_MATCH_HEADER)).toBe('"10"');
    expect(replay.request.body).toEqual(paymentRequest().body);
    replay.flush(SUMMARY, { status: 201, statusText: 'Created', headers: { ETag: '"11"' } });

    const outcome = await again;
    expect(outcome.state).toBe('succeeded');
    expect(cmd.canRetry()).toBe(false);
  });

  it('keeps the same key over several lost responses', async () => {
    const first = cmd.submit(paymentRequest());
    const a = expectPost(apiPaths.payments(CLAIM));
    networkError(a);
    await first;
    const second = cmd.retry();
    const b = expectPost(apiPaths.payments(CLAIM));
    networkError(b);
    await second;
    const third = cmd.retry();
    const c = expectPost(apiPaths.payments(CLAIM));
    expect(keyOf(b)).toBe(keyOf(a));
    expect(keyOf(c)).toBe(keyOf(a));
    c.flush(SUMMARY, { status: 201, statusText: 'Created' });
    await third;
  });

  it('never sends a new submission while the outcome is unknown, and keeps the key at the confirm step', async () => {
    const first = cmd.submit(paymentRequest());
    const lost = expectPost(apiPaths.payments(CLAIM));
    const key = keyOf(lost);
    networkError(lost);
    await first;

    const blocked = await cmd.submit(paymentRequest());
    expect(blocked).toEqual({ state: 'unknownOutcome', traceId: null });
    controller.expectNone(apiPaths.payments(CLAIM));
    expect(cmd.startInstruction()).toBe(key);
    cmd.reset();
    expect(cmd.idempotencyKey()).toBe(key);
    expect(cmd.state()).toBe('unknownOutcome');
  });

  it('treats an error response without a typed refusal as an unknown outcome', async () => {
    const done = cmd.submit(paymentRequest());
    expectPost(apiPaths.payments(CLAIM)).flush('Bad gateway', { status: 502, statusText: 'Bad Gateway' });
    expect((await done).state).toBe('unknownOutcome');
    expect(cmd.canRetry()).toBe(true);
  });

  it('uses a new key for a new instruction after a success', async () => {
    const first = cmd.submit(noteRequest);
    const a = expectPost(apiPaths.notes(CLAIM));
    a.flush({}, { status: 201, statusText: 'Created' });
    await first;
    expect(cmd.idempotencyKey()).toBeNull();

    const second = cmd.submit(noteRequest);
    const b = expectPost(apiPaths.notes(CLAIM));
    expect(keyOf(b)).toMatch(UUID);
    expect(keyOf(b)).not.toBe(keyOf(a));
    b.flush({}, { status: 201, statusText: 'Created' });
    await second;
  });

  it('holds a refusal as a typed Refusal, and the next instruction gets a new key', async () => {
    const first = cmd.submit(paymentRequest(10));
    const a = expectPost(apiPaths.payments(CLAIM));
    refuse(a, 409, 'PAYMENT_EXCEEDS_OUTSTANDING', 'The payment is more than the outstanding reserve.');
    const outcome = await first;

    expect(outcome.state).toBe('refused');
    expect(cmd.state()).toBe('refused');
    expect(cmd.canRetry()).toBe(false);
    expect(cmd.refusal()?.code).toBe('PAYMENT_EXCEEDS_OUTSTANDING');
    expect(cmd.refusal()?.detail).toBe('The payment is more than the outstanding reserve.');
    expect(cmd.idempotencyKey()).toBeNull();

    const second = cmd.submit(paymentRequest(10));
    expect(cmd.refusal()).toBeNull();
    const b = expectPost(apiPaths.payments(CLAIM));
    expect(keyOf(b)).not.toBe(keyOf(a));
    b.flush(SUMMARY, { status: 201, statusText: 'Created' });
    await second;
  });

  it('creates the key when the confirm step is reached and sends that key', async () => {
    const key = cmd.startInstruction();
    expect(key).toMatch(UUID);
    expect(cmd.idempotencyKey()).toBe(key);
    const done = cmd.submit(paymentRequest());
    const req = expectPost(apiPaths.payments(CLAIM));
    expect(keyOf(req)).toBe(key);
    req.flush(SUMMARY, { status: 201, statusText: 'Created' });
    await done;
  });

  it('a new confirm step after a finished instruction creates a new key', async () => {
    const first = cmd.startInstruction();
    const done = cmd.submit(paymentRequest());
    expectPost(apiPaths.payments(CLAIM)).flush(SUMMARY, { status: 201, statusText: 'Created' });
    await done;
    const second = cmd.startInstruction();
    expect(second).not.toBe(first);
    expect(cmd.state()).toBe('idle');
  });

  it('ignores further activations while a request is in flight (one request, one shared outcome)', async () => {
    const a = cmd.submit(paymentRequest());
    const b = cmd.submit(paymentRequest());
    expect(cmd.startInstruction()).toBe(cmd.idempotencyKey());
    const req = expectPost(apiPaths.payments(CLAIM));
    req.flush(SUMMARY, { status: 201, statusText: 'Created' });
    expect(await b).toBe(await a);
  });

  it('refuses retry() unless the outcome is unknown', async () => {
    await expect(cmd.retry()).rejects.toThrow();
    controller.expectNone(apiPaths.payments(CLAIM));
  });

  it('marks command and append requests with ERRORS_SHOWN_IN_PLACE (R1-12)', async () => {
    const a = cmd.submit(paymentRequest());
    const command = expectPost(apiPaths.payments(CLAIM));
    expect(command.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    command.flush(SUMMARY, { status: 201, statusText: 'Created' });
    await a;
    const b = cmd.submit(noteRequest);
    const append = expectPost(apiPaths.notes(CLAIM));
    expect(append.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    append.flush({}, { status: 201, statusText: 'Created' });
    await b;
  });

  describe('H54 failures, never retried automatically (fake timers)', () => {
    beforeEach(() => vi.useFakeTimers());
    afterEach(() => vi.useRealTimers());

    it('429 RATE_LIMITED on a command: refused with the detail, keeps the key, and the ordinary retry reuses it', async () => {
      const first = cmd.submit(paymentRequest(10));
      const a = expectPost(apiPaths.payments(CLAIM));
      const key = keyOf(a);
      refuse(a, 429, 'RATE_LIMITED', 'Too many requests. Wait a moment, then try again.');
      const outcome = await first;

      expect(outcome.state).toBe('refused');
      expect(cmd.state()).toBe('refused');
      expect(cmd.refusal()?.code).toBe('RATE_LIMITED');
      expect(cmd.refusal()?.detail).toBe('Too many requests. Wait a moment, then try again.');
      expect(cmd.idempotencyKey()).toBe(key);
      expect(cmd.canRetry()).toBe(false);

      await vi.advanceTimersByTimeAsync(120_000);
      controller.expectNone(apiPaths.payments(CLAIM));

      const second = cmd.submit(paymentRequest(10));
      const b = expectPost(apiPaths.payments(CLAIM));
      expect(keyOf(b)).toBe(key);
      b.flush(SUMMARY, { status: 201, statusText: 'Created' });
      expect((await second).state).toBe('succeeded');
    });

    it('504 REQUEST_TIMEOUT on a command: unknown outcome; retry() ("Check status") reuses the key', async () => {
      const first = cmd.submit(paymentRequest(10));
      const a = expectPost(apiPaths.payments(CLAIM));
      const key = keyOf(a);
      refuse(a, 504, 'REQUEST_TIMEOUT', 'The request took too long.');

      expect(await first).toEqual({ state: 'unknownOutcome', traceId: 'trace-1' });
      expect(cmd.state()).toBe('unknownOutcome');
      expect(cmd.refusal()).toBeNull();
      expect(cmd.outcomeTraceId()).toBe('trace-1');
      expect(cmd.canRetry()).toBe(true);
      expect(cmd.idempotencyKey()).toBe(key);

      await vi.advanceTimersByTimeAsync(120_000);
      controller.expectNone(apiPaths.payments(CLAIM));

      const again = cmd.retry();
      const b = expectPost(apiPaths.payments(CLAIM));
      expect(keyOf(b)).toBe(key);
      b.flush(SUMMARY, { status: 201, statusText: 'Created' });
      expect((await again).state).toBe('succeeded');
    });

    it('500 INTERNAL_ERROR on a command: unknown outcome; retry() reuses the key', async () => {
      const first = cmd.submit(paymentRequest(10));
      const a = expectPost(apiPaths.payments(CLAIM));
      const key = keyOf(a);
      refuse(a, 500, 'INTERNAL_ERROR', 'Something went wrong. Try again.');

      expect(await first).toEqual({ state: 'unknownOutcome', traceId: 'trace-1' });
      expect(cmd.outcomeTraceId()).toBe('trace-1');
      expect(cmd.canRetry()).toBe(true);
      expect(cmd.idempotencyKey()).toBe(key);

      await vi.advanceTimersByTimeAsync(120_000);
      controller.expectNone(apiPaths.payments(CLAIM));

      const again = cmd.retry();
      const b = expectPost(apiPaths.payments(CLAIM));
      expect(keyOf(b)).toBe(key);
      b.flush(SUMMARY, { status: 201, statusText: 'Created' });
      await again;
    });

    it('any other typed refusal on a command: refused and the key is dropped, nothing resent', async () => {
      const first = cmd.submit(paymentRequest(10));
      refuse(expectPost(apiPaths.payments(CLAIM)), 412, 'STALE_VERSION', 'Updated by someone else.');
      expect((await first).state).toBe('refused');
      expect(cmd.idempotencyKey()).toBeNull();
      await vi.advanceTimersByTimeAsync(120_000);
      controller.expectNone(apiPaths.payments(CLAIM));
    });
  });

  describe('outcomeTraceId (R1-9)', () => {
    const timeOut = async (): Promise<void> => {
      const first = cmd.submit(paymentRequest(10));
      refuse(expectPost(apiPaths.payments(CLAIM)), 504, 'REQUEST_TIMEOUT', 'The request took too long.');
      await first;
      expect(cmd.outcomeTraceId()).toBe('trace-1');
    };

    it('is cleared by every send ("Check status" included) and stays null after a success', async () => {
      await timeOut();
      const again = cmd.retry();
      expect(cmd.outcomeTraceId()).toBeNull();
      expectPost(apiPaths.payments(CLAIM)).flush(SUMMARY, { status: 201, statusText: 'Created' });
      await again;
      expect(cmd.outcomeTraceId()).toBeNull();
    });

    it('a repeat lost without a response leaves no trace id', async () => {
      await timeOut();
      const again = cmd.retry();
      networkError(expectPost(apiPaths.payments(CLAIM)));
      expect(await again).toEqual({ state: 'unknownOutcome', traceId: null });
      expect(cmd.outcomeTraceId()).toBeNull();
    });

    it('stays with the open instruction while its outcome is unknown; startInstruction() and reset() then clear it', async () => {
      await timeOut();
      const key = cmd.idempotencyKey();
      expect(cmd.startInstruction()).toBe(key); // the open instruction keeps its key and its reference
      cmd.reset();
      expect(cmd.outcomeTraceId()).toBe('trace-1');

      const again = cmd.retry();
      refuse(expectPost(apiPaths.payments(CLAIM)), 412, 'STALE_VERSION', 'Updated by someone else.');
      expect((await again).state).toBe('refused');
      expect(cmd.outcomeTraceId()).toBeNull();
      cmd.startInstruction();
      expect(cmd.outcomeTraceId()).toBeNull();
      cmd.reset();
      expect(cmd.outcomeTraceId()).toBeNull();
    });
  });

  it('reset() discards a finished instruction', async () => {
    const done = cmd.submit(noteRequest);
    refuse(expectPost(apiPaths.notes(CLAIM)), 422, 'TEXT_LENGTH_INVALID', 'The note is too long.');
    await done;
    cmd.reset();
    expect(cmd.state()).toBe('idle');
    expect(cmd.refusal()).toBeNull();
    expect(cmd.idempotencyKey()).toBeNull();
  });
});

const refusalWith = (status: number, code: string) => ({ code, status, detail: `Detail of ${code}.`, traceId: 't', extensions: {} });
const typedError = (status: number, code: string) => new HttpErrorResponse({ status, error: refusalWith(status, code) });
const untypedErrors = (): unknown[] => [
  new HttpErrorResponse({ status: 0, error: new ProgressEvent('error') }),
  new HttpErrorResponse({ status: 502, error: 'Bad gateway' }),
  new HttpErrorResponse({ status: 504, error: 'Gateway timeout' }),
  new TypeError('failed'),
];

describe('classifyFailure', () => {
  it('reads 429 RATE_LIMITED as refused, keeping the key', () => {
    expect(classifyFailure(typedError(429, 'RATE_LIMITED')))
      .toEqual({ kind: 'refused', refusal: refusalWith(429, 'RATE_LIMITED'), keepsKey: true });
  });

  it('reads 504 REQUEST_TIMEOUT on a state-changing request as an unknown outcome', () => {
    expect(classifyFailure(typedError(504, 'REQUEST_TIMEOUT'))).toEqual({ kind: 'unknownOutcome', traceId: 't' });
  });

  it('reads 500 INTERNAL_ERROR on a state-changing request as an unknown outcome', () => {
    expect(classifyFailure(typedError(500, 'INTERNAL_ERROR'))).toEqual({ kind: 'unknownOutcome', traceId: 't' });
  });

  it('reads every other typed refusal as refused, dropping the key', () => {
    for (const [status, code] of [[400, 'VALIDATION_FAILED'], [403, 'NOT_ASSIGNEE'], [404, 'CLAIM_NOT_FOUND'],
      [409, 'INVALID_TRANSITION'], [412, 'STALE_VERSION'], [422, 'PAYMENT_EXCEEDS_OUTSTANDING']] as const) {
      expect(classifyFailure(typedError(status, code))).toEqual({ kind: 'refused', refusal: refusalWith(status, code), keepsKey: false });
    }
  });

  it('reads a typed Refusal as refused, without keeping the key', () => {
    const refusal = { code: 'STALE_VERSION', status: 412, detail: 'Updated by someone else.', traceId: 't', extensions: {} };
    const failure = classifyFailure(new HttpErrorResponse({ status: 412, error: refusal }));
    expect(failure).toEqual({ kind: 'refused', refusal, keepsKey: false });
  });

  it('reads a failure with no status, an untyped error body or a non-HTTP error as an unknown outcome without a trace id', () => {
    for (const error of untypedErrors()) {
      expect(classifyFailure(error)).toEqual({ kind: 'unknownOutcome', traceId: null });
    }
  });
});

describe('classifyReadFailure', () => {
  it('429 RATE_LIMITED on a read: the Refusal and canCheckAgain', () => {
    expect(classifyReadFailure(typedError(429, 'RATE_LIMITED'))).toEqual({ refusal: refusalWith(429, 'RATE_LIMITED'), canCheckAgain: true });
  });

  it('504 REQUEST_TIMEOUT on a read: the Refusal and canCheckAgain', () => {
    expect(classifyReadFailure(typedError(504, 'REQUEST_TIMEOUT'))).toEqual({ refusal: refusalWith(504, 'REQUEST_TIMEOUT'), canCheckAgain: true });
  });

  it('500 INTERNAL_ERROR on a read: the Refusal and canCheckAgain (shown in place, R1-12)', () => {
    expect(classifyReadFailure(typedError(500, 'INTERNAL_ERROR'))).toEqual({ refusal: refusalWith(500, 'INTERNAL_ERROR'), canCheckAgain: true });
  });

  it('a read failure without a typed refusal: no Refusal, canCheckAgain', () => {
    for (const error of untypedErrors()) {
      expect(classifyReadFailure(error)).toEqual({ refusal: null, canCheckAgain: true });
    }
  });

  it('any other typed refusal on a read: the Refusal, no Check again', () => {
    for (const [status, code] of [[400, 'VALIDATION_FAILED'], [403, 'ROLE_NOT_PERMITTED'], [404, 'CLAIM_NOT_FOUND']] as const) {
      expect(classifyReadFailure(typedError(status, code))).toEqual({ refusal: refusalWith(status, code), canCheckAgain: false });
    }
  });
});
