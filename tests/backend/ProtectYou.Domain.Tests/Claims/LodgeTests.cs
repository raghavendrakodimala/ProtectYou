using System.Reflection;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Lodge (T2.11, T2.11a; INV-42; DOM-15, DOM-20, DOM-21; FR-48, FR-117): the public factory only the seeder calls
/// (there is no intake) creates a <c>Lodged</c>, unassigned claim at version 1 with the policy, line, market and currency of the
/// policy terms, and rejects, as a programming error, a date of loss after the reported date, a reported date after
/// the business today, and facts of another policy than the terms (whose line the claim would take). Called directly,
/// with the claimant and loss event built through their public constructors, which reject blank texts and an empty
/// claimant id (LLD-2.2 "Lodge construction").
/// </summary>
public sealed class LodgeTests
{
    private static readonly DateTimeOffset ReportedAt = new(2026, 1, 20, 9, 15, 0, TimeSpan.Zero);
    private static readonly DateOnly DateOfLoss = new(2026, 1, 18);

    /// <summary>Blank texts: empty and white space throw <see cref="ArgumentException"/>, null its subtype.</summary>
    private static readonly string?[] Blanks = [null, "", "   ", "\t"];

    [Fact]
    public void Lodge_creates_an_unassigned_Lodged_claim_at_version_1_from_the_policy_terms()
    {
        // INV-42: market and currency from the policy, status Lodged, unassigned, version 1.
        var terms = new PolicyTermsBuilder().WithMarket("IE", "EUR").WithLine(LineOfBusiness.Property).Build();
        var facts = Facts(terms.PolicyId, DateOfLoss, ReportedAt, "IE-PRP-000042");
        var ctx = new CommandContextBuilder().Build();

        var claim = Claim.Lodge(facts, terms, ctx).Value;

        Assert.NotEqual(Guid.Empty, claim.Id);
        Assert.Equal(7, claim.Id.Version);
        Assert.Equal(ClaimNumber.Normalize("IE-PRP-000042"), claim.Number);
        Assert.Equal(terms.PolicyId, claim.PolicyId);
        Assert.Equal(terms.Market, claim.Market);
        Assert.Equal(LineOfBusiness.Property, claim.Line);
        Assert.Equal(terms.Currency, claim.Currency);
        Assert.Equal(ClaimStatus.Lodged, claim.Status);
        Assert.Null(claim.AssigneeId);
        Assert.Null(claim.Closure);
        Assert.Null(claim.FollowUpDate);
        Assert.Equal(0, claim.ReopenCount);
        Assert.Equal(1, claim.Version);
        Assert.Equal(ReportedAt, claim.ReportedAt);
        Assert.Same(facts.Loss, claim.Loss);
        Assert.Same(facts.Claimant, claim.Claimant);
        Assert.Empty(claim.ReserveMovements);
        Assert.Empty(claim.Payments);
    }

    [Fact]
    public void Lodged_claim_can_be_picked_up()
    {
        var terms = new PolicyTermsBuilder().Build();
        var claim = Claim.Lodge(Facts(terms.PolicyId, DateOfLoss, ReportedAt), terms, new CommandContextBuilder().Build()).Value;
        var ada = new Actor(Guid.CreateVersion7(), "Ada Adjuster", Role.Adjuster);

        Assert.True(claim.PickUp(ada, new CommandContextBuilder().Build()).IsSuccess);
        Assert.Equal(2, claim.Version);
    }

    [Fact]
    public void Date_of_loss_on_the_reported_date_and_reported_date_on_business_today_are_accepted()
    {
        // DOM-20 bounds are inclusive.
        var terms = new PolicyTermsBuilder().Build();
        var ctx = new CommandContextBuilder().Build();
        var reportedAt = ctx.Now.AddHours(-1);

        var result = Claim.Lodge(Facts(terms.PolicyId, ctx.Today, reportedAt), terms, ctx);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Date_of_loss_after_the_reported_date_is_rejected()
    {
        var terms = new PolicyTermsBuilder().Build();
        var facts = Facts(terms.PolicyId, DateOnly.FromDateTime(ReportedAt.UtcDateTime).AddDays(1), ReportedAt);

        Assert.Throws<ArgumentException>(() => Claim.Lodge(facts, terms, new CommandContextBuilder().Build()));
    }

    [Fact]
    public void Reported_date_after_business_today_is_rejected()
    {
        var terms = new PolicyTermsBuilder().Build();
        var ctx = new CommandContextBuilder().Build();
        var tomorrow = new DateTimeOffset(ctx.Today.AddDays(1).ToDateTime(new TimeOnly(0, 30)), TimeSpan.Zero);

        Assert.Throws<ArgumentException>(() => Claim.Lodge(Facts(terms.PolicyId, ctx.Today, tomorrow), terms, ctx));
    }

    [Fact]
    public void Reported_date_is_the_UTC_date_of_the_reported_instant()
    {
        // 2026-01-18 23:30 at UTC-02:00 is 2026-01-19 01:30 UTC: a loss on 2026-01-19 is on the reported date.
        var terms = new PolicyTermsBuilder().Build();
        var reportedAt = new DateTimeOffset(2026, 1, 18, 23, 30, 0, TimeSpan.FromHours(-2));

        var result = Claim.Lodge(Facts(terms.PolicyId, new DateOnly(2026, 1, 19), reportedAt), terms, new CommandContextBuilder().Build());

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Facts_of_another_policy_than_the_terms_are_rejected_as_a_line_mismatch()
    {
        // DOM-21: the claim takes the line of the terms, so the facts must name the terms' policy.
        var terms = new PolicyTermsBuilder().WithLine(LineOfBusiness.Motor).Build();
        var facts = Facts(Guid.CreateVersion7(), DateOfLoss, ReportedAt);

        Assert.Throws<ArgumentException>(() => Claim.Lodge(facts, terms, new CommandContextBuilder().Build()));
    }

    [Fact]
    public void Missing_arguments_or_fact_members_throw_ArgumentNullException()
    {
        var terms = new PolicyTermsBuilder().Build();
        var ctx = new CommandContextBuilder().Build();
        var facts = Facts(terms.PolicyId, DateOfLoss, ReportedAt);

        Assert.Throws<ArgumentNullException>(() => Claim.Lodge(null!, terms, ctx));
        Assert.Throws<ArgumentNullException>(() => Claim.Lodge(facts, null!, ctx));
        Assert.Throws<ArgumentNullException>(() => Claim.Lodge(facts, terms, null!));
        Assert.Throws<ArgumentNullException>(() => Claim.Lodge(facts with { Claimant = null! }, terms, ctx));
        Assert.Throws<ArgumentNullException>(() => Claim.Lodge(facts with { Loss = null! }, terms, ctx));
        Assert.Throws<ArgumentNullException>(() => Claim.Lodge(facts with { Number = null! }, terms, ctx));
    }

    [Fact]
    public void Lodge_is_public_static_with_the_drawn_signature()
    {
        // INV-42 (T2.11a): public so the seeder in Infrastructure can call it; the signature is unchanged.
        var lodge = typeof(Claim).GetMethod(nameof(Claim.Lodge), [typeof(LodgeFacts), typeof(PolicyTerms), typeof(CommandContext)]);

        Assert.NotNull(lodge);
        Assert.True(lodge.IsPublic);
        Assert.True(lodge.IsStatic);
        Assert.Equal(typeof(Result<Claim>), lodge.ReturnType);
        Assert.Equal(["facts", "terms", "ctx"], lodge.GetParameters().Select(p => p.Name));
    }

    [Fact]
    public void Claimant_constructor_sets_every_member()
    {
        var id = Guid.CreateVersion7();

        var claimant = new Claimant(id, "Test Claimant", "+440000000000", "claimant@example.test", "1 Test Street");

        Assert.Equal(id, claimant.Id);
        Assert.Equal("Test Claimant", claimant.Name);
        Assert.Equal("+440000000000", claimant.Phone);
        Assert.Equal("claimant@example.test", claimant.Email);
        Assert.Equal("1 Test Street", claimant.Address);
    }

    [Fact]
    public void Claimant_with_an_empty_id_is_rejected()
    {
        var error = Assert.Throws<ArgumentException>(() => new Claimant(Guid.Empty, "Name", "Phone", "Email", "Address"));

        Assert.Equal("id", error.ParamName);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("phone")]
    [InlineData("email")]
    [InlineData("address")]
    public void Claimant_with_a_blank_text_is_rejected(string member)
    {
        foreach (var blank in Blanks)
        {
            var error = Assert.ThrowsAny<ArgumentException>(() => NewClaimant(member, blank));
            Assert.Equal(member, error.ParamName);
        }
    }

    [Fact]
    public void Loss_event_constructor_sets_every_member()
    {
        var loss = new LossEvent("Test loss", DateOfLoss, "Test location");

        Assert.Equal("Test loss", loss.Description);
        Assert.Equal(DateOfLoss, loss.DateOfLoss);
        Assert.Equal("Test location", loss.Location);
    }

    [Theory]
    [InlineData("description")]
    [InlineData("location")]
    public void Loss_event_with_a_blank_text_is_rejected(string member)
    {
        foreach (var blank in Blanks)
        {
            var error = Assert.ThrowsAny<ArgumentException>(() => new LossEvent(
                member == "description" ? blank! : "Test loss",
                DateOfLoss,
                member == "location" ? blank! : "Test location"));
            Assert.Equal(member, error.ParamName);
        }
    }

    [Fact]
    public void Private_parameterless_constructors_are_kept_for_EF_Core()
    {
        // LD-15: EF Core materializes both types through their private parameterless constructor.
        foreach (var type in new[] { typeof(Claimant), typeof(LossEvent) })
        {
            var constructor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes);
            Assert.True(constructor is { IsPrivate: true }, $"{type.Name} has no private parameterless constructor.");
        }
    }

    private static Claimant NewClaimant(string blankMember, string? blank) => new(
        Guid.CreateVersion7(),
        blankMember == "name" ? blank! : "Name",
        blankMember == "phone" ? blank! : "Phone",
        blankMember == "email" ? blank! : "Email",
        blankMember == "address" ? blank! : "Address");

    private static LodgeFacts Facts(Guid policyId, DateOnly dateOfLoss, DateTimeOffset reportedAt, string number = "UK-MOT-000042")
    {
        var claimant = new Claimant(Guid.CreateVersion7(), "Test Claimant", "+440000000000", "claimant@example.test", "1 Test Street");
        var loss = new LossEvent("Test loss", dateOfLoss, "Test location");

        return new LodgeFacts(ClaimNumber.Normalize(number), policyId, claimant, loss, reportedAt);
    }
}
