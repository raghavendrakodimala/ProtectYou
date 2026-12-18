namespace ProtectYou.Domain.Policy;

/// <summary>
/// The insured risk object of a policy (LLD-2.3, DOM-54): a vehicle (registration, make, model) or a property
/// (address). Persistence shape (T1.01, LD-15).
/// </summary>
public sealed record RiskObject
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private RiskObject()
    {
    }

    /// <summary>
    /// A vehicle risk object (LLD-2.3 "Creating persisted reference and audit rows from code"; DOM-54). The kind is set
    /// here, so the <c>ck_policies_risk</c> shape cannot be broken.
    /// </summary>
    /// <param name="registration">Vehicle registration; not null, empty or white space.</param>
    /// <param name="make">Vehicle make; not null, empty or white space.</param>
    /// <param name="model">Vehicle model; not null, empty or white space.</param>
    /// <returns>The vehicle risk object.</returns>
    public static RiskObject Vehicle(string registration, string make, string model)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registration);
        ArgumentException.ThrowIfNullOrWhiteSpace(make);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        return new RiskObject { Kind = RiskObjectKind.Vehicle, Registration = registration, Make = make, Model = model };
    }

    /// <summary>
    /// A property risk object (LLD-2.3 "Creating persisted reference and audit rows from code"; DOM-54). The kind is set
    /// here, so the <c>ck_policies_risk</c> shape cannot be broken.
    /// </summary>
    /// <param name="address">Property address; not null, empty or white space.</param>
    /// <returns>The property risk object.</returns>
    public static RiskObject Property(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        return new RiskObject { Kind = RiskObjectKind.Property, Address = address };
    }

    /// <summary>The kind of risk object.</summary>
    public RiskObjectKind Kind { get; private set; }

    /// <summary>Vehicle registration (vehicle only).</summary>
    public string? Registration { get; private set; }

    /// <summary>Vehicle make (vehicle only).</summary>
    public string? Make { get; private set; }

    /// <summary>Vehicle model (vehicle only).</summary>
    public string? Model { get; private set; }

    /// <summary>Property address (property only).</summary>
    public string? Address { get; private set; }
}
