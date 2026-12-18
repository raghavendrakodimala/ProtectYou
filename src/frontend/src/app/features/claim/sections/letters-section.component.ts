import { HttpContext, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, computed, inject } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { formatUtcDateTime } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { LetterStatus, LetterSummary } from '../../../core/models/api.models';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { focusAfterDialogClose } from '../dialogs/claim-command-dialog';
import { LETTER_EVENTS, LetterDialogComponent, recipientLine } from '../dialogs/letter-dialog.component';
import { newestFirst } from './documents-section.component';

/**
 * The status of every letter in the list. `LetterSummaryDto` carries no status: a stored letter is
 * always `SentSimulated` (LD-28; a letter that failed is not stored and shows in History instead).
 */
const LISTED_LETTER_STATUS: LetterStatus = 'SentSimulated';

/**
 * S-08g Letters section (design: Angular "Components" `LettersSectionComponent`, "Signal state tree"
 * section resources, "Screen text"; ui-spec S-08g; US-49, US-50; FR-87, FR-93; AC-49.11; LD-28).
 *
 * - E19 is read by a section resource, enabled once the section is opened, and marked
 *   `ERRORS_SHOWN_IN_PLACE`; a failed read shows `RefusalAlertComponent` with "Check again" (re-reads
 *   E19) when `classifyReadFailure` allows it (QH54-05).
 * - Columns: event (`LETTER_EVENTS`), recipient with its type (`enum.recipientType`), subject as
 *   stored, sent date-time (UTC), status (`enum.letterStatus`), and "View", which opens D-19
 *   (`LetterDialogComponent`) read-only. The dialog data carries only the claim number and letter id.
 * - No resend, edit or delete.
 */
@Component({
  selector: 'app-letters-section',
  standalone: true,
  imports: [MatButton, RefusalAlertComponent, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-letters" aria-labelledby="py-letters-title">
      <h2 id="py-letters-title" class="py-section-title">{{ m.t('claim.sections.letters.title') }}</h2>
      @if (letters(); as rows) {
        @if (rows.length === 0) {
          <p class="py-letters__empty">{{ m.t('claim.sections.letters.empty') }}</p>
        } @else {
          <div class="py-table-scroll" role="region" tabindex="0" aria-labelledby="py-letters-title">
            <table class="py-table" aria-labelledby="py-letters-title">
              <thead>
                <tr>
                  <th scope="col">{{ m.t('claim.sections.letters.columns.event') }}</th>
                  <th scope="col">{{ m.t('claim.sections.letters.columns.recipient') }}</th>
                  <th scope="col">{{ m.t('claim.sections.letters.columns.subject') }}</th>
                  <th scope="col">{{ m.t('claim.sections.letters.columns.sent') }}</th>
                  <th scope="col">{{ m.t('claim.sections.letters.columns.status') }}</th>
                  <th scope="col"><span class="py-visually-hidden">{{ m.t('claim.sections.letters.columns.actions') }}</span></th>
                </tr>
              </thead>
              <tbody>
                @for (row of rows; track row.id) {
                  <tr>
                    <td class="py-letters__event">{{ m.t(events[row.templateKey]) }}</td>
                    <td class="py-letters__recipient">{{ recipient(row) }}</td>
                    <td class="py-letters__subject">{{ row.subject }}</td>
                    <td class="py-letters__sent">{{ dateTime(row.createdAt) }}</td>
                    <td class="py-letters__status">{{ status() }}</td>
                    <td>
                      <button
                        mat-button
                        type="button"
                        class="py-letters__view"
                        [attr.aria-label]="m.t('claim.sections.letters.viewNamed', { subject: row.subject })"
                        (click)="view(row)"
                      >
                        {{ m.t('claim.sections.letters.view') }}
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      } @else if (loadFailure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="claim.sections.letters.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      } @else {
        <div class="py-letters__loading" aria-busy="true">
          <app-skeleton shape="rows" [rows]="2" />
        </div>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-letters {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .py-section-title {
      font: var(--mat-sys-title-medium);
      margin: 0;
    }

    .py-letters__empty {
      margin: 0;
      color: var(--mat-sys-on-surface-variant);
    }

    .py-table-scroll {
      overflow-x: auto;
    }

    .py-table {
      width: 100%;
      border-collapse: collapse;

      th,
      td {
        padding: 8px 12px;
        text-align: start;
        border-bottom: 1px solid var(--mat-sys-outline-variant);
      }

      th {
        font: var(--mat-sys-title-small);
        color: var(--mat-sys-on-surface-variant);
      }
    }

    .py-letters__sent {
      font-variant-numeric: var(--py-numeric);
      white-space: nowrap;
    }
  `,
})
export class LettersSectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly events = LETTER_EVENTS;

  /** E19, enabled once this section is opened. */
  readonly lettersResource = httpResource<LetterSummary[]>(() => {
    const claimNumber = this.store.claimNumber();
    if (!claimNumber || !this.store.openedSections().has('letters')) return undefined;
    return { url: apiPaths.letters(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /** The letters, newest first; `undefined` while loading or after a failure. */
  protected readonly letters = computed<readonly LetterSummary[] | undefined>(() =>
    this.lettersResource.hasValue() ? newestFirst(this.lettersResource.value(), (l) => l.createdAt) : undefined);

  protected readonly status = computed(() => this.m.enumLabel('letterStatus', LISTED_LETTER_STATUS));

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.lettersResource.status() === 'error' ? classifyReadFailure(this.lettersResource.error()) : null);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.lettersResource.reload());

  constructor() {
    this.store.openSection('letters');
  }

  protected view(letter: LetterSummary): void {
    const claimNumber = this.store.claimNumber();
    if (!claimNumber) return;
    // The trigger is captured before D-19 opens; when D-19 closes focus returns to it, else to the claim `h1`
    // (code audit T9.14a item 10, T9.18 item 1). The handler ends with this section's `DestroyRef`
    // (design "Lifetime"; code audit T9.18 F1), so "Open History" leaving the section throws no NG0911.
    const trigger = this.host.nativeElement.ownerDocument.activeElement;
    focusAfterDialogClose(LetterDialogComponent.open(this.dialog, { claimNumber, letterId: letter.id }), trigger, this.injector);
  }

  protected recipient(letter: LetterSummary): string {
    return recipientLine(this.m, letter.recipientName, letter.recipientType);
  }

  protected dateTime(instant: string): string {
    return formatUtcDateTime(instant, '').trimEnd();
  }
}
