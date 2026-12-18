using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// The claim aggregate store on the request's <see cref="WorkbenchDbContext"/> (CP-4, SAR-1-11; "Port signatures of
/// T3.08", B-2). Scoped; shares the context, and so the open transaction, with <see cref="EfUnitOfWork"/>.
/// </summary>
/// <param name="context">The request's context.</param>
public sealed class EfClaimStore(WorkbenchDbContext context) : IClaimStore
{
    /// <summary>The untracked projection to the four members of <see cref="DuplicateCandidate"/>.</summary>
    private static readonly Expression<Func<Claim, DuplicateCandidate?>> ToCandidate =
        c => new DuplicateCandidate(c.Id, c.PolicyId, c.Closure == null ? null : c.Closure.Outcome, c.Number);

    /// <inheritdoc />
    public async Task<LoadedClaim?> LoadAsync(ClaimNumber number, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);

        // Tracked, split query (CP-4): the claim row with its closure, then the claimant, movements, payments and history.
        var claim = await context.Set<Claim>()
            .Include(c => c.Claimant)
            .Include(c => c.ReserveMovements)
            .Include(c => c.Payments).ThenInclude(p => p.History)
            .AsSplitQuery()
            .SingleOrDefaultAsync(c => c.Number == number, ct);
        if (claim is null)
        {
            return null;
        }

        var policy = await context.Policies.AsNoTracking().SingleOrDefaultAsync(p => p.Id == claim.PolicyId, ct)
            ?? throw new InvalidOperationException("The claim's policy row is missing.");
        return new LoadedClaim(claim, policy.ToTerms());
    }

    /// <inheritdoc />
    public Task<DuplicateCandidate?> FindDuplicateCandidateAsync(ClaimNumber number, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);
        return Candidates().Where(c => c.Number == number).Select(ToCandidate).SingleOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<DuplicateCandidate?> LockDuplicateCandidateAsync(Guid claimId, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Locking the duplicate original needs an open unit-of-work transaction.");
        }

        // The store's only raw SQL: constant text, the id as a parameter (SEC-13). No version bump.
        await context.Database.ExecuteSqlAsync($"SELECT 1 FROM claims.claims WHERE id = {claimId} FOR UPDATE", ct);
        return await Candidates().Where(c => c.Id == claimId).Select(ToCandidate).SingleOrDefaultAsync(ct);
    }

    private IQueryable<Claim> Candidates() => context.Set<Claim>().AsNoTracking();
}
