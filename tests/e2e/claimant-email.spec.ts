/**
 * TS3.02 manual claimant email (S3): US-68; FR-142, FR-143; ui-spec D-15 (claimant recipient), S-08e, S-08h; E45.
 * The email is sent from the New message dialog with the recipient "Claimant (email, simulated)". It is accepted on an open and
 * on a closed claim, shows in History, and never changes the flags. Texts are unique per run.
 */
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures';
import { en, openClaim, sectionTab, signIn, tabCount } from './helpers/t10-07-documents';

const OPEN_CLAIM = 'UK-MOT-000123';
const CLOSED_CLAIM = 'UK-MOT-000101';
const unique = (stem: string) => `${stem} ${Date.now().toString(36)}${Math.random().toString(36).slice(2, 5)}`;

const newMessage = (page: Page) =>
  page.getByRole('button', { name: en('enum.claimAction.SendRepairerMessage'), exact: true });
const dialogOf = (page: Page, claimNumber: string) =>
  page.getByRole('dialog', { name: en('claim.dialogs.repairerMessage.title', { claimNumber }) });
const flagChips = (page: Page) => page.locator('app-claim-header').getByText(en('enum.flag.ReplyOwed'), { exact: true });

async function chooseClaimant(page: Page, claimNumber: string) {
  await newMessage(page).click();
  const dialog = dialogOf(page, claimNumber);
  await dialog.getByRole('combobox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.recipient')}`) }).click();
  await page.getByRole('option', { name: en('claim.dialogs.repairerMessage.recipientClaimant'), exact: true }).click();
  return dialog;
}

async function send(page: Page, dialog: ReturnType<typeof dialogOf>, subject: string, text: string) {
  await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.subject')}`) }).fill(subject);
  await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.text')}`) }).fill(text);
  await dialog.getByRole('button', { name: en('claim.dialogs.repairerMessage.confirm'), exact: true }).click();
}

test.describe('claimant email (S3, D-15, E45)', () => {

  test('US-68: the claimant option shows a subject and no attachments, and a sent email is in History without changing the flags', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, OPEN_CLAIM);
    const flagsBefore = await flagChips(page).count();
    const dialog = await chooseClaimant(page, OPEN_CLAIM);
    await expect(dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.subject')}`) })).toBeVisible();
    await expect(dialog.locator('input[type="file"]')).toHaveCount(0);

    const subject = unique('About your complaint');
    const messagesBefore = (await tabCount(page, 'messages')) ?? 0;
    await send(page, dialog, subject, unique('We have reviewed your complaint'));
    await expect(page.getByText(en('claim.dialogs.repairerMessage.claimantSuccess'))).toBeVisible();
    await expect(dialog).toBeHidden();
    await expect(flagChips(page)).toHaveCount(flagsBefore);
    await expect(sectionTab(page, 'messages')).toContainText(`(${messagesBefore + 1})`);
    await sectionTab(page, 'messages').click();
    await page.getByRole('button', { name: en('claim.sections.messages.claimantThread') }).click();
    await expect(page.getByText(subject)).toBeVisible();

    await openClaim(page, OPEN_CLAIM, 'history');
    const entry = page.locator('.py-history__entry').filter({ hasText: en('enum.auditEventType.ClaimantEmailSent') }).first();
    await expect(entry).toBeVisible();
    await expect(entry).toContainText('Adjuster A');
    await expect(entry).toContainText(/\d{1,2} \w{3} 20\d\d/);
  });

  test('FR-142: an email is accepted on a closed claim from an adjuster who is not the assignee', async ({ page }) => {
    await signIn(page, 'adjuster.b');
    await openClaim(page, CLOSED_CLAIM);
    const dialog = await chooseClaimant(page, CLOSED_CLAIM);

    await send(page, dialog, unique('About your complaint'), unique('Thank you for your patience'));

    await expect(page.getByText(en('claim.dialogs.repairerMessage.claimantSuccess'))).toBeVisible();
    await openClaim(page, CLOSED_CLAIM, 'history');
    await expect(page.locator('.py-history__entry').filter({ hasText: en('enum.auditEventType.ClaimantEmailSent') }).first()).toBeVisible();
  });

  test('AC-46.4 applies: an empty subject and text are refused with the 1-4000 length and nothing is sent', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, OPEN_CLAIM);
    const dialog = await chooseClaimant(page, OPEN_CLAIM);

    await dialog.getByRole('button', { name: en('claim.dialogs.repairerMessage.confirm'), exact: true }).click();

    await expect(dialog.getByText(en('mirror.TEXT_LENGTH_INVALID.Detail', { min: 1, max: 4000 })).first()).toBeVisible();
    await expect(dialog).toBeVisible();
  });
});
