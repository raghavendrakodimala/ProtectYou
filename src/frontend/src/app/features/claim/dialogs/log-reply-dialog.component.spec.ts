import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostTypeFigures, Money, Repairer } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult } from './claim-command-dialog';
import { LogReplyDialogComponent } from './log-reply-dialog.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.messagesInbound(CLAIM);
const TEXT = 'Parts arrive Friday';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

function claimSummary(): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Theft', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('500.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 1, documents: 2, messages: 3, fileNotes: 4, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['SendRepairerMessage', 'LogRepairerReply'], releaseOnClose: [], payments: [], lastChange: null,
  };
}

const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  allowedContentTypes: () => ['application/pdf', 'image/jpeg', 'image/png'],
  maxDocumentBytes: () => 10485760,
  maxDocumentsPerMessage: () => 3,
  documentTypes: () => [{ code: 'RepairEstimate', label: 'Repair Estimate' }],
  documentTypeLabel: (code: string) => code,
};

const REPAIRERS: Repairer[] = [{ id: 'r-1', name: 'Northside Motors', type: 'MotorRepairer', market: 'UK' }];

describe('LogReplyDialogComponent (D-16)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<LogReplyDialogComponent, ClaimDialogResult>;
  let snack: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
        ClaimStore,
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ClaimStore);
    snack = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
  });

  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((resolve) => setTimeout(resolve));
      TestBed.tick();
    }
  };
  const open = async () => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    await settle();
    ref = LogReplyDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    (controller.expectOne((r) => r.url === apiPaths.repairers) as TestRequest).flush(REPAIRERS);
    await settle();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
    });
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-log-reply-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  it('has its own title, labels, ids and primary button; the privacy reminder is shown (ui-spec D-16)', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Log repairer reply UK-MOT-000123');
    expect([...pane().querySelectorAll('mat-label')].map((l) => text(l))).toEqual(['Repairer', 'Reply']);
    expect(text(pane().querySelector('.py-repairer-message__privacy'))).toBe(
      "Don't include claimant information the repair doesn't need.");
    expect(document.getElementById(ref.id)!.getAttribute('aria-labelledby')).toBe('py-log-reply-title');
    expect(text(pane().querySelector('.py-append-dialog__confirm'))).toBe('Log reply');
    (pane().querySelector('.py-append-dialog__confirm') as HTMLButtonElement).click();
    await settle();
    expect(text(pane().querySelector('.py-error-summary a'))).toBe('Choose the repairer who replied.');
    controller.expectNone(URL);
  });

  it('the claim-number confirmation is counted text: one file reads singular, two files plural (ui-spec §9.8)', async () => {
    await open();
    const choose = async (...files: File[]) => {
      const input = pane().querySelector('input[type="file"]') as HTMLInputElement;
      Object.defineProperty(input, 'files', { value: files, configurable: true });
      input.dispatchEvent(new Event('change'));
      await settle();
    };
    const png = (name: string) => new File([new Uint8Array(10)], name, { type: 'image/png' });
    await choose(png('a.png'));
    expect(text(pane().querySelector('mat-checkbox'))).toBe('I confirm this document belongs to claim UK-MOT-000123');
    await choose(png('a.png'), png('b.png'));
    expect(text(pane().querySelector('mat-checkbox'))).toBe('I confirm these documents belong to claim UK-MOT-000123');
  });

  it('sends E39 (same multipart order as E38) with a key and no If-Match; the reply flag comes from the response', async () => {
    await open();
    (pane().querySelector('.mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    (document.querySelector('mat-option') as HTMLElement).click();
    await settle();
    const area = pane().querySelector('textarea') as HTMLTextAreaElement;
    area.value = TEXT;
    area.dispatchEvent(new Event('input'));
    await settle();
    (pane().querySelector('.py-append-dialog__confirm') as HTMLButtonElement).click();
    const req = controller.expectOne(URL);
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect([...(req.request.body as FormData).entries()]).toEqual([['repairerId', 'r-1'], ['text', TEXT]]);
    req.flush({
      item: { id: 'm-1', direction: 'Inbound', text: TEXT, recordedBy: { id: 'a-2', displayName: 'Adjuster B' }, occurredAt: '2026-12-15T10:00:00Z', attachments: [] },
      flags: ['ReplyOwed'],
    }, { status: 201, statusText: 'Created' });
    await settle();
    expect(store.flags()).toEqual(['ReplyOwed']);
    expect(store.sectionCounts()?.messages).toBe(4);
    expect(store.baseVersion()).toBe(7);
    expect(snack).toHaveBeenCalledWith('Reply logged.', undefined, { duration: 5000, politeness: 'polite' });
  });
});
