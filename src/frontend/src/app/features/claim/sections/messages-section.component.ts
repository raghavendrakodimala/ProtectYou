import { HttpContext, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { formatUtcDateTime } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { Document as ClaimDocument, Message, MessageThread } from '../../../core/models/api.models';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { DocumentDownload } from './documents-section.component';
import { focusSectionItem, sectionFocusHint } from './section-focus';

/** One message as shown: its line of facts, text, attachments and whether it was sent (outbound). */
interface MessageView {
  readonly id: string;
  readonly outbound: boolean;
  readonly line: string;
  /** S3: the subject of a claimant email; null on a repairer message. */
  readonly subject: string | null;
  readonly text: string;
  readonly attachments: readonly ClaimDocument[];
}

/** The key of the one claimant thread among the thread keys (a repairer thread's key is its repairer's id). */
const CLAIMANT_THREAD_KEY = 'claimant';
const threadKey = (thread: MessageThread): string => thread.repairer?.id ?? CLAIMANT_THREAD_KEY;

/**
 * S-08e Repairer messages section (design: Angular "Components" `MessagesSectionComponent`, "Signal
 * state tree" section resources; ui-spec S-08e; US-46, US-47; FR-80, FR-82; AC-46.3, AC-46.6, AC-47.1,
 * AC-47.2).
 *
 * - E17 is read by a section resource, enabled once the section is opened, and marked
 *   `ERRORS_SHOWN_IN_PLACE`; a failed read shows `RefusalAlertComponent` with "Check again" (re-reads
 *   E17) when `classifyReadFailure` allows it (QH54-05).
 * - Thread list (one per claim × repairer) on the left; a thread whose `awaitingReply` is true shows
 *   the awaiting-reply marker (icon plus "reply owed" text, never the icon alone). The selected thread
 *   (the first by default) is shown on the right, oldest message at the top, with the "Reply owed" chip
 *   when it awaits a reply. The marker is the server's `awaitingReply`; the SPA decides nothing.
 * - Each message: direction (arrow plus the word), author or "logged by", date-time (UTC), the text as
 *   stored, attachments (each opens through `DocumentDownload`, E16); outbound shows "Sent
 *   (simulated)". No edit or delete.
 * - Writing (D-15) and logging a reply (D-16) are opened from the action bar (T9.18).
 * - Focus from History (AC-15.3; design.md "History focus hint", AC-15.3 review R1-2): a `Message` hint in
 *   the navigation state first selects the thread that holds the message (as a click would), then focuses
 *   the message (`py-message-{id}`, `tabindex="-1"`) on the next render, at most once. A message held by
 *   no thread, or a failed E17 read, drops the hint; nothing is selected or focused. The message shows the
 *   focused-row style (ui-spec §9.2).
 */
@Component({
  selector: 'app-messages-section',
  standalone: true,
  imports: [MatButton, MatIconModule, RefusalAlertComponent, SkeletonComponent],
  providers: [DocumentDownload],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-messages" aria-labelledby="py-messages-title">
      <h2 id="py-messages-title" class="py-section-title">{{ m.t('claim.sections.messages.title') }}</h2>
      @if (downloads.failure(); as failed) {
        <app-refusal-alert
          class="py-messages__download-failure"
          [refusal]="failed.failure.refusal"
          fallback="claim.sections.documents.openFailed"
          [action]="failed.failure.canCheckAgain ? openAgain : null"
          [showReference]="true"
          [dismissible]="true"
          (dismissed)="downloads.dismiss()"
        />
      }
      @if (threads(); as list) {
        @if (list.length === 0) {
          <p class="py-messages__empty">{{ m.t('claim.sections.messages.empty') }}</p>
        } @else {
          <div class="py-messages__layout">
            <nav class="py-messages__threads" [attr.aria-label]="m.t('claim.sections.messages.threads')">
              <ul>
                @for (thread of list; track threadKey(thread)) {
                  <li>
                    <button
                      type="button"
                      class="py-messages__thread"
                      [class.py-messages__thread--selected]="threadKey(thread) === selectedKeyOf()"
                      [attr.aria-current]="threadKey(thread) === selectedKeyOf() ? 'true' : null"
                      (click)="select(threadKey(thread))"
                    >
                      <span class="py-messages__thread-name">{{ threadName(thread) }}</span>
                      @if (thread.awaitingReply) {
                        <span class="py-messages__owed">
                          <mat-icon aria-hidden="true">mail</mat-icon>
                          {{ m.t('claim.sections.messages.replyOwed') }}
                        </span>
                      }
                    </button>
                  </li>
                }
              </ul>
            </nav>
            @if (selected(); as thread) {
              <section class="py-messages__thread-view" aria-labelledby="py-messages-thread-title">
                <div class="py-messages__thread-header">
                  <h3 id="py-messages-thread-title">{{ threadTitle(thread) }}</h3>
                  @if (thread.awaitingReply) {
                    <span class="py-messages__owed-chip">
                      <mat-icon aria-hidden="true">priority_high</mat-icon>
                      {{ m.enumLabel('flag', 'ReplyOwed') }}
                    </span>
                  }
                </div>
                <ol class="py-messages__list">
                  @for (message of messages(); track message.id) {
                    <li
                      class="py-messages__message"
                      [class.py-messages__message--inbound]="!message.outbound"
                      [id]="'py-message-' + message.id"
                      tabindex="-1"
                    >
                      <p class="py-messages__line">
                        <mat-icon aria-hidden="true">{{ message.outbound ? 'arrow_forward' : 'arrow_back' }}</mat-icon>
                        {{ message.line }}
                      </p>
                      @if (message.subject !== null) {
                        <p class="py-messages__subject">{{ message.subject }}</p>
                      }
                      <p class="py-messages__text">{{ message.text }}</p>
                      @if (message.attachments.length > 0) {
                        <ul class="py-messages__attachments">
                          @for (attachment of message.attachments; track attachment.id) {
                            <li>
                              <button
                                mat-button
                                type="button"
                                class="py-messages__attachment"
                                [disabled]="downloads.inFlight() === attachment.id"
                                [attr.aria-label]="m.t('claim.sections.documents.openNamed', { name: attachment.originalFileName })"
                                (click)="open(attachment)"
                              >
                                <mat-icon aria-hidden="true">attach_file</mat-icon>
                                {{ attachment.originalFileName }}
                              </button>
                            </li>
                          }
                        </ul>
                      }
                    </li>
                  }
                </ol>
              </section>
            }
          </div>
        }
      } @else if (loadFailure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="claim.sections.messages.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      } @else {
        <div class="py-messages__loading" aria-busy="true">
          <app-skeleton shape="block" />
        </div>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-messages {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .py-section-title {
      font: var(--mat-sys-title-medium);
      margin: 0;
    }

    .py-messages__empty {
      margin: 0;
      color: var(--mat-sys-on-surface-variant);
    }

    .py-messages__layout {
      display: grid;
      grid-template-columns: minmax(180px, 1fr) 3fr;
      gap: 16px;
    }

    .py-messages__threads ul,
    .py-messages__list,
    .py-messages__attachments {
      list-style: none;
      margin: 0;
      padding: 0;
    }

    .py-messages__thread {
      display: flex;
      flex-direction: column;
      align-items: flex-start;
      width: 100%;
      padding: 8px 12px;
      border: 0;
      border-radius: 8px;
      background: transparent;
      color: inherit;
      font: inherit;
      text-align: start;
      cursor: pointer;
    }

    .py-messages__thread--selected {
      background: var(--mat-sys-secondary-container);
      color: var(--mat-sys-on-secondary-container);
    }

    .py-messages__owed,
    .py-messages__owed-chip,
    .py-messages__line {
      display: inline-flex;
      align-items: center;
      gap: 4px;
    }

    .py-messages__owed {
      font: var(--mat-sys-body-small);
    }

    .py-messages__owed-chip {
      padding: 2px 8px;
      border: 1px solid var(--py-warning);
      border-radius: 8px;
      background: var(--py-warning-container);
      color: var(--py-warning-on-container);
      font: var(--mat-sys-label-medium);
    }

    .py-messages__thread-header {
      display: flex;
      align-items: center;
      gap: 12px;
      padding-bottom: 8px;
      border-bottom: 1px solid var(--mat-sys-outline-variant);

      h3 {
        font: var(--mat-sys-title-small);
        margin: 0;
      }
    }

    .py-messages__message {
      padding: 8px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);

      p {
        margin: 0;
      }
    }

    /* ui-spec §9.2 "Focused row": on :focus (not :focus-visible alone), gone when focus leaves. */
    .py-messages__message:focus {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: -2px;
      background: var(--py-row-highlight);
    }

    .py-messages__line {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
      font-variant-numeric: var(--py-numeric);
    }

    .py-messages__subject {
      padding-inline-start: 28px;
      font: var(--mat-sys-title-small);
      overflow-wrap: anywhere;
    }

    .py-messages__text {
      padding-inline-start: 28px;
      white-space: pre-wrap;
      overflow-wrap: anywhere;
    }

    .py-messages__attachments {
      padding-inline-start: 20px;
    }

    @media (max-width: 599px) {
      .py-messages__layout {
        grid-template-columns: 1fr;
      }
    }
  `,
})
export class MessagesSectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  protected readonly downloads = inject(DocumentDownload);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The History focus hint (AC-15.3), read once from the current navigation; used at most once. */
  private readonly pendingFocus = signal(sectionFocusHint('Message'));

  /** E17, enabled once this section is opened. */
  readonly messagesResource = httpResource<MessageThread[]>(() => {
    const claimNumber = this.store.claimNumber();
    // Read again after each append (code audit T9.12 item 1, R5-3); only while this section is open.
    this.store.appendVersion();
    if (!claimNumber || !this.store.openedSections().has('messages')) return undefined;
    return { url: apiPaths.messages(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /** The threads as the server lists them; `undefined` while loading or after a failure. */
  protected readonly threads = computed<readonly MessageThread[] | undefined>(() =>
    this.messagesResource.hasValue() ? this.messagesResource.value() : undefined);

  private readonly selectedKey = signal<string | null>(null);

  /** The thread shown on the right: the one chosen, else the first. */
  protected readonly selected = computed<MessageThread | undefined>(() => {
    const threads = this.threads() ?? [];
    const key = this.selectedKey();
    return threads.find((t) => threadKey(t) === key) ?? threads[0];
  });

  /** The key of the selected thread, for the thread list. */
  protected readonly selectedKeyOf = computed<string | null>(() => {
    const thread = this.selected();
    return thread ? threadKey(thread) : null;
  });

  protected readonly threadKey = threadKey;

  /** The selected thread's messages, oldest at the top (ui-spec S-08e, AC-47.2). */
  protected readonly messages = computed<readonly MessageView[]>(() => {
    const thread = this.selected();
    if (!thread) return [];
    return [...thread.messages]
      .sort((a, b) => Date.parse(a.occurredAt) - Date.parse(b.occurredAt))
      .map((message) => this.view(thread, message));
  });

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.messagesResource.status() === 'error' ? classifyReadFailure(this.messagesResource.error()) : null);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.messagesResource.reload());

  protected readonly openAgain: RefusalAlertAction = checkAgainAction(() => {
    const failed = this.downloads.failure();
    if (failed) this.open(failed.document);
  });

  constructor() {
    this.store.openSection('messages');
    // R1-2, two steps in one effect: once E17 has a value, find the thread holding the hinted message.
    // (i) none holds it: drop the hint; (ii) it is not the selected thread: select it and keep the hint;
    // (iii) on the re-run with it selected: focus the message and drop the hint. A failed read drops it.
    afterRenderEffect(() => {
      const hint = this.pendingFocus();
      if (hint === null) return;
      const threads = this.threads();
      if (threads === undefined) {
        if (this.messagesResource.status() === 'error') this.pendingFocus.set(null);
        return;
      }
      const holder = threads.find((t) => t.messages.some((message) => message.id === hint.ref));
      if (!holder) {
        this.pendingFocus.set(null);
        return;
      }
      if (this.selectedKeyOf() !== threadKey(holder)) {
        this.select(threadKey(holder));
        return;
      }
      focusSectionItem(this.host.nativeElement, 'py-message-' + hint.ref);
      this.pendingFocus.set(null);
    });
  }

  protected select(key: string): void {
    this.selectedKey.set(key);
  }

  protected open(document: ClaimDocument): void {
    const claimNumber = this.store.claimNumber();
    if (claimNumber) this.downloads.download(claimNumber, document);
  }

  /** The thread's name in the list: the repairer's, or "Claimant emails" (S3, LD-32). */
  protected threadName(thread: MessageThread): string {
    return thread.repairer?.name ?? this.m.t('claim.sections.messages.claimantThread');
  }

  protected threadTitle(thread: MessageThread): string {
    const repairer = thread.repairer;
    if (!repairer) return this.m.t('claim.sections.messages.claimantThread');
    return this.m.t('claim.sections.messages.repairer', {
      name: repairer.name,
      type: this.m.enumLabel('repairerType', repairer.type),
      market: repairer.market,
    });
  }

  private view(thread: MessageThread, message: Message): MessageView {
    const outbound = message.direction === 'Outbound';
    const direction = this.m.enumLabel('messageDirection', message.direction);
    const author = message.recordedBy.displayName;
    const dateTime = formatUtcDateTime(message.occurredAt, this.m.t('format.utc'));
    const line = outbound
      ? this.m.t('claim.sections.messages.outbound', {
        direction, author, dateTime, status: this.m.t('claim.sections.messages.sentSimulated'),
      })
      : this.m.t('claim.sections.messages.inbound', { direction, repairer: thread.repairer?.name ?? '', author, dateTime });
    return { id: message.id, outbound, line, subject: message.subject, text: message.text, attachments: message.attachments };
  }
}
