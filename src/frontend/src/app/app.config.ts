import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { MAT_DIALOG_DEFAULT_OPTIONS, MatDialogConfig } from '@angular/material/dialog';
import { MAT_ICON_DEFAULT_OPTIONS, MatIconDefaultOptions } from '@angular/material/icon';
import { TitleStrategy, provideRouter, withComponentInputBinding } from '@angular/router';
import { routes } from './app.routes';
import { MessageTitleStrategy } from './core/shell/message-title.strategy';
import { authInterceptor } from './core/session/auth.interceptor';
import { problemInterceptor } from './core/session/problem.interceptor';

/** MatIcon uses the vendored Material Symbols Outlined ligature font (design: Angular "Fonts and icons"). */
const iconDefaults: MatIconDefaultOptions = { fontSet: 'material-symbols-outlined' };

/**
 * M-01 dialog open / close (ui-spec §8.8, §9.2; T9.19): focus moves into the dialog at once, never after
 * the animation (`delayFocusTrap: false`), and Angular Material's own transition runs 200 ms in and 150 ms
 * out (the `dialog-enter` / `dialog-exit` tokens of `theme/_motion.scss`; easing and scale are set there).
 * Every other option keeps Material's default. Under reduced motion Material turns its dialog animation off.
 */
const dialogDefaults: MatDialogConfig = {
  ...new MatDialogConfig(),
  delayFocusTrap: false,
  enterAnimationDuration: 200,
  exitAnimationDuration: 150,
};

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Route and query parameters bind to component inputs (the ClaimStore row; the T9.09 and T9.10 list
    // filters and page, A-T9.11 G3; code audit T9.09 and T9.11, B1).
    provideRouter(routes, withComponentInputBinding()),
    // Page title per route from its MessageKey (design: Angular "Screen text" "Page title"; ui-spec §9.1).
    { provide: TitleStrategy, useExisting: MessageTitleStrategy },
    // The two interceptors of HLD-6.14 (design: Angular "Refusal handling", Security "Per-tab session").
    provideHttpClient(withInterceptors([authInterceptor, problemInterceptor])),
    { provide: MAT_ICON_DEFAULT_OPTIONS, useValue: iconDefaults },
    { provide: MAT_DIALOG_DEFAULT_OPTIONS, useValue: dialogDefaults }
  ]
};
