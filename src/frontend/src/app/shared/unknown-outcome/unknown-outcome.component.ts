import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { CommandOutcome, CommandSubmission } from '../../core/command/command-submission';
import { MessageService } from '../../core/i18n/message.service';

/** What the display reads from a dialog's `CommandSubmission` (the class itself satisfies it). */
export type UnknownOutcomeSource = Pick<CommandSubmission, 'state' | 'outcomeTraceId' | 'retry'>;

/**
 * The shared unknown-outcome display of a command (design: Angular "Command failure classification"
 * R1-9, R1-12, R1-14, R2-3; ui-spec §3.3, S-12, M-07; SQ-11, DOM-58).
 *
 * - Shown only while the bound submission's outcome is unknown, and while the repeated request it
 *   started is in flight; otherwise it renders nothing, so a dialog can always embed it.
 * - Its message is always `common.outcomeUnknown` ("Outcome not known yet."), in a `role="status"`
 *   block; a 504 or 500 `detail` is never its main message (R1-12).
 * - Under the message, `common.reference` when the failed response carried a trace id (R1-9): the
 *   `traceId` input, else the submission's `outcomeTraceId` (the typed 504 or 500 refusal's trace id);
 *   with neither (a network failure) the line is left out.
 * - One control, "Check status" (`common.checkStatus`), calls `CommandSubmission.retry()`, which sends
 *   the same instruction with the same idempotency key. While that request is in flight the button is
 *   disabled and reads "Checking…" (`common.checking`) with the spinner (M-07); the busy label is not
 *   part of the status message. The outcome of the repeat is emitted as `checked` for the dialog to
 *   apply. It never sends by itself and never offers a new instruction.
 */
@Component({
  selector: 'app-unknown-outcome',
  standalone: true,
  imports: [MatButton, MatProgressSpinner],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (visible()) {
      <div class="py-unknown-outcome">
        <div class="py-unknown-outcome__status" role="status">
          <p class="py-unknown-outcome__message">{{ m.t('common.outcomeUnknown') }}</p>
          @if (reference(); as reference) {
            <p class="py-unknown-outcome__reference">{{ reference }}</p>
          }
        </div>
        <button
          mat-flat-button
          type="button"
          class="py-unknown-outcome__check"
          [disabled]="checking()"
          [attr.aria-busy]="checking()"
          (click)="checkStatus()"
        >
          @if (checking()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('common.checking') }}
          } @else {
            {{ m.t('common.checkStatus') }}
          }
        </button>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-unknown-outcome {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
      padding: 12px;
      border-radius: 8px;
      background: var(--mat-sys-surface-container-high);
      color: var(--mat-sys-on-surface);
    }

    .py-unknown-outcome__status {
      flex: 1;
      min-width: 0;
    }

    .py-unknown-outcome__message,
    .py-unknown-outcome__reference {
      margin: 0;
      overflow-wrap: anywhere;
    }

    .py-unknown-outcome__reference {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-unknown-outcome__check mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class UnknownOutcomeComponent {
  protected readonly m = inject(MessageService);

  /** The dialog's (or transfer card's) `CommandSubmission`. */
  readonly submission = input.required<UnknownOutcomeSource>();
  /** The trace id of the failed response, when the host has it. */
  readonly traceId = input<string | null>(null);

  /** The outcome of the repeated request started by "Check status". */
  readonly checked = output<CommandOutcome<unknown>>();

  protected readonly checking = signal(false);

  protected readonly visible = computed(() => this.checking() || this.submission().state() === 'unknownOutcome');

  protected readonly reference = computed<string | null>(() => {
    const traceId = this.traceId() || this.submission().outcomeTraceId();
    return traceId ? this.m.t('common.reference', { traceId }) : null;
  });

  protected checkStatus(): void {
    if (this.checking()) return; // a second press while checking is ignored (M-07)
    this.checking.set(true);
    this.submission()
      .retry<unknown>()
      .then((outcome) => this.checked.emit(outcome))
      .catch(() => undefined) // retry() rejects only when no outcome is unknown: nothing to report
      .finally(() => this.checking.set(false));
  }
}
