import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimAction } from '../../../core/models/api.models';
import { ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH } from './claim-command-dialog';
import {
  LOG_REPLY_IDS, REPAIRER_MESSAGE_IMPORTS, REPAIRER_MESSAGE_VIEW, RepairerMessageDialogBase,
  RepairerMessageKeys,
} from './repairer-message-dialog.component';

/** D-16 data (R5-2): see `ClaimDialogData`. */
export type LogReplyDialogData = ClaimDialogData;

/**
 * D-16 Log repairer reply (design: Angular "Components" `LogReplyDialogComponent`; E04, E39; ui-spec
 * D-16; US-47; FR-81, FR-82; AC-47.x). The same fields and multipart order as D-15
 * (`RepairerMessageDialogBase`); sends E39. The server records the reply as inbound from the chosen
 * repairer, logged by the user, at the current time (no back-dating).
 */
@Component({
  selector: 'app-log-reply-dialog',
  standalone: true,
  imports: REPAIRER_MESSAGE_IMPORTS,
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: REPAIRER_MESSAGE_VIEW.template,
  styles: REPAIRER_MESSAGE_VIEW.styles,
})
export class LogReplyDialogComponent extends RepairerMessageDialogBase {
  protected readonly ids = LOG_REPLY_IDS;
  protected readonly keys: RepairerMessageKeys = {
    title: 'claim.dialogs.logReply.title',
    privacyReminder: 'claim.dialogs.logReply.privacyReminder',
    repairer: 'claim.dialogs.logReply.repairer',
    repairerRequired: 'claim.dialogs.logReply.repairerRequired',
    repairersLoadFailed: 'claim.dialogs.logReply.repairersLoadFailed',
    text: 'claim.dialogs.logReply.text',
    attachments: 'claim.dialogs.logReply.attachments',
    documentType: 'claim.dialogs.logReply.documentType',
    confirmClaimNumber: 'claim.dialogs.logReply.confirmClaimNumber',
    confirm: 'claim.dialogs.logReply.confirm',
    success: 'claim.dialogs.logReply.success',
  };

  /** Opens D-16 (R5-2): the only way the header opens it. */
  static open(dialog: MatDialog, data: LogReplyDialogData): MatDialogRef<LogReplyDialogComponent, ClaimDialogResult> {
    return dialog.open<LogReplyDialogComponent, LogReplyDialogData, ClaimDialogResult>(LogReplyDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH, autoFocus: 'first-tabbable',
      restoreFocus: true, ariaLabelledBy: LOG_REPLY_IDS.title, ariaDescribedBy: LOG_REPLY_IDS.lead,
    });
  }

  protected action(): ClaimAction {
    return 'LogRepairerReply';
  }

  protected path(claimNumber: string): string {
    return apiPaths.messagesInbound(claimNumber);
  }
}
