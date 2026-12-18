import { DOCUMENT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ClaimStatus, NeedsAttentionFlag } from '../models/api.models';
import { EN_CATALOGUE, EnumFamily, MessageKey, SupportedLocale } from './message-key';
import { CatalogueTree, MessageService, PluralKey } from './message.service';

/** Test catalogue: spec-only templates, set into the service in place of the shipped English. */
const TEST_CATALOGUE: CatalogueTree = {
  test: {
    greet: 'Hello {name}, you have {count} open claims.',
    pair: '{first} and {second}',
    braces: 'Literal {{braces}} around {value}',
    plain: 'No placeholders here.',
    claims: { one: '{count} claim', other: '{count} claims' },
    days: { one: '{days} day', other: '{days} days' },
    onlyOther: { other: '{count} items' },
  },
};

/** A language with more plural categories than English (CLDR `pl`: one, few, many, other). */
const PL_CATALOGUE: CatalogueTree = {
  test: { claims: { one: '{count} szkoda', few: '{count} szkody', many: '{count} szkód', other: '{count} szkody*' } },
};

const plural = (k: string) => k as PluralKey;

const key = (k: string) => k as MessageKey;

describe('MessageService', () => {
  let service: MessageService;

  const useCatalogues = (catalogues: Record<string, CatalogueTree>) =>
    service['catalogues'].set(catalogues as Partial<Record<SupportedLocale, CatalogueTree>>);

  beforeEach(() => {
    TestBed.configureTestingModule({});
    service = TestBed.inject(MessageService);
  });

  describe('t() fill', () => {
    beforeEach(() => useCatalogues({ en: TEST_CATALOGUE }));

    it('fills every placeholder, numbers with String(n) and no grouping', () => {
      expect(service.t(key('test.greet'), { name: 'Adjuster A', count: 12345 })).toBe(
        'Hello Adjuster A, you have 12345 open claims.',
      );
    });

    it('returns a template without placeholders unchanged', () => {
      expect(service.t(key('test.plain'))).toBe('No placeholders here.');
    });

    it('fills in a single pass: a value containing {x} is not scanned again', () => {
      expect(service.t(key('test.pair'), { first: '{second}', second: 'B' })).toBe('{second} and B');
    });

    it('writes doubled braces as literal braces', () => {
      expect(service.t(key('test.braces'), { value: 'v' })).toBe('Literal {braces} around v');
    });
  });

  describe('t() parameter check in dev mode', () => {
    beforeEach(() => useCatalogues({ en: TEST_CATALOGUE }));

    it('throws on a missing parameter', () => {
      expect(() => service.t(key('test.greet'), { name: 'Adjuster A' })).toThrowError(/missing \[count\]/);
    });

    it('throws when parameters are omitted for a template with placeholders', () => {
      expect(() => service.t(key('test.pair'))).toThrowError(/missing \[first, second\]/);
    });

    it('throws on an extra parameter', () => {
      expect(() => service.t(key('test.plain'), { surplus: 1 })).toThrowError(/extra \[surplus\]/);
    });
  });

  describe('plural() (design C2, ui-spec §9.8)', () => {
    beforeEach(() => useCatalogues({ en: TEST_CATALOGUE }));

    it('picks the "one" form for 1 and passes count as {count}', () => {
      expect(service.plural(plural('test.claims'), 1)).toBe('1 claim');
    });

    it('picks the "other" form for 0 and 2', () => {
      expect(service.plural(plural('test.claims'), 0)).toBe('0 claims');
      expect(service.plural(plural('test.claims'), 2)).toBe('2 claims');
    });

    it('fills other placeholders from args; an unused count is not an extra parameter', () => {
      expect(service.plural(plural('test.days'), 1, { days: 1 })).toBe('1 day');
      expect(service.plural(plural('test.days'), 2, { days: 2 })).toBe('2 days');
    });

    it('falls back to the "other" form when the category has no form', () => {
      expect(service.plural(plural('test.onlyOther'), 1)).toBe('1 items');
    });

    it('still checks args in dev mode: a missing or extra parameter throws', () => {
      expect(() => service.plural(plural('test.days'), 1)).toThrowError(/plural\(test\.days\): missing \[days\]/);
      expect(() => service.plural(plural('test.claims'), 1, { surplus: 1 })).toThrowError(/extra \[surplus\]/);
    });

    it('uses the plural rules of the active language (Intl.PluralRules)', () => {
      useCatalogues({ en: TEST_CATALOGUE, pl: PL_CATALOGUE });
      service['currentLocale'].set('pl' as SupportedLocale);
      expect(service.plural(plural('test.claims'), 1)).toBe('1 szkoda');
      expect(service.plural(plural('test.claims'), 3)).toBe('3 szkody');
      expect(service.plural(plural('test.claims'), 5)).toBe('5 szkód');
      expect(service.plural(plural('test.claims'), 1.5)).toBe('1.5 szkody*');
    });

    it('serves the shipped English families of ui-spec §9.8', () => {
      useCatalogues({ en: EN_CATALOGUE as unknown as CatalogueTree });
      expect(service.plural('claim.header.ageDays', 1, { days: 1 })).toBe('1 day');
      expect(service.plural('claim.sections.summary.reopenedTimes', 2)).toBe('2 times');
      expect(service.plural('caseload.unassigned.footer', 1)).toBe(
        '1 unassigned claim. Lodged claims carry no reserve, so no outstanding is shown.');
    });
  });

  describe('locale and <html lang>', () => {
    it('starts in English', () => {
      expect(service.locale()).toBe('en');
    });

    it('sets <html lang> from locale()', () => {
      const doc = TestBed.inject(DOCUMENT);
      doc.documentElement.lang = 'xx';
      TestBed.tick();
      expect(doc.documentElement.lang).toBe(service.locale());
      expect(doc.documentElement.lang).toBe('en');
    });

    it('setLocale switches the locale and keeps the catalogue', async () => {
      await service.setLocale('en');
      expect(service.locale()).toBe('en');
      expect(service.t('enum.claimStatus.Lodged')).toBe('Lodged');
    });

    it('falls back per key to English for a key the current language lacks', () => {
      useCatalogues({ en: TEST_CATALOGUE, xx: { test: { plain: 'Translated.' } } });
      service['currentLocale'].set('xx' as SupportedLocale);
      expect(service.t(key('test.plain'))).toBe('Translated.');
      expect(service.t(key('test.pair'), { first: 'A', second: 'B' })).toBe('A and B');
    });
  });

  describe('shipped English catalogue', () => {
    it('reads a key of en.json', () => {
      expect(service.t('enum.claimStatus.InAssessment')).toBe('In assessment');
    });

    it('enumLabel gives the display name of a wire value', () => {
      const status: ClaimStatus = 'AwaitingInformation';
      const flag: NeedsAttentionFlag = 'PickUpOverdue';
      expect(service.enumLabel('claimStatus', status)).toBe('Awaiting information');
      expect(service.enumLabel('flag', flag)).toBe('Pick-up overdue');
      expect(service.enumLabel('role', 'Manager')).toBe('Claims Manager');
      expect(service.enumLabel('letterStatus', 'SentSimulated')).toBe('Sent (simulated)');
    });

    it('every enum family value has non-empty text without placeholders', () => {
      const families = EN_CATALOGUE.enum;
      for (const family of Object.keys(families) as EnumFamily[]) {
        for (const value of Object.keys(families[family])) {
          const text = service.enumLabel(family, value as never);
          expect(text.length, `enum.${family}.${value}`).toBeGreaterThan(0);
          expect(text).not.toMatch(/[{}]/);
        }
      }
    });

    it('accepts only MessageKey in t() and only union members in enumLabel (type level)', () => {
      // @ts-expect-error an unknown key is not a MessageKey
      expect(() => service.t('no.such.key')).not.toThrow();
      // @ts-expect-error 'Bogus' is not a ClaimStatus
      expect(service.enumLabel('claimStatus', 'Bogus')).toBe('');
      // @ts-expect-error 'Lodged' is a ClaimStatus, not a NeedsAttentionFlag
      expect(service.enumLabel('flag', 'Lodged')).toBe('');
      // @ts-expect-error 'colour' is not an enum family
      expect(service.enumLabel('colour', 'Red')).toBe('');
    });
  });
});
