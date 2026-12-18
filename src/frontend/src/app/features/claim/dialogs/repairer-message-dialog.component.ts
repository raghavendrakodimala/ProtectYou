import { HttpContext, HttpParams, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, Directive, computed, effect, signal, viewChild, viewChildren } from '@angular/core';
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
import { CommandSubmission, ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { MessageKey } from '../../../core/i18n/message-key';
import { PluralKey } from '../../../core/i18n/message.service';
import { ClaimAction, ClaimantEmailRequest, Message, Repairer } from '../../../core/models/api.models';
import { AttachmentFieldComponent } from '../../../shared/attachment-field/attachment-field.component';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import {
  RefusalAlertAction, RefusalAlertComponent, checkAgainAction,
} from '../../../shared/refusal-alert/refusal-alert.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { AppendCreated } from '../claim.store';
import {
  AppendClaimDialog, ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH,
} from './claim-command-dialog';

/** One attachment of a message: the file and the document type code chosen for it. */
export interface MessageAttachment {
  readonly file: File;
  readonly documentType: string;
}

/**
 * The E38/E39 multipart body in the designed order (LLD-7, SAR-3-05c, SEC-20): `repairerId`, `text`,
 * then, when the message carries files, `confirmedClaimNumber` (always, empty when not confirmed), one
 * `documentTypes[]` per file in file order and then the `files[]` sections. A message without files
 * sends no `confirmedClaimNumber` (the server refuses a present but empty one).
 */
export function messageFormData(
  repairerId: string, text: string, confirmedClaimNumber: string, attachments: readonly MessageAttachment[],
): FormData {
  const form = new FormData();
  form.append('repairerId', repairerId);
  form.append('text', text);
  if (attachments.length > 0) {
    form.append('confirmedClaimNumber', confirmedClaimNumber);
    for (const a of attachments) form.append('documentTypes[]', a.documentType);
    for (const a of attachments) form.append('files[]', a.file, a.file.name);
  }
  return form;
}

/** The catalogue keys of one repairer message dialog (D-15 or D-16). */
export interface RepairerMessageKeys {
  readonly title: MessageKey;
  readonly privacyReminder: MessageKey;
  readonly repairer: MessageKey;
  readonly repairerRequired: MessageKey;
  readonly repairersLoadFailed: MessageKey;
  readonly text: MessageKey;
  readonly attachments: MessageKey;
  readonly documentType: MessageKey;
  readonly confirmClaimNumber: PluralKey;
  readonly confirm: MessageKey;
  readonly success: MessageKey;
  /** S3 (E45): present on D-15 only; D-16 has no claimant recipient. */
  readonly claimant?: RepairerClaimantKeys;
}

/** The catalogue keys of the S3 claimant recipient of D-15. */
export interface RepairerClaimantKeys {
  readonly option: MessageKey;
  readonly subject: MessageKey;
  readonly success: MessageKey;
}

/** The recipient value of the S3 "Claimant (email, simulated)" option; never a repairer id. */
export const CLAIMANT_RECIPIENT = 'claimant';

/** The ids of one repairer message dialog, from its prefix. */
function messageIds(prefix: string) {
  return {
    title: `${prefix}-title`, lead: `${prefix}-privacy`, repairer: `${prefix}-repairer`, text: `${prefix}-text`,
    subject: `${prefix}-subject`,
    attachments: `${prefix}-attachments`, confirm: `${prefix}-confirm`, confirmError: `${prefix}-confirm-error`,
  } as const;
}

/**
 * The D-15 and D-16 view (the two dialogs differ only in their keys, ids, path and action). Kept as
 * `template:` and `styles:` properties so the display-text check reads the template as HTML.
 */
export const REPAIRER_MESSAGE_VIEW = {
  template: `
  <h2 mat-dialog-title [id]="ids.title">{{ m.t(keys.title, { claimNumber: claimNumber() }) }}</h2>
  <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
    <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
    @if (otherRefusal(); as refusal) {
      <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
    }
    <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    <p class="py-append-dialog__lead py-repairer-message__privacy" [id]="ids.lead">{{ m.t(keys.privacyReminder) }}</p>
    @if (repairersFailure(); as failure) {
      <app-refusal-alert
        [refusal]="failure.refusal"
        [fallback]="keys.repairersLoadFailed"
        [action]="failure.canCheckAgain ? checkRepairersAgain : null"
        [showReference]="true"
      />
    }
    <mat-form-field appearance="outline" class="py-append-dialog__field">
      <mat-label>{{ m.t(keys.repairer) }}</mat-label>
      <mat-select
        #repairerSelect
        class="py-repairer-message__repairer"
        required
        [id]="ids.repairer"
        [value]="repairerId()"
        [errorStateMatcher]="repairerMatcher"
        (selectionChange)="chooseRecipient($event.value)"
      >
        @for (r of repairers(); track r.id) {
          <mat-option [value]="r.id">{{ r.name }}</mat-option>
        }
        @if (claimantKeys(); as claimant) {
          <mat-option class="py-repairer-message__claimant" [value]="claimantRecipient">{{ m.t(claimant.option) }}</mat-option>
        }
      </mat-select>
      @if (repairerMissing()) {
        <mat-error>{{ m.t(keys.repairerRequired) }}</mat-error>
      }
    </mat-form-field>
    @if (isClaimant() && claimantKeys(); as claimant) {
      <app-reason-field
        #subjectField
        class="py-repairer-message__subject"
        [label]="claimant.subject"
        rule="messageText"
        [fieldId]="ids.subject"
        [rows]="1"
        [submitted]="submitted()"
        [(value)]="subject"
      />
    }
    <app-reason-field #textField [label]="keys.text" rule="messageText" [fieldId]="ids.text" [rows]="5" [submitted]="submitted()" [(value)]="text" />
    @if (!isClaimant()) {
      <app-attachment-field [label]="keys.attachments" [multiple]="true" [required]="false" [fieldId]="ids.attachments" [(files)]="files" />
    }
    @for (file of files(); track file; let i = $index) {
      <mat-form-field appearance="outline" class="py-append-dialog__field py-repairer-message__type">
        <mat-label>{{ m.t(keys.documentType, { name: file.name }) }}</mat-label>
        <mat-select
          #typeSelect
          required
          [id]="typeId(i)"
          [value]="types().get(file) ?? null"
          [errorStateMatcher]="typeMatcher(file)"
          (selectionChange)="setType(file, $event.value)"
        >
          @for (t of reference.documentTypes(); track t.code) {
            <mat-option [value]="t.code">{{ t.label }}</mat-option>
          }
        </mat-select>
        @if (submitted() && !types().get(file)) {
          <mat-error>{{ m.t('mirror.VALIDATION_FAILED.Field.documentType.Required') }}</mat-error>
        }
      </mat-form-field>
    }
    @if (files().length > 0) {
      <mat-checkbox
        class="py-append-dialog__confirmation"
        [id]="ids.confirm"
        [checked]="confirmed()"
        [aria-describedby]="confirmMissing() ? ids.confirmError : ''"
        (change)="confirmed.set($event.checked)"
      >
        {{ m.plural(keys.confirmClaimNumber, files().length) }} <strong>{{ claimNumber() }}</strong>
      </mat-checkbox>
      @if (confirmMissing()) {
        <p class="py-append-dialog__error" [id]="ids.confirmError">{{ m.t('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail') }}</p>
      }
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
        {{ m.t(keys.confirm) }}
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
  }

  .py-repairer-message__type {
    margin-top: 12px;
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
} as const;

/** The imports of the D-15 and D-16 template. */
export const REPAIRER_MESSAGE_IMPORTS = [
  AttachmentFieldComponent, DialogErrorSummaryComponent, MatButton, MatCheckbox, MatDialogActions, MatDialogClose,
  MatDialogContent, MatDialogTitle, MatFormFieldModule, MatProgressSpinner, MatSelectModule, ReasonFieldComponent,
  RefusalAlertComponent, UnknownOutcomeComponent,
];

/**
 * What D-15 New message and D-16 Log repairer reply share (design: Angular "Components"
 * `RepairerMessageDialogComponent`, `LogReplyDialogComponent`; E04, E38, E39; LLD-7; ui-spec D-15 / D-16,
 * §9.7; H49; US-46, US-47; FR-79…FR-83; AC-46.x, AC-47.x).
 *
 * - Repairer: E04 for the claim's market (partner repairers only, never vendors, AC-46.1), read by an
 *   `httpResource` marked `ERRORS_SHOWN_IN_PLACE`; a failure shows `RefusalAlertComponent` with "Check
 *   again" when allowed.
 * - The privacy reminder is always shown and is the dialog's description (FR-83, AC-46.2).
 * - Text: `ReasonFieldComponent` with the E03 `messageText` rule (1–4000, counter "n / 4000").
 * - Attachments (`AttachmentFieldComponent`, multiple, up to E03 `maxDocumentsPerMessage`, H49), each with
 *   its document type (label shown, code sent), and the claim-number confirmation checkbox as D-14,
 *   shown once a file is chosen. Any attachment error stops the send (AC-46.5).
 * - Sends E38 or E39 as an append with `messageFormData`; the success adds one message and its
 *   attachments to the counts.
 */
@Directive()
export abstract class RepairerMessageDialogBase extends AppendClaimDialog<Message> {
  protected abstract readonly keys: RepairerMessageKeys;
  protected abstract readonly ids: ReturnType<typeof messageIds>;
  /** E38 or E39. */
  protected abstract path(claimNumber: string): string;

  protected readonly repairerId = signal<string | null>(null);
  protected readonly text = signal('');
  protected readonly files = signal<readonly File[]>([]);
  /** The document type chosen for each chosen file (a removed file drops out with its entry unused). */
  protected readonly types = signal<ReadonlyMap<File, string>>(new Map());
  protected readonly confirmed = signal(false);
  /** S3: the subject of a claimant email. */
  protected readonly subject = signal('');
  protected readonly claimantRecipient = CLAIMANT_RECIPIENT;

  /** S3: the claimant option's keys, only on D-15 and only while `EmailClaimant` is allowed (FR-142). */
  protected readonly claimantKeys = computed<RepairerClaimantKeys | null>(() =>
    this.store.canDo('EmailClaimant') ? (this.keys.claimant ?? null) : null);
  /** S3: the claimant option is chosen, so the form is a claimant email (E45): subject and text, no files. */
  protected readonly isClaimant = computed(() => this.repairerId() === CLAIMANT_RECIPIENT && this.claimantKeys() !== null);

  private readonly market = computed(() => this.store.summary()?.policy.market ?? null);

  /** E04 `GET /api/reference/repairers?market=` for the claim's market. */
  readonly repairersResource = httpResource<Repairer[]>(() => {
    const market = this.market();
    if (!market) return undefined;
    return {
      url: apiPaths.repairers,
      params: new HttpParams().set('market', market),
      context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
    };
  });

  protected readonly repairers = computed<readonly Repairer[]>(() =>
    this.repairersResource.hasValue() ? this.repairersResource.value() : []);
  protected readonly repairersFailure = computed<ReadFailure | null>(() =>
    this.repairersResource.status() === 'error' ? classifyReadFailure(this.repairersResource.error()) : null);
  protected readonly checkRepairersAgain: RefusalAlertAction = checkAgainAction(() => this.repairersResource.reload());

  protected readonly repairerMissing = computed(() => this.submitted() && !this.repairerId());
  protected readonly confirmMissing = computed(() => this.submitted() && this.files().length > 0 && !this.confirmed());
  protected readonly repairerMatcher: ErrorStateMatcher = { isErrorState: () => this.repairerMissing() };

  private readonly repairerSelect = viewChild.required<MatSelect>('repairerSelect');
  private readonly typeSelects = viewChildren<MatSelect>('typeSelect');
  private readonly textField = viewChild.required<ReasonFieldComponent>('textField');
  private readonly subjectField = viewChild<ReasonFieldComponent>('subjectField');
  private readonly confirmBox = viewChild(MatCheckbox);

  constructor() {
    super();
    // Without a forms control MatSelect never re-reads its matcher by itself (as `ReasonFieldComponent`).
    effect(() => {
      this.submitted();
      this.repairerId();
      this.types();
      this.repairerSelect().updateErrorState();
      for (const select of this.typeSelects()) select.updateErrorState();
    });
  }

  /** The recipient select's change: a repairer id, or the claimant option (which drops any chosen files). */
  protected chooseRecipient(value: string): void {
    this.repairerId.set(value);
    if (value === CLAIMANT_RECIPIENT) {
      this.files.set([]);
      this.confirmed.set(false);
    }
  }

  protected typeId(index: number): string {
    return `${this.ids.attachments}-type-${index}`;
  }

  private readonly typeMatchers = new WeakMap<File, ErrorStateMatcher>();

  /** One stable matcher per file: Material shows its error state exactly when its error message is shown. */
  protected typeMatcher(file: File): ErrorStateMatcher {
    let matcher = this.typeMatchers.get(file);
    if (!matcher) {
      matcher = { isErrorState: () => this.submitted() && !this.types().get(file) };
      this.typeMatchers.set(file, matcher);
    }
    return matcher;
  }

  protected setType(file: File, code: string): void {
    this.types.update((types) => new Map(types).set(file, code));
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const errors: DialogFieldError[] = [];
    if (!this.repairerId()) {
      const select = this.repairerSelect();
      errors.push({ id: this.ids.repairer, text: this.m.t(this.keys.repairerRequired), focus: () => select.focus() });
    }
    const subjectField = this.isClaimant() ? this.subjectField() : undefined;
    if (subjectField) {
      const subjectError = subjectField.error();
      if (subjectError !== null) {
        errors.push({ id: subjectField.fieldId(), text: subjectError, focus: () => subjectField.focus() });
      }
    }
    const field = this.textField();
    const textError = field.error();
    if (textError !== null) errors.push({ id: field.fieldId(), text: textError, focus: () => field.focus() });
    const selects = this.typeSelects();
    this.files().forEach((file, i) => {
      if (this.types().get(file)) return;
      errors.push({
        id: this.typeId(i), text: this.m.t('mirror.VALIDATION_FAILED.Field.documentType.Required'),
        focus: () => selects[i]?.focus(),
      });
    });
    if (this.files().length > 0 && !this.confirmed()) {
      errors.push({
        id: this.ids.confirm, text: this.m.t('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail'),
        focus: () => this.confirmBox()?.focus(),
      });
    }
    return errors;
  }

  protected fieldsValid(): boolean {
    const types = this.types();
    if (this.isClaimant()) return this.subjectField()?.valid() === true && this.textField().valid();
    return !!this.repairerId() && this.textField().valid() && this.files().every((f) => !!types.get(f))
      && (this.files().length === 0 || this.confirmed());
  }

  protected appendRequest(claimNumber: string): { url: string; body: FormData | ClaimantEmailRequest } {
    if (this.isClaimant()) {
      return { url: apiPaths.claimantEmails(claimNumber), body: { subject: this.subject(), text: this.text() } };
    }
    const types = this.types();
    const attachments = this.files().map((file) => ({ file, documentType: types.get(file) ?? '' }));
    const confirmed = this.confirmed() ? claimNumber : '';
    return { url: this.path(claimNumber), body: messageFormData(this.repairerId() ?? '', this.text(), confirmed, attachments) };
  }

  protected created(item: Message): AppendCreated {
    // A claimant email counts as a message (LD-21, LD-32) and carries no documents.
    return { messages: 1, documents: item.attachments.length };
  }

  protected successMessage(): string {
    const claimant = this.isClaimant() ? this.claimantKeys() : null;
    return this.m.t(claimant ? claimant.success : this.keys.success);
  }
}

const REPAIRER_MESSAGE_IDS = messageIds('py-repairer-message');
/** The ids of D-16 (its own prefix, so the two dialogs never share an id). */
export const LOG_REPLY_IDS = messageIds('py-log-reply');

/** D-15 data (R5-2): see `ClaimDialogData`. */
export type RepairerMessageDialogData = ClaimDialogData;

/**
 * D-15 New message (design: Angular "Components" `RepairerMessageDialogComponent`; E04, E38; ui-spec
 * D-15; US-46; FR-79, FR-80, FR-83; AC-46.x). Everything as `RepairerMessageDialogBase`; sends E38.
 */
@Component({
  selector: 'app-repairer-message-dialog',
  standalone: true,
  imports: REPAIRER_MESSAGE_IMPORTS,
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: REPAIRER_MESSAGE_VIEW.template,
  styles: REPAIRER_MESSAGE_VIEW.styles,
})
export class RepairerMessageDialogComponent extends RepairerMessageDialogBase {
  protected readonly ids = REPAIRER_MESSAGE_IDS;
  protected readonly keys: RepairerMessageKeys = {
    title: 'claim.dialogs.repairerMessage.title',
    privacyReminder: 'claim.dialogs.repairerMessage.privacyReminder',
    repairer: 'claim.dialogs.repairerMessage.recipient',
    repairerRequired: 'claim.dialogs.repairerMessage.recipientRequired',
    repairersLoadFailed: 'claim.dialogs.repairerMessage.repairersLoadFailed',
    text: 'claim.dialogs.repairerMessage.text',
    attachments: 'claim.dialogs.repairerMessage.attachments',
    documentType: 'claim.dialogs.repairerMessage.documentType',
    confirmClaimNumber: 'claim.dialogs.repairerMessage.confirmClaimNumber',
    confirm: 'claim.dialogs.repairerMessage.confirm',
    success: 'claim.dialogs.repairerMessage.success',
    claimant: {
      option: 'claim.dialogs.repairerMessage.recipientClaimant',
      subject: 'claim.dialogs.repairerMessage.subject',
      success: 'claim.dialogs.repairerMessage.claimantSuccess',
    },
  };

  /** Opens D-15 (R5-2): the only way the header opens it. */
  static open(
    dialog: MatDialog, data: RepairerMessageDialogData,
  ): MatDialogRef<RepairerMessageDialogComponent, ClaimDialogResult> {
    return dialog.open<RepairerMessageDialogComponent, RepairerMessageDialogData, ClaimDialogResult>(
      RepairerMessageDialogComponent, {
        data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH, autoFocus: 'first-tabbable',
        restoreFocus: true, ariaLabelledBy: REPAIRER_MESSAGE_IDS.title, ariaDescribedBy: REPAIRER_MESSAGE_IDS.lead,
      });
  }

  protected action(): ClaimAction {
    return this.isClaimant() ? 'EmailClaimant' : 'SendRepairerMessage';
  }

  protected path(claimNumber: string): string {
    return apiPaths.messagesOutbound(claimNumber);
  }
}
