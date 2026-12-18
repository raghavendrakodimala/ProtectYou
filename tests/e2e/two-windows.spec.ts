/**
 * T10.06 Two windows (ui-spec F-06, F-07, D-22; design SQ-07, SQ-08; US-02, US-29, US-57; G6; NFR-05).
 *
 * Every test uses two browser contexts (two windows, each with its own per-tab session, FR-05). The server sends the
 * stale-change text ("Updated by {name} at {time} UTC. Review the changes and try again."), so it is matched by pattern.
 * Seeded claims: AU-MOT-000123 (InAssessment, adjuster.a) and UK-MOT-000131 (AwaitingInformation, adjuster.a). The tests
 * change them, run in order and need a fresh `reseed` (done by the Playwright `globalSetup`).
 */
import type { BrowserContext, Page } from '@playwright/test';
import {
  action, claimHeader, dialog, expect, gotoSection, isoDateFromToday, openClaim, setReserve, snackbar,
  startsWith, test, text, type DemoUser,
} from './helpers/t10-04-walkthrough';

const STALE = /Updated by .+ at \d{1,2}:\d{2}(?: UTC)?\. Review the changes and try again\./;

test.describe.configure({ mode: 'serial' });

type SignedIn = (user: DemoUser) => Promise<{ context: BrowserContext; page: Page }>;

/** A new window (own context, own per-tab session) signed in through the harness, opened on the claim. */
async function window(signedIn: SignedIn, user: DemoUser, claimNumber: string): Promise<{ context: BrowserContext; page: Page }> {
  const { context, page } = await signedIn(user);
  await openClaim(page, claimNumber);
  return { context, page };
}

test('AC-02.2 two windows, two people: each window shows and acts as its own person', async ({ signedIn }) => {
  const w1 = await window(signedIn, 'adjuster.a', 'AU-MOT-000123');
  const w2 = await window(signedIn, 'adjuster.b', 'AU-MOT-000123');
  try {
    await expect(w1.page.getByText(text('shell.userMenu', { name: 'Adjuster A', role: 'Adjuster' }))).toBeVisible();
    await expect(w2.page.getByText(text('shell.userMenu', { name: 'Adjuster B', role: 'Adjuster' }))).toBeVisible();
    // B is not the assignee of AU-MOT-000123: the non-assignee line and Take over, no assignee actions.
    await expect(claimHeader(w2.page)).toContainText('Adjuster A');
    await expect(claimHeader(w2.page).getByRole('button', { name: text('claim.header.takeOver') })).toBeVisible();
    await expect(action(w2.page, 'SetReserve')).toHaveCount(0);
    await expect(action(w1.page, 'SetReserve')).toBeVisible();
  } finally {
    await w1.context.close();
    await w2.context.close();
  }
});

test('AC-57.1, AC-57.5 F-07 stale change: refused naming the colleague and time, input kept after Reload claim, then accepted', async ({ signedIn }) => {
  const claim = 'AU-MOT-000123';
  const w1 = await window(signedIn, 'adjuster.a', claim);
  const w2 = await window(signedIn, 'adjuster.a', claim);
  try {
    // Window 2 changes the Indemnity reserve (version moves on) and appends a file note (which must not matter).
    await setReserve(w2.page, claim, 'Indemnity', '2000.00', 'Supplementary repair estimate received.');
    await action(w2.page, 'AddFileNote').click();
    const note = dialog(w2.page, 'claim.dialogs.fileNote.title', { claimNumber: claim });
    await note.getByLabel(startsWith(text('claim.dialogs.fileNote.text'))).fill('Estimate checked against the policy schedule.');
    await note.getByRole('button', { name: text('claim.dialogs.fileNote.confirm') }).click();
    await expect(snackbar(w2.page, text('claim.dialogs.fileNote.success'))).toBeVisible();

    // Window 1 still holds the old version and submits a status change.
    const reason = 'Waiting for the repairer to send the final invoice.';
    await action(w1.page, 'AskForInformation').click();
    const ask = dialog(w1.page, 'claim.dialogs.askForInformation.title', { claimNumber: claim });
    await ask.getByLabel(startsWith(text('claim.dialogs.askForInformation.reason'))).fill(reason);
    await ask.getByLabel(startsWith(text('claim.dialogs.followUpDate.label'))).fill(isoDateFromToday(7));
    await ask.getByRole('button', { name: text('claim.dialogs.askForInformation.confirm') }).click();

    const alert = ask.getByRole('alert').filter({ hasText: STALE });
    await expect(alert).toBeVisible();
    await expect(alert).toContainText('Adjuster A');
    await expect(claimHeader(w1.page)).toContainText(text('enum.claimStatus.InAssessment')); // nothing changed

    // Reload claim: the dialog stays open and keeps what was typed (AC-57.5).
    await alert.getByRole('button', { name: text('common.reloadClaim') }).click();
    await expect(ask).toBeVisible();
    await expect(ask.getByLabel(startsWith(text('claim.dialogs.askForInformation.reason')))).toHaveValue(reason);
    // The panel stays until the next submit (ui-spec §3.3 asks only that the dialog stays open with the input kept).

    // Submit again on the reloaded version: accepted (the action is still allowed).
    await ask.getByRole('button', { name: text('claim.dialogs.askForInformation.confirm') }).click();
    await expect(snackbar(w1.page, /Information requested\./)).toBeVisible();
    await expect(claimHeader(w1.page)).toContainText(text('enum.claimStatus.AwaitingInformation'));
  } finally {
    await w1.context.close();
    await w2.context.close();
  }
});

test('AC-57.3, AC-57.4 an append during a change never conflicts', async ({ signedIn }) => {
  const claim = 'UK-MOT-000131';
  const a1 = await window(signedIn, 'adjuster.a', claim); // assignee, window 1 opened first
  const a2 = await window(signedIn, 'adjuster.a', claim); // the same adjuster, window 2
  const b = await window(signedIn, 'adjuster.b', claim); // the colleague, opened before anything changes
  try {
    // Window 2 appends a note after window 1 loaded: window 1's status/date change is still accepted (AC-57.4).
    await action(a2.page, 'AddFileNote').click();
    const note = dialog(a2.page, 'claim.dialogs.fileNote.title', { claimNumber: claim });
    await note.getByLabel(startsWith(text('claim.dialogs.fileNote.text'))).fill('Claimant phoned; estimate expected on Friday.');
    await note.getByRole('button', { name: text('claim.dialogs.fileNote.confirm') }).click();
    await expect(snackbar(a2.page, text('claim.dialogs.fileNote.success'))).toBeVisible();

    await action(a1.page, 'SetFollowUpDate').click();
    const date = dialog(a1.page, 'claim.dialogs.followUpDate.title', { claimNumber: claim });
    await date.getByLabel(startsWith(text('claim.dialogs.followUpDate.label'))).fill(isoDateFromToday(5));
    await date.getByRole('button', { name: text('claim.dialogs.followUpDate.confirm') }).click();
    await expect(snackbar(a1.page, /Follow-up date set to /)).toBeVisible();
    await expect(a1.page.getByText(STALE)).toHaveCount(0);

    // Adjuster B opened the claim before A changed it: B's append is still accepted (AC-57.3).
    await action(b.page, 'AddFileNote').click();
    const bNote = dialog(b.page, 'claim.dialogs.fileNote.title', { claimNumber: claim });
    await bNote.getByLabel(startsWith(text('claim.dialogs.fileNote.text'))).fill('Second opinion requested on the estimate.');
    await bNote.getByRole('button', { name: text('claim.dialogs.fileNote.confirm') }).click();
    await expect(snackbar(b.page, text('claim.dialogs.fileNote.success'))).toBeVisible();
    await gotoSection(b.page, 'claim.tabs.notes');
    await expect(b.page.getByText('Second opinion requested on the estimate.')).toBeVisible();
  } finally {
    await a1.context.close();
    await a2.context.close();
    await b.context.close();
  }
});

test('AC-29.4, AC-29.3 F-06 take over: refused as stale after A changed the claim; after Reload it succeeds and A is then refused', async ({ signedIn }) => {
  const claim = 'UK-MOT-000131';
  const a = await window(signedIn, 'adjuster.a', claim);
  const b = await window(signedIn, 'adjuster.b', claim); // B's view is loaded now
  try {
    // A changes the claim after B opened it (a status-affecting change moves the version, an append would not).
    await action(a.page, 'SetFollowUpDate').click();
    const date = dialog(a.page, 'claim.dialogs.followUpDate.title', { claimNumber: claim });
    await date.getByLabel(startsWith(text('claim.dialogs.followUpDate.label'))).fill(isoDateFromToday(9));
    await date.getByRole('button', { name: text('claim.dialogs.followUpDate.confirm') }).click();
    await expect(snackbar(a.page, /Follow-up date set to /)).toBeVisible();

    const reason = 'Adjuster A on leave until 5 Jan 2027';
    await b.page.getByRole('button', { name: text('claim.header.takeOver') }).click();
    const take = dialog(b.page, 'claim.dialogs.takeOver.title', { claimNumber: claim });
    await take.getByLabel(startsWith(text('claim.dialogs.takeOver.reason'))).fill(reason);
    await take.getByRole('button', { name: text('claim.dialogs.takeOver.confirm') }).click();
    const stale = take.getByRole('alert').filter({ hasText: STALE });
    await expect(stale).toBeVisible();
    await expect(stale).toContainText('Adjuster A');

    await stale.getByRole('button', { name: text('common.reloadClaim') }).click();
    await expect(take.getByLabel(startsWith(text('claim.dialogs.takeOver.reason')))).toHaveValue(reason);
    await take.getByRole('button', { name: text('claim.dialogs.takeOver.confirm') }).click();
    await expect(snackbar(b.page, text('claim.dialogs.takeOver.success', { claimNumber: claim }))).toBeVisible();
    await expect(claimHeader(b.page)).toContainText('Adjuster B');
    await expect(action(b.page, 'SetFollowUpDate')).toBeVisible();

    // A, still on the older view, changes something: refused, and the message names Adjuster B (F-06 note, AC-29.3).
    await action(a.page, 'SetFollowUpDate').click();
    const aDate = dialog(a.page, 'claim.dialogs.followUpDate.title', { claimNumber: claim });
    await aDate.getByLabel(startsWith(text('claim.dialogs.followUpDate.label'))).fill(isoDateFromToday(10));
    await aDate.getByRole('button', { name: text('claim.dialogs.followUpDate.confirm') }).click();
    await expect(aDate.getByRole('alert')).toContainText('Adjuster B');
    await expect(aDate.getByRole('alert')).toContainText(/Review the changes and try again\.|Only Adjuster B can do this\./);
  } finally {
    await a.context.close();
    await b.context.close();
  }
});
