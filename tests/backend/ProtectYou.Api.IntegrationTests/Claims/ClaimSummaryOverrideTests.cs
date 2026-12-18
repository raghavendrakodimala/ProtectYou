using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T5.02a, the H55 members of E11 (design.md LLD-6 E11 row, H55-1, H55-2; AC-11.3, AC-31.2): <c>closure.closedAt</c>
/// is the <c>occurred_at</c> of the latest <c>Closed</c> audit event, and <c>coverageOverridden</c> is true only while the
/// claim is Approved and its latest <c>Approved</c> event recorded <c>coverageAlert</c> true. The translation test: every
/// case runs against PostgreSQL through the real mapping with claims arranged by the T2.05 Domain commands, and asserts
/// the unchanged E11 statement count. The Approve and Close response assertions are added with T6.03 and T6.07.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ClaimSummaryOverrideTests(TestDatabase database) : IAsyncLifetime
{
    private const string OverrideReason = "The customer reported the loss in good faith; cover confirmed by the underwriter.";

    private readonly SummaryTestHost host = SummaryTestHost.Create(database);
    private PersistenceScenario scenario = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await host.Factory.ReseedAsync();
        scenario = await PersistenceScenario.CreateAsync(host.Factory.Services);
    }

    public async ValueTask DisposeAsync() => await host.Factory.DisposeAsync();

    [Fact]
    public async Task Approved_with_the_coverage_alert_override_is_overridden()
    {
        var number = await ApprovedWithOverrideAsync();

        var (summary, _) = await ReadAsync(number);

        Assert.Equal(ClaimStatus.Approved, summary.Status);
        Assert.True(summary.CoverageAlert);
        Assert.True(summary.CoverageOverridden);
        Assert.Null(summary.Closure);
    }

    [Fact]
    public async Task Approved_with_no_alert_is_not_overridden()
    {
        var number = await scenario.LodgeAsync(ClaimStage.Approved);

        var (summary, _) = await ReadAsync(number);

        Assert.Equal(ClaimStatus.Approved, summary.Status);
        Assert.False(summary.CoverageAlert);
        Assert.False(summary.CoverageOverridden);
    }

    [Fact]
    public async Task A_later_approval_with_no_alert_after_an_earlier_override_is_not_overridden()
    {
        var number = await ApprovedWithOverrideAsync();
        await scenario.StepAsync(number, (c, _, x) => c.BackToAssessment(scenario.Adjuster, "Reassessing the cover.", x));
        await MoveInceptionBeforeTheLossAsync(number);
        await scenario.StepAsync(number, (c, t, x) => c.Approve(scenario.Adjuster, t, null, x));

        var (summary, _) = await ReadAsync(number);

        Assert.Equal(ClaimStatus.Approved, summary.Status);
        Assert.False(summary.CoverageAlert);
        Assert.False(summary.CoverageOverridden);
    }

    [Fact]
    public async Task After_back_to_assessment_it_is_not_overridden()
    {
        var number = await ApprovedWithOverrideAsync();
        await scenario.StepAsync(number, (c, _, x) => c.BackToAssessment(scenario.Adjuster, "Reassessing the cover.", x));

        var (summary, _) = await ReadAsync(number);

        Assert.Equal(ClaimStatus.InAssessment, summary.Status);
        Assert.False(summary.CoverageOverridden);
    }

    [Fact]
    public async Task A_closed_claim_is_not_overridden_and_closed_at_is_the_closed_event_time()
    {
        var number = await ApprovedWithOverrideAsync();
        await CloseWithdrawnAsync(number);

        var (summary, claimId) = await ReadAsync(number);

        Assert.Equal(ClaimStatus.Closed, summary.Status);
        Assert.False(summary.CoverageOverridden);
        Assert.Equal(await ClosedEventTimesAsync(claimId), [summary.Closure!.ClosedAt]);
    }

    [Fact]
    public async Task A_reopened_claim_is_not_overridden_and_has_no_closure()
    {
        var number = await ApprovedWithOverrideAsync();
        await CloseWithdrawnAsync(number);
        await scenario.StepAsync(number, (c, _, x) => c.Reopen(scenario.Adjuster, "The customer sent new evidence.", x));

        var (summary, _) = await ReadAsync(number);

        Assert.Equal(ClaimStatus.InAssessment, summary.Status);
        Assert.False(summary.CoverageOverridden);
        Assert.Null(summary.Closure);
    }

    [Fact]
    public async Task After_a_reopen_and_a_second_close_closed_at_is_the_latest_close()
    {
        var number = await ApprovedWithOverrideAsync();
        await CloseWithdrawnAsync(number);
        await scenario.StepAsync(number, (c, _, x) => c.Reopen(scenario.Adjuster, "The customer sent new evidence.", x));
        await CloseWithdrawnAsync(number);

        var (summary, claimId) = await ReadAsync(number);

        var times = await ClosedEventTimesAsync(claimId);
        Assert.Equal(2, times.Count);
        Assert.True(times[1] > times[0]);
        Assert.Equal(times[1], summary.Closure!.ClosedAt);
    }

    [Fact]
    public async Task The_new_subqueries_add_no_statement_to_the_E11_read()
    {
        var plain = await scenario.LodgeAsync(ClaimStage.Approved);
        var overridden = await ApprovedWithOverrideAsync();
        var closed = await ApprovedWithOverrideAsync();
        await CloseWithdrawnAsync(closed);

        // The read here has no sign-in lookup, so each exact count is the E11 count of ClaimSummaryTests minus one.
        // None of these claims has a payment, so each is the "without payments" shape.
        var expected = ClaimSummaryTests.StatementsWithoutPayments - 1;
        foreach (var number in new[] { plain, overridden, closed })
        {
            await ReadAsync(number);
            Assert.Equal(expected, host.Counter.Commands.Count);
        }
    }

    private async Task<ClaimNumber> ApprovedWithOverrideAsync()
    {
        // A loss 120 days ago is before the policy's inception 100 days ago: the coverage alert is active.
        var number = await scenario.LodgeAsync(ClaimStage.PickedUp, lossDaysAgo: 120);
        await scenario.StepAsync(number, (c, _, x) => c.SetReserve(scenario.Adjuster, CostType.Indemnity, "50000.00", "Initial estimate.", x));
        await scenario.StepAsync(number, (c, t, x) => c.Approve(scenario.Adjuster, t, OverrideReason, x));
        return number;
    }

    private Task CloseWithdrawnAsync(ClaimNumber number) =>
        scenario.StepAsync(
            number,
            (c, t, x) => c.Close(
                scenario.Adjuster,
                new CloseRequest(ClosureOutcome.Withdrawn, null, null, "The customer withdrew the claim by telephone.", null),
                t,
                null,
                x));

    /// <summary>Reads E11's data the way the use case does (snapshot, load, assemble) and counts the statements.</summary>
    private async Task<(ClaimSummary Summary, Guid ClaimId)> ReadAsync(ClaimNumber number)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IClaimStore>();
        var assembler = scope.ServiceProvider.GetRequiredService<ClaimSummaryAssembler>();
        var snapshot = scope.ServiceProvider.GetRequiredService<IReadSnapshot>();

        host.Counter.Reset();
        return await snapshot.RunAsync(
            async ct =>
            {
                var loaded = await store.LoadAsync(number, ct) ?? throw new InvalidOperationException("The claim was not found.");
                var summary = await assembler.AssembleAsync(loaded, scenario.Adjuster, DateTimeOffset.UtcNow, ct);
                return (summary, loaded.Claim.Id);
            },
            Cancellation);
    }

    private async Task<List<DateTimeOffset>> ClosedEventTimesAsync(Guid claimId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<AuditEvent>().AsNoTracking()
            .Where(a => a.ClaimId == claimId && a.Type == AuditEventType.Closed)
            .OrderBy(a => a.OccurredAt)
            .Select(a => a.OccurredAt)
            .ToListAsync(Cancellation);
    }

    /// <summary>Makes the policy start 200 days ago, so a loss 120 days ago is inside cover (test project only, reflection as the scenario's builder).</summary>
    private async Task MoveInceptionBeforeTheLossAsync(ClaimNumber number)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var policyId = await context.Set<Claim>().AsNoTracking().Where(c => c.Number == number).Select(c => c.PolicyId).SingleAsync(Cancellation);
        var policy = await context.Policies.SingleAsync(p => p.Id == policyId, Cancellation);
        typeof(DomainPolicy).GetProperty(nameof(DomainPolicy.InceptionDate), BindingFlags.Instance | BindingFlags.Public)!
            .GetSetMethod(nonPublic: true)!
            .Invoke(policy, [DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-200)]);
        await context.SaveChangesAsync(Cancellation);
    }
}
