import { TestBed } from '@angular/core/testing';
import { MessageService } from '../../../core/i18n/message.service';
import { HISTORY_TOKENS, RELEASE_TOKENS, resolveHistoryToken } from './history-tokens';

/** The tokens of design LLD-2.10 "Summary tokens": the MVP list and the Stretch 2 approval tokens. */
const LLD_TOKENS = {
  status: 'status', assignee: 'staff', followUpDate: 'date', total: 'money', delta: 'signedMoney', gross: 'money',
  excess: 'money', net: 'money', coverageAlert: 'boolean', outcome: 'enum', previousOutcome: 'enum', costType: 'enum',
  reserveMovementKind: 'enum', payeeType: 'enum', paymentStatus: 'enum', triggerEventType: 'enum',
  letterTemplateKey: 'enum', recipientType: 'enum', declineReason: 'declineReason', documentType: 'documentType',
  failureReason: 'code', originalClaimNumber: 'claimNumber', duplicateClaimNumber: 'claimNumber',
  paymentNumber: 'paymentNumber', retryOfNumber: 'paymentNumber', reference: 'reference', reopenCount: 'count',
  sizeBytes: 'bytes', repairerId: 'name', attachmentDocumentIds: 'idList',
  threshold: 'money', amountAtDecision: 'money', requiresApproval: 'boolean', trigger: 'code', approver: 'staff',
} as const;

describe('HISTORY_TOKENS (LLD-2.10, R7.3-1)', () => {
  it('holds exactly the closed list of tokens, each with its kind', () => {
    expect(Object.fromEntries(Object.entries(HISTORY_TOKENS).map(([t, v]) => [t, v.kind]))).toEqual(LLD_TOKENS);
  });

  it('gives enum tokens their enum family', () => {
    const families = Object.fromEntries(Object.entries(HISTORY_TOKENS)
      .flatMap(([t, v]) => (v.kind === 'enum' ? [[t, v.family]] : [])));
    expect(families).toEqual({
      outcome: 'closureOutcome', previousOutcome: 'closureOutcome', costType: 'costType',
      reserveMovementKind: 'reserveMovementKind', payeeType: 'payeeType', paymentStatus: 'paymentStatus',
      triggerEventType: 'auditEventType', letterTemplateKey: 'letterTemplateKey', recipientType: 'recipientType',
    });
  });

  it('labels every token with claim.sections.history.field.<token>, and codes with code.<token>.<code>', () => {
    for (const [token, entry] of Object.entries(HISTORY_TOKENS)) {
      if (entry.kind === 'hidden') continue;
      expect(entry.label).toBe(`claim.sections.history.field.${token}`);
    }
    const failure = HISTORY_TOKENS['failureReason'];
    expect(failure.kind === 'code' ? failure.codes : null)
      .toEqual({ SimulatedRejection: 'claim.sections.history.code.failureReason.SimulatedRejection' });
  });

  it('has an English text for every label and code key', () => {
    TestBed.configureTestingModule({});
    const m = TestBed.inject(MessageService);
    const keys = [...Object.values(HISTORY_TOKENS), ...Object.values(RELEASE_TOKENS)].flatMap((entry) => [
      ...(entry.kind === 'hidden' ? [] : [entry.label]),
      ...(entry.kind === 'code' ? Object.values(entry.codes) : []),
    ]);
    for (const key of keys) {
      const params = key.startsWith('claim.sections.history.field.release.') ? { n: 1 } : undefined;
      expect(m.t(key, params), key).not.toBe('');
    }
  });
});

describe('resolveHistoryToken', () => {
  it('resolves a listed token with no release number', () => {
    expect(resolveHistoryToken('gross')).toEqual({ token: HISTORY_TOKENS['gross'], release: null });
  });

  it('resolves release.<n>.<part> to the part, with n, and hides movementId', () => {
    expect(resolveHistoryToken('release.2.amount')).toEqual({ token: RELEASE_TOKENS['amount'], release: 2 });
    expect(resolveHistoryToken('release.1.costType')).toEqual({
      token: { kind: 'enum', family: 'costType', label: 'claim.sections.history.field.release.costType' }, release: 1,
    });
    expect(resolveHistoryToken('release.1.movementId')?.token.kind).toBe('hidden');
  });

  it('returns null for an unknown token, a malformed release token or an inherited property name', () => {
    expect(resolveHistoryToken('newToken')).toBeNull();
    expect(resolveHistoryToken('release.0.amount')).toBeNull();
    expect(resolveHistoryToken('release.1.unknown')).toBeNull();
    expect(resolveHistoryToken('release.x.amount')).toBeNull();
    expect(resolveHistoryToken('toString')).toBeNull();
  });
});
