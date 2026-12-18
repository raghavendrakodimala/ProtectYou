import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Location } from '@angular/common';
import { MatAnchor } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { MessageService } from '../../core/i18n/message.service';
import { NoticeKey, noticeFrom } from '../../core/session/session-navigation';

/**
 * S-12 Page not for this role (design: Angular "Components" `ForbiddenPageComponent`, "Routes and
 * guards"; ui-spec S-12; US-04, AC-04.2, AC-65.3). `roleGuard` sends the wrong role here with a
 * notice key in navigation state (`mirror.ROLE_NOT_PERMITTED.Detail` or `mirror.MANAGER_ONLY.Detail`);
 * only the listed `NOTICE_KEYS` are accepted, never text. Opened directly, with no notice, it shows
 * "This page is not available for your role." (`system.forbidden`, code audit T9.06 G2). The next step is "Go to my start page"
 * (`''`, where `startRedirectGuard` picks the role's start page).
 */
@Component({
  selector: 'app-forbidden-page',
  standalone: true,
  imports: [MatAnchor, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="py-system-page">
      <h1 class="py-system-page__message" tabindex="-1">{{ m.t(notice ?? 'system.forbidden') }}</h1>
      <a mat-stroked-button class="py-system-page__action" routerLink="/">{{ m.t('system.goToStartPage') }}</a>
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
export class ForbiddenPageComponent {
  protected readonly m = inject(MessageService);

  protected readonly notice: NoticeKey | null = noticeFrom(
    inject(Router).currentNavigation()?.extras.state ?? inject(Location).getState());
}
