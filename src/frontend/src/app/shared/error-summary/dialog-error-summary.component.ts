import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, effect, inject, input, untracked, viewChild,
} from '@angular/core';
import { MessageService } from '../../core/i18n/message.service';

/*
 * The one dialog error summary (code audit T9.14 item 3; T9.14 review R1-1, R1-5): it replaces T9.14's
 * `DialogErrorSummaryComponent` / `FieldError` and T9.15's `ClaimDialogErrorSummaryComponent` /
 * `DialogFieldError`.
 */

/** One entry of the dialog error summary: the field's id, its message and how to focus it. */
export interface DialogFieldError {
  readonly id: string;
  readonly text: string;
  readonly focus: () => void;
}

/**
 * Error summary of a dialog (ui-spec §9.7 "Error summary (dialogs)", §9.3 "Form errors").
 *
 * - Shown after a submit with errors, at the top of the dialog body, titled with the count
 *   (`common.errorSummary.title`, plural forms); each entry is a link that moves focus to its field.
 * - `role="alert"` and `tabindex="-1"`: it takes focus on every submit attempt that finds errors
 *   (`attempt` changes), so it is announced at once. The dialog clears it on a submit without errors.
 */
@Component({
  selector: 'app-dialog-error-summary',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (errors().length) {
      <div #summary class="py-error-summary" role="alert" tabindex="-1">
        <p class="py-error-summary__title">
          <span aria-hidden="true">✕</span>
          {{ m.plural('common.errorSummary.title', errors().length, { count: errors().length }) }}
        </p>
        <ul>
          @for (error of errors(); track error.id) {
            <li><a [attr.href]="'#' + error.id" (click)="go($event, error)">{{ error.text }}</a></li>
          }
        </ul>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-error-summary {
      margin: 0 0 12px;
      padding: 12px;
      border-radius: 4px;
      border-inline-start: 5px solid var(--mat-sys-error);
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);

      ul {
        margin: 4px 0 0;
        padding-inline-start: 20px;
      }

      a {
        color: inherit;
      }
    }

    .py-error-summary__title {
      margin: 0;
      font-weight: 500;
    }

    .py-error-summary:focus-visible {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: 2px;
    }
  `,
})
export class DialogErrorSummaryComponent {
  protected readonly m = inject(MessageService);
  private readonly injector = inject(Injector);

  readonly errors = input.required<readonly DialogFieldError[]>();
  /** Raised by the dialog on each submit attempt that found errors; the summary then takes focus. */
  readonly attempt = input(0);

  private readonly summary = viewChild<ElementRef<HTMLElement>>('summary');

  constructor() {
    effect(() => {
      if (this.attempt() === 0) return;
      afterNextRender(() => untracked(this.summary)?.nativeElement.focus(), { injector: this.injector });
    });
  }

  protected go(event: Event, error: DialogFieldError): void {
    event.preventDefault();
    error.focus();
  }
}
