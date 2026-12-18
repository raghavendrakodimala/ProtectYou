import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { LengthRule } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ReasonFieldComponent, TextRule } from './reason-field.component';

/** Rules as E03 would give them; deliberately not the defaults, so a literal limit in the SPA would fail. */
const fakeReference = () => ({
  reasonRule: signal<LengthRule | undefined>({ min: 12, max: 40 }),
  noteTextRule: signal<LengthRule | undefined>({ min: 2, max: 20 }),
  messageTextRule: signal<LengthRule | undefined>({ min: 3, max: 30 }),
});

@Component({
  standalone: true,
  imports: [ReasonFieldComponent],
  template: `<app-reason-field label="common.dismiss" [rule]="rule()" [submitted]="submitted()" [(value)]="text" />`,
})
class Host {
  readonly rule = signal<TextRule>('reason');
  readonly submitted = signal(false);
  readonly text = signal('');
  readonly field = viewChild.required(ReasonFieldComponent);
}

describe('ReasonFieldComponent', () => {
  let reference: ReturnType<typeof fakeReference>;

  beforeEach(() => {
    reference = fakeReference();
    TestBed.configureTestingModule({ providers: [{ provide: ReferenceStore, useValue: reference }] });
  });

  const render = async (setup: (host: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    const textarea = root.querySelector('textarea') as HTMLTextAreaElement;
    const type = async (value: string) => {
      textarea.value = value;
      textarea.dispatchEvent(new Event('input'));
      await fixture.whenStable();
    };
    const leave = async () => {
      textarea.dispatchEvent(new Event('blur'));
      await fixture.whenStable();
    };
    return { fixture, host: fixture.componentInstance, root, textarea, type, leave };
  };

  const text = (root: HTMLElement, selector: string) => root.querySelector(selector)?.textContent?.trim() ?? null;

  it('reads the limits from ReferenceStore: helper "{min}–{max} characters" and counter "n / max" (no literal limits)', async () => {
    const { root, type } = await render();
    expect(text(root, 'mat-hint:not(.py-reason-field__counter)')).toBe('12–40 characters');
    expect(text(root, '.py-reason-field__counter')).toBe('0 / 40');
    await type('Need police report');
    expect(text(root, '.py-reason-field__counter')).toBe('18 / 40');
  });

  it('shows no error while typing, then mirror.REASON_LENGTH_INVALID.Detail after leaving the field', async () => {
    const { root, textarea, type, leave } = await render();
    await type('Short');
    expect(root.querySelector('mat-error')).toBeNull();
    await leave();
    expect(text(root, 'mat-error')).toBe('Give a reason of 12–40 characters.');
    expect(textarea.getAttribute('aria-invalid')).toBe('true');
    const describedBy = textarea.getAttribute('aria-describedby') ?? '';
    expect(describedBy).toContain(root.querySelector('mat-error')!.id);
  });

  it('shows the error on submit without leaving the field, and clears it once the text is inside the rule', async () => {
    const { fixture, host, root, type } = await render();
    expect(host.field().valid()).toBe(false);
    host.submitted.set(true);
    await fixture.whenStable();
    expect(text(root, 'mat-error')).toBe('Give a reason of 12–40 characters.');
    await type('Need police report for theft');
    expect(root.querySelector('mat-error')).toBeNull();
    expect(host.field().valid()).toBe(true);
    expect(host.text()).toBe('Need police report for theft');
  });

  it('counts the length as the server does: the maximum is accepted and one more is refused', async () => {
    const { host, type } = await render();
    await type('x'.repeat(40));
    expect(host.field().valid()).toBe(true);
    await type('x'.repeat(41));
    expect(host.field().valid()).toBe(false);
  });

  it('notes and messages use their own rule and mirror.TEXT_LENGTH_INVALID.Detail', async () => {
    const { fixture, host, root, leave } = await render((h) => h.rule.set('noteText'));
    expect(text(root, '.py-reason-field__counter')).toBe('0 / 20');
    await leave();
    expect(text(root, 'mat-error')).toBe('Write 2–20 characters.');
    host.rule.set('messageText');
    await fixture.whenStable();
    expect(text(root, 'mat-error')).toBe('Write 3–30 characters.');
  });

  it('announces the counter politely only from 90% of the limit', async () => {
    const { root, type } = await render();
    const live = root.querySelector('.py-reason-field__live') as HTMLElement;
    await type('x'.repeat(35));
    expect(live.textContent).toBe('');
    await type('x'.repeat(36));
    expect(live.textContent).toBe('36 / 40');
  });

  it('before E03 has loaded the field is not valid and shows no message or limits', async () => {
    reference.reasonRule.set(undefined);
    const { host, root, leave } = await render();
    await leave();
    expect(host.field().valid()).toBe(false);
    expect(root.querySelector('mat-error')).toBeNull();
    expect(root.querySelector('mat-hint')).toBeNull();
  });

  it('is required and focusable for the error summary', async () => {
    const { host, textarea } = await render();
    expect(textarea.required).toBe(true);
    host.field().focus();
    expect(document.activeElement).toBe(textarea);
  });
});
