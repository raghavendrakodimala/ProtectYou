import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HarnessLoader } from '@angular/cdk/testing';
import { TestbedHarnessEnvironment } from '@angular/cdk/testing/testbed';
import { MatButtonHarness } from '@angular/material/button/testing';
import { MatFormFieldHarness } from '@angular/material/form-field/testing';
import { MatSelectHarness } from '@angular/material/select/testing';
import { ClaimStatus, UserRef } from '../../core/models/api.models';
import { ListFilterField, ListFilterValue, ListFiltersComponent, NO_FILTERS } from './list-filters.component';

@Component({
  standalone: true,
  imports: [ListFiltersComponent],
  template: `
    <app-list-filters
      [fields]="fields()"
      [value]="value()"
      [statusOptions]="statuses"
      [marketOptions]="markets"
      [assigneeOptions]="assignees"
      (filtersChange)="changes.push($event); value.set($event)"
    />
  `,
})
class Host {
  readonly fields = signal<readonly ListFilterField[]>(['status', 'market', 'assignee']);
  readonly value = signal<ListFilterValue>(NO_FILTERS);
  readonly statuses: readonly ClaimStatus[] = ['Lodged', 'InAssessment', 'AwaitingInformation', 'Approved'];
  readonly markets = ['UK', 'IN'];
  readonly assignees: readonly UserRef[] = [{ id: 'a-1', displayName: 'Adjuster A' }, { id: 'b-2', displayName: 'Adjuster B' }];
  readonly changes: ListFilterValue[] = [];
}

describe('ListFiltersComponent', () => {
  let loader: HarnessLoader;
  let host: Host;

  const setUp = async (fields?: readonly ListFilterField[]) => {
    const fixture = TestBed.createComponent(Host);
    if (fields) fixture.componentInstance.fields.set(fields);
    await fixture.whenStable();
    host = fixture.componentInstance;
    loader = TestbedHarnessEnvironment.loader(fixture);
  };

  it('shows only the filters asked for, each with a visible label (ui-spec §9.7)', async () => {
    await setUp(['market']);
    const fields = await loader.getAllHarnesses(MatFormFieldHarness);
    expect(await Promise.all(fields.map((f) => f.getLabel()))).toEqual(['Market']);
    await setUp();
    const all = await loader.getAllHarnesses(MatFormFieldHarness);
    expect(await Promise.all(all.map((f) => f.getLabel()))).toEqual(['Status', 'Market', 'Assignee']);
  });

  it('offers "All" then the options, with status names from enumLabel', async () => {
    await setUp();
    const [status, market, assignee] = await loader.getAllHarnesses(MatSelectHarness);
    await status.open();
    expect(await Promise.all((await status.getOptions()).map((o) => o.getText()))).toEqual(
      ['All', 'Lodged', 'In assessment', 'Awaiting information', 'Approved']);
    await status.close();
    await market.open();
    expect(await Promise.all((await market.getOptions()).map((o) => o.getText()))).toEqual(['All', 'UK', 'IN']);
    await market.close();
    await assignee.open();
    expect(await Promise.all((await assignee.getOptions()).map((o) => o.getText()))).toEqual(['All', 'Adjuster A', 'Adjuster B']);
  });

  it('emits the whole new value on each change, keeping the other filters', async () => {
    await setUp();
    const [status, market, assignee] = await loader.getAllHarnesses(MatSelectHarness);
    await status.clickOptions({ text: 'In assessment' });
    await market.clickOptions({ text: 'IN' });
    await assignee.clickOptions({ text: 'Adjuster B' });
    expect(host.changes).toEqual([
      { status: 'InAssessment', market: null, assigneeId: null },
      { status: 'InAssessment', market: 'IN', assigneeId: null },
      { status: 'InAssessment', market: 'IN', assigneeId: 'b-2' },
    ]);
    await market.clickOptions({ text: 'All' });
    expect(host.changes.at(-1)).toEqual({ status: 'InAssessment', market: null, assigneeId: 'b-2' });
  });

  it('"Clear filters" emits no filters', async () => {
    await setUp();
    const [status] = await loader.getAllHarnesses(MatSelectHarness);
    await status.clickOptions({ text: 'Approved' });
    const clear = await loader.getHarness(MatButtonHarness.with({ text: 'Clear filters' }));
    await clear.click();
    expect(host.changes.at(-1)).toEqual(NO_FILTERS);
    expect(await status.getValueText()).toBe('All');
  });
});
