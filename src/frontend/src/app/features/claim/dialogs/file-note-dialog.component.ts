import { ChangeDetectionStrategy, Component, inject, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import {
  MAT_DIALOG_DATA, MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle,
} from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { MessageService } from '../../../core/i18n/message.service';
import { ClaimAction, FileNote, FileNoteRequest } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { AppendCreated } from '../claim.store';
import {
  AppendClaimDialog, ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH,
} from './claim-command-dialog';

/** The ids the D-17 configuration and template share. */
const FILE_NOTE_TITLE_ID = 'py-file-note-title';
const FILE_NOTE_LEAD_ID = 'py-file-note-lead';

/**
 * D-17 data (R5-2): the opener's injector and, for the mistaken-payment variant (Payments row "Record
 * as made in error…", US-42, FR-72), the payment reference the text is pre-filled with. An identifier,
 * never display text.
 */
export interface FileNoteDialogData extends ClaimDialogData {
  readonly madeInErrorReference?: string;
}

/**
 * The pre-filled text of the mistaken-payment variant (FR-72, AC-42.1): "payment {reference} recorded
 * in error; finance to recover", from the catalogue. The adjuster may edit it before adding the note.
 */
export function madeInErrorNoteText(m: MessageService, reference: string): string {
  return m.t('claim.dialogs.fileNote.madeInError', { reference });
}

/**
 * D-17 Add file note (design: Angular "Components" `FileNoteDialogComponent`; E37; ui-spec D-17,
 * S-08f, §9.7; US-42, US-48; FR-72, FR-84, FR-85; AC-42.1, AC-48.4).
 *
 * - One text field (`ReasonFieldComponent` with the E03 `noteText` rule, 1–4000, counter "n / 4000").
 * - Sends E37 `FileNoteRequest` as an append (`AppendClaimDialog`): no `If-Match`; the success adds one
 *   file note to the counts through `applyAppend` and closes with `undefined`.
 * - Opened from the header append "Add file note" and, pre-filled, from the Payments row "Record as made
 *   in error…" (`madeInErrorReference`).
 */
@Component({
  selector: 'app-file-note-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogTitle,
    MatProgressSpinner, ReasonFieldComponent, RefusalAlertComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.fileNote.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      <p class="py-append-dialog__lead" [id]="leadId">{{ m.t('claim.dialogs.fileNote.lead') }}</p>
      <app-reason-field
        label="claim.dialogs.fileNote.text"
        rule="noteText"
        fieldId="py-file-note-text"
        [rows]="5"
        [submitted]="submitted()"
        [(value)]="text"
      />
      <p class="py-append-dialog__required">{{ m.t('common.requiredNote') }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-append-dialog__cancel" mat-dialog-close [disabled]="submission.isBusy()">
        {{ m.t('common.cancel') }}
      </button>
      <button
        mat-flat-button
        type="button"
        class="py-append-dialog__confirm"
        [disabled]="!canSubmit()"
        [attr.aria-busy]="submission.isBusy()"
        (click)="confirm()"
      >
        @if (submission.isBusy()) {
          <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
          {{ m.t('common.saving') }}
        } @else {
          {{ m.t('claim.dialogs.fileNote.confirm') }}
        }
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    app-refusal-alert,
    app-unknown-outcome {
      margin-bottom: 12px;
    }

    .py-append-dialog__lead {
      margin: 0 0 16px;
    }

    .py-append-dialog__required {
      margin: 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-append-dialog__confirm mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class FileNoteDialogComponent extends AppendClaimDialog<FileNote> {
  protected readonly titleId = FILE_NOTE_TITLE_ID;
  protected readonly leadId = FILE_NOTE_LEAD_ID;

  private readonly data = inject<FileNoteDialogData>(MAT_DIALOG_DATA);
  /** The note text; the mistaken-payment variant starts with the FR-72 sentence. */
  protected readonly text = signal(
    this.data.madeInErrorReference ? madeInErrorNoteText(this.m, this.data.madeInErrorReference) : '');
  private readonly textField = viewChild.required(ReasonFieldComponent);

  /** Opens D-17 (R5-2): the only way the header and the Payments section open it. */
  static open(dialog: MatDialog, data: FileNoteDialogData): MatDialogRef<FileNoteDialogComponent, ClaimDialogResult> {
    return dialog.open<FileNoteDialogComponent, FileNoteDialogData, ClaimDialogResult>(FileNoteDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
      autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: FILE_NOTE_TITLE_ID, ariaDescribedBy: FILE_NOTE_LEAD_ID,
    });
  }

  protected action(): ClaimAction {
    return 'AddFileNote';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const field = this.textField();
    const error = field.error();
    return error === null ? [] : [{ id: field.fieldId(), text: error, focus: () => field.focus() }];
  }

  protected fieldsValid(): boolean {
    return this.textField().valid();
  }

  protected appendRequest(claimNumber: string): { url: string; body: FileNoteRequest } {
    return { url: apiPaths.notes(claimNumber), body: { text: this.text() } };
  }

  protected created(): AppendCreated {
    return { fileNotes: 1 };
  }

  protected successMessage(): string {
    return this.m.t('claim.dialogs.fileNote.success');
  }
}
