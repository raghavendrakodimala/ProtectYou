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
import { ClaimSummary, CostTypeFigures, FileNote, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult } from './claim-command-dialog';
import { FileNoteDialogComponent, FileNoteDialogData } from './file-note-dialog.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.notes(CLAIM);
const NOTE = 'Called repairer, parts delayed.';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'Closed', outcome: 'Settled', closure: null,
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
    allowedActions: ['Reopen', 'AddFileNote'], releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
};

const NOTE_ITEM: FileNote = { id: 'n-5', text: NOTE, author: { id: 'a-1', displayName: 'Adjuster A' }, createdAt: '2026-12-15T10:00:00Z' };

const problem = (status: number, code: string, detail: string) =>
  ({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-7' });
const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush(problem(status, code, detail), { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('FileNoteDialogComponent (D-17)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<FileNoteDialogComponent, ClaimDialogResult>;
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
  /** Gate stability ruling (T9.14b): act only once the dialog's initial focus has landed inside it. */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async (data: Partial<FileNoteDialogData> = {}) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    await settle();
    ref = FileNoteDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), ...data });
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-file-note-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const textarea = () => pane().querySelector('textarea') as HTMLTextAreaElement;
  const confirm = () => pane().querySelector('.py-append-dialog__confirm') as HTMLButtonElement;
  const cancel = () => pane().querySelector('.py-append-dialog__cancel') as HTMLButtonElement;
  const type = async (value: string) => {
    textarea().value = value;
    textarea().dispatchEvent(new Event('input'));
    await settle();
  };

  it('shows the title with the claim number, the lead, the note field with its counter (D-17, S-08f)', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Add file note UK-MOT-000123');
    expect(text(pane().querySelector('.py-append-dialog__lead'))).toBe('File notes are internal. They never go to the customer.');
    expect(text(pane().querySelector('mat-label'))).toBe('Note');
    expect(text(pane().querySelector('.py-reason-field__counter'))).toBe('0 / 4000');
    expect(text(confirm())).toBe('Add file note');
    expect(textarea().value).toBe('');
    const container = document.querySelector('mat-dialog-container')!;
    expect(container.getAttribute('aria-labelledby')).toBe('py-file-note-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-file-note-lead');
  });

  it('the mistaken-payment variant starts with "payment {reference} recorded in error; finance to recover" (FR-72, AC-42.1)', async () => {
    await open({ madeInErrorReference: 'SIM-UK-MOT-000123-3' });
    expect(textarea().value).toBe('payment SIM-UK-MOT-000123-3 recorded in error; finance to recover');
    // ui-spec S-08c "Reference" exception, §9.6 (code audit T9.17a item 6): the reference goes in whole, with
    // nothing inserted inside it; the field is plain text that wraps normally (no nowrap markup).
    expect(textarea().value).not.toMatch(/[\u00ad\u200b-\u200d\u2060\ufeff]/);
    expect(textarea().value.split(' ')).toContain('SIM-UK-MOT-000123-3');
  });

  it('an empty note shows "Write 1–4000 characters." in the error summary and sends nothing (AC-48.4)', async () => {
    await open();
    confirm().click();
    await settle();
    expect([...pane().querySelectorAll('.py-error-summary a')].map((a) => text(a))).toEqual(['Write 1–4000 characters.']);
    controller.expectNone(URL);
  });

  it('sends E37 as an append (key, no If-Match); the success applies the flags and counts, keeps the version, closes with nothing', async () => {
    await open();
    await type(NOTE);
    const closed = firstValueFrom(ref.afterClosed());
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(req.request.body).toEqual({ text: NOTE });
    req.flush({ item: NOTE_ITEM, flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(await closed).toBeUndefined();
    expect(store.flags()).toEqual([]);
    expect(store.sectionCounts()?.fileNotes).toBe(5);
    expect(store.baseVersion()).toBe(7);
    expect(store.summary()?.version).toBe(7);
    expect(store.appendVersion()).toBe(1);
    expect(snack).toHaveBeenCalledWith('File note added.', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('a refusal shows the server detail verbatim, keeps the text, and the primary sends again with a new key', async () => {
    await open();
    await type(NOTE);
    confirm().click();
    const first = controller.expectOne(URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 403, 'ADJUSTER_ONLY', 'Only claims adjusters can do this.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Only claims adjusters can do this.');
    expect(textarea().value).toBe(NOTE);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
    confirm().click();
    const again = controller.expectOne(URL);
    expect(again.request.headers.get(IDEMPOTENCY_KEY_HEADER)).not.toBe(key);
    again.flush({ item: NOTE_ITEM, flags: ['ReplyOwed'] }, { status: 201, statusText: 'Created' });
    await settle();
  });

  it('a 429 keeps the key for the repeat (HLD-6.16)', async () => {
    await open();
    await type(NOTE);
    confirm().click();
    const first = controller.expectOne(URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.');
    await settle();
    confirm().click();
    const again = controller.expectOne(URL);
    expect(again.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    again.flush({ item: NOTE_ITEM, flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
  });

  it('a 504 shows "Outcome not known yet." (not the detail); Check status reuses the key and applies the append (R1-14)', async () => {
    await open();
    await type(NOTE);
    confirm().click();
    const first = controller.expectOne(URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.');
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(text(pane().querySelector('.py-unknown-outcome__reference'))).toBe('Reference: trace-7');
    expect(pane().textContent).not.toContain('The request took too long');
    expect(confirm().disabled).toBe(true);
    (pane().querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
    const retry = controller.expectOne(URL);
    expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    retry.flush({ item: NOTE_ITEM, flags: [] }, { status: 201, statusText: 'Created' });
    await settle();
    expect(store.sectionCounts()?.fileNotes).toBe(5);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('a 500 also leaves the outcome unknown, with the reference line', async () => {
    await open();
    await type(NOTE);
    confirm().click();
    refuse(controller.expectOne(URL), 500, 'INTERNAL_ERROR', 'Something went wrong.');
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(pane().textContent).not.toContain('Something went wrong.');
  });

  it('Cancel closes without a request', async () => {
    await open();
    cancel().click();
    await settle();
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    controller.expectNone(URL);
  });
});
