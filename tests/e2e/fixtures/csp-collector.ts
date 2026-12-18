import type { BrowserContext, ConsoleMessage } from '@playwright/test';

/**
 * LD-20 collector: records every `securitypolicyviolation` event (in every frame and across
 * navigations: each event is pushed to the Node side the moment it fires) and every console
 * error that mentions the Content Security Policy.
 */
export class CspCollector {
  readonly #found: string[] = [];

  async attach(context: BrowserContext): Promise<void> {
    await context.exposeFunction('__reportCsp', (text: string) => {
      this.#found.push(text);
    });
    await context.addInitScript(() => {
      document.addEventListener('securitypolicyviolation', (e) => {
        void (window as unknown as { __reportCsp(text: string): Promise<void> }).__reportCsp(
          `${e.violatedDirective} blocked ${e.blockedURI || 'inline'} at ${e.sourceFile || 'page'}`,
        );
      });
    });
    context.on('console', (message: ConsoleMessage) => {
      if (message.type() === 'error' && /content security policy/i.test(message.text())) {
        this.#found.push(message.text());
      }
    });
  }

  /** Every violation and CSP console error seen so far. */
  async violations(): Promise<string[]> {
    return [...this.#found];
  }
}
