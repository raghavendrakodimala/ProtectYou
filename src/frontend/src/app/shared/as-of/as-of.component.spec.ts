import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AsOfComponent } from './as-of.component';

@Component({
  standalone: true,
  imports: [AsOfComponent],
  template: '<app-as-of [asOf]="asOf()" (refresh)="refreshed = refreshed + 1" />',
})
class Host {
  readonly asOf = signal('2026-12-15T10:42:31Z');
  refreshed = 0;
}

@Component({
  standalone: true,
  imports: [AsOfComponent],
  template: '<app-as-of [asOf]="asOf()" textKey="common.asOf.loaded" />',
})
class LoadedHost {
  readonly asOf = signal('2026-12-15T10:42:31Z');
}

describe('AsOfComponent', () => {
  it('shows the as-of instant in UTC with its label and names the Refresh button with it (ui-spec §3.4)', async () => {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.py-as-of__text')?.textContent).toBe('As of 15 Dec 2026, 10:42 UTC');
    const button = root.querySelector('button')!;
    expect(button.getAttribute('aria-label')).toBe('Refresh, last refreshed 15 Dec 2026, 10:42 UTC');
    expect(button.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('emits refresh when the button is pressed, and follows a new asOf', async () => {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector('button')!.click();
    expect(fixture.componentInstance.refreshed).toBe(1);
    fixture.componentInstance.asOf.set('2026-12-15T23:59:00Z');
    await fixture.whenStable();
    expect(root.querySelector('.py-as-of__text')?.textContent).toBe('As of 15 Dec 2026, 23:59 UTC');
  });

  it('with textKey common.asOf.loaded reads "Loaded {time} UTC" and keeps the Refresh name (A-T9.11 G4)', async () => {
    const fixture = TestBed.createComponent(LoadedHost);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.py-as-of__text')?.textContent).toBe('Loaded 15 Dec 2026, 10:42 UTC');
    expect(root.querySelector('button')!.getAttribute('aria-label')).toBe('Refresh, last refreshed 15 Dec 2026, 10:42 UTC');
  });
});
