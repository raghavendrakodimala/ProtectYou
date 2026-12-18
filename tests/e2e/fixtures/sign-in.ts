import { expect, type Browser, type BrowserContext, type Page } from '@playwright/test';
import { demoPassword, type DemoUser } from './env';
import { t } from './messages';

/** Signs in through the S-01 form on `page` and waits until the start page replaced it. */
export async function signInAs(page: Page, user: DemoUser): Promise<void> {
  await page.goto('/sign-in');
  await page.getByLabel(t('auth.username')).fill(user);
  await page.getByLabel(t('auth.password'), { exact: false }).first().fill(demoPassword());
  await page.getByRole('button', { name: t('auth.signIn'), exact: true }).click();
  await expect(page).not.toHaveURL(/\/sign-in/);
}

/** A fresh browser context (own sessionStorage, own cookies) with one signed-in page. */
export async function newSignedInContext(
  browser: Browser,
  user: DemoUser,
  prepare?: (context: BrowserContext) => Promise<void> | void,
): Promise<{ context: BrowserContext; page: Page }> {
  const context = await browser.newContext();
  await prepare?.(context);
  const page = await context.newPage();
  await signInAs(page, user);
  return { context, page };
}
