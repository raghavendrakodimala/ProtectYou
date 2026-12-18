import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { ChangeDetectionStrategy, Component, Injector, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { Subject, config, firstValueFrom } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimAction, ClaimSummary, CostTypeFigures, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimStore } from '../claim.store';
import {
  ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog, focusAfterDialogClose,
  initialFollowUpDate, isDialogNextStep,
} from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.approve(CLAIM);

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'InAssessment', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Theft', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('500.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['Approve', 'SetReserve', 'AddFileNote'],
    releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

/** A minimal single-step dialog on the base: no fields, sends E26 for `Approve`. */
@Component({
  selector: 'app-test-claim-dialog',
  standalone: true,
  imports: [RefusalAlertComponent, UnknownOutcomeComponent],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (otherRefusal(); as refusal) {
      <app-refusal-alert [refusal]="refusal" (allowedActionsChange)="onAllowedActions($event)" />
    }
    <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    <button type="button" class="py-test__confirm" [disabled]="!canSubmit()" (click)="confirm()">go</button>
  `,
})
class TestClaimDialogComponent extends SingleStepClaimDialog {
  static open(dialog: MatDialog, data: ClaimDialogData): MatDialogRef<TestClaimDialogComponent, ClaimDialogResult> {
    return dialog.open<TestClaimDialogComponent, ClaimDialogData, ClaimDialogResult>(TestClaimDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
    });
  }

  protected action(): ClaimAction {
    return 'Approve';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    return [];
  }

  protected fieldsValid(): boolean {
    return true;
  }

  protected request(claimNumber: string): { url: string; body: unknown } {
    return { url: apiPaths.approve(claimNumber), body: { coverageOverrideReason: null } };
  }

  protected successMessage(summary: ClaimSummary): string {
    return summary.claimNumber;
  }

  /** The refusal alert's "Take over…", for the spec. */
  refusalTakeOver(): void {
    this.onTakeOver();
  }

  /** The base's next-step close, for the spec. */
  takeOver(): void {
    this.closeWithNextStep({ next: 'TakeOver' });
  }
}

const problem = (status: number, code: string, detail: string, extensions: Record<string, unknown> = {}) =>
  ({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-7', ...extensions });
const refuse = (req: TestRequest, status: number, code: string, detail: string, extensions: Record<string, unknown> = {}) =>
  req.flush(problem(status, code, detail, extensions),
    { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('ClaimCommandDialog (one base, T9.14a)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<TestClaimDialogComponent, ClaimDialogResult>;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
        ClaimStore,
        { provide: ReferenceStore, useValue: { ...moneyStub(() => 2) } },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ClaimStore);
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
  });

  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((resolve) => setTimeout(resolve));
      TestBed.tick();
    }
  };
  const open = async (summary = claimSummary()) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary);
    await settle();
    ref = TestClaimDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-test-claim-dialog') as HTMLElement;
  const confirm = () => pane().querySelector('.py-test__confirm') as HTMLButtonElement;

  it('INVALID_TRANSITION without the dialog\'s action: the store takes the server\'s list and the primary is disabled (F3)', async () => {
    await open();
    confirm().click();
    refuse(controller.expectOne(URL), 409, 'INVALID_TRANSITION', "That step isn't allowed from Approved.",
      { allowedActions: ['AddFileNote', 'BackToAssessment'] });
    await vi.waitFor(() => {
      TestBed.tick();
      expect([...store.allowedActions()]).toEqual(['AddFileNote', 'BackToAssessment']);
    });
    await settle();
    expect(confirm().disabled).toBe(true);
    expect(store.baseVersion()).toBe(7);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
  });

  it('INVALID_TRANSITION that keeps the dialog\'s action leaves the primary enabled', async () => {
    await open();
    confirm().click();
    refuse(controller.expectOne(URL), 409, 'INVALID_TRANSITION', "That step isn't allowed now.",
      { allowedActions: ['Approve', 'AddFileNote'] });
    await vi.waitFor(() => {
      TestBed.tick();
      expect([...store.allowedActions()]).toEqual(['Approve', 'AddFileNote']);
    });
    await settle();
    expect(confirm().disabled).toBe(false);
  });

  it('closed while the outcome is unknown, the claim is read again (beforeClosed)', async () => {
    await open();
    confirm().click();
    refuse(controller.expectOne(URL), 504, 'REQUEST_TIMEOUT', 'The request took too long.');
    await vi.waitFor(() => {
      TestBed.tick();
      expect(pane().querySelector('.py-unknown-outcome__check')).not.toBeNull();
    });
    ref.close();
    await settle();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary({ version: 8, status: 'Approved' }));
    await settle();
    expect(store.baseVersion()).toBe(8);
  });

  it('closed without an unknown outcome, the claim is not read again', async () => {
    await open();
    ref.close();
    await settle();
    controller.expectNone(apiPaths.claim(CLAIM));
  });

  it('closeWithNextStep closes with the DialogNextStep', async () => {
    await open();
    const closed = firstValueFrom(ref.afterClosed());
    ref.componentInstance.takeOver();
    expect(await closed).toEqual({ next: 'TakeOver' });
  });

  it('"Take over…" on a refusal reads the claim again so D-08 names the current assignee, then closes with the next step', async () => {
    await open();
    const closed = firstValueFrom(ref.afterClosed());
    ref.componentInstance.refusalTakeOver();
    await settle();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary({ version: 9 }));
    expect(await closed).toEqual({ next: 'TakeOver' });
  });

  describe('helpers', () => {
    it('initialFollowUpDate keeps today or later and drops a past date', () => {
      expect(initialFollowUpDate(claimSummary({ followUpDate: '2026-12-15' }))).toBe('2026-12-15');
      expect(initialFollowUpDate(claimSummary({ followUpDate: '2026-12-14' }))).toBeNull();
      expect(initialFollowUpDate(claimSummary())).toBeNull();
      expect(initialFollowUpDate(undefined)).toBeNull();
    });

    it('isDialogNextStep tells a next step from a summary and from nothing', () => {
      expect(isDialogNextStep({ next: 'TakeOver' })).toBe(true);
      expect(isDialogNextStep(claimSummary())).toBe(false);
      expect(isDialogNextStep(undefined)).toBe(false);
    });
  });
});

/** An opener outside the header: the claim `h1` (as the header renders it), a trigger and a fallback. */
@Component({
  template: `
    <h1 class="py-claim-header__number" tabindex="-1">UK-MOT-000123</h1>
    <button type="button" class="trigger">Open</button>
    <button type="button" class="fallback">More</button>
  `,
})
class Opener {
  readonly injector = inject(Injector);
}

describe('focusAfterDialogClose (design "Shared handler for openers outside the header", "Lifetime"; code audit T9.18)', () => {
  let unhandled: unknown[];
  let previous: typeof config.onUnhandledError;

  beforeEach(() => {
    unhandled = [];
    previous = config.onUnhandledError;
    config.onUnhandledError = (error) => unhandled.push(error);
  });

  afterEach(() => {
    config.onUnhandledError = previous;
  });

  const setUp = () => {
    const fixture = TestBed.createComponent(Opener);
    fixture.autoDetectChanges();
    const root = fixture.nativeElement as HTMLElement;
    document.body.appendChild(root);
    const closed = new Subject<ClaimDialogResult | undefined>();
    const ref = { afterClosed: () => closed.asObservable() } as unknown as MatDialogRef<unknown, ClaimDialogResult>;
    const el = (selector: string) => root.querySelector<HTMLElement>(selector)!;
    const outside = document.createElement('button');
    document.body.appendChild(outside);
    outside.focus();
    return { fixture, root, closed, ref, el, outside };
  };
  const settle = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };

  it('tries the trigger first, then fallback() once the trigger has gone', async () => {
    for (const gone of [[], ['.trigger']]) {
      const { fixture, closed, ref, el, outside } = setUp();
      const trigger = el('.trigger');
      const fallback = el('.fallback');
      focusAfterDialogClose(ref, trigger, fixture.componentInstance.injector, () => fallback);
      gone.forEach((selector) => el(selector).remove());
      closed.next(undefined);
      await settle();
      expect(document.activeElement).toBe(gone.length === 0 ? trigger : fallback);
      outside.remove();
      fixture.destroy();
    }
  });

  it('when the trigger and the fallback have both gone, focus goes to the claim h1', async () => {
    const { fixture, closed, ref, el, outside } = setUp();
    const trigger = el('.trigger');
    const fallback = el('.fallback');
    focusAfterDialogClose(ref, trigger, fixture.componentInstance.injector, () => fallback);
    trigger.remove();
    fallback.remove();
    closed.next(undefined);
    await settle();
    expect(document.activeElement).toBe(el('h1.py-claim-header__number'));
    outside.remove();
    fixture.destroy();
  });

  it('a next-step result moves no focus (the next dialog takes it)', async () => {
    const { fixture, closed, ref, el, outside } = setUp();
    focusAfterDialogClose(ref, el('.trigger'), fixture.componentInstance.injector);
    closed.next({ next: 'TakeOver' });
    await settle();
    expect(document.activeElement).toBe(outside);
    outside.remove();
    fixture.destroy();
  });

  it('a close after the opener is destroyed does nothing and throws no NG0911', async () => {
    const { fixture, closed, ref, el, outside } = setUp();
    focusAfterDialogClose(ref, el('.trigger'), fixture.componentInstance.injector);
    fixture.destroy();
    closed.next(undefined);
    await settle();
    expect(unhandled).toEqual([]);
    expect(document.activeElement).toBe(outside);
    outside.remove();
  });
});
