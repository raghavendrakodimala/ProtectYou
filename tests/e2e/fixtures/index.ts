import { execFileSync } from 'node:child_process';
import { test as base, expect, type Browser, type BrowserContext, type Page } from '@playwright/test';
import { CspCollector } from './csp-collector';
import type { DemoUser } from './env';
import { RateHeadroom } from './rate-headroom';
import { newSignedInContext, signInAs } from './sign-in';

/**
 * The one `test` every G10 spec imports. Automatic fixtures:
 * - `rateHeadroom` (RATE-HEADROOM): watches the default context and every context made through
 *   `signedIn`; the test fails at the end if any response was 429.
 * - `csp` (LD-20): a collector attached to the default context and to `signedIn` contexts; call
 *   `await csp.violations()` to assert, or rely on the automatic end-of-test check.
 */
/** Spec file the Demo database was last reseeded for (one worker, so module state is shared). */
let reseededFor: string | undefined;

/** Resets the Demo database to its starting state (the `reseed` verb, as global-setup does). */
function reseed(): void {
  execFileSync(
    'dotnet',
    ['run', '--project', '../backend/ProtectYou.Api', '-c', 'Release', '--no-build', '--no-launch-profile', '--', 'reseed'],
    { env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Demo' }, stdio: 'inherit' },
  );
}

interface Fixtures {
  /** Reseeds the Demo data once before the first test of each spec file, so specs are order-independent. */
  freshData: void;
  rateHeadroom: RateHeadroom;
  csp: CspCollector;
  /** Opens a new isolated context signed in as `user`; closed after the test. */
  signedIn: (user: DemoUser) => Promise<{ context: BrowserContext; page: Page }>;
  /** Signs the default `page` in as `user`. */
  signIn: (user: DemoUser) => Promise<void>;
}

export const test = base.extend<Fixtures>({
  freshData: [
    async ({}, use, testInfo) => {
      if (reseededFor !== testInfo.file) {
        reseed();
        reseededFor = testInfo.file;
      }
      await use();
    },
    { auto: true },
  ],
  rateHeadroom: [
    async ({ context }, use) => {
      const headroom = new RateHeadroom();
      headroom.watch(context);
      await use(headroom);
      headroom.assertNone();
    },
    { auto: true },
  ],
  csp: [
    async ({ context }, use) => {
      const collector = new CspCollector();
      await collector.attach(context);
      await use(collector);
    },
    { auto: true },
  ],
  signedIn: async ({ browser, rateHeadroom, csp }, use) => {
    const opened: BrowserContext[] = [];
    await use(async (user) => {
      const made = await newSignedInContext(browser as Browser, user, async (context) => {
        rateHeadroom.watch(context);
        await csp.attach(context);
      });
      opened.push(made.context);
      return made;
    });
    for (const context of opened) await context.close();
  },
  signIn: async ({ page }, use) => {
    await use((user) => signInAs(page, user));
  },
});

export { expect };
export { LD20_CSP, USERS, BASE_URL, demoPassword, type DemoUser } from './env';
export { t, textsUnder } from './messages';
export { expectNoAxeViolations } from './axe';
export { CspCollector } from './csp-collector';
export { RateHeadroom } from './rate-headroom';
export { signInAs, newSignedInContext } from './sign-in';
