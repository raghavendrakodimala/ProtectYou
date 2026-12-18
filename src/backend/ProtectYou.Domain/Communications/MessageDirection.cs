namespace ProtectYou.Domain.Communications;

/// <summary>Direction of a repairer message (LLD-2.3); stored as text (HLD-9.11).</summary>
public enum MessageDirection
{
    /// <summary>Sent to the repairer.</summary>
    Outbound,

    /// <summary>Reply logged from the repairer.</summary>
    Inbound,
}
