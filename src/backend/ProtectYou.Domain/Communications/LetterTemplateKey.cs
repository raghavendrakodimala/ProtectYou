namespace ProtectYou.Domain.Communications;

/// <summary>Letter template key (LLD-2.3, LLD-2.9); stored as text (HLD-9.11).</summary>
public enum LetterTemplateKey
{
    /// <summary>Claim approved.</summary>
    Approved,

    /// <summary>Claim declined.</summary>
    Declined,

    /// <summary>Payment advice to the claimant.</summary>
    PaymentAdviceClaimant,

    /// <summary>Payment advice to a repairer.</summary>
    PaymentAdviceRepairer,
}
