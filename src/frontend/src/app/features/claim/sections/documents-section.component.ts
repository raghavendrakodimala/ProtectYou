import { DOCUMENT } from '@angular/common';
import { HttpClient, HttpContext, HttpErrorResponse, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injectable, afterRenderEffect, computed, inject, signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import { formatUtcDateTime } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import { Document as ClaimDocument } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { toRefusal } from '../../../core/session/problem.interceptor';
import { RefusalAlertAction, RefusalAlertComponent, checkAgainAction } from '../../../shared/refusal-alert/refusal-alert.component';
import { SkeletonComponent } from '../../../shared/skeleton/skeleton.component';
import { ClaimStore } from '../claim.store';
import { focusSectionItem, sectionFocusHint } from './section-focus';

const BYTES_PER_KILOBYTE = 1024;
const BYTES_PER_MEGABYTE = 1024 * 1024;

/** The `Blob` type used when a document's content type is not in `ReferenceStore.allowedContentTypes`. */
const UNKNOWN_CONTENT_TYPE = 'application/octet-stream';

/**
 * A document's size as the S-08d wireframe shows it: megabytes with one decimal ("2.0 MB"), the same
 * rounding as `AttachmentFieldComponent`; below one megabyte whole kilobytes, rounded up ("12 KB"), so
 * a small file never reads "0.0 MB". Display only.
 */
export function documentSize(m: MessageService, sizeBytes: number): string {
  if (sizeBytes >= BYTES_PER_MEGABYTE) {
    return m.t('claim.sections.documents.sizeMegabytes', { megabytes: (sizeBytes / BYTES_PER_MEGABYTE).toFixed(1) });
  }
  return m.t('claim.sections.documents.sizeKilobytes', { kilobytes: Math.max(1, Math.ceil(sizeBytes / BYTES_PER_KILOBYTE)) });
}

/** Instants (ISO-8601) in display order, newest first; the list from the server is not changed. */
export function newestFirst<T>(items: readonly T[], at: (item: T) => string): T[] {
  return [...items].sort((a, b) => Date.parse(at(b)) - Date.parse(at(a)));
}

/** A failed download: the document and how it failed. */
export interface DownloadFailure {
  readonly document: ClaimDocument;
  readonly failure: ReadFailure;
}

/**
 * Document download (E16; design: Angular "Security" document download, SEC-08, LD-20). Provided per
 * section (Documents, and Messages for attachments).
 *
 * - A plain link cannot carry the bearer header, so the content is fetched with `HttpClient` as a blob
 *   and marked `ERRORS_SHOWN_IN_PLACE` (the section shows a failure itself).
 * - The `Blob` is rebuilt with the document's content type only when it is one of
 *   `ReferenceStore.allowedContentTypes`, never from a response header; otherwise a neutral type.
 * - It is offered through a temporary anchor with the `download` attribute (file name from
 *   `DocumentDto`), never attached to the page, and the object URL is revoked straight after. A
 *   document is never rendered inside the app.
 * - A failure keeps the document, so "Check again" repeats the same download. The SPA never retries
 *   by itself.
 */
@Injectable()
export class DocumentDownload {
  private readonly http = inject(HttpClient);
  private readonly reference = inject(ReferenceStore);
  private readonly dom = inject(DOCUMENT);

  /** The last download that failed, or `null`. */
  readonly failure = signal<DownloadFailure | null>(null);
  /** The id of the document being fetched, or `null`. */
  readonly inFlight = signal<string | null>(null);

  download(claimNumber: string, document: ClaimDocument): void {
    if (this.inFlight() !== null) return;
    this.failure.set(null);
    this.inFlight.set(document.id);
    this.http.get(apiPaths.documentContent(claimNumber, document.id), {
      responseType: 'blob',
      context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
    }).subscribe({
      next: (content) => {
        this.inFlight.set(null);
        this.offer(document, content);
      },
      error: (error: unknown) => {
        void failureOf(error).then((failure) => {
          this.inFlight.set(null);
          this.failure.set({ document, failure });
        });
      },
    });
  }

  dismiss(): void {
    this.failure.set(null);
  }

  private offer(document: ClaimDocument, content: Blob): void {
    const type = this.reference.allowedContentTypes().includes(document.contentType)
      ? document.contentType
      : UNKNOWN_CONTENT_TYPE;
    const url = URL.createObjectURL(new Blob([content], { type }));
    const anchor = this.dom.createElement('a');
    anchor.href = url;
    anchor.download = document.originalFileName;
    anchor.rel = 'noopener';
    anchor.click();
    URL.revokeObjectURL(url);
  }
}

/**
 * How a blob request failed. A problem body arrives as a `Blob` (the interceptor reads JSON bodies
 * only), so it is read here and typed the same way, to show the server's `detail` verbatim.
 */
async function failureOf(error: unknown): Promise<ReadFailure> {
  if (error instanceof HttpErrorResponse && error.error instanceof Blob) {
    try {
      const body: unknown = JSON.parse(await error.error.text());
      const refusal = toRefusal(new HttpErrorResponse({ error: body, headers: error.headers, status: error.status }));
      if (refusal !== null) {
        return classifyReadFailure(new HttpErrorResponse({ error: refusal, headers: error.headers, status: error.status }));
      }
    } catch {
      // Not a problem body: classified below as a failure without a typed refusal.
    }
  }
  return classifyReadFailure(error);
}

/**
 * S-08d Documents section (design: Angular "Components" `DocumentsSectionComponent`, "Signal state
 * tree" section resources, "Screen text"; ui-spec S-08d; US-45; FR-78; AC-45.x; SEC-08; R7.1-4).
 *
 * - E15 is read by a section resource, enabled once the section is opened (`ClaimStore.openSection`),
 *   and marked `ERRORS_SHOWN_IN_PLACE`. A failed read shows `RefusalAlertComponent` with "Check again"
 *   (re-reads E15) when `classifyReadFailure` allows it (QH54-05).
 * - Each row: type (`ReferenceStore.documentTypeLabel`, never the raw code), file name, size, who
 *   added it and when (UTC), and "Open", whose accessible name includes the file name.
 * - "Open" downloads the document through `DocumentDownload` (E16). Every role may open documents.
 * - No delete or replace (AC-45.1). Attaching is D-14, opened from the action bar (T9.18).
 * - Focus from History (AC-15.3; design.md "History focus hint"): a `Document` hint in the navigation
 *   state focuses that row (`py-document-{id}`, `tabindex="-1"`) once E15 has a value, at most once; a
 *   failed E15 read drops the hint. The row shows the focused-row style (ui-spec §9.2).
 */
@Component({
  selector: 'app-documents-section',
  standalone: true,
  imports: [MatButton, MatIconModule, RefusalAlertComponent, SkeletonComponent],
  providers: [DocumentDownload],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-documents" aria-labelledby="py-documents-title">
      <h2 id="py-documents-title" class="py-section-title">{{ m.t('claim.sections.documents.title') }}</h2>
      @if (downloads.failure(); as failed) {
        <app-refusal-alert
          class="py-documents__download-failure"
          [refusal]="failed.failure.refusal"
          fallback="claim.sections.documents.openFailed"
          [action]="failed.failure.canCheckAgain ? openAgain : null"
          [showReference]="true"
          [dismissible]="true"
          (dismissed)="downloads.dismiss()"
        />
      }
      @if (documents(); as rows) {
        @if (rows.length === 0) {
          <p class="py-documents__empty">{{ m.t('claim.sections.documents.empty') }}</p>
        } @else {
          <div class="py-table-scroll" role="region" tabindex="0" aria-labelledby="py-documents-title">
            <table class="py-table" aria-labelledby="py-documents-title">
              <thead>
                <tr>
                  <th scope="col">{{ m.t('claim.sections.documents.columns.type') }}</th>
                  <th scope="col">{{ m.t('claim.sections.documents.columns.name') }}</th>
                  <th scope="col">{{ m.t('claim.sections.documents.columns.size') }}</th>
                  <th scope="col">{{ m.t('claim.sections.documents.columns.addedBy') }}</th>
                  <th scope="col">{{ m.t('claim.sections.documents.columns.added') }}</th>
                  <th scope="col"><span class="py-visually-hidden">{{ m.t('claim.sections.documents.columns.actions') }}</span></th>
                </tr>
              </thead>
              <tbody>
                @for (row of rows; track row.id) {
                  <tr class="py-documents__row" [id]="'py-document-' + row.id" tabindex="-1">
                    <td class="py-documents__type">{{ typeLabel(row.documentType) }}</td>
                    <td class="py-documents__name">{{ row.originalFileName }}</td>
                    <td class="py-documents__size">{{ size(row.sizeBytes) }}</td>
                    <td>{{ row.uploadedBy.displayName }}</td>
                    <td class="py-documents__added">{{ dateTime(row.uploadedAt) }}</td>
                    <td>
                      <button
                        mat-button
                        type="button"
                        class="py-documents__open"
                        [disabled]="downloads.inFlight() === row.id"
                        [attr.aria-label]="m.t('claim.sections.documents.openNamed', { name: row.originalFileName })"
                        (click)="open(row)"
                      >
                        {{ m.t('claim.sections.documents.open') }}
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
          fallback="claim.sections.documents.loadFailed"
          [action]="failure.canCheckAgain ? checkAgain : null"
          [showReference]="true"
        />
      } @else {
        <div class="py-documents__loading" aria-busy="true">
          <app-skeleton shape="rows" [rows]="3" />
        </div>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-documents {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .py-section-title {
      font: var(--mat-sys-title-medium);
      margin: 0;
    }

    .py-documents__empty {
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

    /* ui-spec §9.2 "Focused row": on :focus (not :focus-visible alone), gone when focus leaves. */
    .py-documents__row:focus {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: -2px;
      background: var(--py-row-highlight);
    }

    .py-documents__size,
    .py-documents__added {
      font-variant-numeric: var(--py-numeric);
      white-space: nowrap;
    }
  `,
})
export class DocumentsSectionComponent {
  protected readonly m = inject(MessageService);
  private readonly store = inject(ClaimStore);
  private readonly reference = inject(ReferenceStore);
  protected readonly downloads = inject(DocumentDownload);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The History focus hint (AC-15.3), read once from the current navigation; used at most once. */
  private readonly pendingFocus = signal(sectionFocusHint('Document'));

  /** E15, enabled once this section is opened. */
  readonly documentsResource = httpResource<ClaimDocument[]>(() => {
    const claimNumber = this.store.claimNumber();
    // Read again after each append (code audit T9.12 item 1, R5-3); only while this section is open.
    this.store.appendVersion();
    if (!claimNumber || !this.store.openedSections().has('documents')) return undefined;
    return { url: apiPaths.documents(claimNumber), context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true) };
  });

  /** The documents, newest first; `undefined` while loading or after a failure. */
  protected readonly documents = computed<readonly ClaimDocument[] | undefined>(() =>
    this.documentsResource.hasValue() ? newestFirst(this.documentsResource.value(), (d) => d.uploadedAt) : undefined);

  protected readonly loadFailure = computed<ReadFailure | null>(() =>
    this.documentsResource.status() === 'error' ? classifyReadFailure(this.documentsResource.error()) : null);

  protected readonly checkAgain: RefusalAlertAction = checkAgainAction(() => this.documentsResource.reload());

  protected readonly openAgain: RefusalAlertAction = checkAgainAction(() => {
    const failed = this.downloads.failure();
    if (failed) this.open(failed.document);
  });

  constructor() {
    this.store.openSection('documents');
    // Once E15 has a value, focus the hinted document row (if it is there) and drop the hint; a failed
    // read drops it too. A later re-read never moves focus again.
    afterRenderEffect(() => {
      const hint = this.pendingFocus();
      if (hint === null) return;
      if (this.documentsResource.hasValue()) {
        focusSectionItem(this.host.nativeElement, 'py-document-' + hint.ref);
        this.pendingFocus.set(null);
      } else if (this.documentsResource.status() === 'error') {
        this.pendingFocus.set(null);
      }
    });
  }

  protected open(document: ClaimDocument): void {
    const claimNumber = this.store.claimNumber();
    if (claimNumber) this.downloads.download(claimNumber, document);
  }

  protected typeLabel(code: string): string {
    return this.reference.documentTypeLabel(code);
  }

  protected size(sizeBytes: number): string {
    return documentSize(this.m, sizeBytes);
  }

  protected dateTime(instant: string): string {
    return formatUtcDateTime(instant, '').trimEnd();
  }
}
