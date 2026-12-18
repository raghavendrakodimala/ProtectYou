import { HttpContext, httpResource } from '@angular/common/http';
import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, EnvironmentInjector, afterNextRender, computed, inject } from '@angular/core';
import { MatAnchor, MatButton } from '@angular/material/button';
import {
  MAT_DIALOG_DATA, MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle,
} from '@angular/material/dialog';
import { NavigationCancel, NavigationEnd, NavigationError, NavigationSkipped, Router, RouterLink } from '@angular/router';
import { filter, take } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { UtcDateTimePipe } from '../../../core/format/date.pipes';
import { MessageKey } from '../../../core/i18n/message-key';
import { MessageService } from '../../../core/i18n/message.service';
import { Letter, LetterTemplateKey, RecipientType } from '../../../core/models/api.models';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';

/**
 * The event that produced a letter, by template (E-T9.01a (b), E-T9.01a-1, E-T9.01a-2): each template
 * has exactly one trigger. A literal, fully typed map of the four keys: no key is built at run time,
 * and a new template without an entry fails the build. Used by the Letters "Event" column and D-19.
 */
export const LETTER_EVENTS: Readonly<Record<LetterTemplateKey, MessageKey>> = {
  Approved: 'claim.sections.letters.event.Approved',
  Declined: 'claim.sections.letters.event.Declined',
  PaymentAdviceClaimant: 'claim.sections.letters.event.PaymentAdviceClaimant',
  PaymentAdviceRepairer: 'claim.sections.letters.event.PaymentAdviceRepairer',
};

/** "{name} ({recipientType})", for example "Jane Doe (Claimant)". */
export function recipientLine(m: MessageService, name: string, recipientType: RecipientType): string {
  return m.t('claim.sections.letters.recipientValue', { name, recipientType: m.enumLabel('recipientType', recipientType) });
}

/** The History section heading (`HistorySectionComponent`, `h2#py-history-title`, `tabindex="-1"` in its template). */
const HISTORY_HEADING_ID = 'py-history-title';

/** The D-19 title id, named by `ariaLabelledBy` (code audit T9.12b call 2). */
const LETTER_TITLE_ID = 'py-letter-title';
/** D-19 is wider than the 560 px dialogs: the letter text is read in it (ui-spec §5). */
const LETTER_DIALOG_WIDTH = '720px';
const LETTER_DIALOG_MAX_WIDTH = '95vw';

/** D-19 data: identifiers only, never display text (Angular "Screen text"). */
export interface LetterDialogData {
  readonly claimNumber: string;
  readonly letterId: string;
}

/**
 * D-19 View letter (design: Angular "Components" `LetterDialogComponent`, "Screen text"; ui-spec D-19;
 * US-49, US-50; FR-87…FR-91; LD-28).
 *
 * - Reads E20 for the letter in its data, marked `ERRORS_SHOWN_IN_PLACE`. A failed read shows
 *   `RefusalAlertComponent` (for example 404 `LETTER_NOT_FOUND` with the server's `detail`) and "Check
 *   again" (re-reads E20) when `classifyReadFailure` allows it.
 * - Read-only: recipient, channel (`enum.letterChannel`), template (`enum.letterTemplateKey`), subject,
 *   event (`LETTER_EVENTS`), date-time (UTC), status (`enum.letterStatus`), and the full text in a
 *   scrollable region. Subject and body are shown as stored, by text interpolation only (never as
 *   markup); line breaks are kept by CSS.
 * - "Open History" (ui-spec D-19, T9.13 follow-up) closes the dialog, opens the claim's History section
 *   and moves focus to the History section heading. No edit, resend or delete.
 */
@Component({
  selector: 'app-letter-dialog',
  standalone: true,
  imports: [
    MatAnchor, MatButton, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogTitle, RefusalAlertComponent,
    RouterLink, SkeletonComponent, UtcDateTimePipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.letter.title') }}</h2>
    <mat-dialog-content>
      @if (letter(); as letter) {
        <dl class="py-letter__facts">
          <dt>{{ m.t('claim.dialogs.letter.recipient') }}</dt>
          <dd class="py-letter__recipient">{{ recipient() }}</dd>
          <dt>{{ m.t('claim.dialogs.letter.channel') }}</dt>
          <dd class="py-letter__channel">{{ m.enumLabel('letterChannel', letter.channel) }}</dd>
          <dt>{{ m.t('claim.dialogs.letter.template') }}</dt>
          <dd class="py-letter__template">{{ m.enumLabel('letterTemplateKey', letter.templateKey) }}</dd>
          <dt>{{ m.t('claim.dialogs.letter.subject') }}</dt>
          <dd class="py-letter__subject">{{ letter.subject }}</dd>
          <dt>{{ m.t('claim.dialogs.letter.event') }}</dt>
          <dd class="py-letter__event">{{ m.t(events[letter.templateKey]) }}</dd>
          <dt>{{ m.t('claim.dialogs.letter.sent') }}</dt>
          <dd class="py-letter__sent">{{ letter.createdAt | utcDateTime }}</dd>
          <dt>{{ m.t('claim.dialogs.letter.status') }}</dt>
          <dd class="py-letter__status">{{ m.enumLabel('letterStatus', letter.status) }}</dd>
        </dl>
        <div class="py-letter__body" role="region" tabindex="0" [attr.aria-label]="m.t('claim.dialogs.letter.body')">{{ letter.body }}</div>
      } @else if (loadFailure(); as failure) {
        <app-refusal-alert
          [refusal]="failure.refusal"
          fallback="claim.dialogs.letter.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
          [focusOnShow]="true"
        />
      } @else {
        <div class="py-letter__loading" aria-busy="true">
          <app-skeleton shape="lines" [rows]="6" />
        </div>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      @if (letter()) {
        <a mat-button class="py-letter__history" [routerLink]="historyLink" mat-dialog-close (click)="focusHistoryHeadingAfterNavigation()">
          {{ m.t('claim.dialogs.letter.viewHistory') }}
        </a>
      }
      <button mat-flat-button type="button" class="py-letter__close" mat-dialog-close>{{ m.t('common.close') }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .py-letter__facts {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 4px 12px;
      margin: 0 0 12px;

      dt {
        color: var(--mat-sys-on-surface-variant);
      }

      dd {
        margin: 0;
        overflow-wrap: anywhere;
      }
    }

    .py-letter__sent {
      font-variant-numeric: var(--py-numeric);
    }

    .py-letter__body {
      max-height: 40vh;
      overflow-y: auto;
      padding: 12px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
      white-space: pre-wrap;
      overflow-wrap: anywhere;
    }

    .py-letter__body:focus-visible {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: 2px;
    }
  `,
})
export class LetterDialogComponent {
  protected readonly m = inject(MessageService);
  protected readonly data = inject<LetterDialogData>(MAT_DIALOG_DATA);

  protected readonly titleId = LETTER_TITLE_ID;
  protected readonly events = LETTER_EVENTS;
  protected readonly historyLink: readonly string[] = ['/claims', this.data.claimNumber, 'history'];

  /**
   * Opens D-19 (code audit T9.12b call 2, R5-2 extended to D-19): the only way the Letters and History
   * sections open it. Width 720 px, max width 95vw, `ariaLabelledBy` the title, the default `restoreFocus`
   * (focus returns to the button that opened it).
   */
  static open(dialog: MatDialog, data: LetterDialogData): MatDialogRef<LetterDialogComponent, void> {
    return dialog.open<LetterDialogComponent, LetterDialogData, void>(LetterDialogComponent, {
      data, width: LETTER_DIALOG_WIDTH, maxWidth: LETTER_DIALOG_MAX_WIDTH, ariaLabelledBy: LETTER_TITLE_ID,
    });
  }

  /** E20 for the letter in the dialog data. */
  readonly letterResource = httpResource<Letter>(() => ({
    url: apiPaths.letter(this.data.claimNumber, this.data.letterId),
    context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
  }));

  protected readonly letter = computed<Letter | undefined>(() =>
    this.letterResource.hasValue() ? this.letterResource.value() : undefined);

  protected readonly recipient = computed(() => {
    const letter = this.letter();
    return letter ? recipientLine(this.m, letter.recipientName, letter.recipientType) : '';
  });

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.letterResource.status() === 'error' ? classifyReadFailure(this.letterResource.error()) : null);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.letterResource.reload());

  private readonly router = inject(Router);
  private readonly environment = inject(EnvironmentInjector);
  private readonly document = inject(DOCUMENT);

  /**
   * "Open History": the link navigates and closes the dialog; once the navigation ends, focus moves to
   * the History section heading after the next render (ui-spec D-19). The dialog is destroyed by then,
   * so the render hook is registered on the environment injector. A cancelled, failed or skipped
   * navigation moves no focus. Focus set here wins over the dialog's focus restore, which only acts
   * while focus is still on the page body or inside the dialog.
   */
  protected focusHistoryHeadingAfterNavigation(): void {
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd || e instanceof NavigationCancel
        || e instanceof NavigationError || e instanceof NavigationSkipped),
      take(1),
    ).subscribe((e) => {
      if (!(e instanceof NavigationEnd)) {
        return;
      }
      afterNextRender({
        write: () => {
          const heading = this.document.getElementById(HISTORY_HEADING_ID);
          heading?.focus();
        },
      }, { injector: this.environment });
    });
  }
}
