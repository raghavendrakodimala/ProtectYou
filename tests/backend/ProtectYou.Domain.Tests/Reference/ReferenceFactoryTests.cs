using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using PolicyEntity = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Domain.Tests.Reference;

/// <summary>
/// Task T3.04: the static factories of the persisted reference rows (design.md LLD-2.3 "Creating persisted reference
/// and audit rows from code", T3.04 B-1): one valid case and one case per guard for each factory; a breach throws (a
/// programming or seed error, never a refusal). <c>Policy.ToTerms()</c> returns the given terms; <c>User.Create</c>
/// calls the hash delegate once, with a fully set user.
/// </summary>
public sealed class ReferenceFactoryTests
{
    private static readonly Guid Id = Guid.Parse("0197a000-0000-7000-8000-0000000000b1");
    private static readonly Guid HolderId = Guid.Parse("0197a000-0000-7000-8000-0000000000b2");
    private static readonly MarketCode Uk = new("UK");
    private static readonly Currency Gbp = new("GBP");
    private static readonly Currency Eur = new("EUR");

    // ---- Policyholder -------------------------------------------------------------------------------------------

    [Fact]
    public void Policyholder_Create_sets_every_member()
    {
        var holder = Policyholder.Create(Id, "Harriet Fenmore");

        Assert.Equal(Id, holder.Id);
        Assert.Equal("Harriet Fenmore", holder.Name);
    }

    [Fact]
    public void Policyholder_Create_refuses_an_empty_id() =>
        Assert.Throws<ArgumentException>("id", () => Policyholder.Create(Guid.Empty, "Harriet Fenmore"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Policyholder_Create_refuses_a_blank_name(string? name) =>
        Assert.ThrowsAny<ArgumentException>(() => Policyholder.Create(Id, name!));

    // ---- Repairer -----------------------------------------------------------------------------------------------

    [Fact]
    public void Repairer_Create_sets_every_member()
    {
        var repairer = Repairer.Create(Id, "Northside Motors", RepairerType.MotorRepairer, Uk);

        Assert.Equal(Id, repairer.Id);
        Assert.Equal("Northside Motors", repairer.Name);
        Assert.Equal(RepairerType.MotorRepairer, repairer.Type);
        Assert.Equal(Uk, repairer.Market);
    }

    [Fact]
    public void Repairer_Create_refuses_an_empty_id() =>
        Assert.Throws<ArgumentException>("id", () => Repairer.Create(Guid.Empty, "Northside Motors", RepairerType.MotorRepairer, Uk));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Repairer_Create_refuses_a_blank_name(string? name) =>
        Assert.ThrowsAny<ArgumentException>(() => Repairer.Create(Id, name!, RepairerType.MotorRepairer, Uk));

    [Fact]
    public void Repairer_Create_refuses_an_undefined_type() =>
        Assert.Throws<ArgumentOutOfRangeException>("type", () => Repairer.Create(Id, "Northside Motors", (RepairerType)99, Uk));

    [Fact]
    public void Repairer_Create_refuses_a_null_market() =>
        Assert.Throws<ArgumentNullException>("market", () => Repairer.Create(Id, "Northside Motors", RepairerType.MotorRepairer, null!));

    // ---- Vendor -------------------------------------------------------------------------------------------------

    [Fact]
    public void Vendor_Create_sets_every_member()
    {
        var vendor = Vendor.Create(Id, "Fenwick Lane Surveyors", VendorType.Surveyor, Uk);

        Assert.Equal(Id, vendor.Id);
        Assert.Equal("Fenwick Lane Surveyors", vendor.Name);
        Assert.Equal(VendorType.Surveyor, vendor.Type);
        Assert.Equal(Uk, vendor.Market);
    }

    [Fact]
    public void Vendor_Create_refuses_an_empty_id() =>
        Assert.Throws<ArgumentException>("id", () => Vendor.Create(Guid.Empty, "Fenwick Lane Surveyors", VendorType.Surveyor, Uk));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Vendor_Create_refuses_a_blank_name(string? name) =>
        Assert.ThrowsAny<ArgumentException>(() => Vendor.Create(Id, name!, VendorType.Surveyor, Uk));

    [Fact]
    public void Vendor_Create_refuses_an_undefined_type() =>
        Assert.Throws<ArgumentOutOfRangeException>("type", () => Vendor.Create(Id, "Fenwick Lane Surveyors", (VendorType)99, Uk));

    [Fact]
    public void Vendor_Create_refuses_a_null_market() =>
        Assert.Throws<ArgumentNullException>("market", () => Vendor.Create(Id, "Fenwick Lane Surveyors", VendorType.Surveyor, null!));

    // ---- RiskObject ---------------------------------------------------------------------------------------------

    [Fact]
    public void RiskObject_Vehicle_sets_the_kind_and_the_vehicle_members()
    {
        var vehicle = RiskObject.Vehicle("NX21 QPL", "Arventa", "Lumen 1.4");

        Assert.Equal(RiskObjectKind.Vehicle, vehicle.Kind);
        Assert.Equal("NX21 QPL", vehicle.Registration);
        Assert.Equal("Arventa", vehicle.Make);
        Assert.Equal("Lumen 1.4", vehicle.Model);
        Assert.Null(vehicle.Address);
    }

    [Theory]
    [InlineData(null, "Arventa", "Lumen")]
    [InlineData(" ", "Arventa", "Lumen")]
    [InlineData("NX21 QPL", null, "Lumen")]
    [InlineData("NX21 QPL", "", "Lumen")]
    [InlineData("NX21 QPL", "Arventa", null)]
    [InlineData("NX21 QPL", "Arventa", "  ")]
    public void RiskObject_Vehicle_refuses_a_blank_member(string? registration, string? make, string? model) =>
        Assert.ThrowsAny<ArgumentException>(() => RiskObject.Vehicle(registration!, make!, model!));

    [Fact]
    public void RiskObject_Property_sets_the_kind_and_the_address()
    {
        var property = RiskObject.Property("12 Larkspur Close, Westmere");

        Assert.Equal(RiskObjectKind.Property, property.Kind);
        Assert.Equal("12 Larkspur Close, Westmere", property.Address);
        Assert.Null(property.Registration);
        Assert.Null(property.Make);
        Assert.Null(property.Model);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RiskObject_Property_refuses_a_blank_address(string? address) =>
        Assert.ThrowsAny<ArgumentException>(() => RiskObject.Property(address!));

    // ---- Policy -------------------------------------------------------------------------------------------------

    private static PolicyTerms Terms(Guid? policyId = null, LineOfBusiness line = LineOfBusiness.Motor) =>
        new(policyId ?? Id, line, Uk, Gbp, new DateOnly(2026, 6, 20), new DateOnly(2027, 6, 19), null, new Money(500m, Gbp));

    private static RiskObject Vehicle() => RiskObject.Vehicle("NX21 QPL", "Arventa", "Lumen 1.4");

    [Fact]
    public void Policy_Create_sets_every_member_and_ToTerms_returns_the_given_terms()
    {
        var terms = Terms(line: LineOfBusiness.Property);
        var address = RiskObject.Property("12 Larkspur Close, Westmere");
        var sumInsured = new Money(250_000m, Gbp);

        var policy = PolicyEntity.Create(terms, "UK-POL-PRP-000001", HolderId, address, sumInsured);

        Assert.Equal(terms, policy.ToTerms());
        Assert.Equal("UK-POL-PRP-000001", policy.PolicyNumber);
        Assert.Equal(HolderId, policy.PolicyholderId);
        Assert.Equal(address, policy.RiskObject);
        Assert.Equal(sumInsured, policy.SumInsured);
    }

    [Fact]
    public void Policy_Create_accepts_no_sum_insured()
    {
        var policy = PolicyEntity.Create(Terms(), "UK-POL-MOT-000001", HolderId, Vehicle(), sumInsured: null);

        Assert.Null(policy.SumInsured);
        Assert.Equal(Terms(), policy.ToTerms());
    }

    [Fact]
    public void Policy_Create_refuses_null_terms() =>
        Assert.Throws<ArgumentNullException>("terms", () => PolicyEntity.Create(null!, "UK-POL-MOT-000001", HolderId, Vehicle(), null));

    [Fact]
    public void Policy_Create_refuses_an_empty_policy_id() =>
        Assert.Throws<ArgumentException>("terms", () => PolicyEntity.Create(Terms(Guid.Empty), "UK-POL-MOT-000001", HolderId, Vehicle(), null));

    [Fact]
    public void Policy_Create_refuses_an_empty_policyholder_id() =>
        Assert.Throws<ArgumentException>("policyholderId", () => PolicyEntity.Create(Terms(), "UK-POL-MOT-000001", Guid.Empty, Vehicle(), null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Policy_Create_refuses_a_blank_policy_number(string? number) =>
        Assert.ThrowsAny<ArgumentException>(() => PolicyEntity.Create(Terms(), number!, HolderId, Vehicle(), null));

    [Fact]
    public void Policy_Create_refuses_a_null_risk_object() =>
        Assert.Throws<ArgumentNullException>("riskObject", () => PolicyEntity.Create(Terms(), "UK-POL-MOT-000001", HolderId, null!, null));

    [Fact]
    public void Policy_Create_refuses_a_property_risk_on_a_motor_policy() =>
        Assert.Throws<ArgumentException>("riskObject", () =>
            PolicyEntity.Create(Terms(), "UK-POL-MOT-000001", HolderId, RiskObject.Property("12 Larkspur Close"), null));

    [Fact]
    public void Policy_Create_refuses_a_vehicle_risk_on_a_property_policy() =>
        Assert.Throws<ArgumentException>("riskObject", () =>
            PolicyEntity.Create(Terms(line: LineOfBusiness.Property), "UK-POL-PRP-000001", HolderId, Vehicle(), null));

    [Fact]
    public void Policy_Create_refuses_a_sum_insured_in_another_currency() =>
        Assert.Throws<ArgumentException>("sumInsured", () =>
            PolicyEntity.Create(Terms(), "UK-POL-MOT-000001", HolderId, Vehicle(), new Money(1000m, Eur)));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Policy_Create_refuses_a_sum_insured_not_above_zero(int amount) =>
        Assert.Throws<ArgumentOutOfRangeException>("sumInsured", () =>
            PolicyEntity.Create(Terms(), "UK-POL-MOT-000001", HolderId, Vehicle(), new Money(amount, Gbp)));

    // ---- User ---------------------------------------------------------------------------------------------------

    [Fact]
    public void User_Create_sets_every_member_then_calls_the_hash_delegate_once_with_the_set_user()
    {
        var calls = new List<(Guid Id, string Username, string DisplayName, Role Role)>();

        var user = User.Create(Id, "adjuster.a", "Adjuster A", Role.Adjuster, u =>
        {
            calls.Add((u.Id, u.Username, u.DisplayName, u.Role));
            return "hash-value";
        });

        var call = Assert.Single(calls);
        Assert.Equal((Id, "adjuster.a", "Adjuster A", Role.Adjuster), call);
        Assert.Equal(Id, user.Id);
        Assert.Equal("adjuster.a", user.Username);
        Assert.Equal("Adjuster A", user.DisplayName);
        Assert.Equal(Role.Adjuster, user.Role);
        Assert.Equal("hash-value", user.PasswordHash);
    }

    [Fact]
    public void User_Create_passes_the_returned_instance_to_the_delegate()
    {
        User? seen = null;

        var user = User.Create(Id, "manager", "Manager", Role.Manager, u =>
        {
            seen = u;
            return "hash-value";
        });

        Assert.Same(user, seen);
    }

    [Fact]
    public void User_Create_refuses_an_empty_id() =>
        Assert.Throws<ArgumentException>("id", () => User.Create(Guid.Empty, "adjuster.a", "Adjuster A", Role.Adjuster, _ => "hash"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("adjuster a")]
    [InlineData(" adjuster.a")]
    [InlineData("adjuster.a\t")]
    public void User_Create_refuses_an_empty_user_name_or_one_with_white_space(string? username) =>
        Assert.ThrowsAny<ArgumentException>(() => User.Create(Id, username!, "Adjuster A", Role.Adjuster, _ => "hash"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void User_Create_refuses_a_blank_display_name(string? displayName) =>
        Assert.ThrowsAny<ArgumentException>(() => User.Create(Id, "adjuster.a", displayName!, Role.Adjuster, _ => "hash"));

    [Fact]
    public void User_Create_refuses_an_undefined_role() =>
        Assert.Throws<ArgumentOutOfRangeException>("role", () => User.Create(Id, "adjuster.a", "Adjuster A", (Role)99, _ => "hash"));

    [Fact]
    public void User_Create_refuses_a_null_hash_delegate() =>
        Assert.Throws<ArgumentNullException>("hashPassword", () => User.Create(Id, "adjuster.a", "Adjuster A", Role.Adjuster, null!));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void User_Create_refuses_a_blank_hash(string? hash) =>
        Assert.Throws<InvalidOperationException>(() => User.Create(Id, "adjuster.a", "Adjuster A", Role.Adjuster, _ => hash!));
}
