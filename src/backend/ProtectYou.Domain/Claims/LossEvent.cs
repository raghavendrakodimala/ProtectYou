namespace ProtectYou.Domain.Claims;

/// <summary>
/// The loss event of a claim (LLD-2.2, FR-48): description, date of loss and location.
/// Persistence shape (T1.02, LD-15).
/// </summary>
public sealed record LossEvent
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private LossEvent()
    {
    }

    /// <summary>
    /// Creates the loss event of a new claim (LLD-2.2, INV-42; used only by the seeder, which creates the claims; the
    /// claim factory checks the date of loss against the reported date, DOM-20). A violation is a seed programming
    /// error, so it throws.
    /// </summary>
    /// <param name="description">Description of the loss.</param>
    /// <param name="dateOfLoss">Date of loss.</param>
    /// <param name="location">Location of the loss.</param>
    /// <exception cref="ArgumentException">A text is empty or white space.</exception>
    /// <exception cref="ArgumentNullException">A text is null.</exception>
    public LossEvent(string description, DateOnly dateOfLoss, string location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(location);

        Description = description;
        DateOfLoss = dateOfLoss;
        Location = location;
    }

    /// <summary>Description of the loss.</summary>
    public string Description { get; private set; } = null!;

    /// <summary>Date of loss.</summary>
    public DateOnly DateOfLoss { get; private set; }

    /// <summary>Location of the loss.</summary>
    public string Location { get; private set; } = null!;
}
