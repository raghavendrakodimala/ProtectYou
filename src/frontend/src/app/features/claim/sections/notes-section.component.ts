import { HttpContext, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { formatUtcDateTime } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { FileNote } from '../../../core/models/api.models';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { newestFirst } from './documents-section.component';

/**
 * S-08f File notes section (design: Angular "Components" `NotesSectionComponent`, "Signal state tree"
 * section resources; ui-spec S-08f; US-48; FR-84; AC-48.1, AC-48.2; DOM-77).
 *
 * - E18 is read by a section resource, enabled once the section is opened, and marked
 *   `ERRORS_SHOWN_IN_PLACE`; a failed read shows `RefusalAlertComponent` with "Check again" (re-reads
 *   E18) when `classifyReadFailure` allows it (QH54-05).
 * - Newest first: author, date-time (UTC) and the text, shown with text interpolation as stored.
 * - The heading says "internal": notes never go to the customer. No edit or delete. Adding a note is
 *   D-17, opened from the action bar (T9.18).
 */
@Component({
  selector: 'app-notes-section',
  standalone: true,
  imports: [RefusalAlertComponent, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-notes" aria-labelledby="py-notes-title">
      <h2 id="py-notes-title" class="py-section-title">{{ m.t('claim.sections.notes.title') }}</h2>
      @if (notes(); as items) {
        @if (items.length === 0) {
          <p class="py-notes__empty">{{ m.t('claim.sections.notes.empty') }}</p>
        } @else {
          <ul class="py-notes__list">
            @for (note of items; track note.id) {
              <li class="py-notes__note">
                <p class="py-notes__byline">
                  {{ m.t('claim.sections.notes.byline', { author: note.author.displayName, dateTime: dateTime(note.createdAt) }) }}
                </p>
                <p class="py-notes__text">{{ note.text }}</p>
              </li>
            }
          </ul>
        }
      } @else if (loadFailure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="claim.sections.notes.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      } @else {
        <div class="py-notes__loading" aria-busy="true">
          <app-skeleton shape="lines" [rows]="4" />
        </div>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-notes {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .py-section-title {
      font: var(--mat-sys-title-medium);
      margin: 0;
    }

    .py-notes__empty {
      margin: 0;
      color: var(--mat-sys-on-surface-variant);
    }

    .py-notes__list {
      list-style: none;
      margin: 0;
      padding: 0;
      display: flex;
      flex-direction: column;
    }

    .py-notes__note {
      padding: 8px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);

      p {
        margin: 0;
      }
    }

    .py-notes__byline {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
      font-variant-numeric: var(--py-numeric);
    }

    .py-notes__text {
      white-space: pre-wrap;
      overflow-wrap: anywhere;
    }
  `,
})
export class NotesSectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);

  /** E18, enabled once this section is opened. */
  readonly notesResource = httpResource<FileNote[]>(() => {
    const claimNumber = this.store.claimNumber();
    // Read again after each append (code audit T9.12 item 1, R5-3); only while this section is open.
    this.store.appendVersion();
    if (!claimNumber || !this.store.openedSections().has('notes')) return undefined;
    return { url: apiPaths.notes(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /** The notes, newest first (ui-spec S-08f); `undefined` while loading or after a failure. */
  protected readonly notes = computed<readonly FileNote[] | undefined>(() =>
    this.notesResource.hasValue() ? newestFirst(this.notesResource.value(), (n) => n.createdAt) : undefined);

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.notesResource.status() === 'error' ? classifyReadFailure(this.notesResource.error()) : null);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.notesResource.reload());

  constructor() {
    this.store.openSection('notes');
  }

  protected dateTime(instant: string): string {
    return formatUtcDateTime(instant, this.m.t('format.utc'));
  }
}
