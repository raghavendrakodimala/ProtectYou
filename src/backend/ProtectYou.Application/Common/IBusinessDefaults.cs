using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>
/// Port to the business defaults (LLD-4, HLD-6.6, ADR-0012, FR-125): the immutable snapshot built once from the
/// validated <c>BusinessDefaults</c> configuration. Implemented in Infrastructure by <c>BusinessDefaultsProvider</c>.
/// </summary>
public interface IBusinessDefaults
{
    /// <summary>The business defaults snapshot (the same instance for the life of the host).</summary>
    BusinessDefaultsSnapshot Current { get; }
}
