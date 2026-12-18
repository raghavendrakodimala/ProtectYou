/**
 * T10.07 messages and file notes: US-46, US-47, US-48; AC-46.1..46.6, AC-47.1, AC-48.1..48.4; H49 (3 documents per message);
 * ui-spec D-15, D-16, D-17, S-08e, S-08f. Claim UK-MOT-000123 (UK motor). Message texts are unique per run.
 */
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures';
import {
  en, fileOfSize, openClaim, sectionTab, signIn, tabCount, uniqueName, type Account,
} from './helpers/t10-07-documents';

const CLAIM = 'UK-MOT-000123';
const REPAIRER = 'Northside Motors';
const PRIVACY = en('claim.dialogs.repairerMessage.privacyReminder');
const unique = (stem: string) => `${stem} ${Date.now().toString(36)}${Math.random().toString(36).slice(2, 5)}`;

type Locator = ReturnType<Page['getByRole']>;

async function asAdjuster(page: Page, account: Account = 'adjuster.a') {
  await signIn(page, account);
  await openClaim(page, CLAIM);
}
const header = (page: Page, key: string) => page.getByRole('button', { name: en(`enum.claimAction.${key}`), exact: true });
const dialogOf = (page: Page, titleKey: string) => page.getByRole('dialog', { name: en(titleKey, { claimNumber: CLAIM }) });

async function pick(page: Page, dialog: Locator, field: string, option: string) {
  await dialog.getByRole('combobox', { name: new RegExp(`^${field}`) }).click();
  await page.getByRole('option', { name: option, exact: true }).click();
}

test.describe('repairer messages (D-15, D-16, S-08e)', () => {

  test('AC-46.1 and AC-46.2: only UK partner repairers are offered, no vendors, and the privacy reminder shows', async ({ page }) => {
    await asAdjuster(page);
    await header(page, 'SendRepairerMessage').click();
    const dialog = dialogOf(page, 'claim.dialogs.repairerMessage.title');
    await expect(dialog.getByText(PRIVACY)).toBeVisible();
    await dialog.getByRole('combobox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.recipient')}`) }).click();
    const options = page.getByRole('option');
    await expect(options.filter({ hasText: REPAIRER })).toHaveCount(1);
    await expect(options.filter({ hasText: /Fenwick Lane|Ashgrove|Pemberly/ })).toHaveCount(0); // vendors
    await expect(options.filter({ hasText: /Liffeyvale|Glenmore/ })).toHaveCount(0); // other market
  });

  test('AC-46.3 and AC-46.6: a sent message appears at once, outbound and sent, with no edit or delete', async ({ page }) => {
    await asAdjuster(page);
    const text = unique('Please confirm the parts delivery date');
    await header(page, 'SendRepairerMessage').click();
    const dialog = dialogOf(page, 'claim.dialogs.repairerMessage.title');
    await pick(page, dialog, en('claim.dialogs.repairerMessage.recipient'), REPAIRER);
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.text')}`) }).fill(text);
    await dialog.getByRole('button', { name: en('claim.dialogs.repairerMessage.confirm'), exact: true }).click();
    await expect(page.getByText(en('claim.dialogs.repairerMessage.success'))).toBeVisible();

    await sectionTab(page, 'messages').click();
    await page.getByRole('button', { name: new RegExp(REPAIRER) }).click();
    const message = page.getByRole('listitem').filter({ hasText: text });
    await expect(message).toContainText('Outbound');
    await expect(message).toContainText('Adjuster A');
    await expect(message).toContainText(en('claim.sections.messages.sentSimulated'));
    await expect(message).toContainText('UTC');
    await expect(message.getByRole('button', { name: /edit|delete|remove/i })).toHaveCount(0);
  });

  test('AC-46.4: an empty message and a 4001-character message are refused with the 1-4000 length', async ({ page }) => {
    await asAdjuster(page);
    await header(page, 'SendRepairerMessage').click();
    const dialog = dialogOf(page, 'claim.dialogs.repairerMessage.title');
    await pick(page, dialog, en('claim.dialogs.repairerMessage.recipient'), REPAIRER);
    const send = dialog.getByRole('button', { name: en('claim.dialogs.repairerMessage.confirm'), exact: true });
    await send.click();
    await expect(dialog.getByText(en('mirror.TEXT_LENGTH_INVALID.Detail', { min: 1, max: 4000 })).first()).toBeVisible();
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.text')}`) }).fill('x'.repeat(4001));
    await send.click();
    await expect(dialog.getByText(en('mirror.TEXT_LENGTH_INVALID.Detail', { min: 1, max: 4000 })).first()).toBeVisible();
    await expect(dialog).toBeVisible();
  });

  test('AC-46.5 and H49: an attachment needs a type and the claim-number confirmation; a fourth file is refused', async ({ page }) => {
    await asAdjuster(page);
    await header(page, 'SendRepairerMessage').click();
    const dialog = dialogOf(page, 'claim.dialogs.repairerMessage.title');
    await pick(page, dialog, en('claim.dialogs.repairerMessage.recipient'), REPAIRER);
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.repairerMessage.text')}`) }).fill(unique('With files'));
    const input = dialog.locator('input[type="file"]');

    await input.setInputFiles([1, 2, 3].map((n) => fileOfSize(uniqueName(`att${n}`, 'pdf'), 1024, 'pdf')));
    await expect(dialog.getByText(en('common.attachmentField.count', { count: 3, max: 3 }))).toBeVisible();
    await input.setInputFiles(fileOfSize(uniqueName('att4', 'pdf'), 1024, 'pdf'));
    await expect(dialog.getByText(en('mirror.MESSAGE_DOCUMENT_LIMIT_EXCEEDED.Detail', { maxDocuments: 3 }))).toBeVisible();
    await expect(dialog.getByText(en('common.attachmentField.count', { count: 3, max: 3 }))).toBeVisible(); // the three stay

    // Sending without types or confirmation records nothing.
    const before = await tabCount(page, 'messages');
    await dialog.getByRole('button', { name: en('claim.dialogs.repairerMessage.confirm'), exact: true }).click();
    await expect(dialog.getByText(en('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail')).first()).toBeVisible();
    await expect(dialog).toBeVisible();
    expect(await tabCount(page, 'messages')).toBe(before);
  });

  test('AC-46.5: a non-PDF/JPG/PNG attachment is refused in the browser with the EC-27 text', async ({ page }) => {
    await asAdjuster(page);
    await header(page, 'SendRepairerMessage').click();
    const dialog = dialogOf(page, 'claim.dialogs.repairerMessage.title');
    await dialog.locator('input[type="file"]').setInputFiles(fileOfSize(uniqueName('x', 'docx'), 2048, 'docx'));
    await expect(dialog.getByText(en('mirror.DOCUMENT_TYPE_NOT_ALLOWED.Detail'))).toBeVisible();
  });

  test('AC-47.1 and AC-47.2: Adjuster B logs a reply; it is inbound, logged by B, reply owed shows, threads stay apart', async ({ page }) => {
    await asAdjuster(page, 'adjuster.b');
    const text = unique('Parts arrive Friday');
    await header(page, 'LogRepairerReply').click();
    const dialog = dialogOf(page, 'claim.dialogs.logReply.title');
    await expect(dialog.getByText(PRIVACY)).toBeVisible();
    await pick(page, dialog, en('claim.dialogs.logReply.repairer'), REPAIRER);
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.logReply.text')}`) }).fill(text);
    await dialog.getByRole('button', { name: en('claim.dialogs.logReply.confirm'), exact: true }).click();
    await expect(page.getByText(en('claim.dialogs.logReply.success'))).toBeVisible();

    await expect(page.getByText(en('claim.tabs.replyOwed'), { exact: false }).first()).toBeAttached();
    await sectionTab(page, 'messages').click();
    await page.getByRole('button', { name: new RegExp(REPAIRER) }).click();
    const reply = page.getByRole('listitem').filter({ hasText: text });
    await expect(reply).toContainText(`Inbound from ${REPAIRER}`);
    await expect(reply).toContainText('logged by Adjuster B');
    await expect(page.getByText(en('claim.sections.messages.replyOwed')).first()).toBeVisible();
    // Another repairer's thread (if any) does not show this text.
    const threads = page.getByRole('navigation', { name: en('claim.sections.messages.threads') }).getByRole('button');
    for (const i of Array.from({ length: await threads.count() }, (_, n) => n)) {
      const t = threads.nth(i);
      if (!(await t.innerText()).includes(REPAIRER)) {
        await t.click();
        await expect(page.getByText(text)).toHaveCount(0);
      }
    }
  });

  test('Manager reads messages but has no New message or Log reply button', async ({ page }) => {
    await signIn(page, 'manager');
    await openClaim(page, CLAIM, 'messages');
    await expect(header(page, 'SendRepairerMessage')).toHaveCount(0);
    await expect(header(page, 'LogRepairerReply')).toHaveCount(0);
  });
});

test.describe('file notes (D-17, S-08f)', () => {

  test('AC-48.1 and AC-48.2: a note on a Closed claim shows author, time and text, with no edit or delete', async ({ page }) => {
    await signIn(page, 'adjuster.b');
    await openClaim(page, 'UK-MOT-000101'); // Closed (Settled)
    const text = unique('Called repairer, parts delayed');
    const before = (await tabCount(page, 'notes')) ?? 0;
    await header(page, 'AddFileNote').click();
    const dialog = page.getByRole('dialog', { name: en('claim.dialogs.fileNote.title', { claimNumber: 'UK-MOT-000101' }) });
    await expect(dialog.getByText(en('claim.dialogs.fileNote.lead'))).toBeVisible();
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.fileNote.text')}`) }).fill(text);
    await dialog.getByRole('button', { name: en('claim.dialogs.fileNote.confirm'), exact: true }).click();
    await expect(page.getByText(en('claim.dialogs.fileNote.success'))).toBeVisible();
    await expect(sectionTab(page, 'notes')).toContainText(`(${before + 1})`);

    await sectionTab(page, 'notes').click();
    const note = page.getByText(text).locator('xpath=ancestor::*[self::li or self::article or self::div][1]');
    await expect(note).toContainText('Adjuster B');
    await expect(note).toContainText('UTC');
    await expect(note.getByRole('button', { name: /edit|delete|remove/i })).toHaveCount(0);
  });

  test('AC-48.4: an empty note and a 4001-character note are refused with the 1-4000 length', async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, CLAIM);
    await header(page, 'AddFileNote').click();
    const dialog = dialogOf(page, 'claim.dialogs.fileNote.title');
    const add = dialog.getByRole('button', { name: en('claim.dialogs.fileNote.confirm'), exact: true });
    await add.click();
    await expect(dialog.getByText(en('mirror.TEXT_LENGTH_INVALID.Detail', { min: 1, max: 4000 })).first()).toBeVisible();
    await dialog.getByRole('textbox', { name: new RegExp(`^${en('claim.dialogs.fileNote.text')}`) }).fill('n'.repeat(4001));
    await add.click();
    await expect(dialog.getByText(en('mirror.TEXT_LENGTH_INVALID.Detail', { min: 1, max: 4000 })).first()).toBeVisible();
  });

  test('AC-48.3: the Manager can read notes but has no Add file note button', async ({ page }) => {
    await signIn(page, 'manager');
    await openClaim(page, CLAIM, 'notes');
    await expect(header(page, 'AddFileNote')).toHaveCount(0);
  });
});
