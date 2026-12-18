import { TestBed } from '@angular/core/testing';
import { TabCountsStore } from './tab-counts.store';

describe('TabCountsStore (code audit T9.06 G3, R5-2)', () => {
  it('starts with no count for any view', () => {
    expect(TestBed.inject(TabCountsStore).counts()).toEqual({});
  });

  it('keeps the last published count per view and leaves the others untouched', () => {
    const store = TestBed.inject(TabCountsStore);
    store.set('mine', 12);
    store.set('closed', 0);
    store.set('mine', 11);
    expect(store.counts()).toEqual({ mine: 11, closed: 0 });
  });

  it('clear forgets every count', () => {
    const store = TestBed.inject(TabCountsStore);
    store.set('open', 40);
    store.clear();
    expect(store.counts()).toEqual({});
  });
});
