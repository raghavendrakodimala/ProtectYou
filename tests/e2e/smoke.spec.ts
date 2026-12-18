import { expect, test, t, USERS } from './fixtures';

/** TA-13 smoke: the demo build is served and an Adjuster reaches "My open claims" (AC-01.1). */
test('adjuster signs in and sees My open claims', async ({ page, signIn }) => {
  await signIn('adjuster.a');
  await expect(page).toHaveURL(/\/caseload\/mine/);
  await expect(page.getByText(t('shell.tabs.mine')).first()).toBeVisible();
});

test('every demo user can sign in on a fresh context', async ({ signedIn }) => {
  for (const user of USERS) {
    const { page } = await signedIn(user);
    await expect(page).not.toHaveURL(/\/sign-in/);
  }
});
