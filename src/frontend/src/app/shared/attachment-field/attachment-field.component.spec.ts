import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { LiveAnnouncer } from '@angular/cdk/a11y';
import { ReferenceStore } from '../../core/reference/reference.store';
import { AttachmentFieldComponent } from './attachment-field.component';

const MB = 1024 * 1024;

/** Limits as E03 would give them; deliberately not the defaults, so a literal limit in the SPA would fail. */
const fakeReference = () => ({
  allowedContentTypes: signal<readonly string[]>(['application/pdf', 'image/png']),
  maxDocumentBytes: signal<number | undefined>(5 * MB),
  maxDocumentsPerMessage: signal<number | undefined>(2),
});

const file = (name: string, type: string, bytes: number) => {
  const f = new File(['x'], name, { type });
  Object.defineProperty(f, 'size', { value: bytes });
  return f;
};

const PDF = file('estimate-northside.pdf', 'application/pdf', 2 * MB);
const PNG = file('photo-1.png', 'image/png', MB);
const PNG2 = file('photo-2.png', 'image/png', MB);
const GIF = file('photo.gif', 'image/gif', MB);
const BIG = file('scan.pdf', 'application/pdf', 5 * MB + 1);

@Component({
  standalone: true,
  imports: [AttachmentFieldComponent],
  template: `<app-attachment-field label="common.dismiss" [multiple]="multiple()" [(files)]="files" />`,
})
class Host {
  readonly multiple = signal(false);
  readonly files = signal<readonly File[]>([]);
  readonly field = viewChild.required(AttachmentFieldComponent);
}

describe('AttachmentFieldComponent', () => {
  let announce: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    announce = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        { provide: ReferenceStore, useValue: fakeReference() },
        { provide: LiveAnnouncer, useValue: { announce } },
      ],
    });
  });

  const render = async (setup: (host: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    const host = fixture.componentInstance;
    const choose = async (...files: File[]) => {
      host.field().choose(files);
      await fixture.whenStable();
    };
    return { fixture, host, root, choose };
  };

  const text = (root: HTMLElement, selector: string) => root.querySelector(selector)?.textContent?.trim() ?? null;

  it('takes the accepted types and the size limit from ReferenceStore (no literal limits)', async () => {
    const { root } = await render();
    expect((root.querySelector('input[type="file"]') as HTMLInputElement).accept).toBe('application/pdf,image/png');
    expect(text(root, '.py-attachment-field__helper')).toBe('PDF, JPG or PNG, up to 5 MB');
    expect(text(root, '.py-attachment-field__choose')).toBe('Choose file…');
    expect(root.querySelector('[role="group"]')?.getAttribute('aria-describedby'))
      .toBe(root.querySelector('.py-attachment-field__helper')!.id);
  });

  it('keeps a valid file and shows its name and size; a new choice replaces it (D-14)', async () => {
    const { host, root, choose } = await render();
    expect(host.field().valid()).toBe(false);
    await choose(PDF);
    expect(host.files()).toEqual([PDF]);
    expect(text(root, '.py-attachment-field__file')).toBe('estimate-northside.pdf · 2.0 MB');
    expect(host.field().valid()).toBe(true);
    await choose(PNG);
    expect(host.files()).toEqual([PNG]);
  });

  it('refuses a wrong type or an oversize file with mirror.DOCUMENT_TYPE_NOT_ALLOWED.Detail, announced politely', async () => {
    const { host, root, choose } = await render();
    await choose(GIF);
    expect(host.files()).toEqual([]);
    expect(text(root, '.py-attachment-field__error')).toBe('Only PDF, JPG or PNG up to 10 MB.');
    expect(announce).toHaveBeenCalledWith('Only PDF, JPG or PNG up to 10 MB.', 'polite');
    expect(root.querySelector('[role="group"]')?.getAttribute('aria-describedby'))
      .toBe(root.querySelector('.py-attachment-field__error')!.id);
    await choose(PDF);
    expect(root.querySelector('.py-attachment-field__error')).toBeNull();
    await choose(BIG);
    expect(host.files()).toEqual([PDF]); // the refused file never replaces the valid one
    expect(text(root, '.py-attachment-field__error')).toBe('Only PDF, JPG or PNG up to 10 MB.');
  });

  it('in multiple mode shows "{n} of {max} documents" and refuses a file beyond the limit, keeping the chosen ones (H49)', async () => {
    const { host, root, choose } = await render((h) => h.multiple.set(true));
    expect(text(root, '.py-attachment-field__count')).toBe('0 of 2 documents');
    await choose(PDF, PNG);
    expect(text(root, '.py-attachment-field__count')).toBe('2 of 2 documents');
    await choose(PNG2);
    expect(host.files()).toEqual([PDF, PNG]);
    expect(text(root, '.py-attachment-field__error')).toBe('Attach up to 2 documents per message.');
    expect(announce).toHaveBeenCalledWith('Attach up to 2 documents per message.', 'polite');
  });

  it('in multiple mode each file can be removed by a named button', async () => {
    const { host, root, choose } = await render((h) => h.multiple.set(true));
    await choose(PDF, PNG);
    const remove = root.querySelectorAll('.py-attachment-field__remove');
    expect(remove[0].getAttribute('aria-label')).toBe('Remove estimate-northside.pdf');
    (remove[0] as HTMLButtonElement).click();
    expect(host.files()).toEqual([PNG]);
  });

  it('the choose button opens the file chooser and is focusable for the error summary', async () => {
    const { host, root } = await render();
    const picker = root.querySelector('input[type="file"]') as HTMLInputElement;
    const click = vi.spyOn(picker, 'click').mockImplementation(() => undefined);
    (root.querySelector('.py-attachment-field__choose') as HTMLButtonElement).click();
    expect(click).toHaveBeenCalledTimes(1);
    host.field().focus();
    expect(document.activeElement).toBe(root.querySelector('.py-attachment-field__choose'));
  });
});
