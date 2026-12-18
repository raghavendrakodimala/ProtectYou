import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FollowUpDateFieldComponent } from './follow-up-date-field.component';

@Component({
  standalone: true,
  imports: [FollowUpDateFieldComponent],
  template: `
    <app-follow-up-date-field fieldId="py-test-date" [minDate]="minDate()" [submitted]="submitted()" [(value)]="value" />
  `,
})
class Host {
  readonly minDate = signal('2026-12-15');
  readonly submitted = signal(false);
  readonly value = signal<string | null>(null);
  readonly field = viewChild.required(FollowUpDateFieldComponent);
}

// The field moved here from ask-for-information-dialog.component.ts (T9.14a); D-02 and D-18 specs cover it in place.
describe('FollowUpDateFieldComponent (ui-spec §9.7 "Dates")', () => {
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  const render = async (value: string | null = null) => {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.value.set(value);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, root, input: root.querySelector('input') as HTMLInputElement };
  };

  it('shows the value as "22 Dec 2026" with the helper naming business today, and no error before a submit', async () => {
    const { root, input } = await render('2026-12-22');
    expect(input.id).toBe('py-test-date');
    expect(input.value).toBe('22 Dec 2026');
    expect(text(root.querySelector('mat-hint'))).toBe('Today or later (today is 15 Dec 2026, UTC)');
    expect(root.querySelector('mat-error')).toBeNull();
  });

  it('a typed date is two-way bound as YYYY-MM-DD', async () => {
    const { fixture, host, input } = await render();
    input.value = '2026-12-20';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(host.value()).toBe('2026-12-20');
    expect(host.field().valid()).toBe(true);
  });

  it('after a submit, empty shows the Required mirror and a past date the FOLLOW_UP_DATE_IN_PAST mirror', async () => {
    const { fixture, host, root } = await render();
    host.submitted.set(true);
    await fixture.whenStable();
    expect(text(root.querySelector('mat-error'))).toBe('A follow-up date is required.');
    host.value.set('2026-12-14');
    await fixture.whenStable();
    expect(text(root.querySelector('mat-error'))).toBe('The follow-up date must be today or later.');
    expect(host.field().valid()).toBe(false);
  });

  it('focus() moves focus to the input', async () => {
    const { host, input } = await render();
    host.field().focus();
    expect(document.activeElement).toBe(input);
  });
});
