import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { Location } from '@angular/common';
import { MatAnchor, MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { MessageService } from '../../core/i18n/message.service';

/**
 * S-12 Claim not found (design: Angular "Components" `NotFoundPageComponent`, "Routes and guards";
 * ui-spec S-12; US-12, AC-12.3, SAR-3-05a). Shown inside the shell. The message is
 * `mirror.CLAIM_NOT_FOUND.Detail` filled with the number the user typed (search input or route),
 * never the server's `detail`, which for a malformed number does not name it (SEC-11). The next
 * step is "Back to the previous list". Without a claim number (the `**` route, an unknown URL) it
 * shows "There is no page at this address." (`system.pageNotFound`) and "Go to my start page"
 * (`''`, where `startRedirectGuard` picks the role's start page) (code audit T9.06 G1).
 */
@Component({
  selector: 'app-not-found-page',
  standalone: true,
  imports: [MatAnchor, MatButton, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-system-page">
      @if (message(); as message) {
        <h1 class="py-system-page__message" tabindex="-1">{{ message }}</h1>
        <button mat-stroked-button type="button" class="py-system-page__action" (click)="back()">
          {{ m.t('system.notFound.back') }}
        </button>
      } @else {
        <h1 class="py-system-page__message" tabindex="-1">{{ m.t('system.pageNotFound') }}</h1>
        <a mat-stroked-button class="py-system-page__action" routerLink="/">{{ m.t('system.goToStartPage') }}</a>
      }
    </section>
  `,
  styles: `
    .py-system-page {
      display: flex;
      flex-direction: column;
      align-items: flex-start;
      gap: 16px;
      padding: 24px;
    }

    .py-system-page__message {
      font: var(--mat-sys-title-large);
      margin: 0;
    }
  `,
})
export class NotFoundPageComponent {
  protected readonly m = inject(MessageService);
  private readonly location = inject(Location);

  /** The claim number as the user typed it (trimmed), from the search or the route. */
  readonly claimNumber = input<string | undefined>(undefined);

  protected readonly message = computed(() => {
    const claimNumber = this.claimNumber();
    return claimNumber ? this.m.t('mirror.CLAIM_NOT_FOUND.Detail', { claimNumber }) : null;
  });

  protected back(): void {
    this.location.back();
  }
}
