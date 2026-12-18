import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ClaimStatus, ClosureOutcome, NeedsAttentionFlag, PaymentStatus } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { FLAG_ORDER } from './chip-styles';
import { FlagChipsComponent } from './flag-chips.component';
import { PaymentStatusChipComponent } from './payment-status-chip.component';
import { StatusChipComponent } from './status-chip.component';

const reference = { declineReasonLabel: vi.fn((code: string) => (code === 'EXCLUDED' ? 'Excluded' : code)) };

@Component({
  standalone: true,
  imports: [StatusChipComponent, FlagChipsComponent, PaymentStatusChipComponent],
  template: `
    <app-status-chip [status]="status()" [outcome]="outcome()" [declineReason]="declineReason()" />
    <app-flag-chips [flags]="flags()" />
    <app-payment-status-chip [status]="paymentStatus()" [awaitingApproval]="awaitingApproval()" />
  `,
})
class Host {
  readonly status = signal<ClaimStatus>('Lodged');
  readonly outcome = signal<ClosureOutcome | null>(null);
  readonly declineReason = signal<string | null>(null);
  readonly flags = signal<readonly NeedsAttentionFlag[]>([]);
  readonly paymentStatus = signal<PaymentStatus>('Requested');
  readonly awaitingApproval = signal(false);
}

describe('chips', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [{ provide: ReferenceStore, useValue: reference }] });
  });

  const render = async (set: (h: Host) => void = () => undefined) => {
    const fixture = TestBed.createComponent(Host);
    set(fixture.componentInstance);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  };

  const chip = (root: HTMLElement, selector: string) => root.querySelector(`${selector} .py-chip`) as HTMLElement;
  const textOf = (el: Element | null) => el?.querySelector('.py-chip__text')?.textContent?.trim();
  const iconOf = (el: Element | null) => el?.querySelector('mat-icon');

  describe('StatusChipComponent', () => {
    const cases: [ClaimStatus, string, string, string][] = [
      ['Lodged', 'Lodged', 'inbox', 'neutral'],
      ['InAssessment', 'In assessment', 'manage_search', 'blue'],
      ['AwaitingInformation', 'Awaiting information', 'hourglass_top', 'purple'],
      ['Approved', 'Approved', 'task_alt', 'green'],
      ['Closed', 'Closed', 'lock', 'dark'],
    ];

    it.each(cases)('%s: text from enumLabel, icon %s hidden from assistive technology, tone as a secondary cue', async (status, text, icon, tone) => {
      const root = await render((h) => h.status.set(status));
      const el = chip(root, 'app-status-chip');
      expect(textOf(el)).toBe(text);
      expect(iconOf(el)?.textContent?.trim()).toBe(icon);
      expect(iconOf(el)?.getAttribute('aria-hidden')).toBe('true');
      expect(el.classList).toContain('py-chip');
      expect(el.classList).toContain(`py-chip--${tone}`);
    });

    it('reads "Closed · {Outcome}" for a closed claim with its outcome', async () => {
      const root = await render((h) => { h.status.set('Closed'); h.outcome.set('Settled'); });
      expect(textOf(chip(root, 'app-status-chip'))).toBe('Closed · Settled');
    });

    it('adds the decline reason label from ReferenceStore in brackets (ui-spec §8.1)', async () => {
      const root = await render((h) => { h.status.set('Closed'); h.outcome.set('Declined'); h.declineReason.set('EXCLUDED'); });
      expect(reference.declineReasonLabel).toHaveBeenCalledWith('EXCLUDED');
      expect(textOf(chip(root, 'app-status-chip'))).toBe('Closed · Declined (Excluded)');
    });
  });

  describe('FlagChipsComponent', () => {
    it('shows each flag as icon + text in the fixed ui-spec §8.2 order, whatever the server order', async () => {
      const root = await render((h) => h.flags.set(['ReplyOwed', 'FollowUpOverdue', 'PickUpOverdue']));
      const items = [...root.querySelectorAll('app-flag-chips li')];
      expect(items.map((li) => textOf(li))).toEqual(['Pick-up overdue', 'Follow-up overdue', 'Reply owed']);
      expect(items.map((li) => iconOf(li)?.textContent?.trim())).toEqual(['alarm', 'event_busy', 'mark_email_unread']);
      for (const li of items) expect(iconOf(li)?.getAttribute('aria-hidden')).toBe('true');
    });

    it('uses one neutral, pill-shaped tone for every flag (OQ-UI-08)', async () => {
      const root = await render((h) => h.flags.set([...FLAG_ORDER]));
      const items = [...root.querySelectorAll('app-flag-chips li')];
      expect(items).toHaveLength(7);
      for (const li of items) {
        expect(li.className).toBe('py-chip py-chip--flag');
      }
    });

    it('names the list "Flags: …" for screen readers (ui-spec §9.3)', async () => {
      const root = await render((h) => h.flags.set(['ReplyOwed', 'FollowUpOverdue']));
      const list = root.querySelector('app-flag-chips ul');
      expect(list?.getAttribute('role')).toBe('list');
      expect(list?.getAttribute('aria-label')).toBe('Flags: Follow-up overdue, Reply owed');
    });

    it('announces "No flags" when there are none', async () => {
      const root = await render();
      expect(root.querySelector('app-flag-chips ul')).toBeNull();
      expect(root.querySelector('app-flag-chips .py-visually-hidden')?.textContent).toBe('No flags');
    });
  });

  describe('PaymentStatusChipComponent', () => {
    const cases: [PaymentStatus, string, string, string][] = [
      ['Requested', 'Requested', 'schedule', 'blue'],
      ['Confirmed', 'Confirmed', 'check_circle', 'green'],
      ['Failed', 'Failed', 'error', 'red'],
      ['Cancelled', 'Cancelled', 'block', 'neutral'],
      ['Authorised', 'Approved by Claims Manager', 'verified', 'green'], // Stretch 2
      ['Rejected', 'Rejected', 'cancel', 'red'], // Stretch 2
    ];

    it('a Requested payment awaiting approval shows the purple "Awaiting approval" chip (Stretch 2)', async () => {
      const root = await render((h) => h.awaitingApproval.set(true));
      const el = chip(root, 'app-payment-status-chip');
      expect(textOf(el)).toBe('Awaiting approval');
      expect(iconOf(el)?.textContent?.trim()).toBe('hourglass_top');
      expect(el.classList).toContain('py-chip--purple');
    });

    it.each(cases)('%s: text, icon %s and tone', async (status, text, icon, tone) => {
      const root = await render((h) => h.paymentStatus.set(status));
      const el = chip(root, 'app-payment-status-chip');
      expect(textOf(el)).toBe(text);
      expect(iconOf(el)?.textContent?.trim()).toBe(icon);
      expect(iconOf(el)?.getAttribute('aria-hidden')).toBe('true');
      expect(el.classList).toContain(`py-chip--${tone}`);
    });
  });
});
