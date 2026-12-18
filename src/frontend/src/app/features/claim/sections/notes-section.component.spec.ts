import { Component, inject } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { FileNote } from '../../../core/models/api.models';
import { ClaimStore } from '../claim.store';
import { NotesSectionComponent } from './notes-section.component';

const CLAIM = 'UK-MOT-000123';
const LIST_URL = apiPaths.notes(CLAIM);

const note = (id: string, author: string, createdAt: string, text: string): FileNote =>
  ({ id, author: { id: `u-${id}`, displayName: author }, createdAt, text });

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-9', extensions: {} });

@Component({
  standalone: true,
  imports: [NotesSectionComponent],
  providers: [ClaimStore],
  template: '<app-notes-section />',
})
class Frame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

describe('NotesSectionComponent (S-08f)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  const render = async () => {
    const fixture = TestBed.createComponent(Frame);
    fixture.detectChanges();
    TestBed.tick();
    // The frame's store also reads E11 for the claim number; the section does not use it.
    controller.expectOne(apiPaths.claim(CLAIM)).flush({});
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  it('marks the section opened, reads E18, and lists notes newest first with author and UTC time', async () => {
    const { fixture, root } = await render();
    expect(fixture.componentInstance.store.openedSections().has('notes')).toBe(true);
    expect(root.querySelector('[aria-busy="true"]')).not.toBeNull();
    controller.expectOne(LIST_URL).flush([
      note('n-1', 'Adjuster B', '2026-12-10T09:05:00Z', 'Asked Kestrel Surveys to resend their invoice.'),
      note('n-2', 'Adjuster A', '2026-12-14T16:20:00Z', 'Called repairer, parts delayed.\nSecond line.'),
    ]);
    await fixture.whenStable();
    expect(text(root.querySelector('h2'))).toBe('File notes (internal)');
    const notes = [...root.querySelectorAll('.py-notes__note')];
    expect(notes.map((n) => text(n.querySelector('.py-notes__byline')))).toEqual([
      'Adjuster A · 14 Dec 2026, 16:20 UTC', 'Adjuster B · 10 Dec 2026, 09:05 UTC',
    ]);
    expect(notes[0].querySelector('.py-notes__text')?.textContent).toBe('Called repairer, parts delayed.\nSecond line.');
    expect(root.querySelector('button')).toBeNull();
  });

  it('shows note text as text, never as markup', async () => {
    const { fixture, root } = await render();
    controller.expectOne(LIST_URL).flush([note('n-1', 'Adjuster A', '2026-12-14T16:20:00Z', '<b>bold</b>')]);
    await fixture.whenStable();
    expect(root.querySelector('.py-notes__text b')).toBeNull();
    expect(root.querySelector('.py-notes__text')?.textContent).toBe('<b>bold</b>');
  });

  it('shows the empty text when there are no notes', async () => {
    const { fixture, root } = await render();
    controller.expectOne(LIST_URL).flush([]);
    await fixture.whenStable();
    expect(text(root.querySelector('.py-notes__empty'))).toBe('No file notes yet.');
  });

  it('reads E18 again after an append (appendVersion, code audit T9.12 item 1), not after a versioned summary', async () => {
    const { fixture, root } = await render();
    controller.expectOne(LIST_URL).flush([note('n-1', 'Adjuster A', '2026-12-14T16:20:00Z', 'First.')]);
    await fixture.whenStable();
    fixture.componentInstance.store.applyAppend([], { fileNotes: 1 });
    TestBed.tick();
    controller.expectOne(LIST_URL).flush([
      note('n-1', 'Adjuster A', '2026-12-14T16:20:00Z', 'First.'),
      note('n-2', 'Adjuster A', '2026-12-15T10:00:00Z', 'Second.'),
    ]);
    await fixture.whenStable();
    expect(root.querySelectorAll('.py-notes__note')).toHaveLength(2);
  });

  describe('load errors (QH54-05)', () => {
    const cases: [string, (req: TestRequest) => void, string][] = [
      ['429 RATE_LIMITED', (req) => req.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'),
        { status: 429, statusText: 'Too Many Requests' }), 'Too many requests. Wait a moment and try again.'],
      ['504 REQUEST_TIMEOUT', (req) => req.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
        { status: 504, statusText: 'Gateway Timeout' }), 'The request took too long. Use Check again.'],
      ['a network failure', (req) => req.error(new ProgressEvent('error')), "Couldn't load the file notes."],
    ];
    for (const [name, respond, message] of cases) {
      it(`${name} shows its message with "Check again", which reads E18 again`, async () => {
        const { fixture, root } = await render();
        respond(controller.expectOne(LIST_URL));
        await fixture.whenStable();
        const alert = root.querySelector('app-refusal-alert')!;
        expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe(message);
        const checkAgain = alert.querySelector('.py-refusal-alert__action') as HTMLButtonElement;
        expect(text(checkAgain)).toBe('Check again');
        checkAgain.click();
        TestBed.tick();
        controller.expectOne(LIST_URL).flush([note('n-1', 'Adjuster A', '2026-12-14T16:20:00Z', 'x')]);
        await fixture.whenStable();
        expect(root.querySelector('app-refusal-alert')).toBeNull();
        expect(root.querySelectorAll('.py-notes__note')).toHaveLength(1);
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
