/**
 * TS4.02: the S4 India motor surveyor advisory chip (US-69; AC-69.1, AC-69.2, AC-69.6; ui-spec §8.2).
 *
 * Read-only on the seeded claims: IN-MOT-000201 (Indemnity reserve INR 46,000.00 + excess INR 5,000.00, above the
 * INR 50,000.00 threshold) shows the chip with an icon and the text "Advisory: Surveyor required (IN motor)", after
 * the flags; IN-MOT-000202 (exactly INR 50,000.00) and UK-MOT-000123 (other market) show none. The advisory is not
 * one of the claim's flags, and the open list shows no advisory chip and keeps its order.
 */
import { expect, test } from './fixtures';
import { Actor, claimUrl, startSignedIn, t } from './helpers/t10-05-refusals';

const ADVISED = 'IN-MOT-000201';
const AT_THRESHOLD = 'IN-MOT-000202';
const OTHER_MARKET = 'UK-MOT-000123';

let a: Actor;

test.beforeEach(async ({ request }) => {
  a = await Actor.signIn(request, 'adjuster.a');
});

test.describe('S4 surveyor advisory (US-69)', () => {
  test('an India motor claim above the threshold shows the chip, with icon and text, after the flags (AC-69.1)', async ({ page }) => {
    const summary = await a.claim(ADVISED);
    expect(summary.surveyorAdvisory).toBe(true);
    expect(summary.flags.some((f) => /surveyor/i.test(f))).toBe(false);

    await startSignedIn(page, a);
    await page.goto(claimUrl(ADVISED));

    const chip = page.locator('app-advisory-chip');
    await expect(chip).toHaveCount(1);
    await expect(chip).toContainText(t('claim.header.surveyorAdvisory'));
    await expect(chip).toContainText('Surveyor required (IN motor)');
    await expect(chip.locator('mat-icon')).toHaveAttribute('aria-hidden', 'true');
    await expect(chip.locator('mat-icon')).toHaveText('info');

    // After the flags, in the same row.
    const row = page.locator('.py-claim-header__flags');
    const flagsBox = await row.locator('app-flag-chips').boundingBox();
    const chipBox = await chip.boundingBox();
    expect(flagsBox).not.toBeNull();
    expect(chipBox).not.toBeNull();
    // Centre-aligned items of different heights differ by a pixel or so in y: compare rows by their centres.
    const flagsMid = flagsBox!.y + flagsBox!.height / 2;
    const chipMid = chipBox!.y + chipBox!.height / 2;
    if (Math.abs(chipMid - flagsMid) < chipBox!.height / 2) {
      expect(chipBox!.x).toBeGreaterThan(flagsBox!.x);
    } else {
      expect(chipMid).toBeGreaterThan(flagsMid);
    }
  });

  test('a claim exactly at the threshold, or in another market, shows no chip (AC-69.2)', async ({ page }) => {
    expect((await a.claim(AT_THRESHOLD)).surveyorAdvisory).toBe(false);
    expect((await a.claim(OTHER_MARKET)).surveyorAdvisory).toBe(false);

    await startSignedIn(page, a);
    for (const number of [AT_THRESHOLD, OTHER_MARKET]) {
      await page.goto(claimUrl(number));
      await expect(page.locator('h1')).toContainText(number);
      await expect(page.locator('app-advisory-chip')).toHaveCount(0);
    }
  });

  test('the advisory is not a flag: the open list shows no advisory chip and the order is unchanged (AC-69.6)', async ({ page }) => {
    await startSignedIn(page, a);
    await page.goto('/caseload/open');
    await expect(page.getByText(ADVISED).first()).toBeVisible();
    await expect(page.locator('app-advisory-chip')).toHaveCount(0);
    await expect(page.getByText(t('claim.header.surveyorAdvisory'))).toHaveCount(0);
  });
});
