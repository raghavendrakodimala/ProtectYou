import { DEFAULT_LOCALE, EN_CATALOGUE, SUPPORTED_LOCALES } from './message-key';

describe('message-key', () => {
  it('ships English only, and English is the default', () => {
    expect(SUPPORTED_LOCALES).toEqual(['en']);
    expect(DEFAULT_LOCALE).toBe('en');
  });

  it('imports the English catalogue as a plain object', () => {
    expect(typeof EN_CATALOGUE).toBe('object');
    expect(Array.isArray(EN_CATALOGUE)).toBe(false);
  });
});
