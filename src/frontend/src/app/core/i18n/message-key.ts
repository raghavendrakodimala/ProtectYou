import type {
  AuditEventType, ClaimAction, ClaimStatus, ClosureOutcome, CostType, ExpenseLabel, LetterChannel, LetterStatus,
  LetterTemplateKey, Line, MessageDirection, NeedsAttentionFlag, PayeeType, PaymentAction, PaymentStatus,
  RecipientType, RepairerType, ReserveMovementKind, RiskObjectKind, Role, VendorType,
} from '../models/api.models';
import en from './messages/en.json';

/**
 * Screen-text keys (LD-31, design: Angular "Screen text", HLD-6.15).
 *
 * The English catalogue is imported statically, so its leaf paths are the only
 * valid keys: `MessageKey` is the union of every dotted path that ends in a
 * string value, and an unknown key fails `ng build`. Each UI task adds the keys
 * it uses to `messages/en.json`.
 */
export type MessageCatalogue = typeof en;

/** Dotted paths of every string leaf in a nested catalogue object. */
type LeafPaths<T> = {
  [K in keyof T & string]: T[K] extends string
    ? K
    : T[K] extends Record<string, unknown>
      ? `${K}.${LeafPaths<T[K]>}`
      : never;
}[keyof T & string];

export type MessageKey = LeafPaths<MessageCatalogue>;

/**
 * Enum families (design: Angular "Screen text", `enum.<family>.<Value>`; E-T9.01). Each family is
 * tied to its named union in `api.models.ts`; the union name is the PascalCase of the family, the
 * only exception being `flag` → `NeedsAttentionFlag`. `check-message-keys.mjs` compares the same
 * pairs in `en.json`, and the type checks below fail `ng build` when a family or a value differs.
 */
export interface EnumUnions {
  claimStatus: ClaimStatus;
  closureOutcome: ClosureOutcome;
  costType: CostType;
  paymentStatus: PaymentStatus;
  payeeType: PayeeType;
  flag: NeedsAttentionFlag;
  claimAction: ClaimAction;
  paymentAction: PaymentAction;
  auditEventType: AuditEventType;
  expenseLabel: ExpenseLabel;
  vendorType: VendorType;
  repairerType: RepairerType;
  riskObjectKind: RiskObjectKind;
  line: Line;
  role: Role;
  recipientType: RecipientType;
  messageDirection: MessageDirection;
  reserveMovementKind: ReserveMovementKind;
  letterTemplateKey: LetterTemplateKey;
  letterChannel: LetterChannel;
  letterStatus: LetterStatus;
}

export type EnumFamily = keyof EnumUnions;

/** The wire values of one family: exactly the members of its union. */
export type EnumValue<F extends EnumFamily> = EnumUnions[F];

/** The catalogue key of one enum value, `enum.<family>.<Value>`. */
export type EnumKey<F extends EnumFamily> = F extends EnumFamily ? `enum.${F}.${EnumValue<F>}` : never;

type Same<A, B> = [A] extends [B] ? ([B] extends [A] ? true : false) : false;
type CatalogueEnums = MessageCatalogue['enum'];
type FamiliesMatch = Same<keyof CatalogueEnums, EnumFamily>;
type ValuesMatch = { [F in EnumFamily]: Same<keyof CatalogueEnums[F], EnumUnions[F]> }[EnumFamily];
type EnumKeysAreMessageKeys = Same<EnumKey<EnumFamily> & MessageKey, EnumKey<EnumFamily>>;

/**
 * Build-time proof that `en.json` has every family with exactly its union's members, so every
 * `EnumKey` is a `MessageKey`. A mismatch makes the type `never` and fails `ng build`.
 */
export const ENUM_CATALOGUE_MATCHES_UNIONS: [FamiliesMatch, ValuesMatch, EnumKeysAreMessageKeys] extends [true, true, true]
  ? true
  : never = true;

/**
 * Catalogue list: the languages the SPA ships, the first entry being the default.
 * A later language adds its sibling `messages/<lang>.json` and its code here.
 */
export const SUPPORTED_LOCALES = ['en'] as const;

export type SupportedLocale = (typeof SUPPORTED_LOCALES)[number];

export const DEFAULT_LOCALE: SupportedLocale = SUPPORTED_LOCALES[0];

/** The English catalogue, statically imported (no request, no flash of keys). */
export const EN_CATALOGUE: MessageCatalogue = en;
