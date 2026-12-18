using ProtectYou.Application.Common;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Application.Claims;

/// <summary>
/// Builds the <see cref="PayeeInfo"/> of a payment instruction for <c>PreviewPayment</c> and <c>RequestPayment</c>
/// (A-T2.09 P-3): a repairer or vendor from <see cref="IReferenceData.FindPartnerAsync"/>, null when the id is unknown;
/// a claimant from the loaded claim. It refuses nothing: <c>Claim.EvaluatePayment</c> refuses a null payee at the payee
/// step, after the role, closed, assignee and status guards.
/// </summary>
internal static class PayeeLookup
{
    /// <summary>Loads the payee named by <paramref name="instruction"/>.</summary>
    /// <param name="reference">The reference data port.</param>
    /// <param name="loaded">The loaded claim.</param>
    /// <param name="instruction">The payment instruction.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The payee, or null for an unknown repairer or vendor id.</returns>
    public static async Task<PayeeInfo?> FindAsync(
        IReferenceData reference, LoadedClaim loaded, PaymentInstruction instruction, CancellationToken ct)
    {
        if (instruction.PayeeType == PayeeType.Claimant)
        {
            return new PayeeInfo(PayeeType.Claimant, instruction.PayeeId, loaded.Claim.Market, null);
        }

        var partner = await reference.FindPartnerAsync(instruction.PayeeType, instruction.PayeeId, ct);
        return partner is null ? null : new PayeeInfo(instruction.PayeeType, partner.Id, partner.Market, partner.VendorType);
    }
}
