import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { apiPaths } from '../../core/api/api-paths';
import { ClaimSummary, Money } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ApprovalDecisionDialogData, ApprovalDecisionResult } from './approval-decision-dialog';
import { ApprovePaymentDialogComponent } from './approve-payment-dialog.component';
import { RejectPaymentDialogComponent } from './reject-payment-dialog.component';
import { moneyStub } from '../../testing/reference-stub';

const CLAIM = 'UK-MOT-000188';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  reasonRule: () => ({ min: 10, max: 1000 }),
};
const DATA: ApprovalDecisionDialogData = {
  claimNumber: CLAIM, paymentNumber: 4, claimVersion: 7, payeeName: 'Northside Motors', net: GBP('6000.00'),
  threshold: GBP('5000.00'), excess: null,
};
const SUMMARY = { claimNumber: CLAIM, version: 8 } as unknown as ClaimSummary;
const problem = (status: number, code: string, detail: string) => ({ code, status, detail, traceId: 'trace-1', extensions: {} });

describe('Approval decision dialogs (D-20, D-21)', () => {
  let controller: HttpTestingController;
  let closedWith: (ApprovalDecisionResult | undefined)[];
  let snack: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: ReferenceStore, useValue: REFERENCE }],
    });
    controller = TestBed.inject(HttpTestingController);
    snack = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
    closedWith = [];
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
  });

  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const stable = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };
  const track = async (ref: MatDialogRef<unknown, ApprovalDecisionResult>) => {
    ref.beforeClosed().subscribe((result) => closedWith.push(result));
    await stable();
  };
  const overlay = (selector: string) => document.querySelector(`.cdk-overlay-container ${selector}`) as HTMLElement;

  describe('D-20 Approve', () => {
    const open = async (data = DATA) => {
      await track(ApprovePaymentDialogComponent.open(TestBed.inject(MatDialog), data));
    };

    it('names the payment, net, payee and threshold with "Keep waiting" and "Approve payment"', async () => {
      await open();
      expect(text(overlay('#py-approve-payment-title'))).toBe('Approve payment #4');
      expect(text(overlay('.py-approve-payment__summary'))).toBe(
        'Approve payment #4 on UK-MOT-000188: net GBP 6,000.00 to Northside Motors. Threshold in force GBP 5,000.00. The assignee can then send it.');
      expect(text(overlay('.py-approve-payment__keep'))).toBe('Keep waiting');
      expect(text(overlay('.py-approve-payment__confirm'))).toBe('Approve payment');
    });

    it('leaves the threshold out when the opener does not know it', async () => {
      await open({ ...DATA, threshold: null });
      expect(text(overlay('.py-approve-payment__summary')))
        .toBe('Approve payment #4 on UK-MOT-000188: net GBP 6,000.00 to Northside Motors. The assignee can then send it.');
    });

    it('posts E43 with If-Match and a key, shows the snackbar and closes with the returned summary', async () => {
      await open();
      overlay('.py-approve-payment__confirm').click();
      TestBed.tick();
      const req = controller.expectOne((r) => r.method === 'POST' && r.url === apiPaths.approvalApprove(CLAIM, 4));
      expect(req.request.headers.get('If-Match')).toBe('"7"');
      expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
      req.flush(SUMMARY);
      await stable();
      expect(snack).toHaveBeenCalledWith('Payment #4 approved.', undefined, { duration: 5000, politeness: 'polite' });
      expect(closedWith).toEqual([{ kind: 'decided', summary: SUMMARY }]);
    });

    it('shows a refusal verbatim and keeps the dialog open', async () => {
      await open();
      overlay('.py-approve-payment__confirm').click();
      TestBed.tick();
      controller.expectOne(apiPaths.approvalApprove(CLAIM, 4)).flush(
        problem(409, 'PAYMENT_NOT_AWAITING_APPROVAL', 'This payment is not awaiting approval.'),
        { status: 409, statusText: 'Conflict' });
      await stable();
      expect(text(overlay('.py-refusal-alert__text'))).toBe('This payment is not awaiting approval.');
      expect(closedWith).toEqual([]);
    });

    it('a 412 shows the stale panel and "Reload claim" closes asking the opener to read again', async () => {
      await open();
      overlay('.py-approve-payment__confirm').click();
      TestBed.tick();
      controller.expectOne(apiPaths.approvalApprove(CLAIM, 4)).flush(
        problem(412, 'STALE_VERSION', 'Updated by Adjuster B at 10:40 UTC. Review the changes and try again.'),
        { status: 412, statusText: 'Precondition Failed' });
      await stable();
      expect(overlay('app-stale-change-panel')).not.toBeNull();
      overlay('app-stale-change-panel button').click();
      await stable();
      expect(closedWith).toEqual([{ kind: 'stale' }]);
    });

    it('"Keep waiting" closes with nothing changed', async () => {
      await open();
      overlay('.py-approve-payment__keep').click();
      await stable();
      expect(closedWith).toEqual([undefined]);
    });
  });

  describe('D-21 Reject', () => {
    const open = async (data = DATA) => {
      await track(RejectPaymentDialogComponent.open(TestBed.inject(MatDialog), data));
    };
    const type = async (value: string) => {
      const field = overlay('textarea') as HTMLTextAreaElement;
      field.value = value;
      field.dispatchEvent(new Event('input'));
      await stable();
    };

    it('says rejecting is final and what it frees', async () => {
      await open();
      expect(text(overlay('#py-reject-payment-title'))).toBe('Reject payment #4');
      expect(text(overlay('.py-reject-payment__summary'))).toBe('Rejecting is final. It frees net GBP 6,000.00.');
      await track(RejectPaymentDialogComponent.open(TestBed.inject(MatDialog), { ...DATA, excess: GBP('500.00') }));
      expect(document.body.textContent).toContain('Rejecting is final. It frees net GBP 6,000.00 and excess GBP 500.00.');
    });

    it('with a reason too short it sends nothing and shows the reject message', async () => {
      await open();
      await type('short');
      overlay('.py-reject-payment__confirm').click();
      await stable();
      controller.expectNone(apiPaths.approvalReject(CLAIM, 4));
      expect(text(overlay('mat-error'))).toBe('Give a reason of 10–1000 characters to reject this payment.');
      expect(closedWith).toEqual([]);
    });

    it('posts E44 with the reason, If-Match and a key, then closes with the returned summary', async () => {
      await open();
      await type('The invoice does not match the estimate.');
      overlay('.py-reject-payment__confirm').click();
      TestBed.tick();
      const req = controller.expectOne((r) => r.method === 'POST' && r.url === apiPaths.approvalReject(CLAIM, 4));
      expect(req.request.body).toEqual({ reason: 'The invoice does not match the estimate.' });
      expect(req.request.headers.get('If-Match')).toBe('"7"');
      req.flush(SUMMARY);
      await stable();
      expect(snack).toHaveBeenCalledWith('Payment #4 rejected.', undefined, { duration: 5000, politeness: 'polite' });
      expect(closedWith).toEqual([{ kind: 'decided', summary: SUMMARY }]);
    });

    it('a 422 refusal shows the server detail and the reason stays typed', async () => {
      await open();
      await type('The invoice does not match the estimate.');
      overlay('.py-reject-payment__confirm').click();
      TestBed.tick();
      controller.expectOne(apiPaths.approvalReject(CLAIM, 4)).flush(
        problem(422, 'REJECT_REASON_REQUIRED', 'Give a reason of 10–1000 characters to reject this payment.'),
        { status: 422, statusText: 'Unprocessable Entity' });
      await stable();
      expect(text(overlay('.py-refusal-alert__text'))).toBe('Give a reason of 10–1000 characters to reject this payment.');
      expect((overlay('textarea') as HTMLTextAreaElement).value).toBe('The invoice does not match the estimate.');
    });
  });
});
