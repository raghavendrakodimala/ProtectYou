/**
 * T10.08 reduced motion: NFR-01; ui-spec §8.8 ("prefers-reduced-motion: reduce sets every duration to 0 ms and stops all
 * loops"; "money values never animate"), M-05 (skeleton static), M-07 (spinner static).
 */
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures';
import { en, openClaim, signIn } from './helpers/t10-07-documents';


/** Every element whose computed animation or transition duration is above 0, or whose animation loops. */
async function animatedElements(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const out: string[] = [];
    const ms = (list: string) => list.split(',').map((v) => parseFloat(v) * (v.trim().endsWith('ms') ? 1 : 1000));
    for (const el of Array.from(document.querySelectorAll('body *'))) {
      const s = getComputedStyle(el);
      const durations = [...ms(s.animationDuration), ...ms(s.transitionDuration)];
      const looping = s.animationName !== 'none' && s.animationIterationCount !== '1' && s.animationDuration !== '0s';
      if (durations.some((d) => d > 0) || looping) {
        out.push(`${el.tagName.toLowerCase()}.${(el as HTMLElement).className} (${s.animationName}; ${s.animationDuration}; ${s.transitionDuration})`);
      }
    }
    return out;
  });
}

test.describe('reduced motion (reducedMotion: reduce)', () => {
  test.use({ reducedMotion: 'reduce' });

  test('media query matches and no element has a non-zero animation or transition duration on lists, claim and dialog', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    expect(await page.evaluate(() => matchMedia('(prefers-reduced-motion: reduce)').matches)).toBe(true);

    await page.goto('/caseload/mine');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    expect(await animatedElements(page), 'list page').toEqual([]);

    await openClaim(page, 'UK-MOT-000123');
    expect(await animatedElements(page), 'claim page').toEqual([]);

    await page.getByRole('button', { name: en('enum.claimAction.AddFileNote'), exact: true }).click();
    await expect(page.getByRole('dialog')).toBeVisible(); // M-01: focus and dialog are there at once
    expect(await animatedElements(page), 'dialog open (M-01)').toEqual([]);
  });

  test('M-07: a busy button shows no spinning spinner under reduced motion', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, 'UK-MOT-000123');
    // Hold the note request open so the busy state stays on screen.
    await page.route('**/api/claims/*/notes', async (route) => { await new Promise((r) => setTimeout(r, 1500)); await route.continue(); });
    await page.getByRole('button', { name: en('enum.claimAction.AddFileNote'), exact: true }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.fileNote.text')}`) }).fill(`motion check ${Date.now()}`);
    const confirm = dialog.getByRole('button', { name: en('claim.dialogs.fileNote.confirm'), exact: true });
    await confirm.click();
    const busy = dialog.getByRole('button', { name: en('common.saving') });
    await expect(busy).toBeVisible();
    const spinning = await busy.evaluate((b) => Array.from(b.querySelectorAll('*')).some((e) => {
      const s = getComputedStyle(e);
      return s.animationName !== 'none' && parseFloat(s.animationDuration) > 0;
    }));
    expect(spinning, 'spinner animation (duration 0 means static)').toBe(false);
    await page.unroute('**/api/claims/*/notes');
  });

  test('money values are never animated: no transition or animation on any money text', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, 'UK-MOT-000123', 'financials');
    const offenders = await page.evaluate(() => {
      const out: string[] = [];
      for (const el of Array.from(document.querySelectorAll('app-money, app-money *, td, [class*="money"]'))) {
        if (!/[£$€₹]|\bGBP\b|\d[.,]\d{2}/.test(el.textContent ?? '')) continue;
        const s = getComputedStyle(el);
        const t = s.transitionProperty.split(',').map((x) => x.trim());
        if (s.animationName !== 'none' || (parseFloat(s.transitionDuration) > 0 && t.some((p) => p === 'all' || /content|width|font/.test(p)))) {
          out.push(`${el.tagName}.${(el as HTMLElement).className}`);
        }
      }
      return out;
    });
    expect(offenders).toEqual([]);
  });
});

test.describe('motion without the preference (control)', () => {
  test.use({ reducedMotion: 'no-preference' });

  test('the same page does animate somewhere, so the reduced-motion check above can fail', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, 'UK-MOT-000123');
    await page.getByRole('button', { name: en('enum.claimAction.AddFileNote'), exact: true }).click();
    await expect(page.getByRole('dialog')).toBeVisible();
    expect((await animatedElements(page)).length).toBeGreaterThan(0);
  });
});
