import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, signal } from '@angular/core';

/** The shape of the placeholder: table rows, text lines, or one block. */
export type SkeletonShape = 'rows' | 'lines' | 'block';

/**
 * Delay before the skeleton appears (ui-spec §8.8 M-05: "Shown only if loading takes > 300 ms"), so a
 * fast load never flashes a placeholder.
 */
export const SKELETON_DELAY_MS = 300;

/**
 * Loading placeholder (design: Angular "Components" `SkeletonComponent`; ui-spec §8.8 M-05, S-03
 * "Loading"). Grey blocks with a soft shimmer (`--py-duration-shimmer-loop`, linear), hidden from
 * assistive technology (`aria-hidden`); the page announces loading and sets `aria-busy`. Appears only
 * after `SKELETON_DELAY_MS`; under reduced motion the global block stops the shimmer and the blocks are
 * static grey. Plain CSS, no library.
 */
@Component({
  selector: 'app-skeleton',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `
    @if (visible()) {
      <div class="py-skeleton" [class]="'py-skeleton--' + shape()">
        @for (item of items(); track item) {
          <div class="py-skeleton__bar"></div>
        }
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .py-skeleton {
      display: flex;
      flex-direction: column;
      gap: 8px;
      padding: 8px 0;
    }

    .py-skeleton__bar {
      position: relative;
      overflow: hidden;
      height: 16px;
      border-radius: 4px;
      background: var(--mat-sys-surface-container-high);
    }

    /* Shimmer: only transform is animated (ui-spec §8.8). */
    .py-skeleton__bar::after {
      content: "";
      position: absolute;
      inset: 0;
      background: linear-gradient(90deg, transparent, var(--mat-sys-surface-container-low), transparent);
      transform: translateX(-100%);
      animation: py-skeleton-shimmer var(--py-duration-shimmer-loop) linear infinite;
    }

    .py-skeleton--rows .py-skeleton__bar {
      height: 24px;
    }

    .py-skeleton--lines .py-skeleton__bar:last-child {
      width: 60%;
    }

    .py-skeleton--block .py-skeleton__bar {
      height: 120px;
    }

    @keyframes py-skeleton-shimmer {
      to {
        transform: translateX(100%);
      }
    }
  `,
})
export class SkeletonComponent {
  readonly shape = input<SkeletonShape>('rows');
  /** Number of bars (rows or lines); a block is always one bar. */
  readonly rows = input(1);

  protected readonly visible = signal(false);

  protected readonly items = computed(() =>
    Array.from({ length: this.shape() === 'block' ? 1 : Math.max(1, this.rows()) }, (_, i) => i));

  constructor() {
    const timer = setTimeout(() => this.visible.set(true), SKELETON_DELAY_MS);
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
  }
}
