using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// How a gross payment amount splits into the excess applied and the net paid (LLD-2.2 r7.5 note; DOM-87, DOM-88).
/// Built only by <see cref="ExcessCalculator.Split"/> (internal constructor). Both amounts are in the gross's
/// currency, both are zero or more, and they add up to the gross (which is the caller's input and not repeated).
/// A derived value (LLD-H54 P3).
/// </summary>
public sealed record ExcessSplit
{
    /// <summary>Creates a split; only <see cref="ExcessCalculator.Split"/> calls this.</summary>
    /// <param name="excessApplied">The excess applied, zero or more.</param>
    /// <param name="net">The net paid, zero or more, in the same currency.</param>
    /// <exception cref="ArgumentNullException">An amount is null.</exception>
    /// <exception cref="ArgumentException">The currencies differ.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An amount is negative.</exception>
    internal ExcessSplit(Money excessApplied, Money net)
    {
        ArgumentNullException.ThrowIfNull(excessApplied);
        ArgumentNullException.ThrowIfNull(net);

        if (excessApplied.Currency != net.Currency)
        {
            throw new ArgumentException(
                $"Excess applied in {excessApplied.Currency} and net in {net.Currency} must share a currency.",
                nameof(net));
        }

        if (excessApplied.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(excessApplied), excessApplied.Amount, "Excess applied must not be negative.");
        }

        if (net.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(net), net.Amount, "Net must not be negative.");
        }

        ExcessApplied = excessApplied;
        Net = net;
    }

    /// <summary>The excess applied.</summary>
    public Money ExcessApplied { get; }

    /// <summary>The net paid: gross − excess applied.</summary>
    public Money Net { get; }
}
