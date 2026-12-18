import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CountStripComponent } from './count-strip.component';

@Component({
  selector: 'app-host',
  imports: [CountStripComponent],
  template: `<app-count-strip [countsByStatus]="counts()" [unassignedLodged]="unassigned()" [openCount]="openCount()" />`,
})
class Host {
  readonly counts = signal<Record<string, number>>({ Lodged: 2, InAssessment: 4, AwaitingInformation: 1, Approved: 3 });
  readonly unassigned = signal(2);
  readonly openCount = signal(10);
}

describe('CountStripComponent (S-05a count strip)', () => {
  let harness: RouterTestingHarness;
  let router: Router;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([{ path: 'caseload/open', component: Host }])] });
    router = TestBed.inject(Router);
    harness = await RouterTestingHarness.create();
  });

  const links = (): HTMLAnchorElement[] => [...(harness.routeNativeElement as HTMLElement).querySelectorAll('a')];
  const link = (label: string): HTMLAnchorElement => {
    const found = links().find((a) => a.textContent?.trim() === label);
    if (!found) throw new Error(`no link ${label}`);
    return found;
  };

  async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    await harness.fixture.whenStable();
  }

  it('shows Open (the server openCount), each open status in order, and Unassigned Lodged after a divider', async () => {
    await harness.navigateByUrl('/caseload/open');
    expect(links().map((a) => a.textContent?.trim())).toEqual([
      'Open 10', 'Lodged 2', 'In assessment 4', 'Awaiting information 1', 'Approved 3', 'Unassigned Lodged: 2',
    ]);
    expect((harness.routeNativeElement as HTMLElement).querySelector('.py-count-strip__divider')?.getAttribute('aria-hidden'))
      .toBe('true');
  });

  it('shows Open from openCount, never a sum of the status counts (HLD-6.7)', async () => {
    const host = await harness.navigateByUrl('/caseload/open', Host);
    host.openCount.set(7);
    await harness.fixture.whenStable();
    expect(links().map((a) => a.textContent?.trim())).toContain('Open 7');
    expect(links().map((a) => a.textContent?.trim())).not.toContain('Open 10');
  });

  it('shows 0 for a status the summary does not list', async () => {
    const host = await harness.navigateByUrl('/caseload/open', Host);
    host.counts.set({ Lodged: 1 });
    host.openCount.set(1);
    await harness.fixture.whenStable();
    expect(links().map((a) => a.textContent?.trim())).toContain('Approved 0');
    expect(link('Open 1')).toBeDefined();
  });

  it('a status link applies its status filter, keeps the other filters and goes back to page 1', async () => {
    await harness.navigateByUrl('/caseload/open?market=FR&page=3');
    link('In assessment 4').click();
    await settle();
    expect(router.url).toBe('/caseload/open?market=FR&status=InAssessment');
  });

  it('Open clears the status filter', async () => {
    await harness.navigateByUrl('/caseload/open?status=Approved&market=FR');
    link('Open 10').click();
    await settle();
    expect(router.url).toBe('/caseload/open?market=FR');
  });

  it('Unassigned Lodged filters Lodged claims with no assignee filter', async () => {
    await harness.navigateByUrl('/caseload/open?assigneeId=b&page=2');
    link('Unassigned Lodged: 2').click();
    await settle();
    expect(router.url).toBe('/caseload/open?status=Lodged');
  });

  it('rewrites the URL in place (replaceUrl)', async () => {
    await harness.navigateByUrl('/caseload/open');
    const navigateByUrl = vi.spyOn(router, 'navigateByUrl');
    link('Lodged 2').click();
    await settle();
    expect(navigateByUrl).toHaveBeenCalledWith(expect.anything(), expect.objectContaining({ replaceUrl: true }));
  });
});
