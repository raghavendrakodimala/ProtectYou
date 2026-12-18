import { Component, inject } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { NavigationExtras, Router, RouterOutlet, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { apiPaths } from '../../../core/api/api-paths';
import { Document as ClaimDocument, MessageThread } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { ClaimStore } from '../claim.store';
import { MessagesSectionComponent } from './messages-section.component';

const CLAIM = 'UK-MOT-000123';
const LIST_URL = apiPaths.messages(CLAIM);

const attachment: ClaimDocument = {
  id: 'd-9', documentType: 'RepairEstimate', originalFileName: 'estimate-northside-v2.pdf', sizeBytes: 2097152,
  contentType: 'application/pdf', uploadedBy: { id: 'b', displayName: 'Adjuster B' }, uploadedAt: '2026-12-14T15:02:00Z',
};

const THREADS: MessageThread[] = [
  {
    recipientType: 'Repairer',
    repairer: { id: 'r-1', name: 'Northside Motors', type: 'MotorRepairer', market: 'UK' },
    awaitingReply: true,
    messages: [
      { id: 'm-2', direction: 'Inbound', subject: null, text: 'Parts arrive Friday.', recordedBy: { id: 'b', displayName: 'Adjuster B' },
        occurredAt: '2026-12-14T15:02:00Z', attachments: [attachment] },
      { id: 'm-1', direction: 'Outbound', subject: null, text: 'Please confirm the parts delivery date.',
        recordedBy: { id: 'a', displayName: 'Adjuster A' }, occurredAt: '2026-12-12T09:10:00Z', attachments: [] },
    ],
  },
  {
    recipientType: 'Repairer',
    repairer: { id: 'r-2', name: 'Harbour Glass', type: 'PropertyContractor', market: 'UK' },
    awaitingReply: false,
    messages: [
      { id: 'm-3', direction: 'Outbound', subject: null, text: 'Can you quote for the window?', recordedBy: { id: 'a', displayName: 'Adjuster A' },
        occurredAt: '2026-12-11T08:00:00Z', attachments: [] },
    ],
  },
];

const CLAIMANT_THREAD: MessageThread = {
  recipientType: 'Claimant',
  repairer: null,
  awaitingReply: false,
  messages: [
    { id: 'm-9', direction: 'Outbound', subject: 'About your complaint', text: 'We have reviewed it.',
      recordedBy: { id: 'a', displayName: 'Adjuster A' }, occurredAt: '2026-12-16T08:00:00Z', attachments: [] },
  ],
};

const REFERENCE = { allowedContentTypes: () => ['application/pdf'] };

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-9', extensions: {} });

@Component({
  standalone: true,
  imports: [MessagesSectionComponent],
  providers: [ClaimStore],
  template: '<app-messages-section />',
})
class Frame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

describe('MessagesSectionComponent (S-08e)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE }],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    controller.verify();
    vi.restoreAllMocks();
  });

  const render = async () => {
    const fixture = TestBed.createComponent(Frame);
    fixture.detectChanges();
    TestBed.tick();
    // The frame's store also reads E11 for the claim number; the section does not use it.
    controller.expectOne(apiPaths.claim(CLAIM)).flush({});
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };
  const loaded = async (threads: MessageThread[] = THREADS) => {
    const r = await render();
    controller.expectOne(LIST_URL).flush(threads);
    await r.fixture.whenStable();
    return r;
  };
  /** Visible text without `mat-icon` ligature names (the icons are `aria-hidden`). */
  const text = (el: Element | null | undefined) => {
    if (!el) return undefined;
    const copy = el.cloneNode(true) as Element;
    copy.querySelectorAll('mat-icon').forEach((icon) => icon.remove());
    return copy.textContent?.replace(/\s+/g, ' ').trim();
  };

  it('marks the section opened and lists one thread per repairer, with the awaiting-reply marker as text', async () => {
    const { fixture, root } = await render();
    expect(fixture.componentInstance.store.openedSections().has('messages')).toBe(true);
    expect(root.querySelector('[aria-busy="true"]')).not.toBeNull();
    controller.expectOne(LIST_URL).flush(THREADS);
    await fixture.whenStable();
    expect(text(root.querySelector('h2'))).toBe('Repairer messages');
    expect(root.querySelector('nav')?.getAttribute('aria-label')).toBe('Threads');
    const threads = [...root.querySelectorAll('.py-messages__thread')];
    expect(threads.map((t) => text(t))).toEqual(['Northside Motors reply owed', 'Harbour Glass']);
    expect(threads[0].querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    expect(threads[0].getAttribute('aria-current')).toBe('true');
    expect(threads[1].getAttribute('aria-current')).toBeNull();
  });

  it('shows the selected thread oldest first, with direction, author or "logged by", UTC time and "Sent (simulated)"', async () => {
    const { root } = await loaded();
    expect(text(root.querySelector('.py-messages__thread-header h3'))).toBe('Northside Motors (Motor repairer, UK)');
    expect(text(root.querySelector('.py-messages__owed-chip'))).toBe('Reply owed');
    const messages = [...root.querySelectorAll('.py-messages__message')];
    expect(messages.map((m) => text(m.querySelector('.py-messages__line')))).toEqual([
      'Outbound · Adjuster A · 12 Dec 2026, 09:10 UTC · Sent (simulated)',
      'Inbound from Northside Motors · logged by Adjuster B · 14 Dec 2026, 15:02 UTC',
    ]);
    expect(messages.map((m) => text(m.querySelector('.py-messages__text'))))
      .toEqual(['Please confirm the parts delivery date.', 'Parts arrive Friday.']);
    const attach = messages[1].querySelector('.py-messages__attachment')!;
    expect(text(attach)).toBe('estimate-northside-v2.pdf');
    expect(attach.getAttribute('aria-label')).toBe('Download estimate-northside-v2.pdf');
  });

  it('choosing another thread shows it, without the Reply owed chip when it awaits no reply', async () => {
    const { fixture, root } = await loaded();
    (root.querySelectorAll('.py-messages__thread')[1] as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(text(root.querySelector('.py-messages__thread-header h3'))).toBe('Harbour Glass (Property contractor, UK)');
    expect(root.querySelector('.py-messages__owed-chip')).toBeNull();
    expect(root.querySelectorAll('.py-messages__thread')[1].getAttribute('aria-current')).toBe('true');
    expect(text(root.querySelector('.py-messages__text'))).toBe('Can you quote for the window?');
  });

  it('an attachment downloads through E16 as a blob with the allowed type', async () => {
    const created: Blob[] = [];
    vi.spyOn(URL, 'createObjectURL').mockImplementation((blob) => {
      created.push(blob as Blob);
      return 'blob:test-url';
    });
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    const { fixture, root } = await loaded();
    (root.querySelector('.py-messages__attachment') as HTMLButtonElement).click();
    const req = controller.expectOne(apiPaths.documentContent(CLAIM, 'd-9'));
    expect(req.request.responseType).toBe('blob');
    req.flush(new Blob(['%PDF']));
    await fixture.whenStable();
    expect(created[0].type).toBe('application/pdf');
    expect(click).toHaveBeenCalledTimes(1);
    expect(revoke).toHaveBeenCalledWith('blob:test-url');
  });

  it('shows message text as text, never as markup', async () => {
    const thread: MessageThread = { ...THREADS[1], messages: [{ ...THREADS[1].messages[0], text: '<img src=x>' }] };
    const { root } = await loaded([thread]);
    expect(root.querySelector('.py-messages__text img')).toBeNull();
    expect(root.querySelector('.py-messages__text')?.textContent).toBe('<img src=x>');
  });

  it('shows the empty text, without a button, when there are no threads', async () => {
    const { root } = await loaded([]);
    expect(text(root.querySelector('.py-messages__empty'))).toBe('No repairer messages yet.');
    expect(root.querySelector('button')).toBeNull();
  });

  it('reads E17 again after an append (appendVersion, code audit T9.12 item 1)', async () => {
    const { fixture, root } = await loaded();
    fixture.componentInstance.store.applyAppend(['ReplyOwed'], { messages: 1, documents: 0 });
    TestBed.tick();
    controller.expectOne(LIST_URL).flush(THREADS.slice(0, 1));
    await fixture.whenStable();
    expect(root.querySelectorAll('.py-messages__thread')).toHaveLength(1);
  });

  describe('load errors (QH54-05)', () => {
    const cases: [string, (req: TestRequest) => void, string][] = [
      ['429 RATE_LIMITED', (req) => req.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'),
        { status: 429, statusText: 'Too Many Requests' }), 'Too many requests. Wait a moment and try again.'],
      ['504 REQUEST_TIMEOUT', (req) => req.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
        { status: 504, statusText: 'Gateway Timeout' }), 'The request took too long. Use Check again.'],
      ['a network failure', (req) => req.error(new ProgressEvent('error')), "Couldn't load the messages."],
    ];
    for (const [name, respond, message] of cases) {
      it(`${name} shows its message with "Check again", which reads E17 again`, async () => {
        const { fixture, root } = await render();
        respond(controller.expectOne(LIST_URL));
        await fixture.whenStable();
        const alert = root.querySelector('app-refusal-alert')!;
        expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe(message);
        const checkAgain = alert.querySelector('.py-refusal-alert__action') as HTMLButtonElement;
        expect(text(checkAgain)).toBe('Check again');
        checkAgain.click();
        TestBed.tick();
        controller.expectOne(LIST_URL).flush(THREADS);
        await fixture.whenStable();
        expect(root.querySelector('app-refusal-alert')).toBeNull();
        expect(root.querySelectorAll('.py-messages__thread')).toHaveLength(2);
      });
    }

    it('a refusal that cannot be checked again shows its detail without the action', async () => {
      const { fixture, root } = await render();
      controller.expectOne(LIST_URL).flush(problem(403, 'ROLE_NOT_PERMITTED', 'Not allowed.'), { status: 403, statusText: 'Forbidden' });
      await fixture.whenStable();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('Not allowed.');
      expect(root.querySelector('.py-refusal-alert__action')).toBeNull();
    });
  });
});

/** The claim page frame for routed sections: provides the store and an outlet (History focus hint). */
@Component({ standalone: true, imports: [RouterOutlet], providers: [ClaimStore], template: '<router-outlet />' })
class FocusFrame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

@Component({ standalone: true, template: '' })
class Blank {}

describe('MessagesSectionComponent focus from History (AC-15.3, R1-2, ui-spec S-08e)', () => {
  let controller: HttpTestingController;
  let scroll: ReturnType<typeof vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>>;
  const hint = (ref: string, kind = 'Message'): NavigationExtras => ({ state: { pyFocus: { kind, ref } } });

  beforeEach(() => {
    scroll = vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>();
    Element.prototype.scrollIntoView = scroll;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{
          path: 'c', component: FocusFrame,
          children: [{ path: 'blank', component: Blank }, { path: 'messages', component: MessagesSectionComponent }],
        }]),
        provideHttpClient(), provideHttpClientTesting(), { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    controller.verify();
    delete (Element.prototype as Partial<Element>).scrollIntoView;
    vi.restoreAllMocks();
  });

  /** Loads the claim page frame, then opens Messages with `extras` (as a History link would); E17 is left pending. */
  const arrive = async (extras: NavigationExtras) => {
    const harness = await RouterTestingHarness.create('/c/blank');
    await vi.waitFor(() => {
      TestBed.tick();
      // The frame's store reads E11 for the claim number; the section does not use it.
      controller.expectOne(apiPaths.claim(CLAIM)).flush({});
    });
    await harness.fixture.whenStable();
    await TestBed.inject(Router).navigateByUrl('/c/messages', extras);
    const e17 = await vi.waitFor(() => {
      TestBed.tick();
      return controller.expectOne(LIST_URL);
    });
    const section = harness.fixture.debugElement.query(By.directive(MessagesSectionComponent));
    return { harness, e17, root: section.nativeElement as HTMLElement, component: section.componentInstance as MessagesSectionComponent };
  };

  /** The repairer name of the thread shown as selected. */
  const selectedThread = (root: HTMLElement) =>
    root.querySelector('.py-messages__thread[aria-current="true"] .py-messages__thread-name')?.textContent?.trim();

  it('focuses a message in the default thread once E17 has loaded and scrolls it into view', async () => {
    const { harness, e17, root } = await arrive(hint('m-1'));
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    const message = root.querySelector<HTMLElement>('#py-message-m-1')!;
    expect(message.matches('li.py-messages__message')).toBe(true);
    expect(message.getAttribute('tabindex')).toBe('-1');
    expect(document.activeElement).toBe(message);
    expect(selectedThread(root)).toBe('Northside Motors');
    expect(scroll).toHaveBeenCalledExactlyOnceWith({ block: 'nearest' });
    expect(scroll.mock.contexts[0]).toBe(message);
  });

  it('selects the thread that holds the message first, then focuses the message, once', async () => {
    const { harness, e17, root } = await arrive(hint('m-3'));
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    expect(selectedThread(root)).toBe('Harbour Glass');
    const message = root.querySelector<HTMLElement>('#py-message-m-3')!;
    expect(document.activeElement).toBe(message);
    expect(scroll).toHaveBeenCalledTimes(1);
    // Choosing another thread afterwards is not overridden by the used hint.
    root.querySelectorAll<HTMLButtonElement>('.py-messages__thread')[0].click();
    await harness.fixture.whenStable();
    expect(selectedThread(root)).toBe('Northside Motors');
    expect(scroll).toHaveBeenCalledTimes(1);
  });

  it('renders every message with its id and tabindex="-1", with or without a hint', async () => {
    const { harness, e17, root } = await arrive({});
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    const messages = [...root.querySelectorAll('li.py-messages__message')];
    expect(messages.map((m) => m.id)).toEqual(['py-message-m-1', 'py-message-m-2']);
    expect(messages.every((m) => m.getAttribute('tabindex') === '-1')).toBe(true);
    expect(document.activeElement).toBe(document.body);
  });

  it('selects and focuses nothing for a message held by no thread (unknown id), with no alert or console error', async () => {
    const error = vi.spyOn(console, 'error');
    const { harness, e17, root } = await arrive(hint('no-such-message'));
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    expect(selectedThread(root)).toBe('Northside Motors');
    expect(document.activeElement).toBe(document.body);
    expect(root.querySelector('app-refusal-alert')).toBeNull();
    expect(scroll).not.toHaveBeenCalled();
    expect(error).not.toHaveBeenCalled();
  });

  it('lists the claimant thread as "Claimant emails" with its subject, and a History hint selects it (LD-32)', async () => {
    const { harness, e17, root } = await arrive(hint('m-9'));
    e17.flush([CLAIMANT_THREAD, ...THREADS]);
    await harness.fixture.whenStable();
    const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim();
    const names = [...root.querySelectorAll('.py-messages__thread')].map((t) => {
      const copy = t.cloneNode(true) as HTMLElement;
      copy.querySelectorAll('mat-icon').forEach((icon) => icon.remove());
      return text(copy);
    });
    expect(names).toEqual(['Claimant emails', 'Northside Motors reply owed', 'Harbour Glass']);
    expect(selectedThread(root)).toBe('Claimant emails');
    expect(text(root.querySelector('.py-messages__thread-header h3'))).toBe('Claimant emails');
    expect(root.querySelector('.py-messages__owed-chip')).toBeNull();
    expect(text(root.querySelector('.py-messages__subject'))).toBe('About your complaint');
    expect(document.activeElement).toBe(root.querySelector('#py-message-m-9'));
  });

  it('ignores a hint of another kind', async () => {
    const { harness, e17, root } = await arrive(hint('m-3', 'Document'));
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    expect(selectedThread(root)).toBe('Northside Motors');
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('ignores a replaceUrl: true navigation (a reload)', async () => {
    const { harness, e17, root } = await arrive({ ...hint('m-3'), replaceUrl: true });
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    expect(selectedThread(root)).toBe('Northside Motors');
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('never moves focus again on a later re-read', async () => {
    const { harness, e17, root, component } = await arrive(hint('m-1'));
    e17.flush(THREADS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('#py-message-m-1'));
    (document.activeElement as HTMLElement).blur();
    component.messagesResource.reload();
    TestBed.tick();
    controller.expectOne(LIST_URL).flush(THREADS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).toHaveBeenCalledTimes(1);
  });

  it('drops the hint on a failed E17 read and shows the usual alert', async () => {
    const { harness, e17, root, component } = await arrive(hint('m-3'));
    e17.flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
    await harness.fixture.whenStable();
    expect(root.querySelector('app-refusal-alert')).not.toBeNull();
    expect(document.activeElement).toBe(document.body);
    component.messagesResource.reload();
    TestBed.tick();
    controller.expectOne(LIST_URL).flush(THREADS);
    await harness.fixture.whenStable();
    expect(selectedThread(root)).toBe('Northside Motors');
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });
});
