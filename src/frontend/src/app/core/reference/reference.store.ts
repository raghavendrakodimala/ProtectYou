import { httpResource } from '@angular/common/http';
import { Injectable, Signal, computed, inject, isDevMode } from '@angular/core';
import { apiPaths } from '../api/api-paths';
import { MessageService } from '../i18n/message.service';
import { Currency, DeclineReason, LengthRule, Market, Money, ReferenceData, UserRef } from '../models/api.models';
import { formatMoney as formatMoneyWith, formatSignedMoney as formatSignedMoneyWith } from '../format/money.pipe';
import { SessionStore } from '../session/session.store';

/** A configured code and its label from E03 (`ReferenceData.documentTypes` element). */
export type ReferenceDocumentType = ReferenceData['documentTypes'][number];

/**
 * Reference data of the tab (design: Angular "Signal state tree" `ReferenceStore` row and node;
 * "Screen text" "Configured-code labels outside dropdowns", R7.1-4; HLD-9.12; E03).
 *
 * E03 is loaded once a session exists, and again on a new sign-in or a language change (its
 * labels come in the request's language, `Accept-Language` from `authInterceptor`). Every limit,
 * rule and currency's minor units is read from it; none is hard-coded in the SPA. Until E03 has
 * loaded, every derived value is `undefined` (or an empty list).
 */
@Injectable({ providedIn: 'root' })
export class ReferenceStore {
  private readonly session = inject(SessionStore);
  private readonly m = inject(MessageService);

  /** E03 `GET /api/reference`, requested only while this tab is signed in. */
  readonly reference = httpResource<ReferenceData>(() => {
    if (!this.session.isAuthenticated()) return undefined;
    // Read so that a language change requests the labels again in the new language.
    this.m.locale();
    return { url: apiPaths.reference };
  });

  private readonly data: Signal<ReferenceData | undefined> = computed(() =>
    this.reference.hasValue() ? this.reference.value() : undefined);

  /** True once E03 has answered for this session. */
  readonly isLoaded = computed(() => this.data() !== undefined);

  readonly businessToday = computed<string | undefined>(() => this.data()?.businessToday);
  readonly currencies = computed<readonly Currency[]>(() => this.data()?.currencies ?? []);
  readonly markets = computed<readonly Market[]>(() => this.data()?.markets ?? []);
  /** The adjusters of E03 (the assignee options and names); empty until E03 has loaded (code audit T9.10). */
  readonly adjusters = computed<readonly UserRef[]>(() => this.data()?.adjusters ?? []);
  readonly declineReasons = computed<readonly DeclineReason[]>(() => this.data()?.declineReasons ?? []);
  readonly documentTypes = computed<readonly ReferenceDocumentType[]>(() => this.data()?.documentTypes ?? []);

  readonly reasonRule = computed<LengthRule | undefined>(() => this.data()?.reason);
  readonly noteTextRule = computed<LengthRule | undefined>(() => this.data()?.noteText);
  readonly messageTextRule = computed<LengthRule | undefined>(() => this.data()?.messageText);
  readonly maxDocumentBytes = computed<number | undefined>(() => this.data()?.maxDocumentBytes);
  readonly maxDocumentsPerMessage = computed<number | undefined>(() => this.data()?.maxDocumentsPerMessage);
  readonly allowedContentTypes = computed<readonly string[]>(() => this.data()?.allowedContentTypes ?? []);

  private readonly minorUnitsByCurrency = computed(
    () => new Map(this.currencies().map((c) => [c.code, c.minorUnits] as const)));
  private readonly declineReasonLabels = computed(
    () => new Map(this.declineReasons().map((r) => [r.code, r.label] as const)));
  private readonly complaintsBodies = computed(
    () => new Map(this.markets().map((m) => [m.code, m.complaintsBody] as const)));
  private readonly documentTypeLabels = computed(
    () => new Map(this.documentTypes().map((t) => [t.code, t.label] as const)));

  /** Minor units of a currency from E03 (read by `MoneyComponent`, E-T9.03); `undefined` if not known. */
  minorUnits(currency: string): number | undefined {
    return this.minorUnitsByCurrency().get(currency);
  }

  /** `money` with its currency's minor units from E03; `undefined` until E03 has loaded (callers keep their own fallback). */
  formatMoney(money: Money): string | undefined {
    const minorUnits = this.minorUnits(money.currency);
    return minorUnits === undefined ? undefined : formatMoneyWith(money, minorUnits);
  }

  /** As `formatMoney`, with the sign of a change (`+GBP 500.00`, `−GBP 500.00`). */
  formatSignedMoney(money: Money): string | undefined {
    const minorUnits = this.minorUnits(money.currency);
    return minorUnits === undefined ? undefined : formatSignedMoneyWith(money, minorUnits);
  }

  /** The E03 label of a decline reason code; an unknown code returns the code itself (R7.1-4). */
  declineReasonLabel(code: string): string {
    return this.label(this.declineReasonLabels(), code, 'declineReasons');
  }

  /**
   * The complaints body of a market (`MarketDto.ComplaintsBody`, E03, in the request language; LD-27),
   * shown as sent; `undefined` until E03 has loaded or for a market E03 does not list (code audit T9.15
   * item 3).
   */
  complaintsBody(market: string): string | undefined {
    return this.complaintsBodies().get(market);
  }

  /** The E03 label of a document type code; an unknown code returns the code itself (R7.1-4). */
  documentTypeLabel(code: string): string {
    return this.label(this.documentTypeLabels(), code, 'documentTypes');
  }

  private label(labels: ReadonlyMap<string, string>, code: string, list: string): string {
    const label = labels.get(code);
    if (label !== undefined) return label;
    // Before E03 has loaded nothing is known yet; afterwards a missing code is a configuration gap.
    if (this.isLoaded() && isDevMode()) {
      console.error(`ReferenceStore: code ${code} is not in ReferenceData.${list}`); // text-ok: developer error, dev mode only, never shown to users
    }
    return code;
  }
}
