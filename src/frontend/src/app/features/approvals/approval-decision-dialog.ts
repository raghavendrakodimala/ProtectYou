import { Directive, computed, effect, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { CommandOutcome, CommandSubmission } from '../../core/command/command-submission';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimSummary, Money } from '../../core/models/api.models';
import { Refusal, isStaleRefusal } from '../../core/models/problem';
import { ReferenceStore } from '../../core/reference/reference.store';
import { SUCCESS_SNACKBAR_CONFIG } from '../claim/dialogs/claim-command-dialog';

/**
 * What D-20 Approve and D-21 Reject need about the payment (Stretch 2; ui-spec D-20, D-21, F-09). Both
 * openers have it: the queue row (E42) and the Payments section row (E11). `claimVersion` is the version the
 * opener saw, sent as `If-Match`. `threshold` is known only from the queue; `excess` only from the claim page.
 */
export interface ApprovalDecisionDialogData {
  readonly claimNumber: string;
  readonly paymentNumber: number;
  readonly claimVersion: number;
  readonly payeeName: string;
  readonly net: Money;
  readonly threshold: Money | null;
  readonly excess: Money | null;
}

/**
 * How a decision dialog closed: `decided` with the claim summary the server returned (E43, E44), `stale` when
 * the opener must read the claim or queue again (a 412 "Reload", or an unknown outcome), or `undefined` when
 * nothing changed.
 */
export type ApprovalDecisionResult =
  | { readonly kind: 'decided'; readonly summary: ClaimSummary }
  | { readonly kind: 'stale' }
  | undefined;

/**
 * What D-20 and D-21 share (design: `ApprovalQueueStore`, `ApprovePaymentDialogComponent`,
 * `RejectPaymentDialogComponent`; SQ-10; US-66, US-67; ui-spec §3.3, §10.2). Each dialog provides its own
 * `CommandSubmission`: the instruction starts when it opens (the dialog is the confirm step), the versioned
 * command carries the opener's claim version, a 412 shows the D-22 stale panel, any other refusal shows
 * verbatim, an unknown outcome offers "Check status" only, and the dialog cannot be dismissed while saving.
 * A success closes with the returned summary; the opener applies it (the claim page) or reads the queue again.
 */
@Directive()
export abstract class ApprovalDecisionDialog {
  protected readonly m = inject(MessageService);
  protected readonly data = inject<ApprovalDecisionDialogData>(MAT_DIALOG_DATA);
  protected readonly submission = inject(CommandSubmission);
  protected readonly dialogRef = inject<MatDialogRef<unknown, ApprovalDecisionResult>>(MatDialogRef);
  private readonly reference = inject(ReferenceStore);
  private readonly snackBar = inject(MatSnackBar);

  protected readonly staleRefusal = computed<Refusal | null>(() => {
    const refusal = this.submission.refusal();
    return isStaleRefusal(refusal) ? refusal : null;
  });

  protected readonly otherRefusal = computed<Refusal | null>(() => {
    const refusal = this.submission.refusal();
    return refusal !== null && !isStaleRefusal(refusal) ? refusal : null;
  });

  protected readonly canSubmit = computed(() => !this.submission.isBusy() && !this.submission.canRetry());

  constructor() {
    effect(() => {
      this.dialogRef.disableClose = this.submission.isBusy();
    });
    this.submission.startInstruction();
  }

  /** The command's path and body from the dialog's input. */
  protected abstract request(): { readonly url: string; readonly body: unknown };
  /** The success snackbar text. */
  protected abstract successMessage(): string;

  /** Sends the versioned command (again after a refusal that kept the dialog open). */
  protected async send(): Promise<void> {
    if (!this.canSubmit()) return;
    const { url, body } = this.request();
    this.finish(await this.submission.submit<ClaimSummary>({
      kind: 'command', url, body, baseVersion: this.data.claimVersion,
    }));
  }

  /** Applies the outcome of a submission or of "Check status". */
  protected finish(outcome: CommandOutcome<unknown>): void {
    if (outcome.state !== 'succeeded') return;
    const summary = outcome.body as ClaimSummary | null;
    if (summary === null) {
      this.dialogRef.close({ kind: 'stale' });
      return;
    }
    this.snackBar.open(this.successMessage(), undefined, SUCCESS_SNACKBAR_CONFIG);
    this.dialogRef.close({ kind: 'decided', summary });
  }

  /** The "Keep waiting" button: nothing changes, unless the outcome is still unknown (then the opener reads again). */
  protected close(): void {
    this.dialogRef.close(this.submission.canRetry() ? { kind: 'stale' } : undefined);
  }

  /** D-22 "Reload claim": the opener reads the claim or the queue again. */
  protected reload(): void {
    this.dialogRef.close({ kind: 'stale' });
  }

  /** An amount with its currency's minor units from E03; empty until E03 has loaded. */
  protected amount(value: Money): string {
    return this.reference.formatMoney(value) ?? '';
  }
}
