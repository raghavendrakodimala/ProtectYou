import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostTypeFigures, Document, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { AttachDocumentDialogComponent, documentFormData } from './attach-document-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.documents(CLAIM);

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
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
    flags: ['ReplyOwed'], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['AttachDocument', 'AddFileNote'], releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

/** E03 stand-in: PDF/JPEG/PNG up to 10,485,760 bytes; two document types (label shown, code sent). */
const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  allowedContentTypes: () => ['application/pdf', 'image/jpeg', 'image/png'],
  maxDocumentBytes: () => 10485760,
  maxDocumentsPerMessage: () => 3,
  documentTypes: () => [{ code: 'RepairEstimate', label: 'Repair Estimate' }, { code: 'Photo', label: 'Photo' }],
  documentTypeLabel: (code: string) => code,
};

const DOCUMENT_ITEM: Document = {
  id: 'd-9', documentType: 'RepairEstimate', originalFileName: 'estimate-northside.pdf', sizeBytes: 2097152,
  contentType: 'application/pdf', uploadedBy: { id: 'a-1', displayName: 'Adjuster A' }, uploadedAt: '2026-12-15T10:00:00Z',
};

const problem = (status: number, code: string, detail: string) =>
  ({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-7' });
const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush(problem(status, code, detail), { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

const pdf = (name = 'estimate-northside.pdf', size = 2097152) =>
  new File([new Uint8Array(size)], name, { type: 'application/pdf' });

describe('documentFormData (E40 multipart order, SAR-3-05c, SEC-20)', () => {
  it('appends documentType, confirmedClaimNumber, then file', () => {
    const file = pdf();
    const entries = [...documentFormData('RepairEstimate', CLAIM, file).entries()];
    expect(entries.map(([k]) => k)).toEqual(['documentType', 'confirmedClaimNumber', 'file']);
    expect(entries[0][1]).toBe('RepairEstimate');
    expect(entries[1][1]).toBe(CLAIM);
    expect((entries[2][1] as File).name).toBe('estimate-northside.pdf');
  });

  it('always sends confirmedClaimNumber with the file, empty when nothing was confirmed', () => {
    const entries = [...documentFormData('Photo', '', pdf()).entries()];
    expect(entries.map(([k]) => k)).toEqual(['documentType', 'confirmedClaimNumber', 'file']);
    expect(entries[1][1]).toBe('');
  });
});

describe('AttachDocumentDialogComponent (D-14)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<AttachDocumentDialogComponent, ClaimDialogResult>;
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
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async () => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    await settle();
    ref = AttachDocumentDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-attach-document-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const confirm = () => pane().querySelector('.py-append-dialog__confirm') as HTMLButtonElement;
  const choose = async (...files: File[]) => {
    const input = pane().querySelector('input[type="file"]') as HTMLInputElement;
    Object.defineProperty(input, 'files', { value: files, configurable: true });
    input.dispatchEvent(new Event('change'));
    await settle();
  };
  const pickType = async (label: string) => {
    (pane().querySelector('.py-attach-document__type .mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    [...document.querySelectorAll<HTMLElement>('mat-option')].find((o) => text(o) === label)!.click();
    await settle();
  };
  const tick = async () => {
    (pane().querySelector('mat-checkbox input') as HTMLInputElement).click();
    await settle();
  };

  it('shows the title, File, Type with the E03 labels, the confirmation with the claim number in bold (wireframe d-14)', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Attach document UK-MOT-000123');
    expect(text(pane().querySelector('.py-append-dialog__lead'))).toBe(
      "The document is filed on this claim. It can't be deleted or replaced afterwards; a corrected version is attached as a new document.");
    expect(text(pane().querySelector('.py-attachment-field__label'))).toBe('File *');
    expect(text(pane().querySelector('.py-attachment-field__helper'))).toBe('PDF, JPG or PNG, up to 10 MB');
    expect(text(pane().querySelector('mat-label'))).toBe('Type');
    expect(text(pane().querySelector('mat-checkbox'))).toBe('I confirm this document belongs to claim UK-MOT-000123');
    expect(text(pane().querySelector('mat-checkbox strong'))).toBe(CLAIM);
    expect(text(confirm())).toBe('Attach');
    expect(confirm().disabled).toBe(false);
    (pane().querySelector('.py-attach-document__type .mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    expect([...document.querySelectorAll('mat-option')].map((o) => text(o))).toEqual(['Repair Estimate', 'Photo']);
    const container = document.getElementById(ref.id)!;
    expect(container.getAttribute('aria-labelledby')).toBe('py-attach-document-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-attach-document-lead');
  });

  it('a press with no file, type or confirmation shows the three errors (mirrors) and attaches nothing (AC-43.2, AC-43.3)', async () => {
    await open();
    confirm().click();
    await settle();
    expect([...pane().querySelectorAll('.py-error-summary a')].map((a) => text(a))).toEqual([
      'Choose a file to attach.', 'Choose a document type.', 'Confirm the claim number to attach.',
    ]);
    expect(text(pane().querySelector('mat-error'))).toBe('Choose a document type.');
    const confirmError = pane().querySelector('#py-attach-document-confirm-error')!;
    expect(text(confirmError)).toBe('Confirm the claim number to attach.');
    expect(pane().querySelector('mat-checkbox input')?.getAttribute('aria-describedby')).toContain('py-attach-document-confirm-error');
    controller.expectNone(URL);
  });

  it('a file of another type or over the size limit is refused in the browser before anything is sent (AC-44.1)', async () => {
    await open();
    await choose(new File(['x'], 'photo.heic', { type: 'image/heic' }));
    expect(text(pane().querySelector('.py-attachment-field__error'))).toBe('Only PDF, JPG or PNG up to 10 MB.');
    await choose(pdf('big.pdf', 10485761));
    expect(text(pane().querySelector('.py-attachment-field__error'))).toBe('Only PDF, JPG or PNG up to 10 MB.');
    expect(pane().querySelector('.py-attachment-field__file')).toBeNull();
    controller.expectNone(URL);
  });

  it('sends E40 as multipart in the designed order, with a key and no If-Match; counts update, the version stays', async () => {
    await open();
    await choose(pdf());
    await pickType('Repair Estimate');
    await tick();
    const closed = firstValueFrom(ref.afterClosed());
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    const entries = [...(req.request.body as FormData).entries()];
    expect(entries.map(([k]) => k)).toEqual(['documentType', 'confirmedClaimNumber', 'file']);
    expect(entries[0][1]).toBe('RepairEstimate');
    expect(entries[1][1]).toBe(CLAIM);
    expect((entries[2][1] as File).name).toBe('estimate-northside.pdf');
    req.flush({ item: DOCUMENT_ITEM, flags: ['ReplyOwed'] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(await closed).toBeUndefined();
    expect(store.sectionCounts()?.documents).toBe(3);
    expect(store.baseVersion()).toBe(7);
    expect(store.appendVersion()).toBe(1);
    expect(snack).toHaveBeenCalledWith('Document attached.', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('a server refusal (415) shows the detail verbatim and keeps the input', async () => {
    await open();
    await choose(pdf());
    await pickType('Photo');
    await tick();
    confirm().click();
    refuse(controller.expectOne(URL), 415, 'DOCUMENT_TYPE_NOT_ALLOWED', 'Only PDF, JPG or PNG up to 10 MB.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Only PDF, JPG or PNG up to 10 MB.');
    expect(text(pane().querySelector('.py-attachment-field__file'))).toContain('estimate-northside.pdf');
    expect(ref.getState()).toBe(MatDialogState.OPEN);
  });

  it('a network failure leaves the outcome unknown; Check status reuses the key (R1-14)', async () => {
    await open();
    await choose(pdf());
    await pickType('Photo');
    await tick();
    confirm().click();
    const first = controller.expectOne(URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    first.error(new ProgressEvent('error'));
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    (pane().querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
    const retry = controller.expectOne(URL);
    expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    retry.flush({ item: DOCUMENT_ITEM, flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(store.sectionCounts()?.documents).toBe(3);
  });
});
