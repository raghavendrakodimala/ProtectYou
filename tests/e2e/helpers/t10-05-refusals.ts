/**
 * T10.05 helpers: refusal paths, failure and retry, cancel, the H51 warning (G10).
 *
 * Test, expect, display text (`t`), the demo password and the RATE-HEADROOM watcher come from the T10.01
 * harness (`../fixtures`). What is local to T10.05:
 *
 * - API sign-in and a typed command poster (state set-up and black-box checks of what the UI showed);
 * - a UI session injected into `sessionStorage['py.session']` (the SPA's own per-tab store, FR-05),
 *   so a test starts signed in as `adjuster.a`, `adjuster.b` or `manager` without the sign-in form;
 * - small drivers for D-10 (request or retry a payment), D-12 (cancel), D-13 (simulate bank rejection)
 *   and the transfer page cards.
 *
 * Texts: client-owned wording is read from `en.json` (H52). The server owns refusal wording, so the
 * refusal texts asserted in the specs are the requirement texts (requirements.md EC rows and ACs),
 * character for character.
 */
import type { APIRequestContext, Locator, Page } from '@playwright/test';
import { demoPassword, expect, t, test } from '../fixtures';

export { expect, t, test };

const randomUUID = (): string => globalThis.crypto.randomUUID();

/** A regular expression matching an en.json text whose placeholders can be any text. */
export function tPattern(key: string): RegExp {
  const raw = t(key);
  const source = raw
    .split(/(\{\w+\})/)
    .map((part) => (/^\{\w+\}$/.test(part) ? '.+?' : part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')))
    .join('');
  return new RegExp(`^${source}$`);
}

// ---------------------------------------------------------------------------------------------
// Requirement texts (the server's wording of record; requirements.md EC table and ACs)

export const REFUSAL = {
  withinExcess: 'This amount is absorbed by the policy excess.',
  notPositive: 'The amount must be more than zero.',
  paymentPending: 'A payment is waiting. Send or cancel it first.',
  notAssignee: (name: string) =>
    `Only ${name} can do this. You can take over the claim with a reason, or add notes, messages and documents.`,
  aboveAvailable: (gross: string, excess: string, net: string, available: string) =>
    `Gross ${gross} − excess ${excess} = net ${net}. Net exceeds available to pay (${available}). Raise the reserve first.`,
  paymentFinal: (status: string) =>
    `That step isn't allowed for a payment that is ${status}. Confirmed, failed and cancelled payments are final.`,
  retryTarget:
    'Retry is only available on a failed payment that has not been retried. Request a new payment instead.',
} as const;

// ---------------------------------------------------------------------------------------------
// API actors

export interface Session {
  accessToken: string;
  expiresAt: string;
  user: { id: string; username: string; displayName: string; role: string };
}

export interface Money { amount: string; currency: string }

export interface PaymentSummary {
  paymentNumber: number;
  costType: 'Indemnity' | 'Expense';
  status: 'Requested' | 'Confirmed' | 'Failed' | 'Cancelled';
  gross: Money;
  excessApplied: Money;
  net: Money;
  reference: string | null;
  retryOfPaymentNumber: number | null;
  retriedByPaymentNumber: number | null;
  allowedActions: string[];
}

export interface ClaimSummary {
  claimNumber: string;
  version: number;
  status: 'Lodged' | 'InAssessment' | 'AwaitingInformation' | 'Approved' | 'Closed';
  assignee: { id: string; displayName: string } | null;
  claimant: { id: string; name: string };
  policy: { market: string; currency: string; excess: Money; remainingExcess: Money };
  financials: { indemnity: { reserve: Money; paid: Money; waiting: Money; availableToPay: Money } };
  excessNotYetDeducted: Money | null;
  surveyorAdvisory: boolean;
  flags: string[];
  sectionCounts: { payments: number; documents: number; messages: number; fileNotes: number; letters: number };
  payments: PaymentSummary[];
  allowedActions: string[];
}

export interface CommandResult<T = unknown> {
  status: number;
  body: T;
}

export type Username = 'adjuster.a' | 'adjuster.b' | 'manager';

/** A signed-in person talking to the API directly (no browser). */
export class Actor {
  private constructor(
    private readonly api: APIRequestContext,
    readonly session: Session,
  ) {}

  static async signIn(api: APIRequestContext, username: Username): Promise<Actor> {
    const response = await api.post('/api/auth/sign-in', { data: { username, password: demoPassword() } });
    expect(response.status(), `sign-in as ${username}`).toBe(200);
    return new Actor(api, (await response.json()) as Session);
  }

  get displayName(): string {
    return this.session.user.displayName;
  }

  private headers(extra: Record<string, string> = {}): Record<string, string> {
    return { Authorization: `Bearer ${this.session.accessToken}`, ...extra };
  }

  async get<T>(path: string): Promise<T> {
    const response = await this.api.get(path, { headers: this.headers() });
    expect(response.status(), `GET ${path}`).toBe(200);
    return (await response.json()) as T;
  }

  /** POSTs a command: `Idempotency-Key` always, `If-Match` when a claim version is given. */
  async post<T = unknown>(path: string, body: unknown, version?: number, key: string = randomUUID()): Promise<CommandResult<T>> {
    const headers = this.headers({ 'Idempotency-Key': key });
    if (version !== undefined) headers['If-Match'] = `"${version}"`;
    const response = await this.api.post(path, { headers, data: body ?? undefined });
    const text = await response.text();
    return { status: response.status(), body: (text ? JSON.parse(text) : null) as T };
  }

  claim(claimNumber: string): Promise<ClaimSummary> {
    return this.get<ClaimSummary>(`/api/claims/${claimNumber}`);
  }

  /** A versioned command on the claim's current version. Returns the response; the caller checks it. */
  async command<T = ClaimSummary>(claimNumber: string, path: string, body: unknown): Promise<CommandResult<T>> {
    const summary = await this.claim(claimNumber);
    return this.post<T>(`/api/claims/${claimNumber}/${path}`, body, summary.version);
  }

  async mustCommand(claimNumber: string, path: string, body: unknown): Promise<ClaimSummary> {
    const result = await this.command<ClaimSummary>(claimNumber, path, body);
    expect([200, 201], `${path} on ${claimNumber}: ${JSON.stringify(result.body)}`).toContain(result.status);
    return result.body;
  }
}

// ---------------------------------------------------------------------------------------------
// Baselines (idempotent set-up through the API)

const REASON = 'T10.05 end-to-end set-up of a known state';

/**
 * Brings an Approved claim (UK-MOT-000123) to the known baseline of AC-34.x and AC-36.x: assigned to
 * `owner`, no payment waiting, Indemnity reserve at `reserve`, no Confirmed payment. Safe to repeat. Failed
 * and Cancelled payments left by earlier runs stay; they free their net and excess, so they do not matter.
 * A Confirmed payment (never created by T10.05 on this claim) would make the baseline impossible and fails.
 */
export async function resetApprovedBaseline(
  owner: Actor,
  claimNumber: string,
  reserve: string,
): Promise<ClaimSummary> {
  let summary = await owner.claim(claimNumber);
  expect(summary.status, `${claimNumber} must be Approved for this baseline`).toBe('Approved');
  if (summary.assignee?.id !== owner.session.user.id) {
    summary = await owner.mustCommand(claimNumber, 'take-over', { reason: REASON });
  }
  for (const payment of summary.payments.filter((p) => p.status === 'Requested')) {
    summary = await owner.mustCommand(claimNumber, `payments/${payment.paymentNumber}/cancel`, { reason: REASON });
  }
  expect(summary.payments.some((p) => p.status === 'Confirmed' && p.costType === 'Indemnity'),
    'no Confirmed Indemnity payment may exist on the baseline claim').toBe(false);
  if (Number(summary.financials.indemnity.reserve.amount) !== Number(reserve)) {
    summary = await owner.mustCommand(claimNumber, 'reserves', { costType: 'Indemnity', newTotal: reserve, reason: REASON });
  }
  return summary;
}

/** Looks up a market repairer id by name (E04). */
export async function repairerId(actor: Actor, market: string, name: string): Promise<string> {
  const repairers = await actor.get<{ id: string; name: string }[]>(`/api/reference/repairers?market=${market}`);
  const found = repairers.find((r) => r.name === name);
  if (!found) throw new Error(`No repairer ${name} in ${market}`);
  return found.id;
}

/** Requests an Indemnity payment to a repairer through the API; returns the new payment's number. */
export async function requestIndemnityPayment(
  actor: Actor,
  claimNumber: string,
  repairer: string,
  gross: string,
  retryOf: number | null = null,
): Promise<{ summary: ClaimSummary; paymentNumber: number }> {
  const before = await actor.claim(claimNumber);
  const known = new Set(before.payments.map((p) => p.paymentNumber));
  const body = {
    costType: 'Indemnity', payeeType: 'Repairer', payeeId: repairer, expenseLabel: null,
    grossAmount: gross, retryOfPaymentNumber: retryOf,
  };
  const summary = await actor.mustCommand(claimNumber, 'payments', body);
  const created = summary.payments.find((p) => !known.has(p.paymentNumber));
  if (!created) throw new Error('The request did not add a payment');
  return { summary, paymentNumber: created.paymentNumber };
}

// ---------------------------------------------------------------------------------------------
// Browser: session

/** Starts the page signed in as `actor`, before any app script runs (this tab's own session, FR-05). */
export async function startSignedIn(page: Page, actor: Actor): Promise<void> {
  await page.addInitScript((session: string) => {
    window.sessionStorage.setItem('py.session', session);
  }, JSON.stringify(actor.session));
}

// ---------------------------------------------------------------------------------------------
// Browser: drivers

export const claimUrl = (claimNumber: string, section = 'summary'): string => `/claims/${claimNumber}/${section}`;

export function dialog(page: Page): Locator {
  return page.getByRole('dialog');
}

/** The in-place refusal alert of the open dialog or banner (`RefusalAlertComponent`, `role="alert"`). */
export function refusalAlert(scope: Page | Locator): Locator {
  return scope.locator('.py-refusal-alert');
}

/** The "Take over…" button of a `NOT_ASSIGNEE` refusal alert. */
export function takeOverInAlert(scope: Page | Locator): Locator {
  return scope.locator('.py-refusal-alert').getByRole('button', { name: t('common.refusalAlert.takeOver') });
}

/** The success snackbar (`announce.*`, M-06). */
export function snackbar(page: Page): Locator {
  return page.locator('mat-snack-bar-container');
}

/** Opens D-10 from the claim page, fills it and presses "Review payment ›" (step 1 to step 2). */
export async function fillRequestPayment(
  page: Page,
  options: { repairerName: string; gross: string; currency: string },
): Promise<Locator> {
  await page.locator('.py-action-RequestIndemnityPayment').click();
  const d = dialog(page);
  await expect(d).toBeVisible();
  await d.locator('.py-request-payment__payee-type-Repairer').click();
  await d.locator('.py-request-payment__payee').click();
  await page.getByRole('option', { name: new RegExp(options.repairerName) }).click();
  await fillGross(d, options.gross, options.currency);
  await d.locator('.py-request-payment__review').click();
  return d;
}

export async function fillGross(d: Locator, gross: string, currency: string): Promise<void> {
  const field = d.getByRole('textbox', { name: t('common.amountField.accessibleName', { label: t('claim.dialogs.requestPayment.gross'), currency }) });
  await field.fill(gross);
}

/** "Confirm request" on D-10 step 2. */
export async function confirmRequestPayment(d: Locator): Promise<void> {
  await d.locator('.py-request-payment__confirm').click();
}

/** The transfer page card of a payment (S-09). */
export function transferCard(page: Page, paymentNumber: number): Locator {
  return page.locator('article.py-transfer-card').filter({ has: page.getByRole('heading', { name: new RegExp(`^Payment #${paymentNumber} ·`) }) });
}

/** Opens D-12 from a transfer card, writes the reason and cancels the payment. Returns the dialog. */
export async function openCancelDialog(page: Page, paymentNumber: number): Promise<Locator> {
  await transferCard(page, paymentNumber).locator('.py-transfer-card__cancel').click();
  const d = dialog(page);
  await expect(d.getByRole('heading', { name: t('claim.dialogs.cancelPayment.title', { number: paymentNumber }) })).toBeVisible();
  return d;
}

/** The reason textbox of a dialog that has one (the shared reason field's label is "Reason"). */
export function reasonBox(d: Locator): Locator {
  return d.getByRole('textbox', { name: /Reason/ });
}

/** Opens D-13 from a transfer card and confirms the simulated rejection. */
export async function simulateRejection(page: Page, paymentNumber: number): Promise<void> {
  await transferCard(page, paymentNumber).locator('.py-transfer-card__reject').click();
  const d = dialog(page);
  await expect(d.getByRole('heading', { name: t('claim.dialogs.simulateRejection.title') })).toBeVisible();
  await d.getByRole('button', { name: t('claim.dialogs.simulateRejection.confirm'), exact: true }).click();
  await expect(d).toBeHidden();
}
