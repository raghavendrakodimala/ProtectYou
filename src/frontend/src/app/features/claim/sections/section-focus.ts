import { inject } from '@angular/core';
import { Router } from '@angular/router';

/**
 * History focus hint (AC-15.3; design.md "History focus hint (AC-15.3)", code audit T9.12; user decision
 * U-2026-12-17-A; ui-spec S-08b…S-08e "Focus from History", S-08h "Links", §9.2 "Focused row").
 *
 * A History link for a payment, reserve movement, message or document passes this hint in the router
 * navigation state (`NavigationExtras.state`, never in the URL). The target section reads it once and
 * focuses the exact row. It is a UI type, not an API model. It is never logged and never sent to the
 * server; it holds only an item id or a payment number.
 */
export type SectionFocusKind = 'Payment' | 'ReserveMovement' | 'Message' | 'Document';

export interface SectionFocusHint {
  readonly kind: SectionFocusKind;
  /** `LinkDto.entityRef` as sent: the payment number (decimal text) for Payment, otherwise the entity id. */
  readonly ref: string;
}

/** The router navigation state the History links pass (`NavigationExtras.state`). */
export interface SectionNavigationState {
  readonly pyFocus: SectionFocusHint;
}

/**
 * Reads the hint once, for one kind; null if there is none, it is for another kind, or the navigation
 * restores history. Runs in an injection context (a section component's field initialiser).
 *
 * The hint is returned only for an imperative navigation without `replaceUrl`, so Back and Forward
 * (`popstate`) and a page reload (the initial navigation restores the state with `replaceUrl: true`)
 * never refocus a row. There is no fallback to `Location.getState()`.
 */
export function sectionFocusHint(kind: SectionFocusKind): SectionFocusHint | null {
  const navigation = inject(Router).currentNavigation();
  if (navigation === null || navigation.trigger !== 'imperative' || navigation.extras.replaceUrl === true) return null;
  const hint: unknown = navigation.extras.state?.['pyFocus'];
  if (typeof hint !== 'object' || hint === null) return null;
  const { kind: hintKind, ref } = hint as { readonly kind?: unknown; readonly ref?: unknown };
  if (hintKind !== kind || typeof ref !== 'string' || ref.length === 0) return null;
  return { kind, ref };
}

/**
 * Focuses the element with this id inside the host and scrolls it into view; returns false if it is not
 * there. The scroll is instant (`block: 'nearest'`, no smooth behaviour, ui-spec §8.8).
 */
export function focusSectionItem(host: HTMLElement, elementId: string): boolean {
  const target = host.querySelector<HTMLElement>(`[id="${CSS.escape(elementId)}"]`);
  if (!target) return false;
  target.focus({ preventScroll: true });
  target.scrollIntoView({ block: 'nearest' });
  return true;
}
