import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SKELETON_DELAY_MS, SkeletonComponent, SkeletonShape } from './skeleton.component';

@Component({
  standalone: true,
  imports: [SkeletonComponent],
  template: '<app-skeleton [shape]="shape()" [rows]="rows()" />',
})
class Host {
  readonly shape = signal<SkeletonShape>('rows');
  readonly rows = signal(8);
}

describe('SkeletonComponent', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  const create = () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return fixture;
  };

  it('appears only after 300 ms of loading (M-05), so a fast load never flashes it', () => {
    expect(SKELETON_DELAY_MS).toBe(300);
    const fixture = create();
    const root = fixture.nativeElement as HTMLElement;
    vi.advanceTimersByTime(SKELETON_DELAY_MS - 1);
    fixture.detectChanges();
    expect(root.querySelector('.py-skeleton')).toBeNull();
    vi.advanceTimersByTime(1);
    fixture.detectChanges();
    expect(root.querySelectorAll('.py-skeleton__bar')).toHaveLength(8);
  });

  it('is hidden from assistive technology', () => {
    const fixture = create();
    expect((fixture.nativeElement as HTMLElement).querySelector('app-skeleton')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('renders the requested shape; a block is one bar', () => {
    const fixture = create();
    fixture.componentInstance.shape.set('block');
    vi.advanceTimersByTime(SKELETON_DELAY_MS);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.py-skeleton')?.classList).toContain('py-skeleton--block');
    expect(root.querySelectorAll('.py-skeleton__bar')).toHaveLength(1);
  });

  it('never shows when destroyed before the delay (the timer is cleared)', () => {
    const fixture = create();
    const clear = vi.spyOn(globalThis, 'clearTimeout');
    fixture.destroy();
    expect(clear).toHaveBeenCalled();
    vi.advanceTimersByTime(SKELETON_DELAY_MS);
  });
});
