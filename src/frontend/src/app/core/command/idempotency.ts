/**
 * Repeat safety on the wire (design: HLD-6.3 "Idempotency key" and "Claim version"; Angular
 * "Signal state tree" `CommandSubmission` row; ui-spec §10.4; FR-62, DOM-58, NFR-05).
 *
 * Every state-changing request (versioned command or append) carries an `Idempotency-Key`,
 * created once per instruction and reused for every repeat of it. Every versioned command also
 * carries `If-Match` with the claim version the view was loaded with; appends never do.
 */

/** Header that carries the key of one instruction. */
export const IDEMPOTENCY_KEY_HEADER = 'Idempotency-Key';

/** Header that carries the claim version a versioned command was built on. */
export const IF_MATCH_HEADER = 'If-Match';

/** A fresh key for a new instruction (`crypto.randomUUID()`, design `CommandSubmission` row). */
export function newIdempotencyKey(): string {
  return crypto.randomUUID();
}

/** The `If-Match` value for a claim version: the version as a quoted entity tag, `"{baseVersion}"`. */
export function ifMatchValue(baseVersion: number): string {
  return `"${baseVersion}"`;
}
