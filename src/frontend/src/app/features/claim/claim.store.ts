import { HttpContext, httpResource } from '@angular/common/http';
import { Injectable, Signal, computed, inject, linkedSignal, signal } from '@angular/core';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../core/command/command-submission';
import { ClaimAction, ClaimSummary, NeedsAttentionFlag, PaymentSummary } from '../../core/models/api.models';
import { SessionStore } from '../../core/session/session.store';

/** The section counts of a claim (`ClaimSummary.sectionCounts`, `SectionCountsDto`, LD-21). */
export type SectionCounts = ClaimSummary['sectionCounts'];

/** The balances per cost type of a claim (`ClaimSummary.financials`, `FinancialsDto`). */
export type ClaimFinancials = ClaimSummary['financials'];

/** The claim page sections, each a child route of `/claims/:claimNumber` (design: Angular "Routes and guards"). */
export const CLAIM_SECTIONS = [
  'summary', 'financials', 'payments', 'documents', 'messages', 'notes', 'letters', 'history',
] as const;
export type ClaimSection = (typeof CLAIM_SECTIONS)[number];

/**
 * What an append created, added to `sectionCounts` by `applyAppend` (LD-21, SAR-3-01): E37 a file
 * note `{ fileNotes: 1 }`; E38/E39 a message and its attachments `{ messages: 1, documents: n }`; E40 a
 * document `{ documents: 1 }`. A missing member adds nothing.
 */
export interface AppendCreated {
  readonly fileNotes?: number;
  readonly messages?: number;
  readonly documents?: number;
}

/**
 * State of one claim page (design: Angular "Signal state tree" `ClaimStore` row and node; LD-21;
 * ui-spec §10.1, §10.2; SQ-11; FR-115, FR-113, AC-57.4). Provided by `ClaimPageComponent`; the transfer
 * page provides its own instance.
 *
 * - `claimNumber` is set by the page from its routed input; `summaryResource` reads E11 for it and
 *   marks the request `ERRORS_SHOWN_IN_PLACE`, so a failed read is shown on the page (QH54-05).
 * - `summary` is the resource's value. `baseVersion`, `flags`, `sectionCounts` and `loadedAt` are
 *   linked to it: each full load and each command response (`applyCommandResult`, which sets the
 *   resource) resets them. `loadedAt` is the client clock at that moment (A-T9.11 G4, R3-4).
 * - `applyAllowedActions(actions)` (an `INVALID_TRANSITION` refusal) replaces the allowed actions
 *   until the next summary; it never touches the version (code audit T9.14 F3).
 * - `applyAppend(flags, created)` replaces the flags, adds the created counts and raises `appendVersion`;
 *   it never touches the summary or `baseVersion` (appends do not advance the version, ui-spec §10.2).
 *   The section resources an append changes (History E12, Documents E15, Messages E17, Notes E18) read
 *   `appendVersion`, so an open section reads its list again (code audit T9.12 item 1, R5-3).
 * - Every figure, flag and allowed action is the server's: the store does no arithmetic other than
 *   the count increments of `applyAppend`.
 */
@Injectable()
export class ClaimStore {
  private readonly session = inject(SessionStore);

  /** The claim number of the page, as routed (set by `ClaimPageComponent`). */
  readonly claimNumber = signal<string | undefined>(undefined);

  /** E11 `GET /api/claims/{claimNumber}`. */
  readonly summaryResource = httpResource<ClaimSummary>(() => {
    const claimNumber = this.claimNumber();
    if (!claimNumber) return undefined;
    return { url: apiPaths.claim(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /** The claim as last loaded or returned by a command; `undefined` while loading or after a failure. */
  readonly summary = computed<ClaimSummary | undefined>(() =>
    this.summaryResource.hasValue() ? this.summaryResource.value() : undefined);

  private readonly version = linkedSignal<number | null>(() => this.summary()?.version ?? null);
  /** The claim version sent as `If-Match` by versioned commands; never moved by appends. */
  readonly baseVersion = this.version.asReadonly();

  private readonly currentFlags = linkedSignal<readonly NeedsAttentionFlag[]>(() => this.summary()?.flags ?? []);
  /** The active flags: from the summary, replaced by an append's response flags. */
  readonly flags = this.currentFlags.asReadonly();

  private readonly counts = linkedSignal<SectionCounts | undefined>(() => this.summary()?.sectionCounts);
  /** The counts shown in the section tab labels (LD-21). */
  readonly sectionCounts = this.counts.asReadonly();

  private readonly loaded = linkedSignal<ClaimSummary | undefined, string | null>({
    source: this.summary,
    computation: (summary) => (summary ? new Date().toISOString() : null),
  });
  /** When this page last received the claim, from the client clock (ISO-8601 UTC); `null` before. */
  readonly loadedAt = this.loaded.asReadonly();

  private readonly appends = signal(0);
  /**
   * Raised by one in each `applyAppend` (code audit T9.12 item 1): the History, Documents, Messages and
   * Notes resources read it, so they read again after an append; Financials and Payments do not.
   */
  readonly appendVersion = this.appends.asReadonly();

  /** The sections opened on this page; a section resource loads only once its section is opened. */
  readonly openedSections = signal<ReadonlySet<ClaimSection>>(new Set());

  /**
   * The allowed actions of an `INVALID_TRANSITION` refusal (`applyAllowedActions`), until the next
   * summary (a full load or `applyCommandResult`) resets it to `null` (code audit T9.14 F3).
   */
  private readonly refusedAllowedActions = linkedSignal<ClaimSummary | undefined, readonly ClaimAction[] | null>({
    source: this.summary,
    computation: () => null,
  });

  /** The actor's allowed actions: the refusal's list while one applies, otherwise the summary's (T9.14 review R1-4). */
  readonly allowedActions: Signal<ReadonlySet<ClaimAction>> = computed(() =>
    new Set(this.refusedAllowedActions() ?? this.summary()?.allowedActions ?? []));
  readonly financials = computed<ClaimFinancials | undefined>(() => this.summary()?.financials);
  readonly payments = computed<readonly PaymentSummary[]>(() => this.summary()?.payments ?? []);
  /** Payments waiting to be sent (status `Requested`), for the transfer page. */
  readonly waitingPayments = computed<readonly PaymentSummary[]>(() =>
    this.payments().filter((p) => p.status === 'Requested' || p.status === 'Authorised')); // S2: Authorised waits too
  readonly isClosed = computed(() => this.summary()?.status === 'Closed');
  /** The Claims Manager views claims only (AC-04.1); the server enforces the same rule. */
  readonly isViewOnly = computed(() => this.session.role() === 'Manager');
  /** The H51 warning amount, as the server derived it (LD-22); `null` when it does not apply. */
  readonly excessNotYetDeducted = computed(() => this.summary()?.excessNotYetDeducted ?? null);

  /** How the last E11 read failed, or `null` (QH54-05). */
  readonly loadFailure = computed<ReadFailure | null>(() =>
    this.summaryResource.status() === 'error' ? classifyReadFailure(this.summaryResource.error()) : null);
  /** E11 answered 404 `CLAIM_NOT_FOUND`: the page shows S-12 inside the frame (A-T9.11 G1). */
  readonly notFound = computed(() => this.loadFailure()?.refusal?.code === 'CLAIM_NOT_FOUND');

  canDo(action: ClaimAction): boolean {
    return this.allowedActions().has(action);
  }

  /**
   * A versioned command succeeded: its response body is the new claim summary (CP-7, FR-115). It
   * replaces the summary, so `baseVersion`, `flags`, `sectionCounts` and `loadedAt` follow it.
   */
  applyCommandResult(summary: ClaimSummary): void {
    this.summaryResource.set(summary);
  }

  /**
   * An append succeeded (E37–E40): its response flags replace the flags, the created items are added
   * to the section counts and `appendVersion` is raised. The summary and `baseVersion` stay as they are
   * (FR-113, AC-57.4).
   */
  applyAppend(flags: readonly NeedsAttentionFlag[], created: AppendCreated): void {
    this.currentFlags.set([...flags]);
    this.counts.update((counts) => counts && {
      ...counts,
      fileNotes: counts.fileNotes + (created.fileNotes ?? 0),
      messages: counts.messages + (created.messages ?? 0),
      documents: counts.documents + (created.documents ?? 0),
    });
    this.appends.update((n) => n + 1);
  }

  /**
   * An `INVALID_TRANSITION` refusal carried the actor's allowed actions (`extensions.allowedActions`):
   * the action bar shows them until the next summary replaces them. The version is not touched (the
   * refusal carries none), and `applyAppend` does not reset the list (code audit T9.14 F3).
   */
  applyAllowedActions(actions: readonly ClaimAction[]): void {
    this.refusedAllowedActions.set([...actions]);
  }

  /** Marks a section opened, so its own resource may load. */
  openSection(section: ClaimSection): void {
    if (this.openedSections().has(section)) return;
    this.openedSections.update((opened) => new Set([...opened, section]));
  }

  /** Reads E11 again ("Reload", "Check again"); an open dialog keeps its input (D-22). */
  reload(): void {
    this.summaryResource.reload();
  }
}
