import { HttpContext, HttpParams, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, computed, inject, isDevMode, linkedSignal, signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { formatCalendarDate, formatUtcDateTime } from '../../../core/format/date.pipes';
import { parseStoredMoney } from '../../../core/format/money.pipe';
import { EnumFamily, EnumValue, MessageKey } from '../../../core/i18n/message-key';
import { MessageService } from '../../../core/i18n/message.service';
import { AuditChange, AuditEvent, AuditEventType, HistoryPage, LetterSummary } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { focusAfterDialogClose } from '../dialogs/claim-command-dialog';
import { LetterDialogComponent } from '../dialogs/letter-dialog.component';
import { HistoryToken, resolveHistoryToken } from './history-tokens';
import { SectionFocusKind, SectionNavigationState, focusSectionItem } from './section-focus';

/** E12 `order` (OQ-UI-06): newest first (default) or oldest first. */
export type HistoryOrder = 'newest' | 'oldest';

/** The "Show" filter of ui-spec S-08h, applied to the loaded entries by event type. */
export type HistoryFilter = 'all' | 'statusAndAssignment' | 'money' | 'communication';

const FILTERS: readonly { readonly value: HistoryFilter; readonly label: MessageKey }[] = [
  { value: 'all', label: 'claim.sections.history.filter.all' },
  { value: 'statusAndAssignment', label: 'claim.sections.history.filter.statusAndAssignment' },
  { value: 'money', label: 'claim.sections.history.filter.money' },
  { value: 'communication', label: 'claim.sections.history.filter.communication' },
];

/** The kind of each event: its filter group and its icon (a ligature name, `aria-hidden`). */
const EVENT_KINDS: { readonly [T in AuditEventType]: { readonly group: Exclude<HistoryFilter, 'all'>; readonly icon: string } } = {
  PickedUp: { group: 'statusAndAssignment', icon: 'person_add' },
  InformationRequested: { group: 'statusAndAssignment', icon: 'help' },
  InformationReceived: { group: 'statusAndAssignment', icon: 'task_alt' },
  Approved: { group: 'statusAndAssignment', icon: 'check_circle' },
  BackToAssessment: { group: 'statusAndAssignment', icon: 'undo' },
  Closed: { group: 'statusAndAssignment', icon: 'lock' },
  DuplicateRecorded: { group: 'statusAndAssignment', icon: 'content_copy' },
  Reopened: { group: 'statusAndAssignment', icon: 'lock_open' },
  TakenOver: { group: 'statusAndAssignment', icon: 'swap_horiz' },
  FollowUpDateSet: { group: 'statusAndAssignment', icon: 'event' },
  ReserveSet: { group: 'money', icon: 'savings' },
  PaymentRequested: { group: 'money', icon: 'payments' },
  PaymentSent: { group: 'money', icon: 'payments' },
  PaymentFailed: { group: 'money', icon: 'payments' },
  PaymentCancelled: { group: 'money', icon: 'payments' },
  PaymentAuthorised: { group: 'money', icon: 'verified' }, // S2
  PaymentRejected: { group: 'money', icon: 'cancel' }, // S2
  FileNoteAdded: { group: 'communication', icon: 'sticky_note_2' },
  RepairerMessageSent: { group: 'communication', icon: 'mail' },
  RepairerReplyLogged: { group: 'communication', icon: 'mail' },
  DocumentAttached: { group: 'communication', icon: 'attach_file' },
  NotificationFailed: { group: 'communication', icon: 'warning' },
  ClaimantEmailSent: { group: 'communication', icon: 'mail' },
};

/** The navigation state of a History link that focuses one row in its section (AC-15.3). */
function focusState(kind: SectionFocusKind, ref: string): SectionNavigationState {
  return { pyFocus: { kind, ref } };
}

/** What resets History paging (see `pagingSource`). */
interface PagingSource {
  readonly order: HistoryOrder;
  readonly version: number | null;
  readonly appends: number;
}

/**
 * One part of an entry's summary line; a claim number part links to that claim. A payment reference
 * part (`reference` token) is split around the reference, which is rendered in its own element with
 * `white-space: nowrap` so it is never broken or truncated (ui-spec S-08h "Entry copy", §9.6; T3.08 B-4).
 */
interface SummaryPart {
  readonly text: string;
  readonly claimNumber: string | null;
  readonly code: { readonly before: string; readonly value: string; readonly after: string } | null;
}

interface EntryLink {
  readonly label: MessageKey;
  readonly commands: readonly string[];
  /** The focus hint for the target section (AC-15.3); `undefined` for Claim and FileNote links. */
  readonly state?: SectionNavigationState;
}

/**
 * The letter link of an entry (code audit T9.12 item 3c): "View letter" opens D-19 for the one letter
 * that belongs to the entry; "View letters" opens the Letters section when two or more belong to it.
 */
type LetterLink =
  | { readonly kind: 'one'; readonly letterId: string }
  | { readonly kind: 'many' };

interface EntryView {
  readonly id: string;
  readonly icon: string;
  readonly warning: boolean;
  readonly meta: string;
  readonly title: string;
  readonly parts: readonly SummaryPart[];
  readonly reason: string | null;
  readonly link: EntryLink | null;
  readonly letterLink: LetterLink | null;
  /** The entry "View entry" moves to; `null` unless that entry is among the entries shown. */
  readonly relatedEventId: string | null;
}

/**
 * S-08h History section (design: Angular "Components" `HistorySectionComponent`; LLD-2.10 "Summary
 * tokens"; LLD-6 History; SAR-4-02; ui-spec S-08h; US-15, US-51, US-56; FR-21, FR-108, AC-15.x, AC-56.x).
 *
 * - E12 keyset paging: the first page has no cursor; "Show older" (order `newest`) or "Show newer"
 *   (order `oldest`) keeps the loaded entries and asks for the next page with the last `nextCursor`;
 *   the button is not shown when `nextCursor` is null. The order toggle sends `order=newest|oldest` and
 *   reloads from the first page with no cursor, dropping the loaded entries; entries are never sorted
 *   client-side (OQ-UI-06, SAR-4-02). A versioned command (a new `baseVersion`) and an append (a new
 *   `appendVersion`) also reload the first page, keeping the order and the Show filter (ui-spec §10.2;
 *   code audit T9.12 item 1, R5-3). The request is enabled once the section is opened.
 * - Each entry: icon by kind, the event name (`enum.auditEventType`), date-time UTC and the person
 *   ("System" when there is no actor), the changes and facts rendered by token kind from
 *   `HISTORY_TOKENS` (money through `parseStoredMoney` + `formatMoney`, the reserve `delta` signed
 *   with `formatSignedMoney` as in Financials, decline reasons through
 *   `declineReasonLabel`, unknown tokens raw), the reason, and links to the item involved.
 * - "Show" filters the loaded entries by event group. Entry links open the target section; the Payment,
 *   ReserveMovement, Message and Document links also pass a focus hint in the navigation state
 *   (`state.pyFocus`, never in the URL), so that section focuses the exact row (AC-15.3, "History focus
 *   hint"). Claim and FileNote links carry no state.
 * - Letter links (code audit T9.12 item 3c, T9.12b): E19 is read by a second section resource, enabled
 *   with the section and re-read on a new `baseVersion`. An entry whose id is the
 *   `triggerAuditEventId` of exactly one letter shows "View letter" (opens D-19 for that letter; focus
 *   returns to the button when it closes); two or more show "View letters" (the Letters section). No
 *   recipient name is shown (FR-112). If E19 fails, the letter links are left out with no alert.
 * - "View entry" is shown only when the related entry is among the loaded entries the current Show
 *   filter displays (code audit T9.12 item 3b); it focuses that entry and scrolls it into view.
 * - Links sit in the order item link, letter link, "View entry" (ui-spec S-08h Links).
 * - A failed read shows `RefusalAlertComponent` (QH54-05); "Check again" re-reads the same page.
 * - No edit and no delete on any entry (AC-56.4).
 */
@Component({
  selector: 'app-history-section',
  standalone: true,
  imports: [MatButton, MatFormFieldModule, MatIconModule, MatSelectModule, RefusalAlertComponent, RouterLink, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-history" aria-labelledby="py-history-title">
      <div class="py-history__head">
        <h2 id="py-history-title" tabindex="-1">{{ m.t('claim.sections.history.title') }}</h2>
        <div class="py-history__controls">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ m.t('claim.sections.history.show') }}</mat-label>
            <mat-select class="py-history__filter" [value]="filter()" (valueChange)="filter.set($event)">
              @for (f of filters; track f.value) {
                <mat-option [value]="f.value">{{ m.t(f.label) }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ m.t('claim.sections.history.order') }}</mat-label>
            <mat-select class="py-history__order" [value]="order()" (valueChange)="order.set($event)">
              <mat-option value="newest">{{ m.t('claim.sections.history.newest') }}</mat-option>
              <mat-option value="oldest">{{ m.t('claim.sections.history.oldest') }}</mat-option>
            </mat-select>
          </mat-form-field>
        </div>
      </div>
      @if (firstPageLoading()) {
        <div class="py-history__loading" aria-busy="true">
          <span class="py-visually-hidden">{{ m.t('claim.sections.history.loading') }}</span>
          <app-skeleton shape="rows" [rows]="4" />
        </div>
      } @else {
        @if (entries().length) {
          <ol class="py-history__list">
            @for (entry of entries(); track entry.id) {
              <li class="py-history__entry" [class.py-history__entry--warning]="entry.warning" [id]="'py-history-' + entry.id" tabindex="-1">
                <mat-icon class="py-history__icon" aria-hidden="true">{{ entry.icon }}</mat-icon>
                <div class="py-history__body">
                  <p class="py-history__meta">{{ entry.meta }}</p>
                  <p class="py-history__what">
                    <span class="py-history__title">{{ entry.title }}</span>
                    @for (part of entry.parts; track $index) {
                      <span class="py-history__part">
                        @if (part.claimNumber; as claimNumber) {
                          <a [routerLink]="['/claims', claimNumber]">{{ part.text }}</a>
                        } @else if (part.code; as code) {
                          {{ code.before }}<span class="py-history__code">{{ code.value }}</span>{{ code.after }}
                        } @else {
                          {{ part.text }}
                        }
                      </span>
                    }
                  </p>
                  @if (entry.reason; as reason) {
                    <p class="py-history__reason">{{ reason }}</p>
                  }
                </div>
                <div class="py-history__links">
                  @if (entry.link; as link) {
                    <a mat-button class="py-history__link" [routerLink]="link.commands" [state]="link.state">
                      {{ m.t(link.label) }}
                    </a>
                  }
                  @if (entry.letterLink; as letterLink) {
                    @if (letterLink.kind === 'one') {
                      <button mat-button type="button" class="py-history__letter" (click)="viewLetter(letterLink.letterId)">
                        {{ m.t('claim.sections.history.viewLetter') }}
                      </button>
                    } @else {
                      <a mat-button class="py-history__letters" [routerLink]="lettersLink">
                        {{ m.t('claim.sections.history.viewLetters') }}
                      </a>
                    }
                  }
                  @if (entry.relatedEventId; as related) {
                    <button mat-button type="button" class="py-history__related" (click)="focusEntry(related)">
                      {{ m.t('claim.sections.history.viewEntry') }}
                    </button>
                  }
                </div>
              </li>
            }
          </ol>
        } @else if (loaded().length) {
          <p class="py-history__empty">{{ m.t('claim.sections.history.filteredEmpty') }}</p>
        } @else if (!loadFailure()) {
          <p class="py-history__empty">{{ m.t('claim.sections.history.empty') }}</p>
        }
        @if (loadFailure(); as failure) {
          <app-refusal-alert
            [refusal]="failure.refusal"
            fallback="claim.sections.history.loadFailed"
            [action]="failure.canCheckAgain ? checkAgain : null"
            [showReference]="true"
          />
        } @else if (nextPageLoading()) {
          <div class="py-history__loading" aria-busy="true">
            <span class="py-visually-hidden">{{ m.t('claim.sections.history.loading') }}</span>
            <app-skeleton shape="rows" [rows]="2" />
          </div>
        } @else if (nextCursor()) {
          <button mat-stroked-button type="button" class="py-history__more" (click)="loadMore()">
            @if (order() === 'newest') {
              {{ m.t('claim.sections.history.showOlder') }}
            } @else {
              {{ m.t('claim.sections.history.showNewer') }}
            }
          </button>
        }
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-history {
      display: flex;
      flex-direction: column;
      gap: 12px;
      padding-top: 16px;

      h2 {
        font: var(--mat-sys-title-small);
        margin: 0;
      }
    }

    .py-history__head {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      justify-content: space-between;
    }

    .py-history__controls {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
    }

    .py-history__list {
      display: flex;
      flex-direction: column;
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .py-history__entry {
      display: flex;
      gap: 12px;
      align-items: flex-start;
      padding: 8px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    .py-history__entry--warning .py-history__icon {
      color: var(--py-warning);
    }

    .py-history__body {
      flex: 1;
      min-width: 0;

      p {
        margin: 0;
        overflow-wrap: anywhere;
      }
    }

    .py-history__meta {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
      font-variant-numeric: tabular-nums;
    }

    .py-history__title {
      font-weight: 500;
    }

    .py-history__code {
      white-space: nowrap;
    }

    .py-history__part::before {
      content: ' · ';
      white-space: pre;
    }

    .py-history__links {
      display: flex;
      flex-wrap: wrap;
      gap: 4px;
    }

    .py-history__more {
      align-self: flex-end;
    }

    .py-history__empty {
      margin: 0;
    }
  `,
})
export class HistorySectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  private readonly reference = inject(ReferenceStore);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);

  protected readonly lettersLink: readonly string[] = ['../letters'];

  protected readonly filters = FILTERS;
  protected readonly filter = signal<HistoryFilter>('all');

  /** The E12 order; changing it reloads from the first page (SAR-4-02). */
  readonly order = signal<HistoryOrder>('newest');

  /**
   * What resets paging: the order, the claim version (a versioned command, ui-spec §10.2) and the
   * append counter (an append, code audit T9.12 item 1, R5-3): History starts again from the first page
   * in the chosen order; the Show filter is kept.
   */
  private readonly pagingSource = computed<PagingSource>(() => ({
    order: this.order(), version: this.store.baseVersion(), appends: this.store.appendVersion(),
  }));

  /** The cursor of the page being read; `null` for the first page. */
  private readonly cursor = linkedSignal<PagingSource, string | null>({
    source: this.pagingSource,
    computation: () => null,
  });

  /** Entries of the pages already read before the current one, in the server's order. */
  private readonly earlier = linkedSignal<PagingSource, readonly AuditEvent[]>({
    source: this.pagingSource,
    computation: () => [],
  });

  /** E12 `GET /api/claims/{claimNumber}/history?order=&cursor=`, once the section is opened. */
  readonly historyResource = httpResource<HistoryPage>(() => {
    const claimNumber = this.store.claimNumber();
    const opened = this.store.openedSections().has('history');
    const order = this.order();
    const cursor = this.cursor();
    // Read once the claim is loaded, and again after each versioned command (a new version, ui-spec §10.2)
    // and each append (code audit T9.12 item 1).
    const version = this.store.baseVersion();
    this.store.appendVersion();
    if (!claimNumber || !opened || version === null) return undefined;
    let params = new HttpParams().set('order', order);
    if (cursor !== null) params = params.set('cursor', cursor);
    return { url: apiPaths.history(claimNumber), params, context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /**
   * E19 `GET /api/claims/{claimNumber}/letters` for the letter links (code audit T9.12 item 3c), enabled
   * with the section and read again on a new `baseVersion` (letters come only with versioned commands).
   * Marked `ERRORS_SHOWN_IN_PLACE`: a failure only leaves the letter links out, with no alert.
   */
  readonly lettersResource = httpResource<LetterSummary[]>(() => {
    const claimNumber = this.store.claimNumber();
    const opened = this.store.openedSections().has('history');
    const version = this.store.baseVersion();
    if (!claimNumber || !opened || version === null) return undefined;
    return { url: apiPaths.letters(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /** Letter ids by the audit event they belong to (`triggerAuditEventId`); empty while loading or after a failure. */
  private readonly lettersByEvent = computed<ReadonlyMap<string, readonly string[]>>(() => {
    const byEvent = new Map<string, string[]>();
    if (!this.lettersResource.hasValue()) return byEvent;
    for (const letter of this.lettersResource.value()) {
      const ids = byEvent.get(letter.triggerAuditEventId);
      if (ids) ids.push(letter.id);
      else byEvent.set(letter.triggerAuditEventId, [letter.id]);
    }
    return byEvent;
  });

  private readonly currentPage = computed<HistoryPage | undefined>(() =>
    this.historyResource.hasValue() ? this.historyResource.value() : undefined);

  /** Every entry loaded so far, in the server's order. */
  protected readonly loaded = computed<readonly AuditEvent[]>(() =>
    [...this.earlier(), ...(this.currentPage()?.items ?? [])]);

  protected readonly nextCursor = computed(() => this.currentPage()?.nextCursor ?? null);

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.historyResource.status() === 'error' ? classifyReadFailure(this.historyResource.error()) : null);

  protected readonly firstPageLoading = computed(() =>
    this.historyResource.isLoading() && this.earlier().length === 0 && !this.currentPage());

  protected readonly nextPageLoading = computed(() => this.historyResource.isLoading() && this.earlier().length > 0);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.historyResource.reload());

  protected readonly entries = computed<readonly EntryView[]>(() => {
    const filter = this.filter();
    const shown = this.loaded().filter((e) => filter === 'all' || EVENT_KINDS[e.eventType]?.group === filter);
    const shownIds = new Set(shown.map((e) => e.id));
    const letters = this.lettersByEvent();
    return shown.map((e) => this.toView(e, shownIds, letters));
  });

  constructor() {
    this.store.openSection('history');
  }

  /** "Show older" / "Show newer": keeps the loaded entries and reads the next page. */
  protected loadMore(): void {
    const page = this.currentPage();
    if (!page?.nextCursor) return;
    this.earlier.update((earlier) => [...earlier, ...page.items]);
    this.cursor.set(page.nextCursor);
  }

  /** "View entry": moves focus to the related entry and scrolls it into view; filter and order stay. */
  protected focusEntry(id: string): void {
    focusSectionItem(this.host.nativeElement, 'py-history-' + id);
  }

  /** "View letter": opens D-19 for the letter; the dialog returns focus to the button when it closes. */
  protected viewLetter(letterId: string): void {
    const claimNumber = this.store.claimNumber();
    if (!claimNumber) return;
    // The trigger is captured before D-19 opens; when D-19 closes focus returns to it, else to the claim `h1`
    // (code audit T9.14a item 10, T9.18 item 1). The handler ends with this section's `DestroyRef`
    // (design "Lifetime"; code audit T9.18 F1), so "Open History" leaving the section throws no NG0911.
    const trigger = this.host.nativeElement.ownerDocument.activeElement;
    focusAfterDialogClose(LetterDialogComponent.open(this.dialog, { claimNumber, letterId }), trigger, this.injector);
  }

  private toView(
    event: AuditEvent,
    shownIds: ReadonlySet<string>,
    letters: ReadonlyMap<string, readonly string[]>,
  ): EntryView {
    const letterIds = letters.get(event.id) ?? [];
    const kind = EVENT_KINDS[event.eventType];
    const parts: SummaryPart[] = [];
    for (const change of event.changes) {
      const text = this.changeText(change);
      if (text !== null) parts.push({ text, claimNumber: null, code: null });
    }
    for (const [token, value] of Object.entries(event.facts)) {
      const part = this.factPart(token, value);
      if (part !== null) parts.push(part);
    }
    return {
      id: event.id,
      icon: kind?.icon ?? 'history',
      warning: event.eventType === 'NotificationFailed',
      meta: this.m.t('claim.sections.history.entryMeta', {
        dateTime: formatUtcDateTime(event.occurredAt, this.m.t('format.utc')),
        actor: event.actor?.displayName ?? this.m.t('claim.sections.history.system'),
      }),
      title: this.enumText('auditEventType', event.eventType),
      parts,
      reason: event.reason === null
        ? null
        : event.eventType === 'Approved'
          ? this.m.t('claim.sections.history.coverageOverrideReason', { reason: event.reason })
          : this.m.t('claim.sections.history.reason', { reason: event.reason }),
      link: this.linkOf(event),
      letterLink: letterIds.length === 0
        ? null
        : letterIds.length === 1 ? { kind: 'one', letterId: letterIds[0] } : { kind: 'many' },
      relatedEventId: event.relatedEventId !== null && shownIds.has(event.relatedEventId) ? event.relatedEventId : null,
    };
  }

  private changeText(change: AuditChange): string | null {
    const resolved = this.resolve(change.field);
    if (resolved?.token.kind === 'hidden') return null;
    const field = resolved ? this.label(resolved.token, resolved.release) : change.field;
    const value = (v: string): string => (resolved ? this.valueText(resolved.token, v) : v);
    if (change.before === null && change.after !== null) {
      return this.m.t('claim.sections.history.change.set', { field, after: value(change.after) });
    }
    if (change.before !== null && change.after === null) {
      return this.m.t('claim.sections.history.change.cleared', { field, before: value(change.before) });
    }
    if (change.before === null || change.after === null) return null;
    return this.m.t('claim.sections.history.change.changed', {
      field, before: value(change.before), after: value(change.after),
    });
  }

  private factPart(token: string, raw: string): SummaryPart | null {
    const resolved = this.resolve(token);
    if (resolved?.token.kind === 'hidden') return null;
    const field = resolved ? this.label(resolved.token, resolved.release) : token;
    const value = resolved ? this.valueText(resolved.token, raw) : raw;
    const text = this.m.t('claim.sections.history.fact', { field, value });
    const at = resolved?.token.kind === 'reference' ? text.lastIndexOf(value) : -1;
    return {
      text,
      claimNumber: resolved?.token.kind === 'claimNumber' ? raw : null,
      code: at < 0 || value.length === 0
        ? null
        : { before: text.slice(0, at), value, after: text.slice(at + value.length) },
    };
  }

  private resolve(token: string) {
    const resolved = resolveHistoryToken(token);
    if (resolved === null && isDevMode()) {
      console.warn(`HistorySectionComponent: unknown summary token "${token}", shown raw`); // text-ok: developer warning, dev mode only, never shown to users
    }
    return resolved;
  }

  private label(token: HistoryToken, release: number | null): string {
    if (token.kind === 'hidden') return '';
    return release === null ? this.m.t(token.label) : this.m.t(token.label, { n: release });
  }

  /** The display text of a stored value by token kind (LLD-2.10 "SPA renders with"). */
  private valueText(token: HistoryToken, value: string): string {
    switch (token.kind) {
      case 'status':
        return this.enumText('claimStatus', value);
      case 'enum':
        return this.enumText(token.family, value);
      case 'date':
        try {
          return formatCalendarDate(value);
        } catch {
          return value;
        }
      case 'money':
      case 'signedMoney': {
        try {
          const money = parseStoredMoney(value);
          return (token.kind === 'signedMoney' ? this.reference.formatSignedMoney(money) : this.reference.formatMoney(money)) ?? value;
        } catch {
          return value;
        }
      }
      case 'boolean':
        if (value === 'true') return this.m.t('claim.sections.history.value.true');
        if (value === 'false') return this.m.t('claim.sections.history.value.false');
        return value;
      case 'declineReason':
        return this.reference.declineReasonLabel(value);
      case 'documentType':
        return this.reference.documentTypeLabel(value);
      case 'code':
        return Object.hasOwn(token.codes, value) ? this.m.t(token.codes[value]) : value;
      case 'paymentNumber':
        return this.m.t('claim.sections.history.value.paymentNumber', { number: value });
      case 'bytes': {
        const bytes = Number(value);
        return Number.isFinite(bytes)
          ? this.m.t('claim.sections.history.value.megabytes', { megabytes: (bytes / 1048576).toFixed(1) })
          : value;
      }
      case 'idList':
        return String(value.split(',').filter((id) => id.length > 0).length);
      case 'staff':
      case 'name':
      case 'claimNumber':
      case 'reference':
      case 'count':
      case 'hidden':
        return value;
    }
  }

  /** An enum label; a value the catalogue does not know is shown raw. */
  private enumText<F extends EnumFamily>(family: F, value: string): string {
    return this.m.enumLabel(family, value as EnumValue<F>) || value;
  }

  /** The link to the item involved (`LinkDto`; LLD-2.10 Link column). */
  private linkOf(event: AuditEvent): EntryLink | null {
    const link = event.link;
    if (link === null) return null;
    switch (link.entityType) {
      case 'Payment':
        return { label: 'claim.sections.history.viewPayment', commands: ['../payments'], state: focusState('Payment', link.entityRef) };
      case 'ReserveMovement':
        return {
          label: 'claim.sections.history.viewMovement', commands: ['../financials'],
          state: focusState('ReserveMovement', link.entityRef),
        };
      case 'Claim':
        return link.entityRef === this.store.claimNumber()
          ? null
          : { label: 'claim.sections.history.viewClaim', commands: ['/claims', link.entityRef] };
      case 'FileNote':
        return { label: 'claim.sections.history.viewNote', commands: ['../notes'] };
      case 'Message':
        return { label: 'claim.sections.history.viewMessage', commands: ['../messages'], state: focusState('Message', link.entityRef) };
      case 'Document':
        return { label: 'claim.sections.history.viewDocument', commands: ['../documents'], state: focusState('Document', link.entityRef) };
      default:
        return null;
    }
  }
}
