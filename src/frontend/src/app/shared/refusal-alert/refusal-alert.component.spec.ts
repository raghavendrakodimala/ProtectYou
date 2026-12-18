import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MessageKey } from '../../core/i18n/message-key';
import { ClaimAction } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';
import { RefusalAlertAction, RefusalAlertComponent, allowedActionsOf, checkAgainAction } from './refusal-alert.component';

const refusal = (code: string, detail: string, extensions: Record<string, unknown> = {}, status = 409): Refusal => ({
  code, status, detail, traceId: '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01', extensions,
});

const NOT_ASSIGNEE = refusal('NOT_ASSIGNEE',
  'Only Adjuster A can do this. You can take over the claim with a reason, or add notes, messages and documents.', {}, 403);
const INVALID_TRANSITION = refusal('INVALID_TRANSITION', "That step isn't allowed from InAssessment.",
  { status: 'InAssessment', allowedActions: ['AskForInformation', 'Approve', 'SetReserve'] });
const RATE_LIMITED = refusal('RATE_LIMITED', 'Too many requests. Wait a moment and try again.', {}, 429);

@Component({
  standalone: true,
  imports: [RefusalAlertComponent],
  template: `
    <app-refusal-alert
      [refusal]="refusal()"
      [fallback]="fallback()"
      [action]="action()"
      [showReference]="showReference()"
      [dismissible]="dismissible()"
      [focusOnShow]="focusOnShow()"
      (takeOver)="takeOvers = takeOvers + 1"
      (allowedActionsChange)="allowed.push($event)"
      (dismissed)="dismissals = dismissals + 1"
    />
  `,
})
class Host {
  readonly refusal = signal<Refusal | null>(null);
  readonly fallback = signal<MessageKey | null>(null);
  readonly action = signal<RefusalAlertAction | null>(null);
  readonly showReference = signal(false);
  readonly dismissible = signal(false);
  readonly focusOnShow = signal(false);
  takeOvers = 0;
  dismissals = 0;
  readonly allowed: (readonly ClaimAction[])[] = [];
}

describe('RefusalAlertComponent', () => {
  const render = async (setup: (host: Host) => void) => {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, root, alert: () => root.querySelector('[role="alert"]') as HTMLElement | null };
  };

  it('shows the server detail verbatim in a role="alert" live region with an aria-hidden icon (NFR-03, §9.3)', async () => {
    const { alert } = await render((h) => h.refusal.set(NOT_ASSIGNEE));
    expect(alert()).not.toBeNull();
    expect(alert()!.querySelector('.py-refusal-alert__text')?.textContent).toBe(NOT_ASSIGNEE.detail);
    expect(alert()!.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('renders nothing without a refusal or a fallback, and the fallback text when there is no typed refusal', async () => {
    const { fixture, host, alert } = await render(() => undefined);
    expect(alert()).toBeNull();
    host.fallback.set('common.outcomeUnknown');
    await fixture.whenStable();
    expect(alert()!.querySelector('.py-refusal-alert__text')?.textContent).toBe('Outcome not known yet.');
  });

  it('without an action renders exactly as before: no action button and no reference line', async () => {
    const { alert } = await render((h) => h.refusal.set(INVALID_TRANSITION));
    expect(alert()!.querySelectorAll('button').length).toBe(0);
    expect(alert()!.querySelector('.py-refusal-alert__reference')).toBeNull();
  });

  it('offers the "Take over…" next step only for NOT_ASSIGNEE', async () => {
    const { fixture, host, alert } = await render((h) => h.refusal.set(NOT_ASSIGNEE));
    const button = alert()!.querySelector('.py-refusal-alert__take-over') as HTMLButtonElement;
    expect(button.textContent?.trim()).toBe('Take over…');
    button.click();
    expect(host.takeOvers).toBe(1);
    host.refusal.set(RATE_LIMITED);
    await fixture.whenStable();
    expect(alert()!.querySelector('.py-refusal-alert__take-over')).toBeNull();
  });

  it('emits extensions.allowedActions of an INVALID_TRANSITION refusal so the host re-renders its action bar', async () => {
    const { host } = await render((h) => h.refusal.set(INVALID_TRANSITION));
    expect(host.allowed).toEqual([['AskForInformation', 'Approve', 'SetReserve']]);
    expect(allowedActionsOf(NOT_ASSIGNEE)).toBeNull();
    expect(allowedActionsOf(refusal('INVALID_TRANSITION', 'x'))).toBeNull();
  });

  it('with the read "Check again" action shows the common.checkAgain label, runs the callback and shows the reference (H54-8, R1-9)', async () => {
    const reload = vi.fn();
    const { alert } = await render((h) => {
      h.refusal.set(RATE_LIMITED);
      h.action.set(checkAgainAction(reload));
    });
    const button = alert()!.querySelector('.py-refusal-alert__action') as HTMLButtonElement;
    expect(button.textContent?.trim()).toBe('Check again');
    expect(reload).not.toHaveBeenCalled(); // never runs by itself
    button.click();
    expect(reload).toHaveBeenCalledTimes(1);
    expect(alert()!.querySelector('.py-refusal-alert__reference')?.textContent)
      .toBe(`Reference: ${RATE_LIMITED.traceId}`);
  });

  it('shows the reference with showReference and leaves it out when the response carried no trace id', async () => {
    const { fixture, host, alert } = await render((h) => {
      h.refusal.set(refusal('INTERNAL_ERROR', 'Something went wrong.', {}, 500));
      h.showReference.set(true);
    });
    expect(alert()!.querySelector('.py-refusal-alert__reference')).not.toBeNull();
    host.refusal.set({ ...RATE_LIMITED, traceId: '' });
    await fixture.whenStable();
    expect(alert()!.querySelector('.py-refusal-alert__reference')).toBeNull();
  });

  it('the dismiss button is named "Dismiss" and emits dismissed', async () => {
    const { host, alert } = await render((h) => {
      h.refusal.set(RATE_LIMITED);
      h.dismissible.set(true);
    });
    const button = alert()!.querySelector('.py-refusal-alert__dismiss') as HTMLButtonElement;
    expect(button.getAttribute('aria-label')).toBe('Dismiss');
    button.click();
    expect(host.dismissals).toBe(1);
  });

  it('takes focus when shown with focusOnShow (dialogs, §9.3) and not otherwise', async () => {
    const first = await render((h) => h.refusal.set(RATE_LIMITED));
    expect(document.activeElement).not.toBe(first.alert());
    first.fixture.destroy();
    const second = await render((h) => {
      h.focusOnShow.set(true);
      h.refusal.set(NOT_ASSIGNEE);
    });
    expect(document.activeElement).toBe(second.alert());
  });
});
