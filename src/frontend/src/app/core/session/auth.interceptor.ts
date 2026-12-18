import { DOCUMENT, inject } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';
import { MessageService } from '../i18n/message.service';
import { isSameOriginApi } from './same-origin-api';
import { SessionStore } from './session.store';

/**
 * Adds `Authorization: Bearer …` (when this tab has a session) and `Accept-Language: <locale>` to
 * same-origin `/api` requests only (design: Security "Per-tab session"; Angular "Screen text"
 * "Language on the wire and in the page"; HLD-6.14). Any other URL leaves unchanged.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isSameOriginApi(req.url, inject(DOCUMENT))) return next(req);
  const headers: Record<string, string> = { 'Accept-Language': inject(MessageService).locale() };
  const session = inject(SessionStore).session();
  if (session !== null) headers['Authorization'] = `Bearer ${session.accessToken}`; // text-ok: HTTP auth scheme, not display text
  return next(req.clone({ setHeaders: headers }));
};
