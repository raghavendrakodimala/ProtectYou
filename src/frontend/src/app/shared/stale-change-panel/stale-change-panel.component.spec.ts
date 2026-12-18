import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Refusal } from '../../core/models/problem';
import { StaleChangePanelComponent } from './stale-change-panel.component';

const STALE: Refusal = {
  code: 'STALE_VERSION',
  status: 412,
  detail: 'Updated by Adjuster A at 10:15 UTC. Review the changes and try again.',
  traceId: '00-aa-bb-01',
  extensions: { currentVersion: 8, changedBy: { id: 'a', displayName: 'Adjuster A' }, changedAt: '2026-12-15T10:15:00Z' },
};

/** A dialog body: the panel above a field the user has typed into (ui-spec §3.3, F-07). */
@Component({
  standalone: true,
  imports: [StaleChangePanelComponent],
  template: `
    @if (stale(); as stale) {
      <app-stale-change-panel
        [refusal]="stale"
        [noLongerAvailable]="noLongerAvailable()"
        [dismissible]="dismissible()"
        [focusOnShow]="true"
        (reload)="reloads = reloads + 1"
        (dismissed)="dismissals = dismissals + 1"
      />
    }
    <textarea class="reason" [value]="reason()" (input)="reason.set($any($event.target).value)"></textarea>
  `,
})
class Host {
  readonly stale = signal<Refusal | null>(STALE);
  readonly noLongerAvailable = signal(false);
  readonly dismissible = signal(false);
  readonly reason = signal('');
  reloads = 0;
  dismissals = 0;
}

describe('StaleChangePanelComponent (D-22)', () => {
  const render = async (setup: (host: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, root, panel: () => root.querySelector('[role="alert"]') as HTMLElement | null };
  };

  it('shows the STALE_VERSION detail verbatim in a role="alert" block that takes focus', async () => {
    const { panel } = await render();
    expect(panel()!.querySelector('.py-stale-change__text')?.textContent).toBe(STALE.detail);
    expect(panel()!.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    expect(document.activeElement).toBe(panel());
  });

  it('"Reload claim" emits reload and the typed input is kept', async () => {
    const { fixture, host, root, panel } = await render();
    const reason = root.querySelector('textarea.reason') as HTMLTextAreaElement;
    reason.value = 'Need police report for theft';
    reason.dispatchEvent(new Event('input'));
    const button = panel()!.querySelector('.py-stale-change__reload') as HTMLButtonElement;
    expect(button.textContent?.trim()).toBe('Reload claim');
    button.click();
    expect(host.reloads).toBe(1);
    // The host reloads the claim; the action is still allowed, so it removes the panel.
    host.stale.set(null);
    await fixture.whenStable();
    expect(panel()).toBeNull();
    expect(host.reason()).toBe('Need police report for theft');
    expect((root.querySelector('textarea.reason') as HTMLTextAreaElement).value).toBe('Need police report for theft');
  });

  it('says the action is no longer available after a reload that removed it, with no second Reload', async () => {
    const { panel } = await render((h) => h.noLongerAvailable.set(true));
    expect(panel()!.querySelector('.py-stale-change__text')?.textContent)
      .toBe('This action is no longer available on the updated claim.');
    expect(panel()!.querySelector('.py-stale-change__reload')).toBeNull();
  });

  it('the optional Dismiss button is named "Dismiss" and emits dismissed', async () => {
    const { host, panel } = await render((h) => h.dismissible.set(true));
    const button = panel()!.querySelector('.py-stale-change__dismiss') as HTMLButtonElement;
    expect(button.getAttribute('aria-label')).toBe('Dismiss');
    button.click();
    expect(host.dismissals).toBe(1);
  });
});
