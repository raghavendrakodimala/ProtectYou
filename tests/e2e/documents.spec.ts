/**
 * T10.07 documents: US-43, US-44, US-45; AC-43.1..43.3, AC-44.1..44.3, AC-45.1, AC-45.3; NFR-12j; ui-spec D-14, S-08d.
 * Claim UK-MOT-000123 (Approved, UK). Files get unique names, so reruns on one reseeded database stay valid.
 */
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures';
import {
  LIMIT_BYTES, en, fileOfSize, openClaim, sectionTab, signIn, tabCount, uniqueName,
} from './helpers/t10-07-documents';

const CLAIM = 'UK-MOT-000123';
const REFUSAL = en('mirror.DOCUMENT_TYPE_NOT_ALLOWED.Detail'); // "Only PDF, JPG or PNG up to 10 MB." (EC-27)
const ESTIMATE = 'Repair Estimate';

test.describe('documents (D-14, S-08d)', () => {
  test.beforeEach(async ({ page }) => {
    await signIn(page, 'adjuster.a');
    await openClaim(page, CLAIM);
  });

  async function openAttach(page: Page) {
    await page.getByRole('button', { name: en('enum.claimAction.AttachDocument'), exact: true }).click();
    const dialog = page.getByRole('dialog', { name: en('claim.dialogs.attachDocument.title', { claimNumber: CLAIM }) });
    await expect(dialog).toBeVisible();
    return dialog;
  }
  const chooseFile = (dialog: ReturnType<Page['getByRole']>, file: ReturnType<typeof fileOfSize>) =>
    dialog.locator('input[type="file"]').setInputFiles(file);
  async function chooseType(page: Page, dialog: ReturnType<Page['getByRole']>) {
    await dialog.getByRole('combobox', { name: new RegExp(`^${en('claim.dialogs.attachDocument.type')}`) }).click();
    await page.getByRole('option', { name: ESTIMATE, exact: true }).click();
  }
  const confirmBox = (dialog: ReturnType<Page['getByRole']>) =>
    dialog.getByRole('checkbox', { name: new RegExp(en('claim.dialogs.attachDocument.confirmClaimNumber')) });
  const attachButton = (dialog: ReturnType<Page['getByRole']>) =>
    dialog.getByRole('button', { name: en('claim.dialogs.attachDocument.confirm'), exact: true });

  test('AC-43.1: a 2 MB PDF with a type and the confirmation is listed and counted', async ({ page }) => {
    const before = (await tabCount(page, 'documents')) ?? 0;
    const name = uniqueName('estimate', 'pdf');
    const dialog = await openAttach(page);
    await chooseFile(dialog, fileOfSize(name, 2 * 1024 * 1024, 'pdf'));
    await expect(dialog.getByText(`${name} · 2.0 MB`)).toBeVisible();
    await chooseType(page, dialog);
    await confirmBox(dialog).check();
    await attachButton(dialog).click();

    await expect(page.getByText(en('claim.dialogs.attachDocument.success'))).toBeVisible();
    await expect(dialog).toBeHidden();
    // Tab count goes up by one (EP: tab counts update).
    await expect(sectionTab(page, 'documents')).toContainText(`(${before + 1})`);

    await sectionTab(page, 'documents').click();
    const row = page.getByRole('row').filter({ hasText: name });
    await expect(row).toContainText(ESTIMATE);
    await expect(row).toContainText('2.0 MB');
    await expect(row).toContainText('Adjuster A');
    await expect(row).toContainText(/UTC|\d{4}, \d{2}:\d{2}/);
    // AC-45.1: no delete or replace is offered anywhere on the row.
    await expect(row.getByRole('button', { name: /delete|remove|replace/i })).toHaveCount(0);
  });

  test('AC-43.2 and AC-43.3: no type or no confirmation attaches nothing and names each missing field', async ({ page }) => {
    const before = await tabCount(page, 'documents');
    const dialog = await openAttach(page);
    await chooseFile(dialog, fileOfSize(uniqueName('no-type', 'pdf'), 1024, 'pdf'));
    await attachButton(dialog).click();

    await expect(dialog.getByText(en('mirror.VALIDATION_FAILED.Field.documentType.Required')).first()).toBeVisible();
    await expect(dialog.getByText(en('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail')).first()).toBeVisible();
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: en('common.cancel'), exact: true }).click();
    await expect(dialog).toBeHidden();
    expect(await tabCount(page, 'documents')).toBe(before);
  });

  test('AC-43.3: type chosen but the claim number not confirmed attaches nothing', async ({ page }) => {
    const dialog = await openAttach(page);
    await chooseFile(dialog, fileOfSize(uniqueName('no-confirm', 'pdf'), 1024, 'pdf'));
    await chooseType(page, dialog);
    await attachButton(dialog).click();
    await expect(dialog.getByText(en('mirror.CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail')).first()).toBeVisible();
    await expect(dialog).toBeVisible();
  });

  for (const [label, kind, ext] of [['DOCX', 'docx', 'docx'], ['HEIC photo', 'heic', 'heic'], ['ZIP', 'zip', 'zip']] as const) {
    test(`AC-44.1: a ${label} is refused in the browser with the EC-27 text, before any upload`, async ({ page }) => {
      const uploads: string[] = [];
      page.on('request', (r) => { if (r.method() === 'POST' && /documents/.test(r.url())) uploads.push(r.url()); });
      const dialog = await openAttach(page);
      await chooseFile(dialog, fileOfSize(uniqueName('bad', ext), 4096, kind));
      await expect(dialog.getByText(REFUSAL)).toBeVisible();
      await expect(dialog.getByText(/bad-.*\.(docx|heic|zip) · /)).toHaveCount(0); // not kept as the chosen file
      expect(uploads).toEqual([]);
    });
  }

  test('NFR-12j and AC-44.3: an 11 MB file and a 10,485,761-byte JPG are refused in the browser, nothing sent', async ({ page }) => {
    const uploads: string[] = [];
    page.on('request', (r) => { if (r.method() === 'POST' && /documents/.test(r.url())) uploads.push(r.url()); });
    const dialog = await openAttach(page);
    await chooseFile(dialog, fileOfSize(uniqueName('big', 'pdf'), 11 * 1024 * 1024, 'pdf'));
    await expect(dialog.getByText(REFUSAL)).toBeVisible();
    await chooseFile(dialog, fileOfSize(uniqueName('one-over', 'jpg'), LIMIT_BYTES + 1, 'jpg'));
    await expect(dialog.getByText(REFUSAL)).toBeVisible();
    expect(uploads).toEqual([]);
  });

  test('AC-44.2: a PNG of exactly 10,485,760 bytes is accepted and shown as 10.0 MB', async ({ page }) => {
    const name = uniqueName('at-limit', 'png');
    const dialog = await openAttach(page);
    await chooseFile(dialog, fileOfSize(name, LIMIT_BYTES, 'png'));
    await expect(dialog.getByText(`${name} · 10.0 MB`)).toBeVisible();
    await expect(dialog.getByText(REFUSAL)).toHaveCount(0);
    await chooseType(page, dialog);
    await confirmBox(dialog).check();
    await attachButton(dialog).click();
    await expect(page.getByText(en('claim.dialogs.attachDocument.success'))).toBeVisible();
    await sectionTab(page, 'documents').click();
    await expect(page.getByRole('row').filter({ hasText: name })).toContainText('10.0 MB');
  });

  test('AC-45.2: a corrected estimate is a separate document; both are listed', async ({ page }) => {
    const names = [uniqueName('est-v1', 'pdf'), uniqueName('est-v2', 'pdf')];
    for (const name of names) {
      const dialog = await openAttach(page);
      await chooseFile(dialog, fileOfSize(name, 2048, 'pdf'));
      await chooseType(page, dialog);
      await confirmBox(dialog).check();
      await attachButton(dialog).click();
      await expect(dialog).toBeHidden();
    }
    await sectionTab(page, 'documents').click();
    for (const name of names) await expect(page.getByRole('row').filter({ hasText: name })).toHaveCount(1);
  });

  test('AC-45.3 and SEC-08: Download triggers a file save with the original name and opens no tab', async ({ page, context }) => {
    const name = uniqueName('download', 'pdf');
    const dialog = await openAttach(page);
    await chooseFile(dialog, fileOfSize(name, 3000, 'pdf'));
    await chooseType(page, dialog);
    await confirmBox(dialog).check();
    await attachButton(dialog).click();
    await expect(dialog).toBeHidden();
    await sectionTab(page, 'documents').click();

    const popups: unknown[] = [];
    context.on('page', (p) => popups.push(p));
    const [download] = await Promise.all([
      page.waitForEvent('download'),
      page.getByRole('button', { name: en('claim.sections.documents.openNamed', { name }) }).click(),
    ]);
    expect(download.suggestedFilename()).toBe(name);
    expect(popups).toEqual([]);
    expect(page.url()).toContain(`/claims/${CLAIM}/documents`); // never rendered inside the app
  });
});

test.describe('documents as the Manager (FR-78, S-08d)', () => {
  test('the Manager has no attach button (download by the Manager needs a seeded document: not covered)', async ({ page }) => {
    await signIn(page, 'manager');
    await openClaim(page, CLAIM, 'documents');
    await expect(page.getByRole('button', { name: en('enum.claimAction.AttachDocument'), exact: true })).toHaveCount(0);
  });
});

test.describe('documents, unauthenticated', () => {
  test('a claim deep link without a session leads to sign-in, not to document data', async ({ page }) => {
    await page.goto(`/claims/${CLAIM}/documents`);
    await expect(page).toHaveURL(/sign-in/);
  });
});
