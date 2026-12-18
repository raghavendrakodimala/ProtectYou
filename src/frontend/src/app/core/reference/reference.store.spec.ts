import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../api/api-paths';
import { ReferenceData, Session } from '../models/api.models';
import { SessionStore } from '../session/session.store';
import { ReferenceStore } from './reference.store';

const SESSION: Session = {
  accessToken: 'secret-token',
  expiresAt: '2999-01-01T00:00:00Z',
  user: { id: '33333333-3333-3333-3333-333333333333', username: 'adjuster.a', displayName: 'Adjuster A', role: 'Adjuster' },
};

/** E03 fixture typed by `api.models.ts` (values are illustrations, read only through the store). */
const REFERENCE: ReferenceData = {
  businessToday: '2026-12-15',
  currencies: [{ code: 'GBP', minorUnits: 2 }, { code: 'INR', minorUnits: 2 }, { code: 'JPY', minorUnits: 0 }, { code: 'KWD', minorUnits: 3 }],
  markets: [{ code: 'UK', currency: 'GBP', complaintsBody: 'Financial Ombudsman Service' },
    { code: 'IN', currency: 'INR', complaintsBody: 'Insurance Ombudsman' }],
  declineReasons: [
    { code: 'NOT_COVERED', label: 'Loss not covered by the policy', excludedMarkets: [], requiresCoverageAlert: true },
    { code: 'LATE_NOTIFICATION', label: 'Late notification', excludedMarkets: ['IN'], requiresCoverageAlert: false },
  ],
  documentTypes: [{ code: 'ESTIMATE', label: 'Repair estimate' }, { code: 'PHOTO', label: 'Photograph' }],
  adjusters: [{ id: '33333333-3333-3333-3333-333333333333', displayName: 'Adjuster A' }],
  reason: { min: 10, max: 500 },
  noteText: { min: 1, max: 4000 },
  messageText: { min: 1, max: 2000 },
  maxDocumentBytes: 10485760,
  maxDocumentsPerMessage: 5,
  allowedContentTypes: ['application/pdf', 'image/jpeg', 'image/png'],
};

describe('ReferenceStore', () => {
  let controller: HttpTestingController;
  let session: SessionStore;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    controller = TestBed.inject(HttpTestingController);
    session = TestBed.inject(SessionStore);
  });

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  /** Signs in, lets the resource request E03 and answers it with the fixture. */
  const loaded = async (): Promise<ReferenceStore> => {
    session.signIn(SESSION);
    const store = TestBed.inject(ReferenceStore);
    TestBed.tick();
    const req = controller.expectOne(apiPaths.reference);
    expect(req.request.method).toBe('GET');
    req.flush(REFERENCE);
    await TestBed.inject(ApplicationRef).whenStable();
    return store;
  };

  it('does not request E03 before sign-in, and exposes nothing yet', () => {
    const store = TestBed.inject(ReferenceStore);
    TestBed.tick();
    controller.expectNone(apiPaths.reference);
    expect(store.isLoaded()).toBe(false);
    expect(store.businessToday()).toBeUndefined();
    expect(store.reasonRule()).toBeUndefined();
    expect(store.maxDocumentBytes()).toBeUndefined();
    expect(store.minorUnits('GBP')).toBeUndefined();
    expect(store.documentTypes()).toEqual([]);
    expect(store.adjusters()).toEqual([]);
  });

  it('loads E03 after sign-in and derives every value from it (HLD-9.12: nothing hard-coded)', async () => {
    const store = await loaded();
    expect(store.isLoaded()).toBe(true);
    expect(store.businessToday()).toBe('2026-12-15');
    expect(store.currencies()).toEqual(REFERENCE.currencies);
    expect(store.markets()).toEqual(REFERENCE.markets);
    expect(store.declineReasons()).toEqual(REFERENCE.declineReasons);
    expect(store.documentTypes()).toEqual(REFERENCE.documentTypes);
    expect(store.adjusters()).toEqual(REFERENCE.adjusters);
    expect(store.reasonRule()).toEqual({ min: 10, max: 500 });
    expect(store.noteTextRule()).toEqual({ min: 1, max: 4000 });
    expect(store.messageTextRule()).toEqual({ min: 1, max: 2000 });
    expect(store.maxDocumentBytes()).toBe(10485760);
    expect(store.maxDocumentsPerMessage()).toBe(5);
    expect(store.allowedContentTypes()).toEqual(['application/pdf', 'image/jpeg', 'image/png']);
  });

  it('gives the minor units of each currency from E03, and undefined for an unknown one', async () => {
    const store = await loaded();
    expect(store.minorUnits('GBP')).toBe(2);
    expect(store.minorUnits('JPY')).toBe(0);
    expect(store.minorUnits('KWD')).toBe(3);
    expect(store.minorUnits('XXX')).toBeUndefined();
  });

  it('gives the complaints body of a market from E03, as sent (code audit T9.15 item 3)', async () => {
    const store = await loaded();
    expect(store.complaintsBody('UK')).toBe('Financial Ombudsman Service');
    expect(store.complaintsBody('IN')).toBe('Insurance Ombudsman');
    expect(store.complaintsBody('XX')).toBeUndefined();
  });

  it('gives no complaints body before E03 has loaded', () => {
    const store = TestBed.inject(ReferenceStore);
    TestBed.tick();
    expect(store.complaintsBody('UK')).toBeUndefined();
  });

  it('returns the E03 label of a document type and of a decline reason', async () => {
    const store = await loaded();
    const error = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    expect(store.documentTypeLabel('ESTIMATE')).toBe('Repair estimate');
    expect(store.declineReasonLabel('LATE_NOTIFICATION')).toBe('Late notification');
    expect(error).not.toHaveBeenCalled();
  });

  it('returns an unknown document type code itself and logs a dev-mode error', async () => {
    const store = await loaded();
    const error = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    expect(store.documentTypeLabel('RETIRED_TYPE')).toBe('RETIRED_TYPE');
    expect(error).toHaveBeenCalledTimes(1);
    expect(String(error.mock.calls[0][0])).toContain('RETIRED_TYPE');
  });

  it('returns an unknown decline reason code itself and logs a dev-mode error', async () => {
    const store = await loaded();
    const error = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    expect(store.declineReasonLabel('REMOVED_REASON')).toBe('REMOVED_REASON');
    expect(error).toHaveBeenCalledTimes(1);
    expect(String(error.mock.calls[0][0])).toContain('REMOVED_REASON');
  });

  it('returns the code without an error while E03 has not loaded yet', () => {
    const store = TestBed.inject(ReferenceStore);
    const error = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    expect(store.documentTypeLabel('ESTIMATE')).toBe('ESTIMATE');
    expect(store.declineReasonLabel('NOT_COVERED')).toBe('NOT_COVERED');
    expect(error).not.toHaveBeenCalled();
  });

  it('drops the data on sign-out and requests E03 again on the next sign-in', async () => {
    const store = await loaded();
    session.clear();
    TestBed.tick();
    expect(store.isLoaded()).toBe(false);
    expect(store.minorUnits('GBP')).toBeUndefined();

    session.signIn(SESSION);
    TestBed.tick();
    controller.expectOne(apiPaths.reference).flush(REFERENCE);
    await TestBed.inject(ApplicationRef).whenStable();
    expect(store.minorUnits('GBP')).toBe(2);
  });
});

describe('screen text of configured codes', () => {
  it('has no configured-code labels in en.json (labels come from E03, LD-27)', async () => {
    const en = (await import('../i18n/messages/en.json')).default as unknown;
    expect(JSON.stringify(en)).not.toMatch(/"(documentTypes?|declineReasons?)"\s*:\s*\{/);
  });
});
