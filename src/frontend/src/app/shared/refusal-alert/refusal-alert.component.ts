import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, effect, inject, input, output,
  untracked, viewChild,
} from '@angular/core';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimAction } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';

/**
 * The optional action of a refusal alert (H54-8, R8-10): a label key and the callback it runs. The
 * read screens use it for "Check again" on a failed read (`checkAgainAction`); the SPA never runs it
 * by itself.
 */
export interface RefusalAlertAction {
  readonly label: MessageKey;
  readonly run: () => void;
}

/**
 * The read-failure action "Check again" (`common.checkAgain`, QH54-05; read failures only, R1-14).
 * `run` re-runs the screen's own read. A command never offers it (its unknown outcome offers
 * "Check status" through `UnknownOutcomeComponent`).
 */
export function checkAgainAction(run: () => void): RefusalAlertAction {
  return { label: 'common.checkAgain', run };
}

/**
 * The actor's allowed actions carried by an `INVALID_TRANSITION` refusal (`extensions.allowedActions`,
 * LLD-2.7), or `null` for any other refusal or when the member is missing. The values are the
 * server's; the SPA decides nothing from them except which buttons to render.
 */
export function allowedActionsOf(refusal: Refusal | null): readonly ClaimAction[] | null {
  if (refusal?.code !== 'INVALID_TRANSITION') return null;
  const value = refusal.extensions['allowedActions'];
  if (!Array.isArray(value)) return null;
  return value.filter((v): v is ClaimAction => typeof v === 'string');
}

/**
 * A refusal shown in place (design: Angular "Components" `RefusalAlertComponent`, "Refusal handling";
 * ui-spec §3.3, §9.3, M-08; US-36, US-57; NFR-02, NFR-03).
 *
 * - The text is the server's `detail`, verbatim (never re-worded); with no typed refusal (a read that
 *   failed without a problem body) the screen's `fallback` key is shown instead.
 * - `role="alert"` announces it at once; with `focusOnShow` (dialogs, §9.3) it also takes focus.
 * - `NOT_ASSIGNEE` offers the "Take over…" next step (`takeOver`).
 * - `INVALID_TRANSITION` emits the refusal's `extensions.allowedActions` (`allowedActionsChange`) so
 *   the host re-renders its action bar from the server's list.
 * - The optional `action` (H54-8) adds one button, for example "Check again" on a read failure. With
 *   no action the alert renders exactly as before.
 * - The reference line `common.reference` is shown under the text when the alert has an action or
 *   `showReference` is set (the read refusal alert, R1-9) and the response carried a trace id.
 * - With `dismissible` a "Dismiss" icon button emits `dismissed`; the host removes the alert.
 * - It slides down 8 px and fades in (M-08); under reduced motion it appears at once.
 */
@Component({
  selector: 'app-refusal-alert',
  standalone: true,
  imports: [MatButton, MatIconButton, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (message(); as message) {
      <div #alert class="py-refusal-alert" role="alert" tabindex="-1" animate.enter="py-refusal-alert--enter">
        <mat-icon class="py-refusal-alert__icon" aria-hidden="true">error</mat-icon>
        <div class="py-refusal-alert__body">
          <p class="py-refusal-alert__text">{{ message }}</p>
          @if (reference(); as reference) {
            <p class="py-refusal-alert__reference">{{ reference }}</p>
          }
        </div>
        <div class="py-refusal-alert__actions">
          @if (offersTakeOver()) {
            <button mat-stroked-button type="button" class="py-refusal-alert__take-over" (click)="takeOver.emit()">
              {{ m.t('common.refusalAlert.takeOver') }}
            </button>
          }
          @if (action(); as action) {
            <button mat-stroked-button type="button" class="py-refusal-alert__action" (click)="action.run()">
              {{ m.t(action.label) }}
            </button>
          }
          @if (dismissible()) {
            <button
              mat-icon-button
              type="button"
              class="py-refusal-alert__dismiss"
              [attr.aria-label]="m.t('common.dismiss')"
              (click)="dismissed.emit()"
            >
              <mat-icon aria-hidden="true">close</mat-icon>
            </button>
          }
        </div>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-refusal-alert {
      display: flex;
      gap: 8px;
      align-items: flex-start;
      padding: 12px;
      border-radius: 8px;
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }

    .py-refusal-alert--enter {
      animation: py-refusal-alert-enter var(--py-duration-banner-enter, 200ms)
        var(--py-ease-emphasized-decelerate, ease-out);
    }

    @keyframes py-refusal-alert-enter {
      from {
        opacity: 0;
        transform: translateY(-8px);
      }
    }

    .py-refusal-alert__icon {
      flex: none;
    }

    .py-refusal-alert__body {
      flex: 1;
      min-width: 0;
    }

    .py-refusal-alert__text,
    .py-refusal-alert__reference {
      margin: 0;
      overflow-wrap: anywhere;
    }

    .py-refusal-alert__reference {
      font: var(--mat-sys-body-small);
    }

    .py-refusal-alert__actions {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
  `,
})
export class RefusalAlertComponent {
  protected readonly m = inject(MessageService);
  private readonly injector = inject(Injector);

  /** The refusal to show; its `detail` is the text, verbatim. */
  readonly refusal = input<Refusal | null>(null);
  /** The screen's text when there is no typed refusal (for example `caseload.loadFailed`). */
  readonly fallback = input<MessageKey | null>(null);
  /** One optional action button (H54-8), for example `checkAgainAction(() => store.reload())`. */
  readonly action = input<RefusalAlertAction | null>(null);
  /** Show `common.reference` under the text even without an action (a read refusal alert, R1-9). */
  readonly showReference = input(false);
  /** Show the "Dismiss" icon button (banners under the action bar, ui-spec §3.3). */
  readonly dismissible = input(false);
  /** Move focus to the alert whenever a new message is shown (dialogs, ui-spec §9.3). */
  readonly focusOnShow = input(false);

  /** The "Take over…" next step of a `NOT_ASSIGNEE` refusal was chosen. */
  readonly takeOver = output<void>();
  /** The allowed actions of an `INVALID_TRANSITION` refusal, for the host to re-render its action bar. */
  readonly allowedActionsChange = output<readonly ClaimAction[]>();
  /** The user dismissed the alert. */
  readonly dismissed = output<void>();

  private readonly alert = viewChild<ElementRef<HTMLElement>>('alert');

  protected readonly message = computed<string | null>(() => {
    const refusal = this.refusal();
    if (refusal !== null) return refusal.detail;
    const fallback = this.fallback();
    return fallback === null ? null : this.m.t(fallback);
  });

  protected readonly reference = computed<string | null>(() => {
    const traceId = this.refusal()?.traceId;
    if (!traceId || (this.action() === null && !this.showReference())) return null;
    return this.m.t('common.reference', { traceId });
  });

  protected readonly offersTakeOver = computed(() => this.refusal()?.code === 'NOT_ASSIGNEE');

  constructor() {
    effect(() => {
      const allowed = allowedActionsOf(this.refusal());
      if (allowed !== null) untracked(() => this.allowedActionsChange.emit(allowed));
    });
    effect(() => {
      const message = this.message();
      this.refusal();
      if (message === null || !untracked(this.focusOnShow)) return;
      afterNextRender(() => this.alert()?.nativeElement.focus(), { injector: this.injector });
    });
  }
}
