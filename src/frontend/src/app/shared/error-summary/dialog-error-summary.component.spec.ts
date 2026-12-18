import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { DialogErrorSummaryComponent, DialogFieldError } from './dialog-error-summary.component';

@Component({
  standalone: true,
  imports: [DialogErrorSummaryComponent],
  template: `
    <app-dialog-error-summary [errors]="errors()" [attempt]="attempt()" />
    <input id="py-field-a" />
  `,
})
class Host {
  readonly errors = signal<readonly DialogFieldError[]>([]);
  readonly attempt = signal(0);
}

describe('DialogErrorSummaryComponent (ui-spec §9.7)', () => {
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  const render = async () => {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    return { fixture, host: fixture.componentInstance, root: fixture.nativeElement as HTMLElement };
  };

  it('renders nothing without errors', async () => {
    const { root } = await render();
    expect(root.querySelector('.py-error-summary')).toBeNull();
  });

  it('lists the errors with the count, takes focus on an attempt, and each link focuses its field', async () => {
    const { fixture, host, root } = await render();
    const field = () => root.querySelector('#py-field-a') as HTMLInputElement;
    host.errors.set([
      { id: 'py-field-a', text: 'First error', focus: () => field().focus() },
      { id: 'py-field-b', text: 'Second error', focus: () => undefined },
    ]);
    host.attempt.set(1);
    await fixture.whenStable();
    const summary = root.querySelector('.py-error-summary') as HTMLElement;
    expect(summary.getAttribute('role')).toBe('alert');
    expect(text(summary.querySelector('.py-error-summary__title'))).toBe('✕ 2 fields need attention');
    expect([...summary.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual(['#py-field-a', '#py-field-b']);
    await vi.waitFor(() => expect(document.activeElement).toBe(summary));
    (summary.querySelector('a') as HTMLAnchorElement).click();
    expect(document.activeElement).toBe(field());
  });

  it('counts one error in the singular form', async () => {
    const { fixture, host, root } = await render();
    host.errors.set([{ id: 'py-field-a', text: 'Only error', focus: () => undefined }]);
    await fixture.whenStable();
    expect(text(root.querySelector('.py-error-summary__title'))).toBe('✕ 1 field needs attention');
  });
});
