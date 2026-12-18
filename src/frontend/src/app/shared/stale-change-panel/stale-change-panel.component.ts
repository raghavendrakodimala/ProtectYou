import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, effect, inject, input, output,
  untracked, viewChild,
} from '@angular/core';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MessageService } from '../../core/i18n/message.service';
import { Refusal } from '../../core/models/problem';

/**
 * Stale change (design: Angular "Components" `StaleChangePanelComponent`, "Refusal handling";
 * ui-spec D-22, §3.3, F-07, M-08; US-57, AC-57.5).
 *
 * - Shows the `STALE_VERSION` refusal's `detail` verbatim ("Updated by {name} at {time} UTC. Review the
 *   changes and try again.", or the own-Send variant) with a "Reload claim" button (`reload`).
 * - It only asks for the reload: the host reloads the claim and keeps the dialog open with the user's
 *   input, which this panel never touches ("Reload claim" keeps the typed input).
 * - When the reloaded claim no longer allows the action, the host sets `noLongerAvailable` and the panel
 *   says "This action is no longer available on the updated claim."; the dialog offers its own Close.
 * - `role="alert"`; with `focusOnShow` (dialogs) it takes focus; M-08 enter motion; optional Dismiss.
 */
@Component({
  selector: 'app-stale-change-panel',
  standalone: true,
  imports: [MatButton, MatIconButton, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div #panel class="py-stale-change" role="alert" tabindex="-1" animate.enter="py-stale-change--enter">
      <mat-icon class="py-stale-change__icon" aria-hidden="true">error</mat-icon>
      <p class="py-stale-change__text">{{ message() }}</p>
      <div class="py-stale-change__actions">
        @if (!noLongerAvailable()) {
          <button mat-stroked-button type="button" class="py-stale-change__reload" (click)="reload.emit()">
            {{ m.t('common.reloadClaim') }}
          </button>
        }
        @if (dismissible()) {
          <button
            mat-icon-button
            type="button"
            class="py-stale-change__dismiss"
            [attr.aria-label]="m.t('common.dismiss')"
            (click)="dismissed.emit()"
          >
            <mat-icon aria-hidden="true">close</mat-icon>
          </button>
        }
      </div>
    </div>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-stale-change {
      display: flex;
      gap: 8px;
      align-items: flex-start;
      padding: 12px;
      border-radius: 8px;
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }

    .py-stale-change--enter {
      animation: py-stale-change-enter var(--py-duration-banner-enter, 200ms)
        var(--py-ease-emphasized-decelerate, ease-out);
    }

    @keyframes py-stale-change-enter {
      from {
        opacity: 0;
        transform: translateY(-8px);
      }
    }

    .py-stale-change__icon {
      flex: none;
    }

    .py-stale-change__text {
      flex: 1;
      min-width: 0;
      margin: 0;
      overflow-wrap: anywhere;
    }

    .py-stale-change__actions {
      display: flex;
      gap: 8px;
      align-items: center;
    }
  `,
})
export class StaleChangePanelComponent {
  protected readonly m = inject(MessageService);
  private readonly injector = inject(Injector);

  /** The `STALE_VERSION` refusal; its `detail` is shown verbatim. */
  readonly refusal = input.required<Refusal>();
  /** Set by the host after the reload when the updated claim no longer allows the action (§3.3). */
  readonly noLongerAvailable = input(false);
  /** Show the "Dismiss" icon button (the banner under the action bar, S-08). */
  readonly dismissible = input(false);
  /** Move focus to the panel when it is shown or its text changes (dialogs, ui-spec §9.3). */
  readonly focusOnShow = input(false);

  /** "Reload claim" was chosen: the host reloads the claim and keeps the dialog and its input. */
  readonly reload = output<void>();
  /** The user dismissed the panel. */
  readonly dismissed = output<void>();

  private readonly panel = viewChild.required<ElementRef<HTMLElement>>('panel');

  protected readonly message = computed(() =>
    this.noLongerAvailable() ? this.m.t('common.staleChange.noLongerAvailable') : this.refusal().detail);

  constructor() {
    effect(() => {
      this.message();
      if (!untracked(this.focusOnShow)) return;
      afterNextRender(() => this.panel().nativeElement.focus(), { injector: this.injector });
    });
  }
}
