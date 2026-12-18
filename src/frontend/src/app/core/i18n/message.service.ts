import { DOCUMENT, Injectable, computed, effect, inject, isDevMode, signal } from '@angular/core';
import {
  DEFAULT_LOCALE,
  EN_CATALOGUE,
  EnumFamily,
  EnumValue,
  MessageKey,
  SupportedLocale,
} from './message-key';

/** A message catalogue as loaded: nested objects whose leaves are plain-text templates. */
export interface CatalogueTree {
  readonly [key: string]: string | CatalogueTree;
}

/** Values filled into `{name}` placeholders; already formatted, numbers written with `String(n)`. */
export type MessageParams = Readonly<Record<string, string | number>>;

/**
 * The base key of a plural family (design C2, ui-spec §9.8): a catalogue object whose members are
 * CLDR plural categories, `other` always among them. `plural()` takes the base key, never a form.
 */
export type PluralKey = MessageKey extends infer K ? (K extends `${infer Base}.other` ? Base : never) : never;

/**
 * How each supported language's catalogue is obtained. English is imported statically (no
 * request, no flash of keys); a later language adds its entry here, loaded on demand with
 * `import('./messages/<lang>.json')`, when it widens `SupportedLocale` in `message-key.ts`.
 */
const CATALOGUE_LOADERS: { readonly [L in SupportedLocale]: () => Promise<CatalogueTree> } = {
  en: () => Promise.resolve(EN_CATALOGUE),
};

/** `{name}` or `{name:spec}` placeholders; `{{` and `}}` stand for literal braces. */
const PLACEHOLDER = /\{\{|\}\}|\{([A-Za-z][A-Za-z0-9]*)(?::(?:time|date|dateTime))?\}/g;

function flatten(tree: CatalogueTree, prefix: string, into: Map<string, string>): Map<string, string> {
  for (const [name, value] of Object.entries(tree)) {
    const key = prefix ? `${prefix}.${name}` : name;
    if (typeof value === 'string') into.set(key, value);
    else flatten(value, key, into);
  }
  return into;
}

/**
 * Screen text (LD-31; design: Angular "Signal state tree" `MessageService` row and "Screen text";
 * HLD-6.15). Every user-displayed string of the SPA comes from the catalogue through `t()`.
 */
@Injectable({ providedIn: 'root' })
export class MessageService {
  private readonly document = inject(DOCUMENT);

  private readonly currentLocale = signal<SupportedLocale>(DEFAULT_LOCALE);

  /** The language of the page; also sent as `Accept-Language` on `/api` requests. */
  readonly locale = this.currentLocale.asReadonly();

  /** Catalogues by language: English always, later languages once loaded by `setLocale`. */
  private readonly catalogues = signal<Partial<Record<SupportedLocale, CatalogueTree>>>({ en: EN_CATALOGUE });

  /** The flattened catalogue of `locale()`, falling back per key to English. */
  readonly catalogue = computed(() => {
    const all = this.catalogues();
    const merged = flatten(all[DEFAULT_LOCALE] ?? {}, '', new Map<string, string>());
    const current = all[this.currentLocale()];
    if (current && current !== all[DEFAULT_LOCALE]) flatten(current, '', merged);
    return merged as ReadonlyMap<string, string>;
  });

  constructor() {
    effect(() => {
      this.document.documentElement.lang = this.currentLocale();
    });
  }

  /**
   * The text of `key` with its `{name}` placeholders filled in one pass: a filled value is never
   * scanned again. In dev mode a missing or extra parameter throws.
   */
  t(key: MessageKey, params?: MessageParams): string {
    return this.fill(key, this.catalogue().get(key) ?? '', params ?? {}, false);
  }

  /**
   * Counted text (design C2, ui-spec §9.8): the form `<key>.<category>` chosen by the active
   * language's plural rules (`Intl.PluralRules`), falling back to `<key>.other`. `count` is passed
   * as the `{count}` parameter; a form that shows the number under another name (`{days}`) gets it
   * through `args`, and an unused `count` is not an extra parameter.
   */
  plural(key: PluralKey, count: number, args?: MessageParams): string {
    const catalogue = this.catalogue();
    const category = new Intl.PluralRules(this.currentLocale()).select(count);
    const template = catalogue.get(`${key}.${category}`) ?? catalogue.get(`${key}.other`) ?? '';
    return this.fill(key, template, { count, ...args }, true);
  }

  private fill(key: string, template: string, values: MessageParams, countOptional: boolean): string {
    const used = new Set<string>();
    const missing: string[] = [];
    const text = template.replace(PLACEHOLDER, (match: string, name: string | undefined) => {
      if (name === undefined) return match[0];
      used.add(name);
      if (!Object.hasOwn(values, name)) {
        missing.push(name);
        return '';
      }
      return String(values[name]);
    });
    if (isDevMode()) {
      const extra = Object.keys(values).filter((name) => !used.has(name) && !(countOptional && name === 'count'));
      if (missing.length || extra.length) {
        throw new Error(`MessageService.${countOptional ? 'plural' : 't'}(${key}): missing [${missing.join(', ')}], extra [${extra.join(', ')}]`); // text-ok: developer error, dev mode only, never shown to users
      }
    }
    return text;
  }

  /** The display name of an enum wire value; only a member of the family's union is accepted. */
  enumLabel<F extends EnumFamily>(family: F, value: EnumValue<F>): string {
    return this.t(`enum.${family}.${value}` as MessageKey);
  }

  /** Loads the language's catalogue if needed, then switches the page to it. */
  async setLocale(locale: SupportedLocale): Promise<void> {
    if (!this.catalogues()[locale]) {
      const loaded = await CATALOGUE_LOADERS[locale]();
      this.catalogues.update((all) => ({ ...all, [locale]: loaded }));
    }
    this.currentLocale.set(locale);
  }
}
