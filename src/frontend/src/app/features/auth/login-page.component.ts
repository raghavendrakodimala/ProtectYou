import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, inject, signal, viewChild,
} from '@angular/core';
import { Location } from '@angular/common';
import { HttpClient, HttpContext } from '@angular/common/http';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { ActivatedRoute, Router } from '@angular/router';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE } from '../../core/command/errors-shown-in-place';
import { MessageService } from '../../core/i18n/message.service';
import { Session, SignInRequest } from '../../core/models/api.models';
import { refusalOf } from '../../core/session/problem.interceptor';
import {
  NoticeKey, RETURN_URL_PARAM, noticeFrom, safeReturnUrl, startPageFor,
} from '../../core/session/session-navigation';
import { SessionStore } from '../../core/session/session.store';

/**
 * S-01 Sign in (demo) (design: Angular "Components" `LoginPageComponent`, "Refusal handling";
 * Security "Sign-in"; ui-spec S-01, §9.7; US-01, US-02, US-63, FR-04, AC-01.x, OQ-UI-05).
 *
 * - The demo banner and the demo account names are always shown; the password never is.
 * - E01 is posted with `HttpClient`; on 200 the session is kept for this tab only and the user goes
 *   to the safe `returnUrl` (SEC-15, `Router.navigateByUrl`) or the role's start page (FR-107).
 * - E01 is marked `ERRORS_SHOWN_IN_PLACE`, so `problemInterceptor` never shows its global snackbar
 *   for sign-in (code audit T9.06 G4). Every failure is shown in place, in a `role="alert"` block
 *   that takes focus; the password is cleared, the user name kept. A typed refusal (401
 *   `SIGN_IN_FAILED`, 400, 429, 500, 504, …) shows the server's `detail` verbatim; a failure without
 *   a typed refusal (status 0, a non-problem body) shows `auth.signInUnreachable`. Signing in
 *   changes no claim data, so a plain retry is safe and needs no unknown-outcome handling.
 * - A notice carried in navigation state (session ended, AC-01.5) is shown above the form.
 */
@Component({
  selector: 'app-login-page',
  standalone: true,
  imports: [
    MatButton, MatCardModule, MatFormFieldModule, MatIconButton, MatIconModule, MatInputModule, MatProgressSpinner,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="py-sign-in">
      <mat-card class="py-sign-in__card" appearance="outlined">
        <mat-card-content>
          <h1 class="py-sign-in__title">
            <span aria-hidden="true">◆</span>
            {{ m.t('shell.productName') }}
          </h1>
          <section class="py-sign-in__banner">
            <mat-icon aria-hidden="true">info</mat-icon>
            <div>
              <p class="py-sign-in__banner-heading">{{ m.t('auth.demoBanner.heading') }}</p>
              <p>{{ m.t('auth.demoBanner.fictional') }}</p>
              <p>{{ m.t('auth.demoBanner.noRealData') }}</p>
            </div>
          </section>
          @if (notice) {
            <p class="py-sign-in__notice" role="status">{{ m.t(notice) }}</p>
          }
          <form class="py-sign-in__form" novalidate (submit)="submit($event)">
            <mat-form-field appearance="outline">
              <mat-label>{{ m.t('auth.username') }}</mat-label>
              <input
                matInput
                name="username"
                autocomplete="username"
                [value]="username()"
                (input)="username.set(valueOf($event))"
              />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>{{ m.t('auth.password') }}</mat-label>
              <input
                matInput
                name="password"
                autocomplete="current-password"
                [type]="showPassword() ? 'text' : 'password'"
                [value]="password()"
                (input)="password.set(valueOf($event))"
              />
              <button
                mat-icon-button
                matSuffix
                type="button"
                class="py-sign-in__show-password"
                [attr.aria-label]="m.t('auth.showPassword')"
                [attr.aria-pressed]="showPassword()"
                (click)="showPassword.set(!showPassword())"
              >
                <mat-icon aria-hidden="true">{{ showPassword() ? 'visibility_off' : 'visibility' }}</mat-icon>
              </button>
            </mat-form-field>
            @if (failure(); as failure) {
              <div #alert class="py-sign-in__alert" role="alert" tabindex="-1">
                <mat-icon aria-hidden="true">error</mat-icon>
                <span class="py-sign-in__alert-text">{{ failure }}</span>
              </div>
            }
            <button mat-flat-button type="submit" class="py-sign-in__submit" [attr.aria-busy]="busy()">
              @if (busy()) {
                <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
                {{ m.t('auth.signingIn') }}
              } @else {
                {{ m.t('auth.signIn') }}
              }
            </button>
          </form>
          <p class="py-sign-in__accounts">{{ m.t('auth.demoAccounts') }}</p>
        </mat-card-content>
      </mat-card>
    </main>
  `,
  styles: `
    .py-sign-in {
      display: flex;
      justify-content: center;
      padding: 48px 16px;
    }

    .py-sign-in__card {
      width: 100%;
      max-width: 34rem;
    }

    .py-sign-in__title {
      font: var(--mat-sys-title-large);
      margin: 0 0 16px;
    }

    .py-sign-in__banner,
    .py-sign-in__alert {
      display: flex;
      gap: 8px;
      align-items: flex-start;
      padding: 12px;
      border-radius: 8px;
      margin-bottom: 16px;
    }

    .py-sign-in__banner {
      background: var(--mat-sys-secondary-container);
      color: var(--mat-sys-on-secondary-container);
    }

    .py-sign-in__banner p {
      margin: 0;
    }

    .py-sign-in__banner-heading {
      font: var(--mat-sys-label-large);
    }

    .py-sign-in__alert {
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }

    .py-sign-in__form {
      display: flex;
      flex-direction: column;
    }

    .py-sign-in__submit {
      align-self: flex-end;
    }

    .py-sign-in__accounts {
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }
  `,
})
export class LoginPageComponent {
  protected readonly m = inject(MessageService);
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly injector = inject(Injector);

  protected readonly notice: NoticeKey | null = noticeFrom(
    this.router.currentNavigation()?.extras.state ?? inject(Location).getState());

  protected readonly username = signal('');
  protected readonly password = signal('');
  protected readonly showPassword = signal(false);
  protected readonly busy = signal(false);
  /** The last failure: the server's `detail` verbatim (NFR-03), or `auth.signInUnreachable`. */
  protected readonly failure = signal<string | null>(null);

  private readonly alert = viewChild<ElementRef<HTMLElement>>('alert');

  protected valueOf(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected submit(event: Event): void {
    event.preventDefault();
    if (this.busy()) return; // a second press while signing in is ignored
    this.busy.set(true);
    this.failure.set(null);
    const body: SignInRequest = { username: this.username(), password: this.password() };
    const context = new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true);
    this.http.post<Session>(apiPaths.signIn, body, { context }).subscribe({
      next: (session) => {
        this.password.set('');
        this.session.signIn(session);
        const returnUrl = safeReturnUrl(this.route.snapshot.queryParamMap.get(RETURN_URL_PARAM));
        void this.router.navigateByUrl(returnUrl ?? startPageFor(session.user.role));
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.password.set('');
        const refusal = refusalOf(error);
        this.failure.set(refusal === null ? this.m.t('auth.signInUnreachable') : refusal.detail);
        afterNextRender(() => this.alert()?.nativeElement.focus(), { injector: this.injector });
      },
    });
  }
}
