import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ClaimSearchComponent, normalizeClaimNumber } from './claim-search.component';

@Component({
  standalone: true,
  imports: [ClaimSearchComponent],
  template: '<app-claim-search (claimSearch)="searched.push($event)" />',
})
class Host {
  readonly searched: string[] = [];
}

async function render() {
  const fixture = TestBed.createComponent(Host);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const input = root.querySelector('input')!;
  const type = async (value: string) => {
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  const submit = async () => {
    root.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  };
  return { fixture, root, input, type, submit };
}

describe('normalizeClaimNumber (LD-01)', () => {
  it.each([
    ['uk-mot-000123', 'UK-MOT-000123'],
    ['  UK-MOT-000123  ', 'UK-MOT-000123'],
    ['\tus-prp-999999\n', 'US-PRP-999999'],
  ])('normalizes %j to %s (trim, upper case)', (raw, expected) => {
    expect(normalizeClaimNumber(raw)).toBe(expected);
  });
});

describe('ClaimSearchComponent (S-07)', () => {
  it('is a search landmark with the visible label "Find claim", the accessible name and the format placeholder', async () => {
    const { root, input } = await render();
    const form = root.querySelector('form')!;
    expect(form.getAttribute('role')).toBe('search');
    const label = root.querySelector('label')!;
    expect(label.textContent?.trim()).toBe('Find claim');
    expect(label.getAttribute('for')).toBe(input.id);
    expect(input.getAttribute('aria-label')).toBe('Find claim by number');
    expect(input.getAttribute('placeholder')).toBe('e.g. UK-MOT-000123');
    const button = root.querySelector('button[type="submit"]')!;
    expect(button.getAttribute('aria-labelledby')).toBe(label.id);
    expect(button.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('emits the normalized number on submit (Enter or the search button), ignoring case and surrounding spaces', async () => {
    const { fixture, type, submit } = await render();
    await type('  uk-mot-000123 ');
    await submit();
    expect(fixture.componentInstance.searched).toEqual(['UK-MOT-000123']);
  });

  it('emits nothing for an empty or blank entry', async () => {
    const { fixture, type, submit } = await render();
    await submit();
    await type('   ');
    await submit();
    expect(fixture.componentInstance.searched).toEqual([]);
  });

  it('ignores the native bubbling "search" DOM event of the input (regression: the Event was routed as the claim number)', async () => {
    const { fixture, input, type } = await render();
    await type('uk-mot-000123');
    input.dispatchEvent(new Event('search', { bubbles: true }));
    await fixture.whenStable();
    expect(fixture.componentInstance.searched).toEqual([]);
  });
});
