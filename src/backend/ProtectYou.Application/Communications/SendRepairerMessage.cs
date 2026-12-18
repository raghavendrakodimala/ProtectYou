using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Application.Documents;
using ProtectYou.Application.Identity;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Application.Communications;

/// <summary>
/// E38 send a message to a repairer (US-46; FR-79, FR-80; DOM-30, DOM-31): the outbound case of <see cref="RepairerMessageUseCase"/>.
/// </summary>
/// <param name="currentActor">The signed-in staff member.</param>
/// <param name="claims">The claim store.</param>
/// <param name="idempotency">The idempotency store.</param>
/// <param name="reference">The reference data.</param>
/// <param name="filing">The document filing.</param>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="readModel">The message read.</param>
/// <param name="flagFacts">The flags read.</param>
/// <param name="defaults">The business defaults.</param>
/// <param name="time">The clock.</param>
public sealed class SendRepairerMessage(
    ICurrentActor currentActor,
    IClaimStore claims,
    IIdempotencyStore idempotency,
    IReferenceData reference,
    DocumentFiling filing,
    CommandPipeline pipeline,
    IClaimReadModel readModel,
    IFlagFactsQuery flagFacts,
    IBusinessDefaults defaults,
    TimeProvider time)
    : RepairerMessageUseCase(
        MessageDirection.Outbound, currentActor, claims, idempotency, reference, filing, pipeline, readModel, flagFacts, defaults, time);
