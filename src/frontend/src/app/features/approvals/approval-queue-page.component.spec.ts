import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../core/api/api-paths';
import { ApprovalRow, Money, Page } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { ApprovalQueuePageComponent } from './approval-queue-page.component';
import { moneyStub } from '../../testing/reference-stub';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const row = (overrides: Partial<ApprovalRow> = {}): ApprovalRow => ({
  claimNumber: 'UK-MOT-000188', paymentNumber: 4, market: 'UK', costType: 'Indemnity', payeeName: 'Northside Motors',
  net: GBP('6000.00'), trigger: 'PaymentAmount', threshold: GBP('5000.00'),
  requestedBy: { id: 'u-1', displayName: 'Adjuster A' }, requestedAt: '2026-12-15T09:30:00Z', claimVersion: 7, ...overrides,
});
const page = (items: ApprovalRow[]): Page<ApprovalRow> => ({
  items, page: 1, pageSize: 25, totalCount: items.length, asOf: '2026-12-15T10:00:00Z', totals: null,
});
const REFERENCE = { ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)), reasonRule: () => ({ min: 10, max: 1000 }) };

describe('ApprovalQueuePageComponent (S-11)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: ReferenceStore, useValue: REFERENCE }],
    });
    controller = TestBed.inject(HttpTestingController);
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
  const show = async (items: ApprovalRow[]) => {
    const fixture = TestBed.createComponent(ApprovalQueuePageComponent);
    fixture.detectChanges();
    TestBed.tick();
    controller.expectOne((r) => r.url === apiPaths.approvals).flush(page(items));
    await stable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  it('lists each waiting payment with its trigger text, requester and the two decisions', async () => {
    const el = await show([row(), row({ paymentNumber: 5, trigger: 'ClaimTotal', claimNumber: 'UK-PRP-000190' })]);
    expect(text(el.querySelector('h1'))).toBe('Payments awaiting approval');
    expect(text(el.querySelector('.py-approvals__intro'))).toContain('Oldest request first.');
    const rows = el.querySelectorAll('tr.py-approvals__row');
    expect(rows).toHaveLength(2);
    expect(text(rows[0])).toContain('UK-MOT-000188');
    expect(text(rows[0])).toContain('Payment at or above GBP 5,000.00');
    expect(text(rows[0])).toContain('GBP 6,000.00');
    expect(text(rows[0])).toContain('Adjuster A');
    expect(text(rows[1])).toContain('Claim paid and committed total reaches GBP 5,000.00');
    expect(text(rows[0]?.querySelector('.py-approvals__approve'))).toBe('Approve');
    expect(text(rows[0]?.querySelector('.py-approvals__reject'))).toBe('Reject…');
  });

  it('shows "No payments are awaiting approval." for an empty queue', async () => {
    const el = await show([]);
    expect(text(el.querySelector('.py-approvals__empty'))).toBe('No payments are awaiting approval.');
    expect(el.querySelector('table')).toBeNull();
  });

  it('"Approve" opens D-20 on that row and the queue is read again once it closes', async () => {
    const el = await show([row()]);
    el.querySelector<HTMLButtonElement>('.py-approvals__approve')!.click();
    await stable();
    const dialog = document.querySelector('.cdk-overlay-container app-approve-payment-dialog') as HTMLElement;
    expect(text(dialog.querySelector('#py-approve-payment-title'))).toBe('Approve payment #4');
    dialog.querySelector<HTMLButtonElement>('.py-approve-payment__confirm')!.click();
    TestBed.tick();
    controller.expectOne((r) => r.method === 'POST' && r.url === apiPaths.approvalApprove('UK-MOT-000188', 4))
      .flush({ claimNumber: 'UK-MOT-000188', version: 8 });
    await stable();
    await vi.waitFor(() => {
      TestBed.tick();
      controller.expectOne((r) => r.method === 'GET' && r.url === apiPaths.approvals).flush(page([]));
    });
    await stable();
  });

  it('"Reject…" opens D-21 on that row', async () => {
    const el = await show([row()]);
    el.querySelector<HTMLButtonElement>('.py-approvals__reject')!.click();
    await stable();
    const dialog = document.querySelector('.cdk-overlay-container app-reject-payment-dialog') as HTMLElement;
    expect(text(dialog.querySelector('#py-reject-payment-title'))).toBe('Reject payment #4');
  });

  it('shows the failed read in place with "Check again"', async () => {
    const fixture = TestBed.createComponent(ApprovalQueuePageComponent);
    fixture.detectChanges();
    TestBed.tick();
    controller.expectOne((r) => r.url === apiPaths.approvals).flush(null, { status: 503, statusText: 'Service Unavailable' });
    await stable();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-refusal-alert')).not.toBeNull();
  });
});
