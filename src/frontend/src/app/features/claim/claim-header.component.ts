import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, input,
  output, signal, untracked, viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatSnackBar } from '@angular/material/snack-bar';
import { apiPaths } from '../../core/api/api-paths';
import { CommandOutcome, CommandSubmission } from '../../core/command/command-submission';
import { formatCalendarDate } from '../../core/format/date.pipes';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimAction, ClaimSummary, Money, NeedsAttentionFlag } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';
import { ReferenceStore } from '../../core/reference/reference.store';
import { AsOfComponent } from '../../shared/as-of/as-of.component';
import { AdvisoryChipComponent } from '../../shared/chips/advisory-chip.component';
import { FlagChipsComponent } from '../../shared/chips/flag-chips.component';
import { StatusChipComponent } from '../../shared/chips/status-chip.component';
import { CloseClaimDialogComponent, closeOutcomeOf } from './dialogs/close-claim-dialog.component';
import { ReopenDialogComponent } from './dialogs/reopen-dialog.component';
import { TakeOverDialogComponent } from './dialogs/take-over-dialog.component';
import { RefusalAlertComponent } from '../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimStore } from './claim.store';
import { ApproveDialogComponent } from './dialogs/approve-dialog.component';
import { AskForInformationDialogComponent } from './dialogs/ask-for-information-dialog.component';
import { BackToAssessmentDialogComponent } from './dialogs/back-to-assessment-dialog.component';
import { ClaimDialogResult, SUCCESS_SNACKBAR_CONFIG, focusIfPossible, isDialogNextStep } from './dialogs/claim-command-dialog';
import { openNextStep } from './dialogs/dialog-next-step';
import { AttachDocumentDialogComponent } from './dialogs/attach-document-dialog.component';
import { FileNoteDialogComponent } from './dialogs/file-note-dialog.component';
import { FollowUpDateDialogComponent } from './dialogs/follow-up-date-dialog.component';
import { LogReplyDialogComponent } from './dialogs/log-reply-dialog.component';
import { RepairerMessageDialogComponent } from './dialogs/repairer-message-dialog.component';
import { RequestPaymentDialogComponent } from './dialogs/request-payment-dialog.component';
import { SetReserveDialogComponent } from './dialogs/set-reserve-dialog.component';

/** Action bar groups in the ui-spec S-08 order: lifecycle, money, Close menu, overflow, appends. */
const LIFECYCLE_ACTIONS: readonly ClaimAction[] = ['PickUp', 'AskForInformation', 'RecordInformationReceived', 'Approve'];
const MONEY_ACTIONS: readonly ClaimAction[] = [
  'SetReserve', 'SetFollowUpDate', 'RequestIndemnityPayment', 'RequestExpensePayment', 'OpenTransferPage',
];
const CLOSE_ACTIONS: readonly ClaimAction[] = ['CloseSettled', 'CloseDeclined', 'CloseWithdrawn', 'CloseDuplicate'];
const APPEND_ACTIONS: readonly ClaimAction[] = ['AddFileNote', 'SendRepairerMessage', 'LogRepairerReply', 'AttachDocument'];

/** The one-click commands of the action bar (ui-spec §5 D-01, D-03): no dialog, still `CommandSubmission`. */
type OneClickAction = 'PickUp' | 'RecordInformationReceived';
const isOneClick = (action: ClaimAction): action is OneClickAction =>
  action === 'PickUp' || action === 'RecordInformationReceived';

/**
 * Typed text that fills a template ending in "." (R4-1): trimmed, then **one** trailing full stop is
 * removed, so "Duplicate." never shows as "..". Display trimming only; the stored text is unchanged.
 */
export function withoutTrailingFullStop(text: string): string {
  const trimmed = text.trim();
  return trimmed.endsWith('.') ? trimmed.slice(0, -1) : trimmed;
}

/**
 * The sentences of the closed banner (ui-spec §3.2 rule 4, S-08 "Closed"; FR-22, AC-11.3; A-T9.11b, H55):
 * "Closed · {Outcome} on {date}.", the close reason (omitted for Settled; Declined shows the E03 label
 * and the customer explanation; Withdrawn and Duplicate show `closure.text`), and "Final paid: …" from
 * `financials.*.paid` (no arithmetic). `{date}` is the UTC calendar date of `closure.closedAt` (its
 * first 10 characters, as T9.07 item 5). `null` for an open claim. Shared with the Summary section.
 */
export function closedBannerSentences(
  summary: ClaimSummary,
  m: MessageService,
  reference: ReferenceStore,
  money: (value: Money) => string,
): readonly string[] | null {
  const closure = summary.closure;
  if (summary.status !== 'Closed' || closure === null) return null;
  const sentences = [m.t('claim.closedBanner.outcomeOn', {
    outcome: m.enumLabel('closureOutcome', closure.outcome),
    date: formatCalendarDate(closure.closedAt.slice(0, 10)),
  })];
  if (closure.outcome === 'Declined' && closure.declineReason) {
    sentences.push(m.t('claim.closedBanner.declinedReason', {
      reason: reference.declineReasonLabel(closure.declineReason),
      // The template ends with "." after the explanation, so one of its own is removed (R4-1, C1).
      explanation: withoutTrailingFullStop(closure.customerExplanation ?? ''),
    }));
  } else if ((closure.outcome === 'Withdrawn' || closure.outcome === 'Duplicate') && closure.text) {
    sentences.push(m.t('claim.closedBanner.reason', { reason: withoutTrailingFullStop(closure.text) }));
  }
  sentences.push(m.t('claim.closedBanner.finalPaid', {
    indemnity: money(summary.financials.indemnity.paid),
    expense: money(summary.financials.expense.paid),
  }));
  return sentences;
}

/**
 * S-08 header and action bar (design: Angular "Components" `ClaimHeaderComponent`; ui-spec S-08 frame,
 * §3.2; US-05, US-25, US-28, US-31, US-52; FR-07, FR-22, FR-37, AC-04.1, AC-05.x, AC-30.3).
 *
 * - `h1` = claim number, status chip, "View only" chip for the Manager, line · market · currency, the
 *   header facts, the flags, the S4 surveyor advisory chip (after the flags, `summary.surveyorAdvisory`, US-69)
 *   and "Loaded {time} UTC" with Reload.
 * - H51 warning strip when `summary.excessNotYetDeducted` is set: warning icon plus a visually hidden
 *   "Warning:" before the text, never colour alone (LLD-2.7, ui-spec S-08 "Excess warning").
 * - The action bar renders exactly `allowedActions` (an action not in the list is not rendered) and is
 *   absent for the Manager (`viewOnly`). Take over sits in the non-assignee line and Reopen in the
 *   closed banner (D-07, D-08); ⋮ holds only Back to assessment… (D-06).
 * - T9.14: Pick up (D-01) and Information received (D-03) are one-click commands through the header's
 *   own `CommandSubmission` (E23, E25, versioned with `ClaimStore.baseVersion`). While one is in flight
 *   both are disabled and the pressed one reads "Saving…". A success applies the response
 *   (`applyCommandResult`) and shows the snackbar; a refusal shows in a banner directly under the action
 *   bar (ui-spec §3.3; `STALE_VERSION` as the D-22 panel with Reload claim), which stays until dismissed
 *   or the claim is reloaded; an unknown outcome shows the T9.08 display with Check status.
 * - T9.14: Ask for information (D-02), Approve (D-04), Back to assessment… (D-06) and Set follow-up date
 *   (D-18) open their dialogs, only through each dialog's static `open` helper (R5-2), with this
 *   component's injector so the dialog reads the page's `ClaimStore`. When the dialog closes and its
 *   trigger has gone (focus left on the page body), focus moves to the claim `h1` (ui-spec §5).
 * - T9.15: the Close menu outcomes (D-05), Reopen… (D-07) and Take over… (D-08) open their dialogs
 *   the same way. When a Close menu dialog closes and its trigger has gone, focus moves to the Close
 *   menu button while it is still shown, otherwise to the claim `h1`.
 * - T9.14a: a dialog result asking for a next step (`DialogNextStep`) is passed to `openNextStep`; the
 *   refusal banner's `allowedActionsChange` (`INVALID_TRANSITION`) goes to `ClaimStore.applyAllowedActions`.
 * - T9.15b: the refusal banner's "Take over…" (`NOT_ASSIGNEE`) opens D-08 directly. Focus after a
 *   dialog follows one rule for every link of a chain (code audit T9.14a item 10): the trigger focused
 *   when the first dialog opened is captured, and only the close that ends the chain moves focus, to
 *   that trigger if it is still there and focusable, else to the fallback, else to the claim `h1`.
 * - T9.16.1: Set reserve opens D-09 on Indemnity through `openDialog`, like the other header dialogs.
 * - T9.18: the appends Add file note (D-17), New message (D-15), Log repairer reply (D-16) and Attach
 *   document (D-14) open their dialogs through `openDialog` like the other header dialogs.
 * - Menu fallback (code audit T9.15b item 5): a dialog opened from a menu item falls back to the button
 *   that opened that menu (the Close menu button for Close items, the ⋮ "More actions" button for ⋮
 *   items) while it is shown, else to the claim `h1`; a menu item always leaves the DOM with its menu.
 * - T9.16.2: "Request payment (Indemnity)" and "(Expense)" open D-10 on that cost type through `openDialog`.
 * - Every other button still emits `action` (Open transfer page).
 * - The non-assignee line shows while the server offers Take over on an assigned claim (rule 2).
 */
@Component({
  selector: 'app-claim-header',
  standalone: true,
  imports: [
    AdvisoryChipComponent, AsOfComponent, FlagChipsComponent, StatusChipComponent, MatButton, MatIconButton, MatIconModule, MatMenu,
    MatMenuItem, MatMenuTrigger, MatProgressSpinner, RefusalAlertComponent, StaleChangePanelComponent,
    UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="py-claim-header">
      <div class="py-claim-header__title-row">
        <h1 #heading class="py-claim-header__number" tabindex="-1">{{ summary().claimNumber }}</h1>
        <app-status-chip [status]="summary().status" [outcome]="summary().outcome" />
        @if (viewOnly()) {
          <span class="py-claim-header__view-only">{{ m.t('claim.header.viewOnly') }}</span>
        }
        <span class="py-claim-header__line">{{ lineMarketCurrency() }}</span>
        <span class="py-claim-header__spacer"></span>
        @if (loadedAt(); as loadedAt) {
          <app-as-of [asOf]="loadedAt" textKey="common.asOf.loaded" (refresh)="reloadClaim()" />
        }
      </div>
      <dl class="py-claim-header__facts">
        <div>
          <dt>{{ m.t('claim.header.assignee') }}</dt>
          <dd>{{ summary().assignee?.displayName ?? m.t('claim.header.unassigned') }}</dd>
        </div>
        <div>
          <dt>{{ m.t('claim.header.followUp') }}</dt>
          @if (followUp(); as date) {
            <dd>{{ date }}</dd>
          } @else {
            <dd>
              <span aria-hidden="true">{{ m.t('claim.header.noFollowUp') }}</span><span class="py-visually-hidden">{{ m.t('claim.header.followUpNone') }}</span>
            </dd>
          }
        </div>
        <div>
          <dt>{{ m.t('claim.header.age') }}</dt>
          <dd>{{ m.plural('claim.header.ageDays', summary().ageDays, { days: summary().ageDays }) }}</dd>
        </div>
        <div>
          <dt>{{ m.t('claim.header.reopened') }}</dt>
          <dd>{{ summary().reopenCount }}</dd>
        </div>
        <div>
          <dt>{{ m.t('claim.header.claimant') }}</dt>
          <dd>{{ summary().claimant.name }}</dd>
        </div>
      </dl>
      <div class="py-claim-header__flags">
        <span aria-hidden="true">{{ m.t('claim.header.flags') }}</span>
        <app-flag-chips [flags]="flags()" />
        @if (summary().surveyorAdvisory) {
          <app-advisory-chip />
        }
      </div>
      @if (excessWarning(); as warning) {
        <p class="py-claim-header__warning">
          <mat-icon aria-hidden="true">warning</mat-icon>
          <span class="py-visually-hidden">{{ m.t('claim.warnings.label') }}</span>
          <span>{{ warning }}</span>
        </p>
      }
      @if (closedBanner(); as sentences) {
        <div class="py-claim-header__closed">
          <p class="py-claim-header__closed-text">
            {{ sentences.join(' ') }}
          </p>
          @if (showsActions() && allowedActions().has('Reopen')) {
            <button mat-stroked-button type="button" class="py-action-Reopen" (click)="openReopen()">
              {{ m.t('claim.header.reopen') }}
            </button>
          }
        </div>
      }
      @if (showsActions() && nonAssigneeName(); as name) {
        <div class="py-claim-header__non-assignee">
          <p>{{ m.t('claim.header.nonAssignee', { name }) }}</p>
          <button mat-stroked-button type="button" class="py-action-TakeOver" (click)="openTakeOver()">
            {{ m.t('claim.header.takeOver') }}
          </button>
        </div>
      }
      @if (showsActions()) {
        <div class="py-claim-header__actions" role="toolbar" [attr.aria-label]="m.t('claim.header.actions')">
          @for (a of primary(); track a) {
            <button
              mat-flat-button
              type="button"
              [class]="'py-action-' + a"
              [disabled]="oneClickBlocked(a)"
              [attr.aria-busy]="inFlightAction() === a ? true : null"
              (click)="act(a)"
            >
              @if (inFlightAction() === a) {
                <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
                {{ m.t('common.saving') }}
              } @else {
                {{ m.enumLabel('claimAction', a) }}
              }
            </button>
          }
          @if (closeActions().length) {
            <button #closeTrigger mat-stroked-button type="button" class="py-claim-header__close" [matMenuTriggerFor]="closeMenu">
              {{ m.t('claim.header.closeClaim') }}
              <mat-icon aria-hidden="true" iconPositionEnd>arrow_drop_down</mat-icon>
            </button>
            <mat-menu #closeMenu="matMenu">
              @for (a of closeActions(); track a) {
                <button mat-menu-item type="button" [class]="'py-action-' + a" (click)="openClose(a)">
                  {{ m.enumLabel('claimAction', a) }}
                </button>
              }
            </mat-menu>
          }
          @if (showsBackToAssessment()) {
            <button
              mat-icon-button
              type="button"
              #moreTrigger
              class="py-claim-header__more"
              [attr.aria-label]="m.t('claim.header.moreActions')"
              [matMenuTriggerFor]="moreMenu"
            >
              <mat-icon aria-hidden="true">more_vert</mat-icon>
            </button>
            <mat-menu #moreMenu="matMenu">
              <button mat-menu-item type="button" class="py-action-BackToAssessment" (click)="act('BackToAssessment')">
                {{ m.t('claim.header.backToAssessment') }}
              </button>
            </mat-menu>
          }
          <span class="py-claim-header__spacer"></span>
          @for (a of appends(); track a) {
            <button mat-stroked-button type="button" [class]="'py-action-' + a" (click)="act(a)">
              {{ m.enumLabel('claimAction', a) }}
            </button>
          }
        </div>
        @if (oneClickRefusal(); as refusal) {
          @if (refusal.code === 'STALE_VERSION') {
            <app-stale-change-panel
              class="py-claim-header__banner"
              [refusal]="refusal"
              [dismissible]="true"
              (reload)="reloadClaim()"
              (dismissed)="oneClickRefusal.set(null)"
            />
          } @else {
            <app-refusal-alert
              class="py-claim-header__banner"
              [refusal]="refusal"
              [dismissible]="true"
              (takeOver)="openTakeOver()"
              (allowedActionsChange)="store.applyAllowedActions($event)"
              (dismissed)="oneClickRefusal.set(null)"
            />
          }
        }
        <app-unknown-outcome class="py-claim-header__banner" [submission]="oneClick" (checked)="oneClickDone($event)" />
      }
    </header>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-claim-header {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .py-claim-header__title-row,
    .py-claim-header__flags,
    .py-claim-header__actions,
    .py-claim-header__closed,
    .py-claim-header__non-assignee {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px;
    }

    .py-claim-header__spacer {
      flex: 1;
    }

    .py-claim-header__number {
      font: var(--mat-sys-headline-small);
      margin: 0;
    }

    .py-claim-header__view-only {
      padding: 2px 8px;
      border: 1px solid var(--mat-sys-outline);
      border-radius: 8px;
      font: var(--mat-sys-label-medium);
    }

    .py-claim-header__facts {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 24px;
      margin: 0;

      div {
        display: flex;
        gap: 6px;
      }

      dt {
        color: var(--mat-sys-on-surface-variant);
      }

      dd {
        margin: 0;
        font-variant-numeric: var(--py-numeric);
      }
    }

    .py-claim-header__warning {
      display: flex;
      align-items: center;
      gap: 8px;
      margin: 0;
      padding: 8px 12px;
      background: var(--py-warning-container);
      color: var(--py-warning-on-container);
      border: 1.5px solid var(--py-warning);
      border-inline-start: 5px solid var(--py-warning);
      border-radius: 4px;
    }

    .py-claim-header__closed,
    .py-claim-header__non-assignee {
      padding: 8px 12px;
      border-radius: 8px;
      background: var(--mat-sys-surface-container);

      p {
        margin: 0;
        flex: 1;
      }
    }

    .py-claim-header__actions mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class ClaimHeaderComponent {
  protected readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);
  protected readonly store = inject(ClaimStore);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly document = inject(DOCUMENT);
  /** The one-click commands' submission (D-01, D-03). */
  protected readonly oneClick = inject(CommandSubmission);

  readonly summary = input.required<ClaimSummary>();
  /** The actor's allowed actions (`ClaimStore.allowedActions`). */
  readonly allowedActions = input.required<ReadonlySet<ClaimAction>>();
  /** The flags to show (`ClaimStore.flags`: an append may have replaced them). */
  readonly flags = input.required<readonly NeedsAttentionFlag[]>();
  /** The Manager views only: no action bar (AC-04.1). */
  readonly viewOnly = input(false);
  /** When the page received the claim (`ClaimStore.loadedAt`). */
  readonly loadedAt = input<string | null>(null);

  /** An action button was pressed. */
  readonly action = output<ClaimAction>();
  /** "Reload" was pressed. */
  readonly reload = output<void>();

  protected readonly showsActions = computed(() => !this.viewOnly());

  /** The members of a group the server allows, in the group's order. */
  private allowed(group: readonly ClaimAction[]): readonly ClaimAction[] {
    const allowed = this.allowedActions();
    return group.filter((a) => allowed.has(a));
  }

  protected readonly primary = computed(() => [...this.allowed(LIFECYCLE_ACTIONS), ...this.allowed(MONEY_ACTIONS)]);
  protected readonly closeActions = computed(() => this.allowed(CLOSE_ACTIONS));
  /**
   * ⋮ holds only Back to assessment… (ui-spec S-08 "Action bar", T9.09/T9.11 follow-up): Take over… is
   * in the non-assignee line and Reopen… in the closed banner. No ⋮ when it would be empty (§3.2 rule 1).
   */
  protected readonly showsBackToAssessment = computed(() => this.allowedActions().has('BackToAssessment'));
  protected readonly appends = computed(() => this.allowed(APPEND_ACTIONS));

  protected readonly lineMarketCurrency = computed(() => {
    const policy = this.summary().policy;
    return this.m.t('claim.header.lineMarketCurrency', {
      line: this.m.enumLabel('line', policy.line), market: policy.market, currency: policy.currency,
    });
  });

  /** The follow-up date, or `null` for none: "—" hidden from screen readers plus hidden "None" (ui-spec S-08 "Empty values"). */
  protected readonly followUp = computed(() => {
    const date = this.summary().followUpDate;
    return date ? formatCalendarDate(date) : null;
  });

  /** The assignee's name while the server offers Take over (the actor is not the assignee). */
  protected readonly nonAssigneeName = computed(() =>
    this.allowedActions().has('TakeOver') ? this.summary().assignee?.displayName ?? null : null);

  private readonly money = (value: Money): string | null => {
    return this.reference.formatMoney(value) ?? null;
  };

  protected readonly excessWarning = computed(() => {
    const excess = this.summary().excessNotYetDeducted;
    const amount = excess ? this.money(excess) : null;
    return amount === null ? null : this.m.t('claim.warnings.excessNotYetDeducted', { amount });
  });

  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private readonly closeTrigger = viewChild('closeTrigger', { read: ElementRef<HTMLElement> });
  private readonly moreTrigger = viewChild('moreTrigger', { read: ElementRef<HTMLElement> });

  /** The one-click command last pressed (its snackbar after a success or after Check status). */
  private readonly oneClickAction = signal<OneClickAction | null>(null);
  /** The refusal banner under the action bar, until dismissed or the claim is reloaded (ui-spec §3.3). */
  protected readonly oneClickRefusal = signal<Refusal | null>(null);

  /** The one-click action whose request is in flight (its button reads "Saving…"). */
  protected readonly inFlightAction = computed(() => (this.oneClick.isBusy() ? this.oneClickAction() : null));

  constructor() {
    // A reloaded or updated claim removes the refusal banner (ui-spec §3.3 "until … the claim is reloaded").
    effect(() => {
      this.summary();
      untracked(() => this.oneClickRefusal.set(null));
    });
  }

  /** One-click buttons are disabled while one is in flight or its outcome is unknown (M-07, SQ-11). */
  protected oneClickBlocked(action: ClaimAction): boolean {
    return isOneClick(action) && (this.oneClick.isBusy() || this.oneClick.canRetry());
  }

  /** An action bar button: T9.14's one-click commands and dialogs here, every other action emitted. */
  protected act(action: ClaimAction): void {
    const data = { injector: this.injector };
    switch (action) {
      case 'PickUp':
      case 'RecordInformationReceived':
        void this.runOneClick(action);
        return;
      case 'AskForInformation':
        this.openDialog(() => AskForInformationDialogComponent.open(this.dialog, data));
        return;
      case 'Approve':
        this.openDialog(() => ApproveDialogComponent.open(this.dialog, data));
        return;
      case 'BackToAssessment':
        // Opened from the ⋮ menu: its fallback is the ⋮ button (menu fallback, code audit T9.15b item 5).
        this.openDialog(
          () => BackToAssessmentDialogComponent.open(this.dialog, data),
          () => this.moreTrigger()?.nativeElement ?? null,
        );
        return;
      case 'SetReserve':
        this.openDialog(() => SetReserveDialogComponent.open(this.dialog, { ...data, costType: 'Indemnity' }));
        return;
      case 'RequestIndemnityPayment':
        this.openDialog(() => RequestPaymentDialogComponent.open(this.dialog, { ...data, costType: 'Indemnity' }));
        return;
      case 'RequestExpensePayment':
        this.openDialog(() => RequestPaymentDialogComponent.open(this.dialog, { ...data, costType: 'Expense' }));
        return;
      case 'SetFollowUpDate':
        this.openDialog(() => FollowUpDateDialogComponent.open(this.dialog, data));
        return;
      case 'AddFileNote':
        this.openDialog(() => FileNoteDialogComponent.open(this.dialog, data));
        return;
      case 'SendRepairerMessage':
        this.openDialog(() => RepairerMessageDialogComponent.open(this.dialog, data));
        return;
      case 'LogRepairerReply':
        this.openDialog(() => LogReplyDialogComponent.open(this.dialog, data));
        return;
      case 'AttachDocument':
        this.openDialog(() => AttachDocumentDialogComponent.open(this.dialog, data));
        return;
      default:
        this.action.emit(action);
    }
  }

  /** "Reload" and D-22 "Reload claim": the page reads the claim again; the banner goes with the old claim. */
  protected reloadClaim(): void {
    this.oneClickRefusal.set(null);
    this.reload.emit();
  }

  private async runOneClick(action: OneClickAction): Promise<void> {
    const baseVersion = this.store.baseVersion();
    if (baseVersion === null || this.oneClickBlocked(action)) return;
    const claimNumber = this.summary().claimNumber;
    const url = action === 'PickUp' ? apiPaths.pickUp(claimNumber) : apiPaths.informationReceived(claimNumber);
    this.oneClickRefusal.set(null);
    this.oneClickAction.set(action);
    this.oneClickDone(await this.oneClick.submit<ClaimSummary>({ kind: 'command', url, body: null, baseVersion }));
  }

  /** Applies a one-click outcome (from the press or from Check status). */
  protected oneClickDone(outcome: CommandOutcome<unknown>): void {
    if (outcome.state === 'refused') {
      this.oneClickRefusal.set(outcome.refusal);
      return;
    }
    if (outcome.state !== 'succeeded') return;
    const summary = outcome.body as ClaimSummary | null;
    if (summary === null) {
      this.reload.emit(); // a command answers with the summary (CP-7); without one the page reads it again
      return;
    }
    this.store.applyCommandResult(summary);
    const message = this.oneClickAction() === 'PickUp'
      ? this.m.t('announce.pickedUp', { claimNumber: summary.claimNumber })
      : this.m.t('announce.informationReceived', { claimNumber: summary.claimNumber });
    this.snackBar.open(message, undefined, SUCCESS_SNACKBAR_CONFIG);
  }

  /** A Close menu outcome: D-05 with that outcome preselected (T9.15). */
  protected openClose(action: ClaimAction): void {
    const outcome = closeOutcomeOf(action);
    if (outcome === null) return;
    this.openDialog(
      () => CloseClaimDialogComponent.open(this.dialog, { injector: this.injector, outcome }),
      () => this.closeTrigger()?.nativeElement ?? null,
    );
  }

  /** Reopen… in the closed banner: D-07 (T9.15). */
  protected openReopen(): void {
    this.openDialog(() => ReopenDialogComponent.open(this.dialog, { injector: this.injector }));
  }

  /** Take over… in the non-assignee line, and the refusal banner's "Take over…": D-08 (T9.15, T9.15b). */
  protected openTakeOver(): void {
    this.openDialog(() => TakeOverDialogComponent.open(this.dialog, { injector: this.injector }));
  }

  /**
   * Opens the first dialog of a possible chain (code audit T9.14a item 10). The trigger is captured
   * (`document.activeElement`) before the dialog opens; `focusAfterClose` is applied to this dialog and
   * passed to `openNextStep` as `onOpened`, so every link of the chain targets the same trigger.
   */
  private openDialog(
    open: () => MatDialogRef<unknown, ClaimDialogResult>, fallback: () => HTMLElement | null = () => null,
  ): void {
    const trigger = this.document.activeElement;
    const onOpened = (ref: MatDialogRef<unknown, ClaimDialogResult>) => this.focusAfterClose(ref, trigger, fallback);
    const ref = open();
    onOpened(ref);
    this.dispatchNextStep(ref, onOpened);
  }

  /**
   * The next-step dispatch: a result asking for a next step goes to `openNextStep`, the one handler,
   * which follows any chain (T9.14 review R1-2, R2-3) and calls `onOpened` for each dialog it opens.
   */
  private dispatchNextStep(
    ref: MatDialogRef<unknown, ClaimDialogResult>, onOpened: (ref: MatDialogRef<unknown, ClaimDialogResult>) => void,
  ): void {
    ref.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (isDialogNextStep(result)) openNextStep(this.dialog, this.injector, result, onOpened);
    });
  }

  /**
   * Focus only (ui-spec §5; code audit T9.14a item 10). Runs in `afterClosed()`, after the CDK restore.
   * A next-step result does nothing: the next dialog takes focus and its own `onOpened` covers its close.
   * Otherwise focus goes to the captured trigger if it is still connected and focusable, else to
   * `fallback` (the Close menu button where one applies), else to the claim `h1`.
   */
  private focusAfterClose(
    ref: MatDialogRef<unknown, ClaimDialogResult>, trigger: Element | null, fallback: () => HTMLElement | null,
  ): void {
    ref.afterClosed().pipe(takeUntilDestroyed(this.destroyRef)).subscribe((result) => {
      if (isDialogNextStep(result)) return;
      afterNextRender({
        write: () => {
          if (focusIfPossible(trigger) || focusIfPossible(fallback())) return;
          this.heading().nativeElement.focus();
        },
      }, { injector: this.injector });
    });
  }

  protected readonly closedBanner = computed(() => {
    const summary = this.summary();
    if (this.money(summary.financials.indemnity.paid) === null) return null; // E03 not loaded yet
    return closedBannerSentences(summary, this.m, this.reference, (v) => this.money(v) ?? '');
  });
}
