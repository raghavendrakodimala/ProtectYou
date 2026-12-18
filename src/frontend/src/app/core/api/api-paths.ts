/**
 * Paths of the 40 MVP endpoints (design: ".NET 11 API Contracts" "Endpoint catalogue", E01–E40).
 * Same-origin `/api` paths only; route values are URI-encoded. Query parameters (for example
 * `market`, `page`, `order`, `cursor`) are added by the caller, never built into these strings.
 * S1–S3 add their paths in their stretch tasks.
 */

const API = '/api';

const claim = (claimNumber: string): string => `${API}/claims/${encodeURIComponent(claimNumber)}`;

const payment = (claimNumber: string, paymentNumber: number, action: string): string => {
  const base = claim(claimNumber);
  const number = encodeURIComponent(String(paymentNumber));
  return `${base}/payments/${number}/${action}`;
};

export const apiPaths = {
  /** E01 POST */
  signIn: `${API}/auth/sign-in`,
  /** E02 GET */
  me: `${API}/me`,
  /** E03 GET */
  reference: `${API}/reference`,
  /** E04 GET, query `market` */
  repairers: `${API}/reference/repairers`,
  /** E05 GET, query `market` */
  vendors: `${API}/reference/vendors`,
  /** E06 GET */
  caseloadMine: `${API}/caseload/mine`,
  /** E07 GET */
  caseloadUnassigned: `${API}/caseload/unassigned`,
  /** E08 GET */
  caseloadOpen: `${API}/caseload/open`,
  /** E09 GET */
  caseloadOpenSummary: `${API}/caseload/open/summary`,
  /** E10 GET */
  caseloadClosed: `${API}/caseload/closed`,
  /** E41 GET, query `market`, `line`, `adjusterId`, `periodFrom`, `periodTo` (S1, Manager only) */
  dashboard: `${API}/dashboard`,

  /** E11 GET */
  claim,
  /** E12 GET, query `order`, `cursor`, `limit` */
  history: (claimNumber: string): string => `${claim(claimNumber)}/history`,
  /** E13 GET */
  reserveMovements: (claimNumber: string): string => `${claim(claimNumber)}/reserve-movements`,
  /** E14 GET (list), E33 POST (request a payment) */
  payments: (claimNumber: string): string => `${claim(claimNumber)}/payments`,
  /** E15 GET (list), E40 POST (attach) */
  documents: (claimNumber: string): string => `${claim(claimNumber)}/documents`,
  /** E16 GET */
  documentContent: (claimNumber: string, documentId: string): string =>
    `${claim(claimNumber)}/documents/${encodeURIComponent(documentId)}/content`,
  /** E17 GET */
  messages: (claimNumber: string): string => `${claim(claimNumber)}/messages`,
  /** E18 GET (list), E37 POST (add) */
  notes: (claimNumber: string): string => `${claim(claimNumber)}/notes`,
  /** E19 GET */
  letters: (claimNumber: string): string => `${claim(claimNumber)}/letters`,
  /** E20 GET */
  letter: (claimNumber: string, letterId: string): string =>
    `${claim(claimNumber)}/letters/${encodeURIComponent(letterId)}`,

  /** E21 POST */
  reservePreview: (claimNumber: string): string => `${claim(claimNumber)}/reserves/preview`,
  /** E22 POST */
  paymentPreview: (claimNumber: string): string => `${claim(claimNumber)}/payments/preview`,
  /** E23 POST */
  pickUp: (claimNumber: string): string => `${claim(claimNumber)}/pick-up`,
  /** E24 POST */
  askForInformation: (claimNumber: string): string => `${claim(claimNumber)}/ask-for-information`,
  /** E25 POST */
  informationReceived: (claimNumber: string): string => `${claim(claimNumber)}/information-received`,
  /** E26 POST */
  approve: (claimNumber: string): string => `${claim(claimNumber)}/approve`,
  /** E27 POST */
  backToAssessment: (claimNumber: string): string => `${claim(claimNumber)}/back-to-assessment`,
  /** E28 POST */
  close: (claimNumber: string): string => `${claim(claimNumber)}/close`,
  /** E29 POST */
  reopen: (claimNumber: string): string => `${claim(claimNumber)}/reopen`,
  /** E30 POST */
  takeOver: (claimNumber: string): string => `${claim(claimNumber)}/take-over`,
  /** E31 POST */
  followUpDate: (claimNumber: string): string => `${claim(claimNumber)}/follow-up-date`,
  /** E32 POST */
  reserves: (claimNumber: string): string => `${claim(claimNumber)}/reserves`,
  /** E34 POST */
  paymentSend: (claimNumber: string, paymentNumber: number): string =>
    payment(claimNumber, paymentNumber, 'send'),
  /** E35 POST */
  paymentSimulateRejection: (claimNumber: string, paymentNumber: number): string =>
    payment(claimNumber, paymentNumber, 'simulate-rejection'),
  /** E36 POST */
  paymentCancel: (claimNumber: string, paymentNumber: number): string =>
    payment(claimNumber, paymentNumber, 'cancel'),
  /** E42 GET (Stretch 2) */
  approvals: `${API}/approvals`,
  /** E43 POST (Stretch 2) */
  approvalApprove: (claimNumber: string, paymentNumber: number): string =>
    `${API}/approvals/${encodeURIComponent(claimNumber)}/${paymentNumber}/approve`,
  /** E44 POST (Stretch 2) */
  approvalReject: (claimNumber: string, paymentNumber: number): string =>
    `${API}/approvals/${encodeURIComponent(claimNumber)}/${paymentNumber}/reject`,
  /** E38 POST */
  messagesOutbound: (claimNumber: string): string => `${claim(claimNumber)}/messages/outbound`,
  /** E39 POST */
  messagesInbound: (claimNumber: string): string => `${claim(claimNumber)}/messages/inbound`,
  /** E45 POST (S3) */
  claimantEmails: (claimNumber: string): string => `${claim(claimNumber)}/claimant-emails`,
} as const;
