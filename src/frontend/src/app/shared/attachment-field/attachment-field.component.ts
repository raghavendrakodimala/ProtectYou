import {
  ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, model, signal, viewChild,
} from '@angular/core';
import { LiveAnnouncer } from '@angular/cdk/a11y';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { ReferenceStore } from '../../core/reference/reference.store';

const BYTES_PER_MEGABYTE = 1024 * 1024;

/** A size in megabytes with one decimal, as the wireframes show it ("2.0 MB"). */
function megabytes(bytes: number): string {
  return (bytes / BYTES_PER_MEGABYTE).toFixed(1);
}

let nextId = 0;

/**
 * File chooser for documents (design: Angular "Components" `AttachmentFieldComponent`, "Screen text"
 * mirrors table; ui-spec D-14, D-15, §9.7; US-44, FR-75, AC-44.1, H49, INV-39, INV-46).
 *
 * - The allowed content types, the size limit and (with `multiple`) the number of documents per
 *   message come from `ReferenceStore` (E03); none is written in the SPA.
 * - A chosen file of another type or over the size limit is refused in the browser before anything is
 *   sent, with `mirror.DOCUMENT_TYPE_NOT_ALLOWED.Detail`; a file beyond the per-message limit is refused
 *   with `mirror.MESSAGE_DOCUMENT_LIMIT_EXCEEDED.Detail` (`maxDocuments`), and the files already chosen
 *   stay. The message is shown under the field (linked by `aria-describedby`) and announced politely.
 *   The server repeats every check (by content, not by the browser's type).
 * - Single mode (D-14): a valid new choice replaces the file; a refused one leaves it. Multiple mode (D-15, D-16): files are added,
 *   "{n} of {max} documents" is shown, and each file can be removed.
 */
@Component({
  selector: 'app-attachment-field',
  standalone: true,
  imports: [MatButton, MatIconButton, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="py-attachment-field" role="group" [attr.aria-labelledby]="labelId" [attr.aria-describedby]="describedBy()">
      <span class="py-attachment-field__label" [id]="labelId">
        {{ m.t(label()) }}@if (required()) {<span aria-hidden="true">&nbsp;*</span>}
      </span>
      <div class="py-attachment-field__row">
        <input
          #picker
          class="py-attachment-field__input"
          type="file"
          tabindex="-1"
          aria-hidden="true"
          [accept]="accept()"
          [multiple]="multiple()"
          (change)="onChosen($event)"
        />
        <button #choose mat-stroked-button type="button" class="py-attachment-field__choose" [id]="fieldId()" (click)="picker.click()">
          {{ m.t('common.attachmentField.choose') }}
        </button>
        @if (multiple() && countText(); as countText) {
          <span class="py-attachment-field__count">{{ countText }}</span>
        }
      </div>
      @if (files().length > 0) {
        <ul class="py-attachment-field__files">
          @for (file of files(); track $index) {
            <li class="py-attachment-field__file">
              <span>{{ m.t('common.attachmentField.file', { name: file.name, megabytes: size(file) }) }}</span>
              @if (multiple()) {
                <button
                  mat-icon-button
                  type="button"
                  class="py-attachment-field__remove"
                  [attr.aria-label]="m.t('common.attachmentField.remove', { name: file.name })"
                  (click)="remove($index)"
                >
                  <mat-icon aria-hidden="true">close</mat-icon>
                </button>
              }
            </li>
          }
        </ul>
      }
      @if (error(); as error) {
        <p class="py-attachment-field__error" [id]="messageId">{{ error }}</p>
      } @else if (helper(); as helper) {
        <p class="py-attachment-field__helper" [id]="messageId">{{ helper }}</p>
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-attachment-field__label {
      display: block;
      font: var(--mat-sys-body-medium);
      margin-bottom: 4px;
    }

    .py-attachment-field__row {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }

    .py-attachment-field__input {
      display: none;
    }

    .py-attachment-field__count {
      color: var(--mat-sys-on-surface-variant);
      font-variant-numeric: var(--py-numeric, tabular-nums);
    }

    .py-attachment-field__files {
      margin: 8px 0 0;
      padding: 0;
      list-style: none;
    }

    .py-attachment-field__file {
      display: flex;
      gap: 8px;
      align-items: center;
      overflow-wrap: anywhere;
    }

    .py-attachment-field__helper,
    .py-attachment-field__error {
      margin: 4px 0 0;
      font: var(--mat-sys-body-small);
    }

    .py-attachment-field__helper {
      color: var(--mat-sys-on-surface-variant);
    }

    .py-attachment-field__error {
      color: var(--mat-sys-error);
    }
  `,
})
export class AttachmentFieldComponent {
  protected readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);
  private readonly announcer = inject(LiveAnnouncer);

  /** The chosen files, two-way bound by the dialog (only files that passed the browser checks). */
  readonly files = model<readonly File[]>([]);
  /** The visible label's key (for example the dialog's "File" key). */
  readonly label = input.required<MessageKey>();
  /** Several documents per message (D-15, D-16) instead of one (D-14). */
  readonly multiple = input(false);
  readonly required = input(true);
  /** The choose button's id, for the dialog's error summary links. */
  readonly fieldId = input(`py-attachment-field-${nextId++}`);

  protected readonly labelId = `py-attachment-field-label-${nextId++}`;
  protected readonly messageId = `py-attachment-field-message-${nextId++}`;

  /** The last refusal of a chosen file, or `null`. */
  readonly error = signal<string | null>(null);
  /** True when the field holds a file, or none is needed. */
  readonly valid = computed(() => !this.required() || this.files().length > 0);

  private readonly chooseButton = viewChild.required('choose', { read: ElementRef<HTMLButtonElement> });

  protected readonly accept = computed(() => this.reference.allowedContentTypes().join(','));

  protected readonly helper = computed<string | null>(() => {
    const max = this.reference.maxDocumentBytes();
    return max === undefined
      ? null
      : this.m.t('common.attachmentField.helper', { megabytes: String(Number(megabytes(max))) });
  });

  protected readonly countText = computed<string | null>(() => {
    const max = this.reference.maxDocumentsPerMessage();
    return max === undefined ? null : this.m.t('common.attachmentField.count', { count: this.files().length, max });
  });

  protected readonly describedBy = computed(() => (this.error() !== null || this.helper() !== null ? this.messageId : null));

  /** Moves focus to the choose button (error summary link). */
  focus(): void {
    this.chooseButton().nativeElement.focus();
  }

  protected size(file: File): string {
    return megabytes(file.size);
  }

  protected remove(index: number): void {
    this.files.update((files) => files.filter((_, i) => i !== index));
    this.error.set(null);
  }

  protected onChosen(event: Event): void {
    const input = event.target as HTMLInputElement;
    const chosen = Array.from(input.files ?? []);
    input.value = ''; // the same file can be chosen again after a refusal
    if (chosen.length === 0) return;
    this.choose(chosen);
  }

  /** Applies the browser checks to newly chosen files (see the class notes). */
  choose(chosen: readonly File[]): void {
    const allowed = this.reference.allowedContentTypes();
    const maxBytes = this.reference.maxDocumentBytes();
    const maxDocuments = this.reference.maxDocumentsPerMessage();
    let kept = [...this.files()];
    let refusal: string | null = null;
    for (const file of chosen) {
      if (!allowed.includes(file.type) || maxBytes === undefined || file.size > maxBytes) {
        refusal ??= this.m.t('mirror.DOCUMENT_TYPE_NOT_ALLOWED.Detail');
        continue;
      }
      if (!this.multiple()) {
        kept = [file];
        continue;
      }
      if (maxDocuments !== undefined && kept.length >= maxDocuments) {
        refusal ??= this.m.t('mirror.MESSAGE_DOCUMENT_LIMIT_EXCEEDED.Detail', { maxDocuments });
        break;
      }
      kept.push(file);
    }
    this.files.set(kept);
    this.error.set(refusal);
    if (refusal !== null) this.announcer.announce(refusal, 'polite');
  }
}
