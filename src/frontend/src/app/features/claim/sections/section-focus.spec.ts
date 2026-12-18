import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Navigation, NavigationExtras, Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SectionFocusHint, focusSectionItem, sectionFocusHint } from './section-focus';

/** A stand-in navigation with only what `sectionFocusHint` reads. */
const navigation = (trigger: Navigation['trigger'], extras: NavigationExtras): Navigation =>
  ({ trigger, extras } as unknown as Navigation);

/** Reads the hint with a router whose current navigation is `current`. */
const hintWith = (current: Navigation | null, kind: SectionFocusHint['kind'] = 'Payment') => {
  TestBed.configureTestingModule({ providers: [{ provide: Router, useValue: { currentNavigation: signal(current) } }] });
  return TestBed.runInInjectionContext(() => sectionFocusHint(kind));
};

describe('sectionFocusHint (AC-15.3)', () => {
  it('returns the hint for an imperative navigation with the matching kind', () => {
    const hint = hintWith(navigation('imperative', { state: { pyFocus: { kind: 'Payment', ref: '3' } } }));
    expect(hint).toEqual({ kind: 'Payment', ref: '3' });
  });

  it('returns null for another kind', () => {
    expect(hintWith(navigation('imperative', { state: { pyFocus: { kind: 'Document', ref: 'd-1' } } }), 'Payment')).toBeNull();
  });

  for (const [name, state] of [
    ['no state', undefined],
    ['no pyFocus', { other: 1 }],
    ['pyFocus not an object', { pyFocus: 'Payment' }],
    ['pyFocus null', { pyFocus: null }],
    ['an empty ref', { pyFocus: { kind: 'Payment', ref: '' } }],
    ['a ref that is not text', { pyFocus: { kind: 'Payment', ref: 3 } }],
    ['no kind', { pyFocus: { ref: '3' } }],
  ] as const) {
    it(`returns null for a missing or malformed hint (${name})`, () => {
      expect(hintWith(navigation('imperative', { state: state as NavigationExtras['state'] }))).toBeNull();
    });
  }

  it('returns null for replaceUrl: true (a reload restores the state this way)', () => {
    const hint = hintWith(navigation('imperative', { replaceUrl: true, state: { pyFocus: { kind: 'Payment', ref: '3' } } }));
    expect(hint).toBeNull();
  });

  it('returns null for a popstate navigation (Back and Forward)', () => {
    expect(hintWith(navigation('popstate', { state: { pyFocus: { kind: 'Payment', ref: '3' } } }))).toBeNull();
  });

  it('returns null when there is no current navigation', () => {
    expect(hintWith(null)).toBeNull();
  });

  describe('with the real router', () => {
    @Component({ standalone: true, template: '' })
    class Reader {
      readonly hint = sectionFocusHint('ReserveMovement');
    }

    @Component({ standalone: true, template: '' })
    class Blank {}

    beforeEach(() => {
      TestBed.configureTestingModule({ providers: [provideRouter([{ path: 'a', component: Blank }, { path: 'b', component: Reader }])] });
    });

    const reached = async (extras: NavigationExtras) => {
      const harness = await RouterTestingHarness.create('/a');
      await TestBed.inject(Router).navigateByUrl('/b', extras);
      harness.detectChanges();
      return harness.routeDebugElement!.componentInstance as Reader;
    };

    it('reads the hint passed in the navigation state, once, in a field initialiser', async () => {
      const reader = await reached({ state: { pyFocus: { kind: 'ReserveMovement', ref: 'm-2' } } });
      expect(reader.hint).toEqual({ kind: 'ReserveMovement', ref: 'm-2' });
      expect(TestBed.inject(Router).url).toBe('/b');
    });

    it('ignores the hint of a replaceUrl navigation', async () => {
      const reader = await reached({ replaceUrl: true, state: { pyFocus: { kind: 'ReserveMovement', ref: 'm-2' } } });
      expect(reader.hint).toBeNull();
    });
  });
});

describe('focusSectionItem (AC-15.3)', () => {
  let host: HTMLElement;
  let scroll: ReturnType<typeof vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>>;

  beforeEach(() => {
    scroll = vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>();
    Element.prototype.scrollIntoView = scroll;
    host = document.createElement('div');
    const row = document.createElement('div');
    row.id = 'py-payment-3';
    row.tabIndex = -1;
    host.append(row);
    document.body.append(host);
  });

  afterEach(() => {
    host.remove();
    delete (Element.prototype as Partial<Element>).scrollIntoView;
  });

  it('focuses the element without scrolling, then scrolls it into view with block "nearest"', () => {
    const row = host.querySelector<HTMLElement>('#py-payment-3')!;
    const focus = vi.spyOn(row, 'focus');
    expect(focusSectionItem(host, 'py-payment-3')).toBe(true);
    expect(document.activeElement).toBe(row);
    expect(focus).toHaveBeenCalledWith({ preventScroll: true });
    expect(scroll).toHaveBeenCalledExactlyOnceWith({ block: 'nearest' });
    expect(scroll.mock.contexts[0]).toBe(row);
    expect(focus.mock.invocationCallOrder[0]).toBeLessThan(scroll.mock.invocationCallOrder[0]);
  });

  it('returns false and does nothing for an unknown id', () => {
    const before = document.activeElement;
    expect(focusSectionItem(host, 'py-payment-9')).toBe(false);
    expect(document.activeElement).toBe(before);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('finds ids with characters that need escaping', () => {
    host.querySelector('div')!.id = 'py-message-a"b';
    expect(focusSectionItem(host, 'py-message-a"b')).toBe(true);
  });
});
