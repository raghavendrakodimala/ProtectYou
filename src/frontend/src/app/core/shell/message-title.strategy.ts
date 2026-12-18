import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { ActivatedRouteSnapshot, RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { MessageKey } from '../i18n/message-key';
import { MessageParams, MessageService } from '../i18n/message.service';

/**
 * The `title` of a route: a `MessageKey`, never display text (design: Angular "Screen text"
 * "Page title"). Typed, so an unknown key fails `ng build`.
 */
export function pageTitle(key: MessageKey): string {
  return key;
}

/** Route parameters along the primary route path, the deepest value winning. */
function routeParams(snapshot: RouterStateSnapshot): Record<string, string> {
  const params: Record<string, string> = {};
  let route: ActivatedRouteSnapshot | null = snapshot.root;
  while (route) {
    Object.assign(params, route.params);
    route = route.firstChild;
  }
  return params;
}

/**
 * Page title per route (design: Angular "Screen text" "Page title", decided by lead-engineer,
 * 2026-12-16; ui-spec §3.1, §9.1). The route's `title` holds a `MessageKey`; its text is the page
 * name, filled with the route parameters its template names (the claim page passes its claim
 * number). The document title is "{Page} · ProtectYou Claims Workbench" (`shell.titleFormat`) and
 * never names the person: a name in `document.title` would spread into browser history and shared
 * screens (code audit T9.06, judgement call (b)).
 */
@Injectable({ providedIn: 'root' })
export class MessageTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly m = inject(MessageService);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const product = this.m.t('shell.productName');
    const key = this.buildTitle(snapshot) as MessageKey | undefined;
    if (!key) {
      this.title.setTitle(product);
      return;
    }
    const page = this.m.t(key, this.paramsFor(key, routeParams(snapshot)));
    this.title.setTitle(this.m.t('shell.titleFormat', { Page: page }));
  }

  /** Only the route parameters the title's template names (`t()` refuses extra parameters). */
  private paramsFor(key: MessageKey, params: Record<string, string>): MessageParams {
    const template = this.m.catalogue().get(key) ?? '';
    return Object.fromEntries(Object.entries(params).filter(([name]) =>
      template.includes(`{${name}}`) || template.includes(`{${name}:`)));
  }
}
