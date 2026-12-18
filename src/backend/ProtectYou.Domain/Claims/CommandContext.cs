using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// What a command method needs besides its inputs (LLD-2.2, CP-6, HLD-6.5): the request's instant, the business
/// today, the business defaults snapshot and the loaded claim's current assignee. Built by Application from
/// <c>TimeProvider</c> once per request; the Domain never reads a clock.
/// </summary>
public sealed record CommandContext
{
    /// <summary>Creates a command context.</summary>
    /// <param name="now">The request's instant (UTC).</param>
    /// <param name="today">The business today (<see cref="BusinessCalendar.Today"/>).</param>
    /// <param name="defaults">The business defaults snapshot.</param>
    /// <param name="assignee">
    /// The loaded claim's current assignee, resolved by Application in CP-6 (A2-T2.04): null when the claim is
    /// unassigned or the command does not run the assignment guard (appends). Optional, so existing callers stay valid.
    /// </param>
    public CommandContext(DateTimeOffset now, DateOnly today, BusinessDefaultsSnapshot defaults, Actor? assignee = null)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        Now = now;
        Today = today;
        Defaults = defaults;
        Assignee = assignee;
    }

    /// <summary>The request's instant (UTC).</summary>
    public DateTimeOffset Now { get; }

    /// <summary>The business today.</summary>
    public DateOnly Today { get; }

    /// <summary>The business defaults snapshot.</summary>
    public BusinessDefaultsSnapshot Defaults { get; }

    /// <summary>
    /// The loaded claim's current assignee, named by a <c>NOT_ASSIGNEE</c> refusal (LLD-2.5, AC-28.1); null when not
    /// resolved.
    /// </summary>
    public Actor? Assignee { get; }
}
