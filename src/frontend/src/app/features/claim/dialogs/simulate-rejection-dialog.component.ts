import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimSummary, PaymentAction } from '../../../core/models/api.models';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH } from './claim-command-dialog';
import { PaymentStepDialog, PaymentStepDialogData } from './payment-step-dialog';

/** D-13 data (R5-2): see `PaymentStepDialogData`. */
export type SimulateRejectionDialogData = PaymentStepDialogData;

/**
 * D-13 Simulate bank rejection (demo) (design: Angular "Components" `SimulateRejectionDialogComponent`,
 * E35; "Screen text"; ui-spec D-13, S-09 "Simulate bank rejection"; US-39; FR-65; AC-39.1).
 *
 * - The demo-control text names the payment and the server's net and excess applied (no arithmetic).
 * - "Simulate rejection" posts E35 (no body) with `If-Match` and the instruction's key; "Keep payment"
 *   dismisses. Refusals in place (412: stale-change panel), unknown outcome with "Check status" only; on
 *   success the returned claim is applied, the snackbar reads "Payment #{n} marked as Failed (simulated
 *   rejection)." and the dialog closes with the summary (ui-spec §3.3, D-13; T9.17b). Everything not
 *   payment-specific is `ClaimCommandDialog` (T9.17a).
 */
@Component({
  selector: 'app-simulate-rejection-dialog',
  standalone: true,
  imports: [
    MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner, RefusalAlertComponent,
    StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title id="py-simulate-rejection-title">{{ m.t('claim.dialogs.simulateRejection.title') }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy() ? 'true' : null">
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel
          [refusal]="refusal"
          [noLongerAvailable]="noLongerAvailable()"
          [focusOnShow]="true"
          (reload)="reloadClaim()"
        />
      }
      <app-refusal-alert [refusal]="otherRefusal()" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
      @if (text(); as text) {
        <p class="py-simulate-rejection__text">{{ text }}</p>
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-simulate-rejection__keep" [disabled]="submission.isBusy()" (click)="dialogRef.close()">
        {{ m.t('claim.dialogs.simulateRejection.keep') }}
      </button>
      @if (!noLongerAvailable() && !submission.canRetry()) {
        <button
          mat-flat-button
          type="button"
          class="py-simulate-rejection__confirm"
          [disabled]="!canSubmit() || !payment()"
          [attr.aria-busy]="submission.isBusy() ? 'true' : null"
          (click)="confirm()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('claim.dialogs.simulateRejection.busy') }}
          } @else {
            {{ m.t('claim.dialogs.simulateRejection.confirm') }}
          }
        </button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    :host {
      display: block;
    }

    mat-dialog-content {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .py-simulate-rejection__text {
      margin: 0;
    }

    mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class SimulateRejectionDialogComponent extends PaymentStepDialog {
  /** Opens D-13 with its configuration (T9.12 review R5-2); the opener's injector resolves its store. */
  static open(
    dialog: MatDialog, data: SimulateRejectionDialogData,
  ): MatDialogRef<SimulateRejectionDialogComponent, ClaimDialogResult> {
    return dialog.open<SimulateRejectionDialogComponent, SimulateRejectionDialogData, ClaimDialogResult>(
      SimulateRejectionDialogComponent, {
        data,
        injector: data.injector,
        width: DIALOG_WIDTH,
        maxWidth: DIALOG_MAX_WIDTH,
        ariaLabelledBy: 'py-simulate-rejection-title',
      });
  }

  protected readonly text = computed(() => {
    const payment = this.payment();
    if (!payment) return null;
    return this.m.t('claim.dialogs.simulateRejection.text', {
      number: payment.paymentNumber,
      amount: this.amount(payment.net),
      excess: this.amount(payment.excessApplied),
    });
  });

  protected paymentAction(): PaymentAction {
    return 'SimulateBankRejection';
  }

  /** The success snackbar (ui-spec §3.3, D-13; T9.17b). */
  protected override successMessage(summary: ClaimSummary): string {
    void summary;
    return this.m.t('announce.paymentRejectionSimulated', { paymentNumber: this.data.paymentNumber });
  }

  protected request(claimNumber: string): { url: string; body: null } {
    return { url: apiPaths.paymentSimulateRejection(claimNumber, this.data.paymentNumber), body: null };
  }
}
