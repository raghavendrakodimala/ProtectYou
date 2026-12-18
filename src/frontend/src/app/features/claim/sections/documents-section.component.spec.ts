import { Component, inject } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { NavigationExtras, Router, RouterOutlet, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { apiPaths } from '../../../core/api/api-paths';
import { MessageService } from '../../../core/i18n/message.service';
import { Document as ClaimDocument } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { ClaimStore } from '../claim.store';
import { DocumentsSectionComponent, documentSize } from './documents-section.component';

const CLAIM = 'UK-MOT-000123';
const LIST_URL = apiPaths.documents(CLAIM);

const doc = (overrides: Partial<ClaimDocument> = {}): ClaimDocument => ({
  id: 'd-1', documentType: 'RepairEstimate', originalFileName: 'estimate-northside.pdf', sizeBytes: 1887437,
  contentType: 'application/pdf', uploadedBy: { id: 'a-1', displayName: 'Adjuster A' },
  uploadedAt: '2026-12-08T11:00:00Z', ...overrides,
});

const LABELS: Record<string, string> = { RepairEstimate: 'Repair Estimate', Photo: 'Photo' };
const REFERENCE = {
  documentTypeLabel: (code: string) => LABELS[code] ?? code,
  allowedContentTypes: () => ['application/pdf', 'image/jpeg', 'image/png'],
};

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-9', extensions: {} });

/** The claim page stand-in: provides the store, with the routed claim number set. */
@Component({
  standalone: true,
  imports: [DocumentsSectionComponent],
  providers: [ClaimStore],
  template: '<app-documents-section />',
})
class Frame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

describe('DocumentsSectionComponent (S-08d)', () => {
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
  const loaded = async (rows: ClaimDocument[]) => {
    const r = await render();
    controller.expectOne(LIST_URL).flush(rows);
    await r.fixture.whenStable();
    return r;
  };
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const cells = (root: HTMLElement) =>
    [...root.querySelectorAll('tbody tr')].map((tr) => [...tr.querySelectorAll('td')].slice(0, 5).map((td) => text(td)));
  const settle = async (fixture: { whenStable(): Promise<unknown> }) => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };

  it('marks the section opened, reads E15 with a skeleton (aria-busy), then lists documents newest first', async () => {
    const { fixture, root } = await render();
    expect(fixture.componentInstance.store.openedSections().has('documents')).toBe(true);
    expect(root.querySelector('[aria-busy="true"]')).not.toBeNull();
    controller.expectOne(LIST_URL).flush([
      doc(),
      doc({ id: 'd-2', documentType: 'Photo', originalFileName: 'rear-bumper.jpg', sizeBytes: 12000,
        contentType: 'image/jpeg', uploadedBy: { id: 'b', displayName: 'Adjuster B' }, uploadedAt: '2026-12-14T15:02:00Z' }),
    ]);
    await fixture.whenStable();
    expect(root.querySelector('[aria-busy]')).toBeNull();
    expect(text(root.querySelector('h2'))).toBe('Documents');
    expect([...root.querySelectorAll('th')].map((th) => text(th)))
      .toEqual(['Type', 'Name', 'Size', 'Added by', 'Added (UTC)', 'Actions']);
    expect(cells(root)).toEqual([
      ['Photo', 'rear-bumper.jpg', '12 KB', 'Adjuster B', '14 Dec 2026, 15:02'],
      ['Repair Estimate', 'estimate-northside.pdf', '1.8 MB', 'Adjuster A', '8 Dec 2026, 11:00'],
    ]);
  });

  it('puts the table in a focusable scroll region named by the section heading (ui-spec §9.6)', async () => {
    const { root } = await loaded([doc()]);
    const region = root.querySelector('table')!.parentElement!;
    expect(region.getAttribute('role')).toBe('region');
    expect(region.getAttribute('tabindex')).toBe('0');
    expect(region.getAttribute('aria-labelledby')).toBe('py-documents-title');
  });

  it('never shows a document type as its raw code: the label comes from ReferenceStore (R7.1-4)', async () => {
    const spy = vi.spyOn(REFERENCE, 'documentTypeLabel');
    const { root } = await loaded([doc()]);
    expect(spy).toHaveBeenCalledWith('RepairEstimate');
    expect(text(root.querySelector('.py-documents__type'))).toBe('Repair Estimate');
    expect(root.textContent).not.toContain('RepairEstimate');
  });

  it('the Download button names the file for screen readers', async () => {
    const { root } = await loaded([doc()]);
    const open = root.querySelector('.py-documents__open')!;
    expect(text(open)).toBe('Download');
    expect(open.getAttribute('aria-label')).toBe('Download estimate-northside.pdf');
  });

  it('shows the empty text when there are no documents', async () => {
    const { root } = await loaded([]);
    expect(text(root.querySelector('.py-documents__empty'))).toBe('No documents yet.');
    expect(root.querySelector('table')).toBeNull();
  });

  it('formats sizes in MB with one decimal, and below 1 MB in whole KB rounded up', () => {
    const m = TestBed.inject(MessageService);
    expect(documentSize(m, 2 * 1024 * 1024)).toBe('2.0 MB');
    expect(documentSize(m, 3565158)).toBe('3.4 MB');
    expect(documentSize(m, 1025)).toBe('2 KB');
    expect(documentSize(m, 1)).toBe('1 KB');
  });

  it('reads E15 again after an append (appendVersion, code audit T9.12 item 1)', async () => {
    const { fixture, root } = await loaded([doc()]);
    fixture.componentInstance.store.applyAppend([], { documents: 1 });
    TestBed.tick();
    controller.expectOne(LIST_URL).flush([doc(), doc({ id: 'd-new', originalFileName: 'photo.png' })]);
    await fixture.whenStable();
    expect(root.querySelectorAll('tbody tr')).toHaveLength(2);
  });

  describe('Download (E16, SEC-08)', () => {
    const spyDownload = () => {
      const created: Blob[] = [];
      vi.spyOn(URL, 'createObjectURL').mockImplementation((blob) => {
        created.push(blob as Blob);
        return 'blob:test-url';
      });
      const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
      const clicked: HTMLAnchorElement[] = [];
      vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
        clicked.push(this);
      });
      return { created, revoke, clicked };
    };

    it('fetches the content as a blob and offers it through a temporary download anchor, then revokes the URL', async () => {
      const { created, revoke, clicked } = spyDownload();
      const { fixture, root } = await loaded([doc()]);
      (root.querySelector('.py-documents__open') as HTMLButtonElement).click();
      const req = controller.expectOne(apiPaths.documentContent(CLAIM, 'd-1'));
      expect(req.request.method).toBe('GET');
      expect(req.request.responseType).toBe('blob');
      req.flush(new Blob(['%PDF-1.7'], { type: 'text/html' }));
      await fixture.whenStable();
      expect(created).toHaveLength(1);
      expect(created[0].type).toBe('application/pdf');
      expect(clicked).toHaveLength(1);
      expect(clicked[0].download).toBe('estimate-northside.pdf');
      expect(clicked[0].getAttribute('href')).toBe('blob:test-url');
      expect(clicked[0].isConnected).toBe(false);
      expect(revoke).toHaveBeenCalledWith('blob:test-url');
      expect(document.querySelector('a[download]')).toBeNull();
    });

    it('never takes the type from the response: a content type outside allowedContentTypes gets a neutral type', async () => {
      const { created } = spyDownload();
      const { fixture, root } = await loaded([doc({ contentType: 'text/html' })]);
      (root.querySelector('.py-documents__open') as HTMLButtonElement).click();
      controller.expectOne(apiPaths.documentContent(CLAIM, 'd-1')).flush(new Blob(['x'], { type: 'text/html' }));
      await fixture.whenStable();
      expect(created[0].type).toBe('application/octet-stream');
    });

    it('a 404 DOCUMENT_NOT_FOUND shows the server detail verbatim, without "Check again"', async () => {
      spyDownload();
      const { fixture, root } = await loaded([doc()]);
      (root.querySelector('.py-documents__open') as HTMLButtonElement).click();
      const body = new Blob([JSON.stringify({ ...problem(404, 'DOCUMENT_NOT_FOUND', 'The document was not found.'), extensions: undefined })]);
      controller.expectOne(apiPaths.documentContent(CLAIM, 'd-1')).flush(body,
        { status: 404, statusText: 'Not Found', headers: { 'Content-Type': 'application/problem+json' } });
      await settle(fixture);
      const alert = root.querySelector('.py-documents__download-failure')!;
      expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe('The document was not found.');
      expect(alert.querySelector('.py-refusal-alert__action')).toBeNull();
    });

    it('a network failure shows the fallback text with "Check again", which repeats the same download', async () => {
      const { clicked } = spyDownload();
      const { fixture, root } = await loaded([doc()]);
      (root.querySelector('.py-documents__open') as HTMLButtonElement).click();
      controller.expectOne(apiPaths.documentContent(CLAIM, 'd-1')).error(new ProgressEvent('error'));
      await settle(fixture);
      const alert = root.querySelector('.py-documents__download-failure')!;
      expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe("Couldn't download the document.");
      (alert.querySelector('.py-refusal-alert__action') as HTMLButtonElement).click();
      controller.expectOne(apiPaths.documentContent(CLAIM, 'd-1')).flush(new Blob(['%PDF']));
      await settle(fixture);
      expect(clicked).toHaveLength(1);
      expect(root.querySelector('.py-documents__download-failure')).toBeNull();
    });
  });

  describe('load errors (QH54-05)', () => {
    const cases: [string, (req: TestRequest) => void, string][] = [
      ['429 RATE_LIMITED', (req) => req.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'),
        { status: 429, statusText: 'Too Many Requests' }), 'Too many requests. Wait a moment and try again.'],
      ['504 REQUEST_TIMEOUT', (req) => req.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
        { status: 504, statusText: 'Gateway Timeout' }), 'The request took too long. Use Check again.'],
      ['a network failure', (req) => req.error(new ProgressEvent('error')), "Couldn't load the documents."],
    ];
    for (const [name, respond, message] of cases) {
      it(`${name} shows its message with "Check again", which reads E15 again`, async () => {
        const { fixture, root } = await render();
        respond(controller.expectOne(LIST_URL));
        await fixture.whenStable();
        const alert = root.querySelector('app-refusal-alert')!;
        expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe(message);
        const checkAgain = alert.querySelector('.py-refusal-alert__action') as HTMLButtonElement;
        expect(text(checkAgain)).toBe('Check again');
        checkAgain.click();
        TestBed.tick();
        controller.expectOne(LIST_URL).flush([doc()]);
        await fixture.whenStable();
        expect(root.querySelector('app-refusal-alert')).toBeNull();
        expect(cells(root)).toHaveLength(1);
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

describe('DocumentsSectionComponent focus from History (AC-15.3, ui-spec S-08d)', () => {
  let controller: HttpTestingController;
  let scroll: ReturnType<typeof vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>>;
  const hint = (ref: string, kind = 'Document'): NavigationExtras => ({ state: { pyFocus: { kind, ref } } });
  const ROWS = [doc({ id: 'd-2', uploadedAt: '2026-12-10T11:00:00Z' }), doc({ id: 'd-1' })];

  beforeEach(() => {
    scroll = vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>();
    Element.prototype.scrollIntoView = scroll;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{
          path: 'c', component: FocusFrame,
          children: [{ path: 'blank', component: Blank }, { path: 'documents', component: DocumentsSectionComponent }],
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

  /** Loads the claim page frame, then opens Documents with `extras` (as a History link would); E15 is left pending. */
  const arrive = async (extras: NavigationExtras) => {
    const harness = await RouterTestingHarness.create('/c/blank');
    await vi.waitFor(() => {
      TestBed.tick();
      // The frame's store reads E11 for the claim number; the section does not use it.
      controller.expectOne(apiPaths.claim(CLAIM)).flush({});
    });
    await harness.fixture.whenStable();
    await TestBed.inject(Router).navigateByUrl('/c/documents', extras);
    const e15 = await vi.waitFor(() => {
      TestBed.tick();
      return controller.expectOne(LIST_URL);
    });
    const section = harness.fixture.debugElement.query(By.directive(DocumentsSectionComponent));
    return { harness, e15, root: section.nativeElement as HTMLElement, component: section.componentInstance as DocumentsSectionComponent };
  };

  it('focuses the document row once E15 has loaded and scrolls it into view', async () => {
    const { harness, e15, root } = await arrive(hint('d-1'));
    expect(document.activeElement).toBe(document.body);
    e15.flush(ROWS);
    await harness.fixture.whenStable();
    const row = root.querySelector<HTMLElement>('#py-document-d-1')!;
    expect(row.tagName).toBe('TR');
    expect(row.getAttribute('tabindex')).toBe('-1');
    expect(document.activeElement).toBe(row);
    expect(scroll).toHaveBeenCalledExactlyOnceWith({ block: 'nearest' });
    expect(scroll.mock.contexts[0]).toBe(row);
  });

  it('renders every document row with its id and tabindex="-1", with or without a hint', async () => {
    const { harness, e15, root } = await arrive({});
    e15.flush(ROWS);
    await harness.fixture.whenStable();
    const rows = [...root.querySelectorAll('tbody tr')];
    expect(rows.map((r) => r.id)).toEqual(['py-document-d-2', 'py-document-d-1']);
    expect(rows.every((r) => r.getAttribute('tabindex') === '-1')).toBe(true);
    expect(document.activeElement).toBe(document.body);
  });

  it('focuses nothing for a document not in the list, with no alert and no console error', async () => {
    const error = vi.spyOn(console, 'error');
    const { harness, e15, root } = await arrive(hint('d-404'));
    e15.flush(ROWS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(root.querySelector('app-refusal-alert')).toBeNull();
    expect(scroll).not.toHaveBeenCalled();
    expect(error).not.toHaveBeenCalled();
  });

  it('ignores a hint of another kind', async () => {
    const { harness, e15 } = await arrive(hint('d-1', 'Message'));
    e15.flush(ROWS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('ignores a replaceUrl: true navigation (a reload)', async () => {
    const { harness, e15 } = await arrive({ ...hint('d-1'), replaceUrl: true });
    e15.flush(ROWS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('never moves focus again on a later re-read', async () => {
    const { harness, e15, root, component } = await arrive(hint('d-1'));
    e15.flush(ROWS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('#py-document-d-1'));
    (document.activeElement as HTMLElement).blur();
    component.documentsResource.reload();
    TestBed.tick();
    controller.expectOne(LIST_URL).flush(ROWS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).toHaveBeenCalledTimes(1);
  });

  it('drops the hint on a failed E15 read and shows the usual alert', async () => {
    const { harness, e15, root, component } = await arrive(hint('d-1'));
    e15.flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
    await harness.fixture.whenStable();
    expect(root.querySelector('app-refusal-alert')).not.toBeNull();
    expect(document.activeElement).toBe(document.body);
    component.documentsResource.reload();
    TestBed.tick();
    controller.expectOne(LIST_URL).flush(ROWS);
    await harness.fixture.whenStable();
    expect(root.querySelector('#py-document-d-1')).not.toBeNull();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });
});
