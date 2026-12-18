import { ChangeDetectionStrategy, Component, computed, effect, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatCheckbox } from '@angular/material/checkbox';
import { ErrorStateMatcher } from '@angular/material/core';
import {
  MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle,
} from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatSelect, MatSelectModule } from '@angular/material/select';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimAction, Document } from '../../../core/models/api.models';
import { AttachmentFieldComponent } from '../../../shared/attachment-field/attachment-field.component';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { AppendCreated } from '../claim.store';
import {
  AppendClaimDialog, ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH,
} from './claim-command-dialog';

/** The ids the D-14 configuration and template share. */
const ATTACH_TITLE_ID = 'py-attach-document-title';
const ATTACH_LEAD_ID = 'py-attach-document-lead';
const FILE_ID = 'py-attach-document-file';
const FILE_ERROR_ID = 'py-attach-document-file-error';
const TYPE_ID = 'py-attach-document-type';
const CONFIRM_ID = 'py-attach-document-confirm';
const CONFIRM_ERROR_ID = 'py-attach-document-confirm-error';

/** D-14 data (R5-2): see `ClaimDialogData`. */
export type AttachDocumentDialogData = ClaimDialogData;

/**
 * The E40 multipart body in the designed order (LLD-7, SAR-3-05c, SEC-20): `documentType`,
 * `confirmedClaimNumber`, then `file`. `confirmedClaimNumber` is always sent with the file, empty when
 * the claim number was not confirmed (the server then refuses with `CLAIM_NUMBER_CONFIRMATION_REQUIRED`).
 */
export function documentFormData(documentType: string, confirmedClaimNumber: string, file: File): FormData {
  const form = new FormData();
  form.append('documentType', documentType);
  form.append('confirmedClaimNumber', confirmedClaimNumber);
  form.append('file', file, file.name);
  return form;
}

/**
 * D-14 Attach document (design: Angular "Components" `AttachDocumentDialogComponent`, "Screen text"
 * mirrors table; E40; LLD-7; ui-spec D-14, §9.7; OQ-UI-09 (checkbox); US-43, US-44; FR-73…FR-77;
 * AC-43.x, AC-44.x).
 *
 * - File (`AttachmentFieldComponent`, single): a wrong type or a file over the E03 size limit is refused
 *   in the browser before anything is sent (`mirror.DOCUMENT_TYPE_NOT_ALLOWED.Detail`).
 * - Type: the E03 `documentTypes` (label shown, code sent; R7.1-4); none chosen shows
 *   `mirror.VALIDATION_FAILED.Field.documentType.Required`.
 * - The claim-number confirmation is a checkbox showing the number in bold (OQ-UI-09); not ticked shows
 *   `mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail`. "Attach" stays enabled; a press with an error
 *   shows the field errors and the error summary and attaches nothing (AC-43.2, AC-43.3).
 * - Sends E40 as an append with `documentFormData`; the success adds one document to the counts.
 */
@Component({
  selector: 'app-attach-document-dialog',
  standalone: true,
  imports: [
    AttachmentFieldComponent, DialogErrorSummaryComponent, MatButton, MatCheckbox, MatDialogActions, MatDialogClose,
    MatDialogContent, MatDialogTitle, MatFormFieldModule, MatProgressSpinner, MatSelectModule, RefusalAlertComponent,
    UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="ids.title">{{ m.t('claim.dialogs.attachDocument.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      <p class="py-append-dialog__lead" [id]="ids.lead">{{ m.t('claim.dialogs.attachDocument.lead') }}</p>
      <app-attachment-field label="claim.dialogs.attachDocument.file" [fieldId]="ids.file" [(files)]="files" />
      @if (fileMissing()) {
        <p class="py-append-dialog__error" [id]="ids.fileError">{{ m.t('claim.dialogs.attachDocument.fileRequired') }}</p>
      }
      <mat-form-field appearance="outline" class="py-append-dialog__field">
        <mat-label>{{ m.t('claim.dialogs.attachDocument.type') }}</mat-label>
        <mat-select
          class="py-attach-document__type"
          required
          [id]="ids.type"
          [value]="documentType()"
          [errorStateMatcher]="typeMatcher"
          (selectionChange)="documentType.set($event.value)"
        >
          @for (t of reference.documentTypes(); track t.code) {
            <mat-option [value]="t.code">{{ t.label }}</mat-option>
          }
        </mat-select>
        @if (typeMissing()) {
          <mat-error>{{ m.t('mirror.VALIDATION_FAILED.Field.documentType.Required') }}</mat-error>
        }
      </mat-form-field>
      <mat-checkbox
        class="py-append-dialog__confirmation"
        [id]="ids.confirm"
        [checked]="confirmed()"
        [aria-describedby]="confirmMissing() ? ids.confirmError : ''"
        (change)="confirmed.set($event.checked)"
      >
        {{ m.t('claim.dialogs.attachDocument.confirmClaimNumber') }} <strong>{{ claimNumber() }}</strong>
      </mat-checkbox>
      @if (confirmMissing()) {
        <p class="py-append-dialog__error" [id]="ids.confirmError">{{ m.t('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail') }}</p>
      }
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
          {{ m.t('claim.dialogs.attachDocument.confirm') }}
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

    .py-append-dialog__field {
      width: 100%;
      margin-top: 16px;
    }

    .py-append-dialog__error {
      margin: 4px 0 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-error);
    }

    .py-append-dialog__required {
      margin: 8px 0 0;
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
export class AttachDocumentDialogComponent extends AppendClaimDialog<Document> {
  protected readonly ids = {
    title: ATTACH_TITLE_ID, lead: ATTACH_LEAD_ID, file: FILE_ID, fileError: FILE_ERROR_ID, type: TYPE_ID,
    confirm: CONFIRM_ID, confirmError: CONFIRM_ERROR_ID,
  } as const;

  protected readonly files = signal<readonly File[]>([]);
  protected readonly documentType = signal<string | null>(null);
  protected readonly confirmed = signal(false);

  protected readonly fileMissing = computed(() => this.submitted() && this.files().length === 0);
  protected readonly typeMissing = computed(() => this.submitted() && !this.documentType());
  protected readonly confirmMissing = computed(() => this.submitted() && !this.confirmed());

  /** Material shows the select's error state exactly when its error message is shown. */
  protected readonly typeMatcher: ErrorStateMatcher = { isErrorState: () => this.typeMissing() };

  private readonly fileField = viewChild.required(AttachmentFieldComponent);
  private readonly typeSelect = viewChild.required(MatSelect);
  private readonly confirmBox = viewChild.required(MatCheckbox);

  constructor() {
    super();
    // Without a forms control MatSelect never re-reads its matcher by itself (as `ReasonFieldComponent`).
    effect(() => {
      this.typeMissing();
      this.typeSelect().updateErrorState();
    });
  }

  /** Opens D-14 (R5-2): the only way the header opens it. */
  static open(
    dialog: MatDialog, data: AttachDocumentDialogData,
  ): MatDialogRef<AttachDocumentDialogComponent, ClaimDialogResult> {
    return dialog.open<AttachDocumentDialogComponent, AttachDocumentDialogData, ClaimDialogResult>(
      AttachDocumentDialogComponent, {
        data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
        autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: ATTACH_TITLE_ID, ariaDescribedBy: ATTACH_LEAD_ID,
      });
  }

  protected action(): ClaimAction {
    return 'AttachDocument';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const errors: DialogFieldError[] = [];
    if (this.files().length === 0) {
      const field = this.fileField();
      errors.push({ id: FILE_ID, text: this.m.t('claim.dialogs.attachDocument.fileRequired'), focus: () => field.focus() });
    }
    if (!this.documentType()) {
      const select = this.typeSelect();
      errors.push({ id: TYPE_ID, text: this.m.t('mirror.VALIDATION_FAILED.Field.documentType.Required'), focus: () => select.focus() });
    }
    if (!this.confirmed()) {
      const box = this.confirmBox();
      errors.push({ id: CONFIRM_ID, text: this.m.t('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail'), focus: () => box.focus() });
    }
    return errors;
  }

  protected fieldsValid(): boolean {
    return this.files().length === 1 && !!this.documentType() && this.confirmed();
  }

  protected appendRequest(claimNumber: string): { url: string; body: FormData } {
    const confirmed = this.confirmed() ? claimNumber : '';
    return { url: apiPaths.documents(claimNumber), body: documentFormData(this.documentType() ?? '', confirmed, this.files()[0]) };
  }

  protected created(): AppendCreated {
    return { documents: 1 };
  }

  protected successMessage(): string {
    return this.m.t('claim.dialogs.attachDocument.success');
  }
}
