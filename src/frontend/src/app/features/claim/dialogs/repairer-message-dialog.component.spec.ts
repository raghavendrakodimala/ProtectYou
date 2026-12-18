import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE } from '../../../core/command/errors-shown-in-place';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostTypeFigures, Message, Money, Repairer } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult } from './claim-command-dialog';
import { RepairerMessageDialogComponent, messageFormData } from './repairer-message-dialog.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.messagesOutbound(CLAIM);
const TEXT = 'Please confirm the parts delivery date.';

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
    allowedActions: ['SendRepairerMessage', 'LogRepairerReply'], releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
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
  documentTypes: () => [{ code: 'RepairEstimate', label: 'Repair Estimate' }, { code: 'Photo', label: 'Photo' }],
  documentTypeLabel: (code: string) => code,
};

const REPAIRERS: Repairer[] = [
  { id: 'r-1', name: 'Northside Motors', type: 'MotorRepairer', market: 'UK' },
  { id: 'r-2', name: 'Eastgate Body Shop', type: 'MotorRepairer', market: 'UK' },
];

const message = (attachments: number): Message => ({
  id: 'm-9', direction: 'Outbound', subject: null, text: TEXT, recordedBy: { id: 'a-1', displayName: 'Adjuster A' },
  occurredAt: '2026-12-15T10:00:00Z',
  attachments: Array.from({ length: attachments }, (_, i) => ({
    id: `d-${i}`, documentType: 'Photo', originalFileName: `p${i}.png`, sizeBytes: 10, contentType: 'image/png',
    uploadedBy: { id: 'a-1', displayName: 'Adjuster A' }, uploadedAt: '2026-12-15T10:00:00Z',
  })),
});

const problem = (status: number, code: string, detail: string) =>
  ({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-7' });
const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush(problem(status, code, detail), { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

const png = (name: string) => new File([new Uint8Array(10)], name, { type: 'image/png' });

describe('messageFormData (E38/E39 multipart order, SAR-3-05c, SEC-20)', () => {
  it('appends repairerId, text, confirmedClaimNumber, one documentTypes[] per file, then files[]', () => {
    const a = png('a.png');
    const b = png('b.png');
    const entries = [...messageFormData('r-1', TEXT, CLAIM, [
      { file: a, documentType: 'Photo' }, { file: b, documentType: 'RepairEstimate' },
    ]).entries()];
    expect(entries.map(([k]) => k)).toEqual([
      'repairerId', 'text', 'confirmedClaimNumber', 'documentTypes[]', 'documentTypes[]', 'files[]', 'files[]',
    ]);
    expect(entries.slice(0, 5).map(([, v]) => v)).toEqual(['r-1', TEXT, CLAIM, 'Photo', 'RepairEstimate']);
    expect(entries.slice(5).map(([, v]) => (v as File).name)).toEqual(['a.png', 'b.png']);
  });

  it('always sends confirmedClaimNumber with files, empty when nothing was confirmed', () => {
    const entries = [...messageFormData('r-1', TEXT, '', [{ file: png('a.png'), documentType: 'Photo' }]).entries()];
    expect(entries.map(([k]) => k)).toEqual(['repairerId', 'text', 'confirmedClaimNumber', 'documentTypes[]', 'files[]']);
    expect(entries[2][1]).toBe('');
  });

  it('a message without files sends no confirmedClaimNumber', () => {
    expect([...messageFormData('r-1', TEXT, '', []).keys()]).toEqual(['repairerId', 'text']);
  });
});

describe('RepairerMessageDialogComponent (D-15)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<RepairerMessageDialogComponent, ClaimDialogResult>;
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
  /** The pending E04 request for the claim's market. */
  const e04 = (): TestRequest => {
    const req = controller.expectOne((r) => r.url === apiPaths.repairers);
    expect(req.request.params.get('market')).toBe('UK');
    expect(req.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    return req;
  };
  const open = async (repairers: Repairer[] | 'fail' = REPAIRERS) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    await settle();
    ref = RepairerMessageDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    if (repairers === 'fail') e04().error(new ProgressEvent('error'));
    else e04().flush(repairers);
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-repairer-message-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const confirm = () => pane().querySelector('.py-append-dialog__confirm') as HTMLButtonElement;
  const options = () => [...document.querySelectorAll<HTMLElement>('mat-option')];
  const pick = async (trigger: Element, label: string) => {
    (trigger.querySelector('.mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    options().find((o) => text(o) === label)!.click();
    await settle();
    // The panel closes with an animation: the next pick waits until its options have gone.
    await vi.waitFor(() => {
      TestBed.tick();
      expect(options()).toHaveLength(0);
    });
  };
  const type = async (value: string) => {
    const area = pane().querySelector('textarea') as HTMLTextAreaElement;
    area.value = value;
    area.dispatchEvent(new Event('input'));
    await settle();
  };
  const choose = async (...files: File[]) => {
    const input = pane().querySelector('input[type="file"]') as HTMLInputElement;
    Object.defineProperty(input, 'files', { value: files, configurable: true });
    input.dispatchEvent(new Event('change'));
    await settle();
  };
  const typeFields = () => [...pane().querySelectorAll('.py-repairer-message__type')];

  it('shows the title, the privacy reminder as the description, the market\'s repairers and the counter (AC-46.1, AC-46.2)', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('New message UK-MOT-000123');
    expect(text(pane().querySelector('.py-repairer-message__privacy'))).toBe(
      "Don't include claimant information the repair doesn't need.");
    const container = document.getElementById(ref.id)!;
    expect(container.getAttribute('aria-labelledby')).toBe('py-repairer-message-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-repairer-message-privacy');
    expect([...pane().querySelectorAll('mat-label')].map((l) => text(l))).toEqual(['Recipient', 'Message']);
    expect(text(pane().querySelector('.py-reason-field__counter'))).toBe('0 / 4000');
    expect(text(pane().querySelector('.py-attachment-field__count'))).toBe('0 of 3 documents');
    expect(pane().querySelector('mat-checkbox')).toBeNull();
    (pane().querySelector('.py-repairer-message__repairer .mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    expect(options().map((o) => text(o))).toEqual(['Northside Motors', 'Eastgate Body Shop']);
    expect(text(confirm())).toBe('Send message');
  });

  it('an E04 failure shows the fallback with Check again, which reads E04 again', async () => {
    await open('fail');
    expect(text(pane().querySelector('.py-refusal-alert'))).toContain("Couldn't load the repairers.");
    (pane().querySelector('.py-refusal-alert button') as HTMLButtonElement).click();
    await settle();
    e04().flush(REPAIRERS);
    await settle();
    expect(pane().querySelector('.py-refusal-alert')).toBeNull();
  });

  it('a press with nothing filled shows the recipient and text errors and sends nothing', async () => {
    await open();
    confirm().click();
    await settle();
    expect([...pane().querySelectorAll('.py-error-summary a')].map((a) => text(a))).toEqual([
      'Choose a recipient.', 'Write 1–4000 characters.',
    ]);
    controller.expectNone(URL);
  });

  it('each attachment needs a type and the claim number confirmed; a 4th file is refused (AC-46.5, H49)', async () => {
    await open();
    await pick(pane().querySelector('.py-repairer-message__repairer')!, 'Northside Motors');
    await type(TEXT);
    await choose(png('a.png'), png('b.png'), png('c.png'), png('d.png'));
    expect(text(pane().querySelector('.py-attachment-field__error'))).toBe('Attach up to 3 documents per message.');
    expect(text(pane().querySelector('.py-attachment-field__count'))).toBe('3 of 3 documents');
    expect(typeFields().map((f) => text(f.querySelector('mat-label')))).toEqual(['Type of a.png', 'Type of b.png', 'Type of c.png']);
    expect(text(pane().querySelector('mat-checkbox'))).toBe('I confirm these documents belong to claim UK-MOT-000123');
    confirm().click();
    await settle();
    expect([...pane().querySelectorAll('.py-error-summary a')].map((a) => text(a))).toEqual([
      'Choose a document type.', 'Choose a document type.', 'Choose a document type.', 'Confirm the claim number to attach.',
    ]);
    controller.expectNone(URL);
  });

  it('the claim-number confirmation is counted text: one file reads singular, two files plural (ui-spec §9.8)', async () => {
    await open();
    await choose(png('a.png'));
    expect(text(pane().querySelector('mat-checkbox'))).toBe('I confirm this document belongs to claim UK-MOT-000123');
    expect(text(pane().querySelector('mat-checkbox strong'))).toBe('UK-MOT-000123');
    await choose(png('a.png'), png('b.png'));
    expect(text(pane().querySelector('mat-checkbox'))).toBe('I confirm these documents belong to claim UK-MOT-000123');
  });

  it('sends E38 as multipart in the designed order with a key and no If-Match; counts add the message and its files', async () => {
    await open();
    await pick(pane().querySelector('.py-repairer-message__repairer')!, 'Eastgate Body Shop');
    await type(TEXT);
    await choose(png('a.png'), png('b.png'));
    await pick(typeFields()[0], 'Photo');
    await pick(typeFields()[1], 'Repair Estimate');
    (pane().querySelector('mat-checkbox input') as HTMLInputElement).click();
    await settle();
    const closed = firstValueFrom(ref.afterClosed());
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    const entries = [...(req.request.body as FormData).entries()];
    expect(entries.map(([k]) => k)).toEqual([
      'repairerId', 'text', 'confirmedClaimNumber', 'documentTypes[]', 'documentTypes[]', 'files[]', 'files[]',
    ]);
    expect(entries.slice(0, 5).map(([, v]) => v)).toEqual(['r-2', TEXT, CLAIM, 'Photo', 'RepairEstimate']);
    req.flush({ item: message(2), flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(await closed).toBeUndefined();
    expect(store.sectionCounts()).toEqual({ payments: 1, documents: 4, messages: 4, fileNotes: 4, letters: 0 });
    expect(store.flags()).toEqual([]);
    expect(store.baseVersion()).toBe(7);
    expect(snack).toHaveBeenCalledWith('Message sent (simulated).', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('a message without files sends no confirmedClaimNumber', async () => {
    await open();
    await pick(pane().querySelector('.py-repairer-message__repairer')!, 'Northside Motors');
    await type(TEXT);
    confirm().click();
    const req = controller.expectOne(URL);
    expect([...(req.request.body as FormData).keys()]).toEqual(['repairerId', 'text']);
    req.flush({ item: message(0), flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(store.sectionCounts()?.documents).toBe(2);
  });

  it('a server refusal shows the detail verbatim and keeps the input; a 504 shows the unknown outcome', async () => {
    await open();
    await pick(pane().querySelector('.py-repairer-message__repairer')!, 'Northside Motors');
    await type(TEXT);
    confirm().click();
    refuse(controller.expectOne(URL), 422, 'RECIPIENT_NOT_ALLOWED', 'Choose a partner repairer in UK.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Choose a partner repairer in UK.');
    expect((pane().querySelector('textarea') as HTMLTextAreaElement).value).toBe(TEXT);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
    confirm().click();
    refuse(controller.expectOne(URL), 504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.');
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(pane().textContent).not.toContain('The request took too long');
  });
});

describe('RepairerMessageDialogComponent, claimant email (S3, E45, D-15)', () => {
  const EMAIL_URL = apiPaths.claimantEmails(CLAIM);
  const SUBJECT = 'About your complaint';
  const BODY = 'We have reviewed your complaint and will call you tomorrow.';
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<RepairerMessageDialogComponent, ClaimDialogResult>;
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
  const open = async (summary: Partial<ClaimSummary> = {}) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary(summary));
    await settle();
    ref = RepairerMessageDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    controller.expectOne((r) => r.url === apiPaths.repairers).flush(REPAIRERS);
    await settle();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
    });
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-repairer-message-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const confirm = () => pane().querySelector('.py-append-dialog__confirm') as HTMLButtonElement;
  const options = () => [...document.querySelectorAll<HTMLElement>('mat-option')];
  const pick = async (label: string) => {
    (pane().querySelector('.py-repairer-message__repairer .mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    options().find((o) => text(o) === label)!.click();
    await settle();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(options()).toHaveLength(0);
    });
  };
  const fill = async (selector: string, value: string) => {
    const area = pane().querySelector(selector) as HTMLTextAreaElement;
    area.value = value;
    area.dispatchEvent(new Event('input'));
    await settle();
  };
  const withClaimant = { allowedActions: ['SendRepairerMessage', 'EmailClaimant'] } satisfies Partial<ClaimSummary>;

  it('offers "Claimant (email, simulated)" after the repairers only when EmailClaimant is allowed', async () => {
    await open(withClaimant);
    (pane().querySelector('.py-repairer-message__repairer .mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    expect(options().map((o) => text(o))).toEqual(['Northside Motors', 'Eastgate Body Shop', 'Claimant (email, simulated)']);
  });

  it('does not offer the claimant option without EmailClaimant', async () => {
    await open();
    (pane().querySelector('.py-repairer-message__repairer .mat-mdc-select-trigger') as HTMLElement).click();
    await settle();
    expect(options().map((o) => text(o))).toEqual(['Northside Motors', 'Eastgate Body Shop']);
  });

  it('choosing the claimant shows a subject and drops the attachments', async () => {
    await open(withClaimant);
    expect(pane().querySelector('app-attachment-field')).not.toBeNull();
    expect(pane().querySelector('.py-repairer-message__subject')).toBeNull();
    await pick('Claimant (email, simulated)');
    expect([...pane().querySelectorAll('mat-label')].map((l) => text(l))).toEqual(['Recipient', 'Subject', 'Message']);
    expect(pane().querySelector('app-attachment-field')).toBeNull();
    expect(pane().querySelector('mat-checkbox')).toBeNull();
  });

  it('a press with a missing subject and text shows both errors and sends nothing', async () => {
    await open(withClaimant);
    await pick('Claimant (email, simulated)');
    confirm().click();
    await settle();
    expect([...pane().querySelectorAll('.py-error-summary a')].map((a) => text(a))).toEqual([
      'Write 1–4000 characters.', 'Write 1–4000 characters.',
    ]);
    controller.expectNone(EMAIL_URL);
  });

  it('sends E45 as JSON with a key and no If-Match; the Messages count adds one; the flags are replaced', async () => {
    await open(withClaimant);
    await pick('Claimant (email, simulated)');
    await fill('.py-repairer-message__subject textarea', SUBJECT);
    await fill('textarea#py-repairer-message-text', BODY);
    const closed = firstValueFrom(ref.afterClosed());
    confirm().click();
    const req = controller.expectOne(EMAIL_URL);
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(req.request.body).toEqual({ subject: SUBJECT, text: BODY });
    req.flush({ item: message(0), flags: ['ReplyOwed'] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(await closed).toBeUndefined();
    expect(store.sectionCounts()).toEqual({ payments: 1, documents: 2, messages: 4, fileNotes: 4, letters: 0 });
    expect(store.flags()).toEqual(['ReplyOwed']);
    expect(store.baseVersion()).toBe(7);
    expect(snack).toHaveBeenCalledWith('Email sent (simulated).', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('choosing a repairer again returns to the repairer form and E38', async () => {
    await open(withClaimant);
    await pick('Claimant (email, simulated)');
    await pick('Northside Motors');
    expect([...pane().querySelectorAll('mat-label')].map((l) => text(l))).toEqual(['Recipient', 'Message']);
    expect(pane().querySelector('app-attachment-field')).not.toBeNull();
    await fill('textarea#py-repairer-message-text', TEXT);
    confirm().click();
    controller.expectOne(URL).flush({ item: message(0), flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(snack).toHaveBeenCalledWith('Message sent (simulated).', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('a server refusal shows the detail verbatim and keeps the input', async () => {
    await open(withClaimant);
    await pick('Claimant (email, simulated)');
    await fill('.py-repairer-message__subject textarea', SUBJECT);
    await fill('textarea#py-repairer-message-text', BODY);
    confirm().click();
    refuse(controller.expectOne(EMAIL_URL), 422, 'TEXT_LENGTH_INVALID', 'Write 1–4000 characters.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Write 1–4000 characters.');
    expect((pane().querySelector('.py-repairer-message__subject textarea') as HTMLTextAreaElement).value).toBe(SUBJECT);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
  });
});
