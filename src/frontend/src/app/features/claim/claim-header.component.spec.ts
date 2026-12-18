import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, Injector, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { Subject, firstValueFrom, of } from 'rxjs';
import { apiPaths } from '../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../core/command/idempotency';
import en from '../../core/i18n/messages/en.json';
import { ClaimAction, ClaimSummary, Closure, Money } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { problemInterceptor } from '../../core/session/problem.interceptor';
import { ClaimHeaderComponent, withoutTrailingFullStop } from './claim-header.component';
import { ClaimStore } from './claim.store';
import { ApproveDialogComponent } from './dialogs/approve-dialog.component';
import { AskForInformationDialogComponent } from './dialogs/ask-for-information-dialog.component';
import { BackToAssessmentDialogComponent } from './dialogs/back-to-assessment-dialog.component';
import { FollowUpDateDialogComponent } from './dialogs/follow-up-date-dialog.component';
import { CloseClaimDialogComponent } from './dialogs/close-claim-dialog.component';
import { ReopenDialogComponent } from './dialogs/reopen-dialog.component';
import { RequestPaymentDialogComponent } from './dialogs/request-payment-dialog.component';
import { SetReserveDialogComponent } from './dialogs/set-reserve-dialog.component';
import { TakeOverDialogComponent } from './dialogs/take-over-dialog.component';
import { AttachDocumentDialogComponent } from './dialogs/attach-document-dialog.component';
import { FileNoteDialogComponent } from './dialogs/file-note-dialog.component';
import { LogReplyDialogComponent } from './dialogs/log-reply-dialog.component';
import { RepairerMessageDialogComponent } from './dialogs/repairer-message-dialog.component';
import { ClaimDialogResult } from './dialogs/claim-command-dialog';
import { claimSummary } from '../../testing/claim-summary';
import { moneyStub } from '../../testing/reference-stub';

/** A dialog ref stand-in whose `afterClosed` the spec completes. */
function fakeRef(): { ref: MatDialogRef<never, never>; closed: Subject<void> } {
  const closed = new Subject<void>();
  return { ref: { afterClosed: () => closed.asObservable() } as unknown as MatDialogRef<never, never>, closed };
}

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const closure = (overrides: Partial<Closure>): Closure => ({
  outcome: 'Settled', declineReason: null, customerExplanation: null, text: null, duplicateOfClaimNumber: null,
  closedAt: '2026-12-14T16:05:00Z', ...overrides,
});

const closed = (c: Closure, allowedActions: ClaimAction[] = ['Reopen', 'AddFileNote']): ClaimSummary =>
  claimSummary({ status: 'Closed', outcome: c.outcome, closure: c, allowedActions });

/** E03 stand-in: GBP has 2 minor units; one decline reason label; the text rules the dialogs read. */
const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  declineReasonLabel: (code: string) => (code === 'NOT_COVERED' ? 'Loss not covered by the policy' : code),
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
};

@Component({
  standalone: true,
  imports: [ClaimHeaderComponent],
  template: `<app-claim-header [summary]="summary()" [allowedActions]="allowed()" [flags]="summary().flags"
    [viewOnly]="viewOnly()" [loadedAt]="loadedAt()" (action)="actions.push($event)" (reload)="reloads = reloads + 1" />`,
})
class Host {
  readonly summary = signal(claimSummary());
  readonly viewOnly = signal(false);
  readonly loadedAt = signal<string | null>('2026-12-15T10:42:00Z');
  readonly allowed = signal<ReadonlySet<ClaimAction>>(new Set(claimSummary().allowedActions));
  actions: ClaimAction[] = [];
  reloads = 0;
}

describe('ClaimHeaderComponent (S-08 header, action bar, §3.2)', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
        ClaimStore,
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    TestBed.inject(HttpTestingController).verify();
  });

  const render = async (summary: ClaimSummary, setup: (host: Host) => void = () => undefined) => {
    // The page's store holds the same claim (the version sent by the header's one-click commands).
    TestBed.inject(ClaimStore).applyCommandResult(summary);
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.summary.set(summary);
    fixture.componentInstance.allowed.set(new Set(summary.allowedActions));
    setup(fixture.componentInstance);
    await fixture.whenStable();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };
  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const facts = (root: HTMLElement) => [...root.querySelectorAll('.py-claim-header__facts div')]
    .map((d) => `${text(d.querySelector('dt'))} ${text(d.querySelector('dd'))}`).join(' ');
  const buttonLabels = (root: HTMLElement) =>
    [...root.querySelectorAll('.py-claim-header__actions button')].map((b) => text(b));

  it('shows the claim number as h1, status, line · market · currency, the facts, the flags and "Loaded … UTC"', async () => {
    const { root, fixture } = await render(claimSummary());
    expect(text(root.querySelector('h1'))).toBe('UK-MOT-000123');
    expect(text(root.querySelector('app-status-chip'))).toContain('Approved');
    expect(text(root.querySelector('.py-claim-header__line'))).toBe('Motor · UK · GBP');
    expect(facts(root)).toBe('Assignee Adjuster A Follow-up 20 Dec 2026 Age 10 days Reopened 0 Claimant Jane Doe');
    expect(root.querySelector('app-flag-chips ul')?.getAttribute('aria-label')).toBe('Flags: Coverage alert, Reply owed');
    expect(text(root.querySelector('.py-as-of__text'))).toBe('Loaded 15 Dec 2026, 10:42 UTC');
    (root.querySelector('app-as-of button') as HTMLButtonElement).click();
    expect(fixture.componentInstance.reloads).toBe(1);
    expect(root.querySelector('.py-claim-header__view-only')).toBeNull();
  });

  for (const [days, age] of [[1, '1 day'], [2, '2 days']] as const) {
    it(`shows the claim age in its plural form for ${days} (design C2, ui-spec §9.8)`, async () => {
      const { root } = await render(claimSummary({ ageDays: days }));
      expect(facts(root)).toContain(`Age ${age} Reopened`);
    });
  }

  it('shows "Unassigned" (no dash) and a hidden-from-readers "—" plus hidden "None" for no follow-up date', async () => {
    const { root } = await render(claimSummary({ status: 'Lodged', assignee: null, followUpDate: null, allowedActions: ['PickUp'] }));
    const [assignee, followUp] = [...root.querySelectorAll('.py-claim-header__facts dd')];
    expect(text(assignee)).toBe(en.claim.header.unassigned);
    expect(en.claim.header.unassigned).toBe('Unassigned');
    const dash = followUp.querySelector('[aria-hidden="true"]');
    expect(text(dash)).toBe(en.claim.header.noFollowUp);
    expect(text(followUp.querySelector('.py-visually-hidden'))).toBe(en.claim.header.followUpNone);
    expect(en.claim.header.followUpNone).toBe('None');
    // What a screen reader gets: the dash is hidden, so the fact reads "Follow-up, None".
    const spoken = followUp.cloneNode(true) as HTMLElement;
    spoken.querySelectorAll('[aria-hidden="true"]').forEach((e) => e.remove());
    expect(text(spoken)).toBe('None');
  });

  it('a follow-up date shows the date only, with no hidden "None"', async () => {
    const { root } = await render(claimSummary());
    const followUp = root.querySelectorAll('.py-claim-header__facts dd')[1];
    expect(text(followUp)).toBe('20 Dec 2026');
    expect(followUp.querySelector('.py-visually-hidden')).toBeNull();
  });

  it('⋮ holds only "Back to assessment…", even when Take over and Reopen are allowed (ui-spec S-08 follow-up)', async () => {
    const { root, fixture } = await render(claimSummary({
      allowedActions: ['BackToAssessment', 'TakeOver', 'Reopen', 'SetReserve', 'AddFileNote'],
    }));
    (root.querySelector('.py-claim-header__more') as HTMLButtonElement).click();
    await fixture.whenStable();
    const items = [...document.querySelectorAll('.mat-mdc-menu-panel [mat-menu-item]')];
    expect(items.map((i) => text(i))).toEqual([en.claim.header.backToAssessment]);
    expect(en.claim.header.backToAssessment).toBe('Back to assessment…');
    // Take over… stays in the non-assignee line; Reopen… is never in ⋮ or the action bar.
    expect(root.querySelector('.py-claim-header__non-assignee .py-action-TakeOver')).not.toBeNull();
    expect(root.querySelector('.py-claim-header__actions .py-action-TakeOver')).toBeNull();
    expect(root.querySelector('.py-claim-header__actions .py-action-Reopen')).toBeNull();
  });

  it('renders no ⋮ when Back to assessment is not allowed (§3.2 rule 1)', async () => {
    const { root } = await render(claimSummary({ allowedActions: ['TakeOver', 'SetReserve', 'AddFileNote'] }));
    expect(root.querySelector('.py-claim-header__more')).toBeNull();
  });

  it('renders exactly the allowed actions, in the ui-spec order (FR-07)', async () => {
    const summary = claimSummary({ allowedActions: ['AddFileNote', 'SetReserve', 'Approve', 'CloseDeclined', 'BackToAssessment'] });
    const { root } = await render(summary);
    expect(buttonLabels(root)).toEqual(['Approve', 'Set reserve', 'Close claim arrow_drop_down', 'more_vert', 'Add file note']);
    expect(root.querySelector('.py-claim-header__more')?.getAttribute('aria-label')).toBe('More actions');
    expect(root.querySelector('.py-claim-header__actions')?.getAttribute('aria-label')).toBe('Claim actions');
    // T9.18: Add file note now opens D-17 ('T9.18 appends'); the buttons still emitted are covered by
    // 'the transfer page action is still emitted'.
    expect(root.querySelector('.py-action-PickUp')).toBeNull();
    expect(root.querySelector('.py-action-RequestIndemnityPayment')).toBeNull();
  });

  it('the Manager sees "View only" and no action buttons at all (AC-04.1)', async () => {
    const { root } = await render(claimSummary({ allowedActions: ['AddFileNote', 'SetReserve', 'TakeOver'] }),
      (host) => host.viewOnly.set(true));
    expect(text(root.querySelector('.py-claim-header__view-only'))).toBe('View only');
    expect(root.querySelector('.py-claim-header__actions')).toBeNull();
    expect(root.querySelector('.py-claim-header__non-assignee')).toBeNull();
    expect([...root.querySelectorAll('button')].filter((b) => !b.closest('app-as-of'))).toEqual([]);
  });

  it('a non-assignee sees the information line with Take over… (§3.2 rule 2)', async () => {
    const { root, fixture } = await render(claimSummary({ allowedActions: ['TakeOver', 'AddFileNote'] }));
    expect(text(root.querySelector('.py-claim-header__non-assignee p'))).toBe('Assigned to Adjuster A. Only Adjuster A can change status, ' +
      'reserves, follow-up date or payments. You can take over the claim with a reason, or add notes, messages and documents.');
    const takeOver = root.querySelector('.py-action-TakeOver') as HTMLButtonElement;
    expect(text(takeOver)).toBe('Take over…');
    const open = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(fakeRef().ref);
    takeOver.click();
    // T9.15: D-08 opens through its helper, with the header's injector (R5-2); nothing is emitted.
    expect(open).toHaveBeenCalledWith(TestBed.inject(MatDialog), { injector: expect.anything() });
    expect(fixture.componentInstance.actions).toEqual([]);
  });

  it('a Close menu outcome opens D-05 through its helper with that outcome preselected (T9.15)', async () => {
    const { root, fixture } = await render(claimSummary({ allowedActions: ['CloseDeclined', 'CloseWithdrawn'] }));
    const { ref, closed } = fakeRef();
    const open = vi.spyOn(CloseClaimDialogComponent, 'open').mockReturnValue(ref);
    (root.querySelector('.py-claim-header__close') as HTMLButtonElement).click();
    await fixture.whenStable();
    (document.querySelector('.py-action-CloseWithdrawn') as HTMLButtonElement).click();
    expect(open).toHaveBeenCalledWith(TestBed.inject(MatDialog), { injector: expect.anything(), outcome: 'Withdrawn' });
    expect(fixture.componentInstance.actions).toEqual([]);
    // The menu item that opened D-05 (the captured trigger) leaves the DOM with the menu (condition wait).
    await vi.waitFor(() => {
      TestBed.tick();
      expect(document.querySelector('.py-action-CloseWithdrawn')).toBeNull();
    });
    // Focus left on the page body after the dialog closes goes to the Close menu button, still shown.
    (document.activeElement as HTMLElement | null)?.blur();
    closed.next();
    await fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('.py-claim-header__close'));
  });

  it('when the trigger has gone after the dialog closes, focus moves to the claim h1 (ui-spec §5)', async () => {
    const { root, fixture } = await render(claimSummary({ allowedActions: ['TakeOver', 'AddFileNote'] }));
    const { ref, closed } = fakeRef();
    vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(ref);
    (root.querySelector('.py-action-TakeOver') as HTMLButtonElement).click();
    fixture.componentInstance.allowed.set(new Set(['SetReserve']));
    await fixture.whenStable();
    (document.activeElement as HTMLElement | null)?.blur();
    closed.next();
    await fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('h1'));
    expect(root.querySelector('h1')?.getAttribute('tabindex')).toBe('-1');
  });

  it('the claim h1 carries tabindex="-1" in the template, before any dialog has opened (T9.15b)', async () => {
    const { root } = await render(claimSummary());
    expect(root.querySelector('h1')?.getAttribute('tabindex')).toBe('-1');
  });

  it('shows the H51 warning with icon and hidden "Warning:" text, never colour alone (LLD-2.7)', async () => {
    const { root } = await render(claimSummary({ excessNotYetDeducted: GBP('500.00') }));
    const warning = root.querySelector('.py-claim-header__warning')!;
    expect(text(warning.querySelector('span:last-child'))).toBe(
      'Excess GBP 500.00 not yet deducted. It comes off the next Indemnity payment or a retry.');
    expect(warning.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    expect(text(warning.querySelector('.py-visually-hidden'))).toBe('Warning:');
  });

  it('shows the S4 advisory chip with icon and text after the flags when the server sets it (US-69, AC-69.6)', async () => {
    const { root } = await render(claimSummary({ surveyorAdvisory: true }));
    const chip = root.querySelector('app-advisory-chip .py-chip--advisory')!;
    expect(text(chip.querySelector('.py-chip__text'))).toBe('Advisory: Surveyor required (IN motor)');
    expect(chip.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
    const row = root.querySelector('.py-claim-header__flags')!;
    expect(row.querySelector('app-flag-chips')!.compareDocumentPosition(row.querySelector('app-advisory-chip')!)
      & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('shows no advisory chip when the server does not set it, and the flag chips are unchanged', async () => {
    const { root } = await render(claimSummary());
    expect(root.querySelector('app-advisory-chip')).toBeNull();
    expect(root.querySelectorAll('app-flag-chips li')).toHaveLength(2);
  });

  it('shows no H51 warning when the server sends none', async () => {
    const { root } = await render(claimSummary());
    expect(root.querySelector('.py-claim-header__warning')).toBeNull();
  });

  describe('closed banner (FR-22, AC-11.3; H55, R4-1)', () => {
    const banner = (root: HTMLElement) => text(root.querySelector('.py-claim-header__closed-text'));

    it('Settled: "Closed · Settled on 14 Dec 2026." (UTC date of closedAt), no close reason, final paid', async () => {
      const { root, fixture } = await render(closed(closure({ outcome: 'Settled', closedAt: '2026-12-14T23:59:59Z' })));
      expect(banner(root)).toBe('Closed · Settled on 14 Dec 2026. Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00.');
      const reopen = root.querySelector('.py-action-Reopen') as HTMLButtonElement;
      expect(text(reopen)).toBe('Reopen…');
      const open = vi.spyOn(ReopenDialogComponent, 'open').mockReturnValue(fakeRef().ref);
      reopen.click();
      // T9.15: D-07 opens through its helper (R5-2); nothing is emitted.
      expect(open).toHaveBeenCalledWith(TestBed.inject(MatDialog), { injector: expect.anything() });
      expect(fixture.componentInstance.actions).toEqual([]);
    });

    it('Declined: the E03 decline reason label and the customer explanation', async () => {
      const { root } = await render(closed(closure({
        outcome: 'Declined', declineReason: 'NOT_COVERED', customerExplanation: '  The damage was there before the policy started. ',
      })));
      expect(banner(root)).toBe('Closed · Declined on 14 Dec 2026. Close reason: Loss not covered by the policy. ' +
        'The damage was there before the policy started. Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00.');
    });

    it('Declined: an explanation without a trailing "." gets the template\'s one full stop (C1)', async () => {
      const { root } = await render(closed(closure({
        outcome: 'Declined', declineReason: 'NOT_COVERED', customerExplanation: 'The damage was there before the policy started',
      })));
      expect(banner(root)).toBe('Closed · Declined on 14 Dec 2026. Close reason: Loss not covered by the policy. ' +
        'The damage was there before the policy started. Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00.');
    });

    it('Declined: an explanation with a trailing "." renders one full stop, never ".." (C1)', async () => {
      const { root } = await render(closed(closure({
        outcome: 'Declined', declineReason: 'NOT_COVERED', customerExplanation: 'The damage was there before the policy started.',
      })));
      expect(banner(root)).toContain('The damage was there before the policy started. Final paid');
      expect(banner(root)).not.toContain('..');
    });

    it('Duplicate: closure.text ending in "." renders a single full stop', async () => {
      const { root } = await render(closed(closure({ outcome: 'Duplicate', text: 'Duplicate. ', duplicateOfClaimNumber: 'UK-MOT-000100' })));
      expect(banner(root)).toBe('Closed · Duplicate on 14 Dec 2026. Close reason: Duplicate. Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00.');
    });

    it('Withdrawn: closure.text without a full stop gets the template\'s one', async () => {
      const { root } = await render(closed(closure({ outcome: 'Withdrawn', text: 'Claimant withdrew by phone' })));
      expect(banner(root)).toContain('Close reason: Claimant withdrew by phone. Final paid');
    });

    it('an open claim has no banner', async () => {
      const { root } = await render(claimSummary());
      expect(root.querySelector('.py-claim-header__closed')).toBeNull();
    });
  });

  describe('T9.14 one-click commands (D-01, D-03) and status dialogs (D-02, D-04, D-06, D-18)', () => {
    const PROBLEM = { 'Content-Type': 'application/problem+json' };
    const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
      req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-1' },
        { status, statusText: 'Error', headers: PROBLEM });
    const lodged = () => claimSummary({
      status: 'Lodged', assignee: null, followUpDate: null, allowedActions: ['PickUp', 'AddFileNote'], version: 3,
    });
    const awaiting = () => claimSummary({ status: 'AwaitingInformation', allowedActions: ['RecordInformationReceived'] });
    const settle = async () => {
      for (let i = 0; i < 3; i++) {
        await new Promise((resolve) => setTimeout(resolve));
        TestBed.tick();
      }
    };
    const http = () => TestBed.inject(HttpTestingController);
    const pickUpUrl = apiPaths.pickUp('UK-MOT-000123');

    it('Pick up sends E23 with If-Match and a key, applies the response and shows the D-01 snackbar', async () => {
      const snack = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
      const { root, fixture } = await render(lodged());
      (root.querySelector('.py-action-PickUp') as HTMLButtonElement).click();
      await settle();
      const pickUp = root.querySelector('.py-action-PickUp') as HTMLButtonElement;
      expect(text(pickUp)).toBe('Saving…');
      expect(pickUp.disabled).toBe(true);
      const req = http().expectOne(pickUpUrl);
      expect(req.request.method).toBe('POST');
      expect(req.request.body).toBeNull();
      expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"3"');
      expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
      const picked = claimSummary({ status: 'InAssessment', version: 4, flags: ['NoReserveSet', 'NoFollowUpDate'] });
      req.flush(picked);
      await settle();
      expect(TestBed.inject(ClaimStore).summary()).toEqual(picked);
      expect(snack).toHaveBeenCalledWith('You picked up UK-MOT-000123. It is now In assessment and assigned to you.',
        undefined, { duration: 5000, politeness: 'polite' });
      expect(fixture.componentInstance.actions).toEqual([]);
    });

    it('Information received sends E25 and shows its snackbar', async () => {
      const snack = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
      const { root } = await render(awaiting());
      (root.querySelector('.py-action-RecordInformationReceived') as HTMLButtonElement).click();
      const req = http().expectOne(apiPaths.informationReceived('UK-MOT-000123'));
      expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"7"');
      req.flush(claimSummary({ status: 'InAssessment', version: 8 }));
      await settle();
      expect(snack).toHaveBeenCalledWith('Information received. UK-MOT-000123 is back In assessment.',
        undefined, { duration: 5000, politeness: 'polite' });
    });

    it('a stale refusal shows the banner under the action bar; Reload claim asks the page to reload and removes it (F-01)', async () => {
      const { root, fixture } = await render(lodged());
      (root.querySelector('.py-action-PickUp') as HTMLButtonElement).click();
      refuse(http().expectOne(pickUpUrl), 412, 'STALE_VERSION', 'Updated by Adjuster A at 10:15 UTC. Review the changes and try again.');
      await settle();
      const banner = root.querySelector('.py-claim-header__actions + app-stale-change-panel')!;
      expect(text(banner.querySelector('.py-stale-change__text'))).toBe(
        'Updated by Adjuster A at 10:15 UTC. Review the changes and try again.');
      expect(banner.querySelector('.py-stale-change__dismiss')?.getAttribute('aria-label')).toBe('Dismiss');
      (banner.querySelector('.py-stale-change__reload') as HTMLButtonElement).click();
      await settle();
      expect(fixture.componentInstance.reloads).toBe(1);
      expect(root.querySelector('app-stale-change-panel')).toBeNull();
    });

    it('another refusal shows the server detail verbatim until dismissed; NOT_ASSIGNEE offers Take over…', async () => {
      const { root, fixture } = await render(lodged());
      (root.querySelector('.py-action-PickUp') as HTMLButtonElement).click();
      refuse(http().expectOne(pickUpUrl), 403, 'NOT_ASSIGNEE', 'Only Adjuster A can change this claim.');
      await settle();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('Only Adjuster A can change this claim.');
      // T9.15b: the banner's "Take over…" opens D-08 directly, through its helper; nothing is emitted.
      const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(fakeRef().ref);
      (root.querySelector('.py-refusal-alert__take-over') as HTMLButtonElement).click();
      expect(takeOver).toHaveBeenCalledExactlyOnceWith(TestBed.inject(MatDialog), { injector: expect.anything() });
      expect(fixture.componentInstance.actions).toEqual([]);
      (root.querySelector('.py-refusal-alert__dismiss') as HTMLButtonElement).click();
      await settle();
      expect(root.querySelector('app-refusal-alert .py-refusal-alert')).toBeNull();
    });

    it('a 504 shows "Outcome not known yet." with Check status, which repeats with the same key (R1-14)', async () => {
      const { root } = await render(lodged());
      (root.querySelector('.py-action-PickUp') as HTMLButtonElement).click();
      const first = http().expectOne(pickUpUrl);
      const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
      refuse(first, 504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.');
      await settle();
      expect(text(root.querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
      expect(text(root.querySelector('.py-unknown-outcome__reference'))).toBe('Reference: trace-1');
      expect(root.textContent).not.toContain('The request took too long');
      expect((root.querySelector('.py-action-PickUp') as HTMLButtonElement).disabled).toBe(true);
      (root.querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
      const retry = http().expectOne(pickUpUrl);
      expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
      retry.flush(claimSummary({ status: 'InAssessment', version: 4 }));
      await settle();
      expect(TestBed.inject(ClaimStore).baseVersion()).toBe(4);
      expect(root.querySelector('.py-unknown-outcome')).toBeNull();
    });

    const dialogCases = [
      ['AskForInformation', AskForInformationDialogComponent],
      ['Approve', ApproveDialogComponent],
      ['SetFollowUpDate', FollowUpDateDialogComponent],
    ] as const;
    for (const [action, dialog] of dialogCases) {
      it(`${action} opens its dialog only through the static open helper, with an injector that reaches ClaimStore (R5-2)`, async () => {
        const open = vi.spyOn(dialog, 'open').mockReturnValue({ afterClosed: () => of(undefined) } as unknown as MatDialogRef<never>);
        const { root, fixture } = await render(claimSummary({ status: 'InAssessment', allowedActions: [action] }));
        (root.querySelector(`.py-action-${action}`) as HTMLButtonElement).click();
        expect(open).toHaveBeenCalledTimes(1);
        const [matDialog, data] = open.mock.calls[0] as [MatDialog, { injector: Injector }];
        expect(matDialog).toBe(TestBed.inject(MatDialog));
        expect(data.injector.get(ClaimStore)).toBe(TestBed.inject(ClaimStore));
        expect(fixture.componentInstance.actions).toEqual([]);
      });
    }

    it('⋮ "Back to assessment…" opens D-06 through its helper; Cancel closes it with no request', async () => {
      const open = vi.spyOn(BackToAssessmentDialogComponent, 'open');
      const { root, fixture } = await render(claimSummary({ allowedActions: ['BackToAssessment', 'SetReserve'] }));
      (root.querySelector('.py-claim-header__more') as HTMLButtonElement).click();
      await fixture.whenStable();
      (document.querySelector('.mat-mdc-menu-panel .py-action-BackToAssessment') as HTMLButtonElement).click();
      await settle();
      expect(open).toHaveBeenCalledTimes(1);
      expect(fixture.componentInstance.actions).toEqual([]);
      const dialog = document.querySelector('.cdk-overlay-container app-back-to-assessment-dialog')!;
      expect(text(dialog.querySelector('[mat-dialog-title]'))).toBe('Back to assessment UK-MOT-000123');
      const allClosed = firstValueFrom(TestBed.inject(MatDialog).afterAllClosed);
      (dialog.querySelector('.py-status-dialog__cancel') as HTMLButtonElement).click();
      await allClosed; // the dialog's exit animation has ended (gate stability ruling: a condition, not a fixed sleep)
      await settle();
      expect(TestBed.inject(MatDialog).openDialogs).toHaveLength(0);
    });

    it('when the dialog closes and its trigger has gone, focus moves to the claim h1 (ui-spec §5)', async () => {
      const closed = new Subject<undefined>();
      vi.spyOn(ApproveDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
      const { root, fixture } = await render(claimSummary({ status: 'InAssessment', allowedActions: ['Approve'] }));
      const approve = root.querySelector('.py-action-Approve') as HTMLButtonElement;
      approve.focus();
      approve.click();
      // The claim was approved: the Approve button is gone and focus was left on the page body.
      fixture.componentInstance.allowed.set(new Set());
      await settle();
      expect(root.querySelector('.py-action-Approve')).toBeNull();
      closed.next(undefined);
      await settle();
      const heading = root.querySelector('h1')!;
      expect(document.activeElement).toBe(heading);
      expect(heading.getAttribute('tabindex')).toBe('-1');
    });

    it('when focus went back to a trigger that is still there, it stays there', async () => {
      const closed = new Subject<undefined>();
      vi.spyOn(FollowUpDateDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
      const { root } = await render(claimSummary({ status: 'InAssessment', allowedActions: ['SetFollowUpDate'] }));
      const trigger = root.querySelector('.py-action-SetFollowUpDate') as HTMLButtonElement;
      trigger.focus();
      trigger.click();
      (document.activeElement as HTMLElement | null)?.blur(); // the CDK restore left focus on the body
      closed.next(undefined);
      await settle();
      expect(document.activeElement).toBe(trigger);
    });

    it('an INVALID_TRANSITION banner gives its allowed actions to ClaimStore.applyAllowedActions (code audit T9.14 F3)', async () => {
      const { root } = await render(lodged());
      (root.querySelector('.py-action-PickUp') as HTMLButtonElement).click();
      http().expectOne(pickUpUrl).flush(
        { type: 'about:blank', title: 'Title', status: 409, detail: "That step isn't allowed from In assessment.",
          code: 'INVALID_TRANSITION', traceId: 'trace-1', allowedActions: ['AddFileNote', 'TakeOver'] },
        { status: 409, statusText: 'Error', headers: PROBLEM });
      await settle();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe("That step isn't allowed from In assessment.");
      expect([...TestBed.inject(ClaimStore).allowedActions()]).toEqual(['AddFileNote', 'TakeOver']);
      expect(TestBed.inject(ClaimStore).baseVersion()).toBe(3);
    });

    it('a dialog closing with a next step is passed to openNextStep, which opens D-08 with the header\'s injector (R1-2)', async () => {
      const closed = new Subject<ClaimDialogResult | undefined>();
      vi.spyOn(ApproveDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
      const { ref } = fakeRef();
      const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(ref);
      const { root } = await render(claimSummary({ status: 'InAssessment', allowedActions: ['Approve'] }));
      (root.querySelector('.py-action-Approve') as HTMLButtonElement).click();
      expect(takeOver).not.toHaveBeenCalled();
      closed.next({ next: 'TakeOver' });
      await settle();
      expect(takeOver).toHaveBeenCalledExactlyOnceWith(TestBed.inject(MatDialog), { injector: expect.anything() });
    });

    describe('focus on chained dialogs (code audit T9.14a item 10, ui-spec §5)', () => {
      /** Stands in for focus inside an open dialog (the dialogs themselves are stubbed). */
      let inDialog: HTMLButtonElement;
      beforeEach(() => {
        inDialog = document.createElement('button');
        document.body.appendChild(inDialog);
      });
      afterEach(() => inDialog.remove());

      /** Approve (D-04) refused NOT_ASSIGNEE → "Take over…" → D-08; returns the D-08 close subject. */
      const chain = async () => {
        const approveClosed = new Subject<ClaimDialogResult | undefined>();
        vi.spyOn(ApproveDialogComponent, 'open')
          .mockReturnValue({ afterClosed: () => approveClosed } as unknown as MatDialogRef<never>);
        const takeOverClosed = new Subject<ClaimDialogResult | undefined>();
        const takeOver = vi.spyOn(TakeOverDialogComponent, 'open')
          .mockReturnValue({ afterClosed: () => takeOverClosed } as unknown as MatDialogRef<never>);
        const rendered = await render(claimSummary({ status: 'InAssessment', allowedActions: ['Approve'] }));
        const trigger = rendered.root.querySelector('.py-action-Approve') as HTMLButtonElement;
        trigger.focus();
        trigger.click();
        inDialog.focus(); // D-04 has taken focus
        approveClosed.next({ next: 'TakeOver' });
        await settle();
        expect(takeOver).toHaveBeenCalledTimes(1);
        // Focus never moves while a dialog is open: the first close was a next step.
        expect(document.activeElement).toBe(inDialog);
        return { ...rendered, trigger, takeOverClosed };
      };

      it('after NOT_ASSIGNEE → D-08 → success, focus lands on the trigger when it is still there', async () => {
        const { trigger, takeOverClosed } = await chain();
        inDialog.blur(); // D-08 closed and the CDK restore left focus on the body
        takeOverClosed.next(claimSummary({ status: 'InAssessment', version: 8, allowedActions: ['Approve'] }));
        await settle();
        expect(document.activeElement).toBe(trigger);
      });

      /** D-04 → "Set reserve" → D-09 → (refused NOT_ASSIGNEE) "Take over…" → D-08; returns the D-08 close subject. */
      const twoStepChain = async () => {
        const approveClosed = new Subject<ClaimDialogResult | undefined>();
        vi.spyOn(ApproveDialogComponent, 'open')
          .mockReturnValue({ afterClosed: () => approveClosed } as unknown as MatDialogRef<never>);
        const reserveClosed = new Subject<ClaimDialogResult | undefined>();
        const setReserve = vi.spyOn(SetReserveDialogComponent, 'open')
          .mockReturnValue({ afterClosed: () => reserveClosed } as unknown as MatDialogRef<never>);
        const takeOverClosed = new Subject<ClaimDialogResult | undefined>();
        const takeOver = vi.spyOn(TakeOverDialogComponent, 'open')
          .mockReturnValue({ afterClosed: () => takeOverClosed } as unknown as MatDialogRef<never>);
        const rendered = await render(claimSummary({ status: 'InAssessment', allowedActions: ['Approve'] }));
        const trigger = rendered.root.querySelector('.py-action-Approve') as HTMLButtonElement;
        trigger.focus();
        trigger.click();
        inDialog.focus(); // D-04 has taken focus
        approveClosed.next({ next: 'SetReserve', costType: 'Indemnity' });
        await settle();
        expect(setReserve).toHaveBeenCalledExactlyOnceWith(TestBed.inject(MatDialog), { injector: expect.anything(), costType: 'Indemnity' });
        expect(document.activeElement).toBe(inDialog); // D-09 is open: focus has not moved
        reserveClosed.next({ next: 'TakeOver' });
        await settle();
        expect(takeOver).toHaveBeenCalledTimes(1);
        expect(document.activeElement).toBe(inDialog); // D-08 is open: focus has not moved
        return { ...rendered, trigger, takeOverClosed };
      };

      it('two-step chain D-04 → D-09 → D-08: focus never leaves an open dialog, then lands on the trigger (T9.16.1)', async () => {
        const { trigger, takeOverClosed } = await twoStepChain();
        inDialog.blur();
        takeOverClosed.next(claimSummary({ status: 'InAssessment', version: 8, allowedActions: ['Approve'] }));
        await settle();
        expect(document.activeElement).toBe(trigger);
      });

      it('two-step chain D-04 → D-09 → D-08: on the claim h1 when the trigger has gone (T9.16.1)', async () => {
        const { root, fixture, takeOverClosed } = await twoStepChain();
        fixture.componentInstance.allowed.set(new Set());
        await settle();
        expect(document.activeElement).toBe(inDialog);
        inDialog.blur();
        takeOverClosed.next(claimSummary({ status: 'InAssessment', version: 8, allowedActions: [] }));
        await settle();
        expect(document.activeElement).toBe(root.querySelector('h1'));
      });

      it('after NOT_ASSIGNEE → D-08 → success, focus lands on the claim h1 when the trigger has gone', async () => {
        const { root, fixture, takeOverClosed } = await chain();
        fixture.componentInstance.allowed.set(new Set());
        await settle();
        expect(document.activeElement).toBe(inDialog); // still nothing moves while D-08 is open
        inDialog.blur();
        takeOverClosed.next(claimSummary({ status: 'InAssessment', version: 8, allowedActions: [] }));
        await settle();
        expect(document.activeElement).toBe(root.querySelector('h1'));
      });
    });

    it('a dialog closing with a summary opens no next dialog', async () => {
      const closed = new Subject<ClaimDialogResult | undefined>();
      vi.spyOn(ApproveDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
      const takeOver = vi.spyOn(TakeOverDialogComponent, 'open');
      const { root } = await render(claimSummary({ status: 'InAssessment', allowedActions: ['Approve'] }));
      (root.querySelector('.py-action-Approve') as HTMLButtonElement).click();
      closed.next(claimSummary({ status: 'Approved', version: 8 }));
      await settle();
      expect(takeOver).not.toHaveBeenCalled();
    });

    describe('T9.18 appends (D-14…D-17)', () => {
      const appendCases = [
        ['AddFileNote', FileNoteDialogComponent],
        ['SendRepairerMessage', RepairerMessageDialogComponent],
        ['LogRepairerReply', LogReplyDialogComponent],
        ['AttachDocument', AttachDocumentDialogComponent],
      ] as const;
      const ALL_APPENDS: ClaimAction[] = ['AddFileNote', 'SendRepairerMessage', 'LogRepairerReply', 'AttachDocument'];

      it('sit after the spacer in the ui-spec order: Add file note, New message, Log repairer reply, Attach document', async () => {
        const { root } = await render(claimSummary({ allowedActions: ['AttachDocument', 'LogRepairerReply', 'AddFileNote', 'SendRepairerMessage'] }));
        expect(buttonLabels(root)).toEqual(['Add file note', 'New message', 'Log repairer reply', 'Attach document']);
      });

      for (const [action, dialog] of appendCases) {
        it(`${action} opens its dialog only through the static open helper, with an injector that reaches ClaimStore (R5-2)`, async () => {
          const open = vi.spyOn(dialog, 'open').mockReturnValue({ afterClosed: () => of(undefined) } as unknown as MatDialogRef<never>);
          const { root, fixture } = await render(claimSummary({ allowedActions: ALL_APPENDS }));
          (root.querySelector(`.py-action-${action}`) as HTMLButtonElement).click();
          expect(open).toHaveBeenCalledTimes(1);
          const [matDialog, data] = open.mock.calls[0] as [MatDialog, { injector: Injector }];
          expect(matDialog).toBe(TestBed.inject(MatDialog));
          expect(data.injector.get(ClaimStore)).toBe(TestBed.inject(ClaimStore));
          expect(fixture.componentInstance.actions).toEqual([]);
        });
      }

      it('an append dialog follows the captured-trigger rule: focus returns to its button when it closes (openDialog)', async () => {
        const closed = new Subject<undefined>();
        vi.spyOn(FileNoteDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
        const { root } = await render(claimSummary({ allowedActions: ALL_APPENDS }));
        const trigger = root.querySelector('.py-action-AddFileNote') as HTMLButtonElement;
        trigger.focus();
        trigger.click();
        (document.activeElement as HTMLElement | null)?.blur();
        closed.next(undefined);
        await settle();
        expect(document.activeElement).toBe(trigger);
      });

      it('an append dialog closing with a next step is passed to openNextStep (D-08 with the header\'s injector)', async () => {
        vi.spyOn(AttachDocumentDialogComponent, 'open').mockReturnValue(
          { afterClosed: () => of({ next: 'TakeOver' }) } as unknown as MatDialogRef<never>);
        const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue({ afterClosed: () => of(undefined) } as unknown as MatDialogRef<never>);
        const { root } = await render(claimSummary({ allowedActions: ALL_APPENDS }));
        (root.querySelector('.py-action-AttachDocument') as HTMLButtonElement).click();
        expect(takeOver).toHaveBeenCalledTimes(1);
        expect((takeOver.mock.calls[0][1] as { injector: Injector }).injector.get(ClaimStore)).toBe(TestBed.inject(ClaimStore));
      });
    });

    it('Set reserve opens D-09 on Indemnity through its helper, with an injector that reaches ClaimStore (T9.16.1)', async () => {
      const open = vi.spyOn(SetReserveDialogComponent, 'open').mockReturnValue(fakeRef().ref);
      const { root, fixture } = await render(claimSummary({ allowedActions: ['SetReserve'] }));
      (root.querySelector('.py-action-SetReserve') as HTMLButtonElement).click();
      expect(open).toHaveBeenCalledTimes(1);
      const [matDialog, data] = open.mock.calls[0] as [MatDialog, { injector: Injector; costType: string }];
      expect(matDialog).toBe(TestBed.inject(MatDialog));
      expect(data.costType).toBe('Indemnity');
      expect(data.injector.get(ClaimStore)).toBe(TestBed.inject(ClaimStore));
      expect(fixture.componentInstance.actions).toEqual([]);
    });

    for (const [action, costType] of [['RequestIndemnityPayment', 'Indemnity'], ['RequestExpensePayment', 'Expense']] as const) {
      it(`${action} opens D-10 on ${costType} through its helper, with an injector that reaches ClaimStore (T9.16.2)`, async () => {
        const open = vi.spyOn(RequestPaymentDialogComponent, 'open').mockReturnValue(fakeRef().ref);
        const { root, fixture } = await render(claimSummary({ allowedActions: [action] }));
        (root.querySelector(`.py-action-${action}`) as HTMLButtonElement).click();
        expect(open).toHaveBeenCalledTimes(1);
        const [matDialog, data] = open.mock.calls[0];
        expect(matDialog).toBe(TestBed.inject(MatDialog));
        expect(data.costType).toBe(costType);
        expect(data.retryOfPaymentNumber).toBeUndefined();
        expect(data.injector.get(ClaimStore)).toBe(TestBed.inject(ClaimStore));
        expect(fixture.componentInstance.actions).toEqual([]);
      });
    }

    it('D-10 follows the captured-trigger rule: focus returns to its button when it closes (openDialog)', async () => {
      const closed = new Subject<undefined>();
      vi.spyOn(RequestPaymentDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
      const { root } = await render(claimSummary({ allowedActions: ['RequestIndemnityPayment'] }));
      const trigger = root.querySelector('.py-action-RequestIndemnityPayment') as HTMLButtonElement;
      trigger.focus();
      trigger.click();
      (document.activeElement as HTMLElement | null)?.blur();
      closed.next(undefined);
      await settle();
      expect(document.activeElement).toBe(trigger);
    });

    it('the transfer page action is still emitted', async () => {
      const { root, fixture } = await render(claimSummary({ allowedActions: ['OpenTransferPage', 'CloseSettled'] }));
      (root.querySelector('.py-action-OpenTransferPage') as HTMLButtonElement).click();
      expect(fixture.componentInstance.actions).toEqual(['OpenTransferPage']);
      expect(TestBed.inject(MatDialog).openDialogs).toHaveLength(0);
    });

    describe('menu fallback (code audit T9.15b item 5)', () => {
      /** ⋮ → "Back to assessment…" → Cancel, with the real D-06; returns once the dialog has closed. */
      const cancelFromMoreMenu = async (whileOpen: (fixture: Awaited<ReturnType<typeof render>>['fixture']) => void = () => undefined) => {
        const rendered = await render(claimSummary({ allowedActions: ['BackToAssessment', 'SetReserve'] }));
        const more = rendered.root.querySelector('.py-claim-header__more') as HTMLButtonElement;
        more.focus();
        more.click();
        await rendered.fixture.whenStable();
        const item = document.querySelector('.mat-mdc-menu-panel .py-action-BackToAssessment') as HTMLButtonElement;
        item.focus();
        item.click();
        const pane = () => document.querySelector('.cdk-overlay-container app-back-to-assessment-dialog');
        await vi.waitFor(() => {
          TestBed.tick();
          expect(pane()?.querySelector('.py-status-dialog__cancel')).toBeTruthy();
        });
        // The menu item that opened D-06 (the captured trigger) has left the DOM with its menu.
        await vi.waitFor(() => {
          TestBed.tick();
          expect(document.querySelector('.py-action-BackToAssessment')).toBeNull();
        });
        whileOpen(rendered.fixture);
        await settle();
        const allClosed = firstValueFrom(TestBed.inject(MatDialog).afterAllClosed);
        (pane()!.querySelector('.py-status-dialog__cancel') as HTMLButtonElement).click();
        // The CDK restore target (the menu item) has gone, so its restore leaves focus on the page body.
        (document.activeElement as HTMLElement | null)?.blur();
        await allClosed;
        await settle();
        return rendered;
      };

      it('⋮ → Back to assessment… → Cancel puts focus on the ⋮ button', async () => {
        const { root } = await cancelFromMoreMenu();
        expect(document.activeElement).toBe(root.querySelector('.py-claim-header__more'));
      });

      it('… and on the claim h1 when the ⋮ button is no longer shown', async () => {
        const { root } = await cancelFromMoreMenu((fixture) => fixture.componentInstance.allowed.set(new Set(['SetReserve'])));
        expect(root.querySelector('.py-claim-header__more')).toBeNull();
        expect(document.activeElement).toBe(root.querySelector('h1'));
      });
    });
  });

  it('withoutTrailingFullStop trims and removes exactly one full stop', () => {
    expect(withoutTrailingFullStop(' Duplicate. ')).toBe('Duplicate');
    expect(withoutTrailingFullStop('Wait..')).toBe('Wait.');
    expect(withoutTrailingFullStop('No stop')).toBe('No stop');
  });
});
