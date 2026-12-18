namespace ProtectYou.Domain.SharedKernel;

/// <summary>Cost type of a reserve or payment (LLD-2.1); stored as text (HLD-9.11).</summary>
public enum CostType
{
    /// <summary>Indemnity.</summary>
    Indemnity,

    /// <summary>Expense.</summary>
    Expense,
}
