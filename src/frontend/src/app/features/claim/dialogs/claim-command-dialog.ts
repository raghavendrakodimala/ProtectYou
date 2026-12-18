import { DOCUMENT } from '@angular/common';
import { DestroyRef, Directive, Injector, afterNextRender, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatDialogRef } from '@angular/material/dialog';
import { MatSnackBar, MatSnackBarConfig } from '@angular/material/snack-bar';
import { CommandOutcome, CommandSubmission } from '../../../core/command/command-submission';
import { MessageService } from '../../../core/i18n/message.service';
import { AppendResponse, ClaimAction, ClaimSummary, CostType, Money } from '../../../core/models/api.models';
import { Refusal, isStaleRefusal } from '../../../core/models/problem';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { AppendCreated, ClaimStore } from '../claim.store';

/*
 * The one claim dialog base (code audit T9.14 item 3; T9.14 review R1-1, R1-2, R1-5; built by T9.14a).
 * It replaces T9.14's `StatusCommandDialog`, `StatusDialogData`, `STATUS_DIALOG_WIDTH`,
 * `STATUS_DIALOG_MAX_WIDTH` and T9.15's `ClaimCommandDialog`, `DIALOG_WIDTH`, `DIALOG_MAX_WIDTH`.
 * `openNextStep` lives in `dialog-next-step.ts`: it imports dialogs that extend this base.
 */

/** ui-spec §5: dialogs are 560 px wide (D-05 and D-10 keep their own widths in their files). */
export const DIALOG_WIDTH = '560px';
/** At 400% zoom a dialog may not exceed the viewport (ui-spec §9.6). */
export const DIALOG_MAX_WIDTH = '95vw';
/** M-06: a success snackbar stays 5 s. */
export const SUCCESS_SNACKBAR_CONFIG: MatSnackBarConfig = { duration: 5000, politeness: 'polite' };

/**
 * The data every claim dialog's data interface extends (R5-2; `MatDialog` data carries no display
 * string). The dialog reads the claim from the page's `ClaimStore`, so its injector must be one under
 * the page: the opener passes its own `Injector`, and each `open` helper sets it as the dialog's
 * parent injector (code audit T9.14 item 2).
 */
export interface ClaimDialogData {
  readonly injector: Injector;
}

/**
 * The next dialog a claim dialog asks its opener for (code audit T9.14 F1, F2; T9.14 review R1-2):
 * `TakeOver` (D-08), and `SetReserve` (D-09 on the given cost type, added by T9.16.1).
 */
export type DialogNextStep =
  | { readonly next: 'TakeOver' }
  | { readonly next: 'SetReserve'; readonly costType: CostType };

/** What a claim dialog closes with; closing with nothing gives `undefined` (T9.14 review R1-1 b, R1-2). */
export type ClaimDialogResult = ClaimSummary | DialogNextStep;

/** True when a dialog result asks for a next step (the opener then calls `openNextStep`). */
export function isDialogNextStep(result: unknown): result is DialogNextStep {
  return typeof result === 'object' && result !== null && 'next' in result;
}

/** The claim page's heading, which the claim header renders (ui-spec §5: the last focus target). */
const CLAIM_HEADING = 'h1.py-claim-header__number';

/**
 * The focus-only close handler for a dialog opened outside the claim header (design "Focus on chained
 * dialogs", "Shared handler for openers outside the header" and "Lifetime"; code audit T9.18 item 1 and
 * F1). Users: Letters and History (D-19) and Payments (D-10 Request payment and Retry, D-12, D-17).
 * `trigger` is `document.activeElement` captured by the opener before the first dialog opened; `injector`
 * is the opener's own injector. A next-step result does nothing (the next dialog takes focus; pass this
 * handler as `openNextStep`'s `onOpened` to cover its close). Otherwise, after the close and the next
 * render, focus goes, in order, to the trigger, else to `fallback()` (for example the row menu button
 * whose menu item has gone), else to the claim `h1`, each only if it is still in the page and takes focus.
 * The subscription ends with the opener's `DestroyRef`: once the opener is destroyed (a navigation, or
 * browser Back closing the dialog), nothing runs and no render hook is registered on a destroyed injector.
 */
export function focusAfterDialogClose(
  ref: MatDialogRef<unknown, unknown>, trigger: Element | null, injector: Injector,
  fallback: () => HTMLElement | null = () => null,
): void {
  ref.afterClosed().pipe(takeUntilDestroyed(injector.get(DestroyRef))).subscribe((result) => {
    if (isDialogNextStep(result)) return;
    afterNextRender({
      write: () => {
        if (focusIfPossible(trigger) || focusIfPossible(fallback())) return;
        focusIfPossible(injector.get(DOCUMENT).querySelector(CLAIM_HEADING));
      },
    }, { injector });
  });
}

/** Focuses `element` when it is still in the page and takes focus; true when it then has focus. */
export function focusIfPossible(element: Element | null): boolean {
  if (!(element instanceof HTMLElement) || element === element.ownerDocument.body || !element.isConnected) return false;
  element.focus();
  return element.ownerDocument.activeElement === element;
}

/**
 * The follow-up date a dialog starts with (OQ-UI-20): the claim's current follow-up date when it is
 * today or later (business today), otherwise empty.
 */
export function initialFollowUpDate(summary: ClaimSummary | undefined): string | null {
  const current = summary?.followUpDate ?? null;
  return current !== null && summary !== undefined && current >= summary.businessToday ? current : null;
}

/**
 * What every claim command dialog shares (design: Angular "Signal state tree" `CommandSubmission` per
 * dialog, "Refusal handling", "Command failure classification"; T9.14 review R1-1 b; ui-spec §3.3,
 * §5, §9.7, §10.2–§10.4; SQ-11; R1-14; lead-engineer ruling of batch L).
 *
 * - Each dialog provides its own `CommandSubmission` and reads the claim from the page's `ClaimStore`
 *   (its `open` helper makes the opener's injector the dialog's parent injector).
 * - Field format checks run before a send (`checkFields`); errors go to the error summary (§9.7).
 * - `send` sends the versioned command with the store's `baseVersion`. After a refusal the step stays
 *   open and the primary button submits again (a 429 keeps its key).
 * - While a request is in flight the primary button reads "Saving…" with the spinner and is disabled,
 *   the body is `aria-busy` and Escape does not close the dialog (§3.3, M-07).
 * - A refusal shows at the top: `STALE_VERSION` as the D-22 panel, any other refusal verbatim in
 *   `RefusalAlertComponent`. An `INVALID_TRANSITION` refusal's allowed actions go to
 *   `ClaimStore.applyAllowedActions` (`onAllowedActions`, F3). After "Reload claim" or such a refusal,
 *   when the store no longer allows `action()`, the primary button stays disabled (`noLongerAvailable`).
 * - An unknown outcome (no typed refusal, 504, 500) shows the T9.08 display bound to this dialog's
 *   submission; "Check status" is then the only way on (`retry()`). A dialog closed while the outcome
 *   is unknown reloads the claim (`beforeClosed`, code audit T9.17 item 3), so the opener does nothing.
 * - A success applies the response with `ClaimStore.applyCommandResult`, shows the snackbar (5 s,
 *   polite), closes the dialog with the new summary and runs `afterSuccess`.
 */
@Directive()
export abstract class ClaimCommandDialog {
  protected readonly m = inject(MessageService);
  protected readonly store = inject(ClaimStore);
  protected readonly submission = inject(CommandSubmission);
  protected readonly reference = inject(ReferenceStore);
  protected readonly dialogRef = inject<MatDialogRef<unknown, ClaimDialogResult>>(MatDialogRef);
  protected readonly snackBar = inject(MatSnackBar);

  /** Set by the first submit attempt: field errors show from then on. */
  protected readonly submitted = signal(false);
  /** The errors listed in the summary, as found by the last submit attempt. */
  protected readonly summaryErrors = signal<readonly DialogFieldError[]>([]);
  /** Raised on each submit attempt that found errors (the summary takes focus). */
  protected readonly summaryAttempt = signal(0);
  /** Set by "Reload claim" or an `INVALID_TRANSITION` refusal: the action is checked against the store. */
  private readonly actionCheck = signal(false);

  protected readonly claimNumber = computed(() => this.store.summary()?.claimNumber ?? '');

  protected readonly staleRefusal = computed<Refusal | null>(() => {
    const refusal = this.submission.refusal();
    return isStaleRefusal(refusal) ? refusal : null;
  });

  protected readonly otherRefusal = computed<Refusal | null>(() => {
    const refusal = this.submission.refusal();
    return refusal !== null && !isStaleRefusal(refusal) ? refusal : null;
  });

  /**
   * After "Reload claim" or an `INVALID_TRANSITION` refusal, the store no longer allows this action
   * (§3.3, AC-57.5; code audit T9.14 F3).
   */
  protected readonly noLongerAvailable = computed(() =>
    this.actionCheck() && this.store.summary() !== undefined && !this.store.canDo(this.action()));

  /** The primary button can be pressed: nothing in flight, no unknown outcome, the action still allowed. */
  protected readonly canSubmit = computed(() =>
    !this.submission.isBusy() && !this.submission.canRetry() && !this.noLongerAvailable());

  constructor() {
    effect(() => {
      this.dialogRef.disableClose = this.submission.isBusy();
    });
    // Closed while the outcome is unknown: the claim is read again to learn it (code audit T9.17 item 3).
    this.dialogRef.beforeClosed().subscribe(() => {
      if (this.submission.canRetry()) this.store.reload();
    });
  }

  /** The allowed action this dialog performs (for the "no longer available" check). */
  protected abstract action(): ClaimAction;
  /** The format-check errors of the current input, for the error summary. */
  protected abstract fieldErrors(): readonly DialogFieldError[];
  /** True when every field can be sent (false too while E03 has not loaded the rules yet). */
  protected abstract fieldsValid(): boolean;
  /** The success snackbar text, from the response summary. */
  protected abstract successMessage(summary: ClaimSummary): string;

  /** Runs the format checks; shows the error summary when one fails. True when the input can be sent. */
  protected checkFields(): boolean {
    this.submitted.set(true);
    const errors = this.fieldErrors();
    this.summaryErrors.set(errors);
    if (errors.length) {
      this.summaryAttempt.update((n) => n + 1);
      return false;
    }
    return this.fieldsValid();
  }

  /** Sends the versioned command with the store's `baseVersion` and applies the outcome. */
  protected async send(url: string, body: unknown): Promise<void> {
    const baseVersion = this.store.baseVersion();
    if (baseVersion === null || !this.canSubmit()) return;
    this.actionCheck.set(false);
    this.finish(await this.submission.submit<ClaimSummary>({ kind: 'command', url, body, baseVersion }));
  }

  /** D-22 "Reload claim": the claim is read again and the dialog keeps its input. */
  protected reloadClaim(): void {
    this.actionCheck.set(true);
    this.store.reload();
  }

  /**
   * The refusal alert's `allowedActionsChange` (an `INVALID_TRANSITION` refusal, code audit T9.14 F3):
   * the action bar follows the server's list until the next summary, and the primary button is
   * disabled when this dialog's action is no longer in it.
   */
  protected onAllowedActions(actions: readonly ClaimAction[]): void {
    this.actionCheck.set(true);
    this.store.applyAllowedActions(actions);
  }

  /** Closes the dialog asking the opener for the next dialog (`openNextStep`, T9.14 review R1-2). */
  protected closeWithNextStep(step: DialogNextStep): void {
    this.dialogRef.close(step);
  }

  /**
   * The refusal alert's `takeOver` ("Take over…" on a `NOT_ASSIGNEE` refusal, code audit T9.14 F2):
   * the dialog closes with `{ next: 'TakeOver' }` and its opener passes that to `openNextStep` (D-08).
   * The claim is read again first: the refusal means the assignee changed, so D-08 must name the current one.
   */
  protected onTakeOver(): void {
    this.store.reload();
    this.closeWithNextStep({ next: 'TakeOver' });
  }

  /** Applies the outcome of a submission or of "Check status". */
  protected finish(outcome: CommandOutcome<unknown>): void {
    if (outcome.state !== 'succeeded') return;
    const summary = outcome.body as ClaimSummary | null;
    if (summary === null) {
      // A command answers with the claim summary (CP-7); without one the page reads it again.
      this.store.reload();
      this.dialogRef.close();
      return;
    }
    this.store.applyCommandResult(summary);
    this.snackBar.open(this.successMessage(summary), undefined, SUCCESS_SNACKBAR_CONFIG);
    this.dialogRef.close(summary);
    this.afterSuccess(summary);
  }

  /** What a dialog does after its success has been applied and it has closed (D-07 opens Financials). */
  protected afterSuccess(summary: ClaimSummary): void {
    void summary;
  }

  /** An amount formatted with its currency's minor units from E03, or `null` before E03 has loaded. */
  protected money(value: Money): string | null {
    return this.reference.formatMoney(value) ?? null;
  }
}

/**
 * A dialog with one step (D-02, D-04, D-06, D-07, D-08, D-18; T9.14 review R1-1 b): the primary button
 * checks the fields and sends `request()`. These dialogs have no separate confirm step, so the key is
 * made by `submit()`. A specialisation of the one base, with no state of its own.
 */
@Directive()
export abstract class SingleStepClaimDialog extends ClaimCommandDialog {
  /** The command's path and body from the current input. */
  protected abstract request(claimNumber: string): { readonly url: string; readonly body: unknown };

  /** The primary button: checks the fields, then sends the command (again after a refusal). */
  protected async confirm(): Promise<void> {
    if (!this.canSubmit() || !this.checkFields()) return;
    const claimNumber = this.claimNumber();
    if (!claimNumber) return;
    const { url, body } = this.request(claimNumber);
    await this.send(url, body);
  }
}

/**
 * An append dialog (D-14…D-17; T9.18; design: E37–E40 "Appends", `ClaimStore.applyAppend`, T9.14 review
 * R1-2; ui-spec §10.2, §10.4): one step, like `SingleStepClaimDialog`, and a specialisation of the one
 * base with no state of its own.
 *
 * - The primary button checks the fields and sends `appendRequest()` as an append: `Idempotency-Key`
 *   (made by `submit()`), never `If-Match`, so the claim version is not used (HLD-6.3, DOM-51).
 * - A success (201 `AppendResponse { item, flags }`) goes to `ClaimStore.applyAppend(flags, created(item))`
 *   (flags replaced, counts added, `appendVersion` raised; `baseVersion` and the summary unchanged),
 *   shows the snackbar (5 s, polite) and closes the dialog with `undefined` (`ClaimDialogResult`).
 * - Refusals, the unknown outcome and "Check status" are the base's (the same `finish`).
 */
@Directive()
export abstract class AppendClaimDialog<T> extends ClaimCommandDialog {
  /** The append's path and body (a JSON body or `FormData` in the designed field order). */
  protected abstract appendRequest(claimNumber: string): { readonly url: string; readonly body: unknown };
  /** What the append created, for the section counts (LD-21). */
  protected abstract created(item: T): AppendCreated;
  /** The success snackbar text (an append returns no claim summary). */
  protected abstract override successMessage(): string;

  /** The primary button: checks the fields, then sends the append (again after a refusal). */
  protected async confirm(): Promise<void> {
    if (!this.canSubmit() || !this.checkFields()) return;
    const claimNumber = this.claimNumber();
    if (!claimNumber) return;
    const { url, body } = this.appendRequest(claimNumber);
    this.finish(await this.submission.submit<AppendResponse<T>>({ kind: 'append', url, body }));
  }

  /** Applies the outcome of a submission or of "Check status". */
  protected override finish(outcome: CommandOutcome<unknown>): void {
    if (outcome.state !== 'succeeded') return;
    const response = outcome.body as AppendResponse<T> | null;
    if (response === null) {
      // An append answers with `AppendResponse` (SA-Q2); without one the page reads the claim again.
      this.store.reload();
      this.dialogRef.close();
      return;
    }
    this.store.applyAppend(response.flags, this.created(response.item));
    this.snackBar.open(this.successMessage(), undefined, SUCCESS_SNACKBAR_CONFIG);
    this.dialogRef.close();
  }
}
