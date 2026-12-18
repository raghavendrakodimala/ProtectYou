using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// Facts of a confirmed payment (LLD-2.3, LLD-2.9, FR-86(c), FR-90): the payee, gross, excess applied, net and the
/// payment reference. Carried by <c>PaymentSent</c> (TA-H05). A vendor payee gets no letter (AC-49.7); the composer
/// decides that.
/// </summary>
public sealed record PaymentConfirmedLetterFacts : LetterFacts
{
    /// <summary>Creates the facts of a confirmed payment.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="market">The claim's market.</param>
    /// <param name="payeeType">The payee type.</param>
    /// <param name="payeeId">The payee's id.</param>
    /// <param name="payeeName">The payee's name.</param>
    /// <param name="gross">The gross amount (for a repairer: the invoice amount).</param>
    /// <param name="excessApplied">The excess applied (for a repairer: the balance to collect from the policyholder).</param>
    /// <param name="net">The net amount paid.</param>
    /// <param name="reference">The payment reference.</param>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is empty or white space.</exception>
    public PaymentConfirmedLetterFacts(
        ClaimNumber claimNumber,
        MarketCode market,
        PayeeType payeeType,
        Guid payeeId,
        string payeeName,
        Money gross,
        Money excessApplied,
        Money net,
        string reference)
        : base(claimNumber, market)
    {
        ArgumentNullException.ThrowIfNull(payeeName);
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(excessApplied);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        PayeeType = payeeType;
        PayeeId = payeeId;
        PayeeName = payeeName;
        Gross = gross;
        ExcessApplied = excessApplied;
        Net = net;
        Reference = reference;
    }

    /// <inheritdoc />
    public override string Trigger => LetterTriggers.PaymentConfirmed;

    /// <summary>The payee type.</summary>
    public PayeeType PayeeType { get; }

    /// <summary>The payee's id.</summary>
    public Guid PayeeId { get; }

    /// <summary>The payee's name.</summary>
    public string PayeeName { get; }

    /// <summary>The gross amount (for a repairer: the invoice amount).</summary>
    public Money Gross { get; }

    /// <summary>The excess applied (for a repairer: the balance to collect from the policyholder).</summary>
    public Money ExcessApplied { get; }

    /// <summary>The net amount paid.</summary>
    public Money Net { get; }

    /// <summary>The payment reference.</summary>
    public string Reference { get; }
}
