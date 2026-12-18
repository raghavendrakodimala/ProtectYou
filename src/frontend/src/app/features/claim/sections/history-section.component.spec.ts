import { Component } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { By } from '@angular/platform-browser';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { firstValueFrom } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE } from '../../../core/command/errors-shown-in-place';
import { AuditEvent, ClaimSummary, CostTypeFigures, HistoryPage, LetterSummary, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { SessionStore } from '../../../core/session/session.store';
import { ClaimPageComponent } from '../claim-page.component';
import { ClaimStore } from '../claim.store';
import { LetterDialogComponent } from '../dialogs/letter-dialog.component';
import { HistorySectionComponent } from './history-section.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const ADJUSTER_A = { id: 'a-1', displayName: 'Adjuster A' };

const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: ADJUSTER_A, followUpDate: null, reopenCount: 0, reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44', email: 'jane@example.test', address: 'Leeds' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false, allowedActions: [],
    releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

const event = (id: string, overrides: Partial<AuditEvent>): AuditEvent => ({
  id, eventType: 'PickedUp', actor: ADJUSTER_A, occurredAt: '2026-12-15T09:30:00Z', changes: [], facts: {},
  reason: null, link: null, relatedEventId: null, ...overrides,
});

const PAYMENT_REQUESTED = event('e-6', {
  eventType: 'PaymentRequested',
  changes: [
    { field: 'gross', before: null, after: 'GBP 800.00' },
    { field: 'net', before: null, after: 'GBP 800.00' },
  ],
  facts: { paymentNumber: '4', costType: 'Indemnity', payeeType: 'Repairer' },
  link: { entityType: 'Payment', entityRef: '4' },
});
const RESERVE_SET = event('e-5', {
  eventType: 'ReserveSet', occurredAt: '2026-12-12T11:02:00Z',
  changes: [
    { field: 'total', before: 'GBP 3000.00', after: 'GBP 3500.00' },
    { field: 'delta', before: null, after: 'GBP 500.00' },
  ],
  facts: { costType: 'Indemnity', reserveMovementKind: 'Adjustment' },
  reason: 'Revised estimate from repairer', link: { entityType: 'ReserveMovement', entityRef: 'm-2' },
});
const LETTER_FAILED = event('e-4', {
  eventType: 'NotificationFailed', actor: null, occurredAt: '2026-12-11T14:22:00Z',
  facts: { triggerEventType: 'Approved' }, relatedEventId: 'e-3',
});
const APPROVED = event('e-3', {
  eventType: 'Approved', occurredAt: '2026-12-11T14:22:00Z',
  changes: [{ field: 'status', before: 'InAssessment', after: 'Approved' }],
  facts: { coverageAlert: 'true' }, reason: 'Policyholder paid renewal on time', link: { entityType: 'Claim', entityRef: CLAIM },
});
const CLOSED = event('e-2', {
  eventType: 'Closed', occurredAt: '2026-12-10T10:00:00Z',
  changes: [
    { field: 'status', before: 'Approved', after: 'Closed' },
    { field: 'followUpDate', before: '2026-12-20', after: null },
    { field: 'release.1.amount', before: null, after: 'GBP 250.00' },
  ],
  facts: {
    outcome: 'Declined', declineReason: 'NotCovered', 'release.1.costType': 'Expense', 'release.1.movementId': 'm-9',
    originalClaimNumber: 'UK-MOT-000100',
  },
  reason: 'Not covered.', link: { entityType: 'Claim', entityRef: CLAIM },
});
const MESSAGE = event('e-1', {
  eventType: 'RepairerMessageSent', occurredAt: '2026-12-09T08:00:00Z',
  facts: { repairerId: 'Northside Motors', attachmentDocumentIds: 'd-1,d-2', sizeBytes: '2097152', failureReason: 'SimulatedRejection', newToken: 'raw-value' },
  link: { entityType: 'Message', entityRef: 'msg-1' },
});

const PAYMENT_SENT = event('e-7', {
  eventType: 'PaymentSent', occurredAt: '2026-12-13T10:05:00Z',
  changes: [{ field: 'paymentStatus', before: 'Requested', after: 'Confirmed' }],
  facts: { paymentNumber: '3' },
  link: { entityType: 'Payment', entityRef: '3' },
});

const letter = (id: string, triggerAuditEventId: string, overrides: Partial<LetterSummary> = {}): LetterSummary => ({
  id, templateKey: 'Approved', recipientType: 'Claimant', recipientName: 'Jane Doe', subject: `Subject ${id}`,
  createdAt: '2026-12-13T10:05:00Z', triggerAuditEventId, ...overrides,
});

/** One letter for the approval (claimant), two for the payment sent (claimant and repairer). */
const LETTERS: LetterSummary[] = [
  letter('l-1', 'e-3'),
  letter('l-2', 'e-7', { templateKey: 'PaymentAdviceClaimant' }),
  letter('l-3', 'e-7', { templateKey: 'PaymentAdviceRepairer', recipientType: 'Repairer', recipientName: 'Northside Motors' }),
];

const FIRST_PAGE: HistoryPage = { items: [PAYMENT_REQUESTED, RESERVE_SET, LETTER_FAILED, APPROVED], nextCursor: 'cursor-1' };
const SECOND_PAGE: HistoryPage = { items: [CLOSED, MESSAGE], nextCursor: null };

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  declineReasonLabel: (code: string) => (code === 'NotCovered' ? 'Not covered by your policy' : code),
  documentTypeLabel: (code: string) => code,
};

const problem = (status: number, code: string, detail: string) => ({ code, status, detail, traceId: 'trace-1', extensions: {} });

@Component({ standalone: true, template: '' })
class Blank {}

describe('HistorySectionComponent (S-08h)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          {
            path: 'claims/:claimNumber',
            component: ClaimPageComponent,
            children: [
              { path: 'history', component: HistorySectionComponent },
              { path: 'payments', component: Blank },
              { path: 'financials', component: Blank },
              { path: 'messages', component: Blank },
              { path: 'documents', component: Blank },
              { path: 'notes', component: Blank },
              { path: 'letters', component: Blank },
            ],
          },
        ], withComponentInputBinding()),
        provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z', user: { id: 'u-1', username: 'u', displayName: 'U', role: 'Adjuster' },
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
    sessionStorage.clear();
  });

  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  /** The pending E12 request; asserts its `order` and `cursor` query parameters. */
  const e12 = (order: 'newest' | 'oldest', cursor: string | null): TestRequest => {
    const req = controller.expectOne((r) => r.url === apiPaths.history(CLAIM));
    expect(req.request.params.get('order')).toBe(order);
    expect(req.request.params.get('cursor')).toBe(cursor);
    expect(req.request.params.has('limit')).toBe(false);
    return req;
  };

  /** The pending E19 request (letter links, T9.12b); its failures are shown in place (no global alert). */
  const e19 = (): TestRequest => {
    const req = controller.expectOne(apiPaths.letters(CLAIM));
    expect(req.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    return req;
  };

  /** Opens the History section, answers E11 and E19 (`'fail'`: a 500); E12 is left pending. */
  const open = async (letters: LetterSummary[] | 'fail' = []) => {
    const harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigateByUrl(`/claims/${CLAIM}/history`);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
    if (letters === 'fail') {
      e19().flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
    } else {
      e19().flush(letters);
    }
    harness.detectChanges();
    const section = harness.fixture.debugElement.query(By.directive(HistorySectionComponent));
    return { harness, root: harness.routeNativeElement as HTMLElement, store: section.injector.get(ClaimStore) };
  };

  const answer = async (harness: RouterTestingHarness, req: TestRequest, page: HistoryPage) => {
    req.flush(page);
    await harness.fixture.whenStable();
  };

  const entries = (root: HTMLElement) => [...root.querySelectorAll('.py-history__entry')];
  const entry = (root: HTMLElement, id: string) => root.querySelector(`#py-history-${id}`)!;
  const parts = (el: Element) => [...el.querySelectorAll('.py-history__part')].map((p) => text(p));

  /** Picks an option; with `reloads` the choice starts an E12 read, so the app is rendered once instead of awaited. */
  const choose = async (harness: RouterTestingHarness, root: HTMLElement, select: string, option: string, reloads = false) => {
    root.querySelector<HTMLElement>(`${select} .mat-mdc-select-trigger`)!.click();
    await harness.fixture.whenStable();
    const options = [...document.querySelectorAll<HTMLElement>('mat-option')];
    options.find((o) => text(o) === option)!.click();
    if (reloads) TestBed.tick();
    else await harness.fixture.whenStable();
  };

  it('reads the first page newest first with no cursor, and renders entries by token kind (LLD-2.10)', async () => {
    const { harness, root, store } = await open();
    expect(store.openedSections().has('history')).toBe(true);
    await answer(harness, e12('newest', null), FIRST_PAGE);
    expect(entries(root).map((e) => e.id)).toEqual(['py-history-e-6', 'py-history-e-5', 'py-history-e-4', 'py-history-e-3']);

    const payment = entry(root, 'e-6');
    expect(text(payment.querySelector('.py-history__meta'))).toBe('15 Dec 2026, 09:30 UTC · Adjuster A');
    expect(text(payment.querySelector('.py-history__title'))).toBe('Payment requested');
    expect(parts(payment)).toEqual(['Gross GBP 800.00', 'Net GBP 800.00', 'Payment #4', 'Cost type Indemnity', 'Payee type Repairer']);

    const reserve = entry(root, 'e-5');
    expect(parts(reserve)).toEqual(['Total GBP 3,000.00 → GBP 3,500.00', 'Change +GBP 500.00', 'Cost type Indemnity', 'Movement Adjustment']);
    expect(text(reserve.querySelector('.py-history__reason'))).toBe('Reason: "Revised estimate from repairer"');

    const letter = entry(root, 'e-4');
    expect(text(letter.querySelector('.py-history__meta'))).toBe('11 Dec 2026, 14:22 UTC · System');
    expect(text(letter.querySelector('.py-history__title'))).toBe('Letter not produced');
    expect(parts(letter)).toEqual(['Linked to Claim approved']);
    expect(letter.classList).toContain('py-history__entry--warning');

    const approved = entry(root, 'e-3');
    expect(parts(approved)).toEqual(['Status In assessment → Approved', 'Coverage alert Yes']);
    expect(text(approved.querySelector('.py-history__reason'))).toBe('Coverage override reason: "Policyholder paid renewal on time"');
    expect(approved.querySelector('.py-history__link')).toBeNull(); // a link to the claim itself is not shown

    expect(root.querySelectorAll('.py-history__entry button:not(.py-history__related), .py-history__entry input')).toHaveLength(0);
    expect(text(root.querySelector('.py-history__more'))).toBe('Show older');
  });

  it('"Show older" keeps the loaded entries and reads the next page with the cursor; the button goes at the end', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    root.querySelector<HTMLButtonElement>('.py-history__more')!.click();
    TestBed.tick();
    await answer(harness, e12('newest', 'cursor-1'), SECOND_PAGE);
    expect(entries(root)).toHaveLength(6);
    expect(root.querySelector('.py-history__more')).toBeNull();

    const closed = entry(root, 'e-2');
    expect(parts(closed)).toEqual([
      'Status Approved → Closed', 'Follow-up date 20 Dec 2026 → cleared', 'Release 1 amount GBP 250.00',
      'Outcome Declined', 'Decline reason Not covered by your policy', 'Release 1 cost type Expense', 'Duplicate of UK-MOT-000100',
    ]);
    expect(closed.querySelector('.py-history__part a')?.getAttribute('href')).toBe('/claims/UK-MOT-000100');

    const message = entry(root, 'e-1');
    expect(parts(message)).toEqual([
      'Repairer Northside Motors', 'Attachments 2', 'Size 2.0 MB', 'Failure reason Simulated rejection', 'newToken raw-value',
    ]);
    expect(warn).toHaveBeenCalledWith(expect.stringContaining('"newToken"'));
    expect(message.querySelector('.py-history__link')?.getAttribute('href')).toBe(`/claims/${CLAIM}/messages`);
    warn.mockRestore();
  });

  it('switching the order reloads from the first page with no cursor, drops the loaded entries and reads "Show newer"', async () => {
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    root.querySelector<HTMLButtonElement>('.py-history__more')!.click();
    TestBed.tick();
    await answer(harness, e12('newest', 'cursor-1'), { items: [CLOSED], nextCursor: 'cursor-2' });
    expect(entries(root)).toHaveLength(5);

    await choose(harness, root, '.py-history__order', 'Oldest first', true);
    const req = e12('oldest', null);
    harness.detectChanges();
    expect(root.querySelector('.py-history__loading')?.getAttribute('aria-busy')).toBe('true');
    expect(entries(root)).toHaveLength(0);
    await answer(harness, req, { items: [MESSAGE, CLOSED], nextCursor: 'cursor-3' });
    expect(entries(root).map((e) => e.id)).toEqual(['py-history-e-1', 'py-history-e-2']);
    expect(text(root.querySelector('.py-history__more'))).toBe('Show newer');
  });

  it('renders a payment reference in its own nowrap element, never broken or truncated (S-08h "Entry copy", §9.6)', async () => {
    const { harness, root } = await open();
    const sent = { ...PAYMENT_SENT, facts: { paymentNumber: '3', reference: 'SIM-UK-MOT-000123-3' } };
    await answer(harness, e12('newest', null), { items: [sent], nextCursor: null });
    const code = entry(root, 'e-7').querySelector<HTMLElement>('.py-history__code')!;
    expect(code.textContent).toBe('SIM-UK-MOT-000123-3');
    expect(getComputedStyle(code).whiteSpace).toBe('nowrap');
    expect(text(code.closest('.py-history__part'))).toBe('Reference SIM-UK-MOT-000123-3');
    expect(parts(entry(root, 'e-7'))).toContain('Reference SIM-UK-MOT-000123-3');
    expect(entry(root, 'e-7').querySelectorAll('.py-history__code')).toHaveLength(1);
  });

  it('the Show filter keeps only the chosen group of the loaded entries', async () => {
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    await choose(harness, root, '.py-history__filter', 'Money (reserves and payments)');
    expect(entries(root).map((e) => e.id)).toEqual(['py-history-e-6', 'py-history-e-5']);
    await choose(harness, root, '.py-history__filter', 'Communication (messages, letters, notes, documents)');
    expect(entries(root).map((e) => e.id)).toEqual(['py-history-e-4']);
  });

  it('links each entry to the item involved, and "View entry" focuses the related entry and scrolls it into view', async () => {
    const scroll = vi.fn();
    Element.prototype.scrollIntoView = scroll;
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    const paymentLink = entry(root, 'e-6').querySelector('.py-history__link')!;
    expect(text(paymentLink)).toBe('View payment');
    expect(paymentLink.getAttribute('href')).toBe(`/claims/${CLAIM}/payments`);
    const movementLink = entry(root, 'e-5').querySelector('.py-history__link')!;
    expect(text(movementLink)).toBe('View movement');
    expect(movementLink.getAttribute('href')).toBe(`/claims/${CLAIM}/financials`);
    const related = entry(root, 'e-4').querySelector<HTMLButtonElement>('.py-history__related')!;
    expect(text(related)).toBe('View entry');
    related.click();
    expect(document.activeElement).toBe(entry(root, 'e-3'));
    expect(scroll).toHaveBeenCalledWith({ block: 'nearest' });
    expect(scroll.mock.contexts[0]).toBe(entry(root, 'e-3'));
    delete (Element.prototype as Partial<Element>).scrollIntoView;
  });

  it('"View entry" is shown only when the related entry is among the entries the Show filter displays', async () => {
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    expect(entry(root, 'e-4').querySelector('.py-history__related')).not.toBeNull();
    await choose(harness, root, '.py-history__filter', 'Communication (messages, letters, notes, documents)');
    expect(entries(root).map((e) => e.id)).toEqual(['py-history-e-4']);
    expect(entry(root, 'e-4').querySelector('.py-history__related')).toBeNull();
    await choose(harness, root, '.py-history__filter', 'All');
    expect(entry(root, 'e-4').querySelector('.py-history__related')).not.toBeNull();
  });

  it('"View entry" is not shown when the related entry is not loaded', async () => {
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), { items: [PAYMENT_REQUESTED, LETTER_FAILED], nextCursor: 'cursor-1' });
    expect(entry(root, 'e-4')).not.toBeNull();
    expect(root.querySelector('.py-history__related')).toBeNull();
  });

  describe('History focus hint (AC-15.3, U-2026-12-17-A)', () => {
    const DOCUMENT_ATTACHED = event('e-8', {
      eventType: 'DocumentAttached', occurredAt: '2026-12-08T08:00:00Z', link: { entityType: 'Document', entityRef: 'd-7' },
    });
    const NOTE_ADDED = event('e-9', {
      eventType: 'FileNoteAdded', occurredAt: '2026-12-07T08:00:00Z', link: { entityType: 'FileNote', entityRef: 'n-1' },
    });
    const DUPLICATE = event('e-10', {
      eventType: 'DuplicateRecorded', occurredAt: '2026-12-06T08:00:00Z', link: { entityType: 'Claim', entityRef: 'UK-MOT-000100' },
    });
    const PAGE: HistoryPage = {
      items: [PAYMENT_SENT, PAYMENT_REQUESTED, RESERVE_SET, MESSAGE, DOCUMENT_ATTACHED, NOTE_ADDED, DUPLICATE],
      nextCursor: null,
    };

    /** Clicks the entry's item link and returns the extras the router navigated with, and the URL reached. */
    const follow = async (harness: RouterTestingHarness, root: HTMLElement, id: string, selector = '.py-history__link') => {
      const router = TestBed.inject(Router);
      const navigate = vi.spyOn(router, 'navigateByUrl');
      entry(root, id).querySelector<HTMLElement>(selector)!.click();
      await vi.waitFor(() => expect(navigate).toHaveBeenCalledTimes(1));
      const result = navigate.mock.results[0].value as Promise<boolean>;
      await result;
      const extras = navigate.mock.calls[0][1];
      navigate.mockRestore();
      await harness.fixture.whenStable();
      return { extras, url: router.url };
    };

    const cases = [
      { id: 'e-7', kind: 'Payment', ref: '3', path: 'payments' },
      { id: 'e-5', kind: 'ReserveMovement', ref: 'm-2', path: 'financials' },
      { id: 'e-1', kind: 'Message', ref: 'msg-1', path: 'messages' },
      { id: 'e-8', kind: 'Document', ref: 'd-7', path: 'documents' },
    ] as const;

    for (const c of cases) {
      it(`the ${c.kind} link navigates with state.pyFocus = { kind, ref } and no query or fragment in the URL`, async () => {
        const { harness, root } = await open();
        await answer(harness, e12('newest', null), PAGE);
        const { extras, url } = await follow(harness, root, c.id);
        expect(extras?.state).toEqual({ pyFocus: { kind: c.kind, ref: c.ref } });
        expect(url).toBe(`/claims/${CLAIM}/${c.path}`);
        expect(url).not.toMatch(/[?#]/);
      });
    }

    it('FileNote and Claim links carry no state', async () => {
      const { harness, root } = await open();
      await answer(harness, e12('newest', null), PAGE);
      const claimLink = entry(root, 'e-10').querySelector<HTMLElement>('.py-history__link')!;
      expect(claimLink.getAttribute('href')).toBe('/claims/UK-MOT-000100');
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
      claimLink.click();
      expect(navigate).toHaveBeenCalledTimes(1);
      expect(navigate.mock.calls[0][1]?.state).toBeUndefined();
      navigate.mockRestore();
      const note = await follow(harness, root, 'e-9');
      expect(note.extras?.state).toBeUndefined();
      expect(note.url).toBe(`/claims/${CLAIM}/notes`);
    });

    it('the letter links are unchanged: "View letter" is a button (D-19), "View letters" opens Letters with no state', async () => {
      const { harness, root } = await open(LETTERS);
      await answer(harness, e12('newest', null), { items: [PAYMENT_SENT, APPROVED], nextCursor: null });
      const one = entry(root, 'e-3').querySelector('.py-history__letter')!;
      expect(one.tagName).toBe('BUTTON');
      expect(one.hasAttribute('href')).toBe(false);
      const many = await follow(harness, root, 'e-7', '.py-history__letters');
      expect(many.extras?.state).toBeUndefined();
      expect(many.url).toBe(`/claims/${CLAIM}/letters`);
    });
  });

  describe('letter links (T9.12b, E19)', () => {
    const links = (el: Element) => [...el.querySelector('.py-history__links')!.children].map((c) => text(c));

    it('one letter shows "View letter", two or more show "View letters" to the Letters section; no recipient name', async () => {
      const { harness, root } = await open(LETTERS);
      await answer(harness, e12('newest', null), { items: [PAYMENT_SENT, RESERVE_SET, APPROVED], nextCursor: null });

      const sent = entry(root, 'e-7');
      expect(links(sent)).toEqual(['View payment', 'View letters']);
      expect(sent.querySelector('.py-history__letters')?.getAttribute('href')).toBe(`/claims/${CLAIM}/letters`);
      expect(sent.querySelector('.py-history__letter')).toBeNull();

      const approved = entry(root, 'e-3');
      expect(links(approved)).toEqual(['View letter']);
      expect(approved.querySelector('.py-history__letters')).toBeNull();

      expect(links(entry(root, 'e-5'))).toEqual(['View movement']);
      const history = root.querySelector('.py-history')!; // the claim header above names the claimant
      expect(history.textContent).not.toContain('Jane Doe');
      expect(history.textContent).not.toContain('Northside Motors');
    });

    it('links sit in the order item link, letter link, "View entry"', async () => {
      const { harness, root } = await open(LETTERS);
      await answer(harness, e12('newest', null), {
        // Synthetic combination (code audit T9.12b call 5): in stored data only NotificationFailed carries a related entry.
        items: [{ ...PAYMENT_SENT, relatedEventId: 'e-3' }, APPROVED], nextCursor: null,
      });
      expect(links(entry(root, 'e-7'))).toEqual(['View payment', 'View letters', 'View entry']);
    });

    it('"View letter" opens D-19 for that letter, and focus returns to the button when D-19 closes', async () => {
      const { harness, root } = await open(LETTERS);
      await answer(harness, e12('newest', null), { items: [PAYMENT_SENT, APPROVED], nextCursor: null });
      const button = entry(root, 'e-3').querySelector<HTMLButtonElement>('.py-history__letter')!;
      const helper = vi.spyOn(LetterDialogComponent, 'open');
      button.focus();
      button.click();
      TestBed.tick();
      const dialog = TestBed.inject(MatDialog);
      expect(dialog.openDialogs).toHaveLength(1);
      // Opened only through the D-19 helper (code audit T9.12b call 2).
      expect(helper).toHaveBeenCalledWith(dialog, { claimNumber: CLAIM, letterId: 'l-1' });
      controller.expectOne(apiPaths.letter(CLAIM, 'l-1')).flush({
        ...LETTERS[0], channel: 'EmailSimulated', body: 'Dear Jane', status: 'SentSimulated',
      });
      await harness.fixture.whenStable();
      // Code audit T9.14b: wait for the close itself (taken before it), then for focus, never a fixed sleep.
      const allClosed = firstValueFrom(dialog.afterAllClosed);
      dialog.openDialogs[0].close();
      await allClosed;
      await vi.waitFor(() => {
        harness.detectChanges();
        expect(document.activeElement).toBe(button);
      });
    });

    it('an E19 failure leaves the letter links out with no second alert, and History still shows', async () => {
      const { harness, root } = await open('fail');
      await answer(harness, e12('newest', null), { items: [PAYMENT_SENT, APPROVED], nextCursor: null });
      expect(entries(root)).toHaveLength(2);
      expect(root.querySelector('.py-history__letter')).toBeNull();
      expect(root.querySelector('.py-history__letters')).toBeNull();
      expect(root.querySelector('.py-refusal-alert')).toBeNull();
      expect(document.querySelector('.py-refusal-alert, mat-snack-bar-container')).toBeNull();
    });
  });

  it('reads the first page again after a versioned command', async () => {
    const { harness, root, store } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    root.querySelector<HTMLButtonElement>('.py-history__more')!.click();
    TestBed.tick();
    await answer(harness, e12('newest', 'cursor-1'), SECOND_PAGE);
    store.applyCommandResult(claimSummary({ version: 8 }));
    TestBed.tick();
    e19().flush(LETTERS);
    await answer(harness, e12('newest', null), FIRST_PAGE);
    expect(entry(root, 'e-3').querySelector('.py-history__letter')).not.toBeNull();
    expect(entries(root)).toHaveLength(4);
  });

  it('reads the first page again after an append, keeping the order and the Show filter; E19 is not read again (R5-3)', async () => {
    const { harness, root, store } = await open();
    await answer(harness, e12('newest', null), FIRST_PAGE);
    await choose(harness, root, '.py-history__order', 'Oldest first', true);
    await answer(harness, e12('oldest', null), FIRST_PAGE);
    root.querySelector<HTMLButtonElement>('.py-history__more')!.click();
    TestBed.tick();
    await answer(harness, e12('oldest', 'cursor-1'), SECOND_PAGE);
    await choose(harness, root, '.py-history__filter', 'Money (reserves and payments)');
    store.applyAppend([], { fileNotes: 1 });
    TestBed.tick();
    await answer(harness, e12('oldest', null), FIRST_PAGE);
    controller.expectNone(apiPaths.letters(CLAIM));
    expect(entries(root).map((e) => e.id)).toEqual(['py-history-e-6', 'py-history-e-5']);
    expect(text(root.querySelector('.py-history__filter .mat-mdc-select-value'))).toBe('Money (reserves and payments)');
    expect(text(root.querySelector('.py-history__order .mat-mdc-select-value'))).toBe('Oldest first');
  });

  it('shows "No history entries." for an empty history', async () => {
    const { harness, root } = await open();
    await answer(harness, e12('newest', null), { items: [], nextCursor: null });
    expect(text(root.querySelector('.py-history__empty'))).toBe('No history entries.');
  });

  describe('a failed read (QH54-05)', () => {
    for (const [status, code] of [[429, 'RATE_LIMITED'], [504, 'REQUEST_TIMEOUT']] as const) {
      it(`${status} ${code} on a next page keeps the loaded entries and Check again reads the same page`, async () => {
        const { harness, root } = await open();
        await answer(harness, e12('newest', null), FIRST_PAGE);
        root.querySelector<HTMLButtonElement>('.py-history__more')!.click();
        TestBed.tick();
        e12('newest', 'cursor-1').flush(problem(status, code, 'Try again.'), { status, statusText: code });
        await harness.fixture.whenStable();
        expect(entries(root)).toHaveLength(4);
        expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('Try again.');
        root.querySelector<HTMLButtonElement>('.py-refusal-alert__action')!.click();
        TestBed.tick();
        await answer(harness, e12('newest', 'cursor-1'), SECOND_PAGE);
        expect(entries(root)).toHaveLength(6);
        expect(root.querySelector('.py-refusal-alert')).toBeNull();
      });
    }

    it('a network failure on the first page shows the fallback text with Check again', async () => {
      const { harness, root } = await open();
      e12('newest', null).error(new ProgressEvent('error'));
      await harness.fixture.whenStable();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe("Couldn't load the history.");
      expect(root.querySelector('.py-history__empty')).toBeNull();
      root.querySelector<HTMLButtonElement>('.py-refusal-alert__action')!.click();
      TestBed.tick();
      await answer(harness, e12('newest', null), FIRST_PAGE);
      expect(entries(root)).toHaveLength(4);
    });
  });
});
