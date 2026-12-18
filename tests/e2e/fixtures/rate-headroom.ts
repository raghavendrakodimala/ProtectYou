import type { BrowserContext, Response } from '@playwright/test';

/**
 * RATE-HEADROOM (HLD-6.16 item 1; LLD-H54 H54-7/H54-8): the Demo host runs with the default limits,
 * so any 429 seen by any page of any context is a failed test. The fix for a trip is a higher
 * configured value, never removing the limiter. Installed automatically by `fixtures/index.ts`.
 */
export class RateHeadroom {
  readonly #trips: string[] = [];

  /** Watches every response of every page of the context (pages opened later included). */
  watch(context: BrowserContext): void {
    context.on('response', (response: Response) => {
      if (response.status() === 429) {
        this.#trips.push(`${response.request().method()} ${new URL(response.url()).pathname}`);
      }
    });
  }

  get trips(): readonly string[] {
    return this.#trips;
  }

  assertNone(): void {
    if (this.#trips.length > 0) {
      throw new Error(`RATE-HEADROOM: HTTP 429 under default limits for: ${this.#trips.join(', ')}`);
    }
  }
}
