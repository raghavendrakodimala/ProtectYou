import { HttpClient, HttpContext, HttpHeaders, HttpResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Refusal } from '../models/problem';
import { refusalOf } from '../session/problem.interceptor';
import { ERRORS_SHOWN_IN_PLACE } from './errors-shown-in-place';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER, ifMatchValue, newIdempotencyKey } from './idempotency';

export { ERRORS_SHOWN_IN_PLACE } from './errors-shown-in-place';

/** States of one dialog's submission (design: Angular "Signal state tree" `CommandSubmission` node). */
export type CommandState = 'idle' | 'inFlight' | 'succeeded' | 'refused' | 'unknownOutcome';

/**
 * What one instruction sends. A versioned command (status, reserve, follow-up date, assignment,
 * payment steps) carries the claim version the view was loaded with and is sent with `If-Match`;
 * an append (note, message, reply, document) never carries a version and never sends `If-Match`
 * (HLD-6.3, DOM-51, ui-spec §10.2). The body may be `FormData` for the multipart appends.
 */
export type CommandRequest<B = unknown> =
  | { readonly kind: 'command'; readonly url: string; readonly body: B; readonly baseVersion: number }
  | { readonly kind: 'append'; readonly url: string; readonly body: B };

/** How a submission ended, as returned to the dialog that started it. */
export type CommandOutcome<T> =
  | { readonly state: 'succeeded'; readonly body: T | null; readonly response: HttpResponse<T> }
  | { readonly state: 'refused'; readonly refusal: Refusal }
  | { readonly state: 'unknownOutcome'; readonly traceId: string | null };

/** HTTP statuses the failure rules below name (design: HLD-6.2, HLD-6.16; LLD-2.7, LLD-H54). */
const TOO_MANY_REQUESTS = 429; // RATE_LIMITED
const INTERNAL_SERVER_ERROR = 500; // INTERNAL_ERROR
const GATEWAY_TIMEOUT = 504; // REQUEST_TIMEOUT

/**
 * How a failed command is read (design: Angular "Signal state tree" `CommandSubmission` row and
 * "Command failure classification", code audit T9.05; SQ-11; DOM-58; HLD-6.16):
 *
 * - no typed `Refusal` (status 0, a non-problem body such as a proxy 502, a non-HTTP error) →
 *   unknown outcome: the change may or may not have been committed, so the key is kept; there is
 *   no trace id (`traceId: null`);
 * - 429 `RATE_LIMITED` → refused with `keepsKey: true`: nothing changed, and the ordinary repeat
 *   reuses the key;
 * - 504 `REQUEST_TIMEOUT` or 500 `INTERNAL_ERROR` → unknown outcome (same key, "Check status",
 *   R1-14): a 504 can follow a commit and a 500 never proves that nothing committed. Every request
 *   `CommandSubmission` sends is state-changing, so this rule always applies here. The outcome
 *   carries the typed refusal's `traceId` for the reference line (R1-9);
 * - every other typed refusal → refused, key dropped (nothing was written).
 */
export type SubmissionFailure =
  | { readonly kind: 'refused'; readonly refusal: Refusal; readonly keepsKey: boolean }
  | { readonly kind: 'unknownOutcome'; readonly traceId: string | null };

/**
 * Reads an error thrown by `HttpClient` after `problemInterceptor` for a state-changing request
 * (see `SubmissionFailure`). The single place that classifies command failures.
 */
export function classifyFailure(error: unknown): SubmissionFailure {
  const refusal = refusalOf(error);
  if (refusal === null) return { kind: 'unknownOutcome', traceId: null };
  if (refusal.status === GATEWAY_TIMEOUT || refusal.status === INTERNAL_SERVER_ERROR) {
    return { kind: 'unknownOutcome', traceId: refusal.traceId };
  }
  return { kind: 'refused', refusal, keepsKey: refusal.status === TOO_MANY_REQUESTS };
}

/**
 * How a failed read is shown (design: QH54-05, R1-12, R2-1; Status code rules "SPA"): the typed
 * `Refusal` (or `null`) and whether the read screen offers "Check again" (`common.checkAgain`),
 * which re-runs the read. Read failures only: a command never offers "Check again" (R1-14).
 */
export interface ReadFailure {
  readonly refusal: Refusal | null;
  readonly canCheckAgain: boolean;
}

/**
 * Reads an error thrown by `HttpClient` after `problemInterceptor` for a read (see `ReadFailure`).
 * `canCheckAgain` is true for 429 `RATE_LIMITED`, 504 `REQUEST_TIMEOUT`, 500 `INTERNAL_ERROR` and a
 * failure without a typed refusal, and false otherwise. The SPA never re-runs a read by itself.
 */
export function classifyReadFailure(error: unknown): ReadFailure {
  const refusal = refusalOf(error);
  if (refusal === null) return { refusal: null, canCheckAgain: true };
  const canCheckAgain = refusal.status === TOO_MANY_REQUESTS || refusal.status === GATEWAY_TIMEOUT ||
    refusal.status === INTERNAL_SERVER_ERROR;
  return { refusal, canCheckAgain };
}

/**
 * Command submission for one dialog (or one-click action) (design: Angular "Signal state tree"
 * `CommandSubmission` row; SQ-11; ui-spec §10.3, §10.4; FR-62, DOM-58, NFR-05). Provided per
 * dialog instance (`providers: [CommandSubmission]`).
 *
 * - The idempotency key (`crypto.randomUUID()`) is created when the confirm step is reached
 *   (`startInstruction()`), or by `submit()` for an instruction that has none yet (one-click
 *   commands), and is reused for every repeat of that instruction. A new key is made only for a
 *   new instruction: after a success or a refusal, the next instruction gets a new key.
 * - `submit()` sends `Idempotency-Key`, plus `If-Match: "{baseVersion}"` for a versioned command,
 *   and marks the request with `ERRORS_SHOWN_IN_PLACE`: the dialog shows its failure, so the global
 *   500 snackbar never shows it a second time (R1-12).
 * - While a request is in flight, further activations are ignored (they share its result).
 * - Every failure goes through `classifyFailure`. An unknown outcome (no typed refusal, 504 or
 *   500) keeps the key and only `retry()` is offered ("Check status", R1-14), which sends the same
 *   request with the same key; a new submission is never sent from that state ("never Pay again").
 *   A 429 refusal keeps the key, so the ordinary repeat (`submit()`) reuses it; nothing is ever
 *   resent automatically.
 * - The dialog applies a success itself (for example `ClaimStore.applyCommandResult(body)` for a
 *   command, `applyAppend(...)` for an append), so this class knows no store.
 */
@Injectable()
export class CommandSubmission {
  private readonly http = inject(HttpClient);

  private readonly currentState = signal<CommandState>('idle');
  private readonly currentRefusal = signal<Refusal | null>(null);
  private readonly currentKey = signal<string | null>(null);
  private readonly currentOutcomeTraceId = signal<string | null>(null);

  /** The request of the open instruction, resent unchanged by `retry()`. */
  private lastRequest: CommandRequest | null = null;
  /** The request in flight, shared by any activation made while it runs. */
  private pending: Promise<CommandOutcome<unknown>> | null = null;

  readonly state = this.currentState.asReadonly();
  readonly refusal = this.currentRefusal.asReadonly();
  readonly idempotencyKey = this.currentKey.asReadonly();
  /**
   * The trace id of the response that left the outcome unknown (a typed 504 or 500), for the
   * `common.reference` line (R1-9); `null` without one (a network failure). Set on an unknown outcome
   * and cleared by `startInstruction()`, `reset()` and every send.
   */
  readonly outcomeTraceId = this.currentOutcomeTraceId.asReadonly();

  /** True while a request is in flight: the primary button is disabled (ui-spec §10.4). */
  readonly isBusy = computed(() => this.currentState() === 'inFlight');
  /** True only after an unknown outcome: "Check status" is the one action offered (SQ-11, R1-14). */
  readonly canRetry = computed(() => this.currentState() === 'unknownOutcome');

  /**
   * The confirm step of a new instruction is reached: a new key is created and returned. While a
   * request is in flight or its outcome is unknown, the open instruction keeps its key.
   */
  startInstruction(): string {
    const open = this.currentKey();
    if (open !== null && (this.isBusy() || this.canRetry())) return open;
    const key = newIdempotencyKey();
    this.currentKey.set(key);
    this.currentRefusal.set(null);
    this.currentOutcomeTraceId.set(null);
    this.currentState.set('idle');
    return key;
  }

  /** Sends the instruction (see the class notes for keys, headers and ignored activations). */
  submit<T, B = unknown>(request: CommandRequest<B>): Promise<CommandOutcome<T>> {
    if (this.pending !== null) return this.pending as Promise<CommandOutcome<T>>;
    if (this.canRetry()) return Promise.resolve({ state: 'unknownOutcome', traceId: this.currentOutcomeTraceId() });
    const key = this.currentKey() ?? newIdempotencyKey();
    this.currentKey.set(key);
    this.lastRequest = request;
    return this.send<T>(request, key);
  }

  /** "Check status" after an unknown outcome: the same request with the same key (SQ-11, R1-14). */
  retry<T>(): Promise<CommandOutcome<T>> {
    if (this.pending !== null) return this.pending as Promise<CommandOutcome<T>>;
    const key = this.currentKey();
    if (!this.canRetry() || key === null || this.lastRequest === null) {
      return Promise.reject(new Error('CommandSubmission.retry: only after an unknown outcome')); // text-ok: developer error, never shown to users
    }
    return this.send<T>(this.lastRequest, key);
  }

  /** Back to `idle` with no open instruction (for example when the dialog returns to its first step). */
  reset(): void {
    if (this.isBusy() || this.canRetry()) return;
    this.currentKey.set(null);
    this.currentRefusal.set(null);
    this.currentOutcomeTraceId.set(null);
    this.currentState.set('idle');
    this.lastRequest = null;
  }

  private send<T>(request: CommandRequest, key: string): Promise<CommandOutcome<T>> {
    let headers = new HttpHeaders({ [IDEMPOTENCY_KEY_HEADER]: key });
    if (request.kind === 'command') headers = headers.set(IF_MATCH_HEADER, ifMatchValue(request.baseVersion));

    this.currentRefusal.set(null);
    this.currentOutcomeTraceId.set(null);
    this.currentState.set('inFlight');

    const context = new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true);
    const outcome = firstValueFrom(this.http.post<T>(request.url, request.body, { headers, context, observe: 'response' }))
      .then((response): CommandOutcome<T> => {
        this.finishInstruction();
        this.currentState.set('succeeded');
        return { state: 'succeeded', body: response.body, response };
      })
      .catch((error: unknown): CommandOutcome<T> => {
        const failure = classifyFailure(error);
        if (failure.kind === 'unknownOutcome') {
          this.currentOutcomeTraceId.set(failure.traceId);
          this.currentState.set('unknownOutcome');
          return { state: 'unknownOutcome', traceId: failure.traceId };
        }
        if (!failure.keepsKey) this.finishInstruction();
        this.currentRefusal.set(failure.refusal);
        this.currentState.set('refused');
        return { state: 'refused', refusal: failure.refusal };
      })
      .finally(() => {
        this.pending = null;
      });

    this.pending = outcome as Promise<CommandOutcome<unknown>>;
    return outcome;
  }

  /** The instruction has a definite outcome: its key is spent and the next instruction gets a new one. */
  private finishInstruction(): void {
    this.currentKey.set(null);
    this.lastRequest = null;
  }
}
