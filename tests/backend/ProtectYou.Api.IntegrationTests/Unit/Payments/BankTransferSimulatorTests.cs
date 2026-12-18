using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Payments;

namespace ProtectYou.Api.IntegrationTests.Unit.Payments;

/// <summary>
/// Task T3.08: <see cref="BankTransferSimulator"/> (FR-64, AC-38.2; "Port signatures of T3.08", B-4). Pure, no database.
/// </summary>
public sealed class BankTransferSimulatorTests
{
    private static readonly ClaimNumber Number = ClaimNumber.Normalize("UK-MOT-000123");

    [Theory]
    [InlineData(1, "SIM-UK-MOT-000123-1")]
    [InlineData(3, "SIM-UK-MOT-000123-3")]
    [InlineData(1234, "SIM-UK-MOT-000123-1234")]
    public void Next_reference_is_SIM_claim_number_payment_number(int paymentNumber, string expected) =>
        Assert.Equal(expected, new BankTransferSimulator().NextReference(Number, paymentNumber));

    [Fact]
    public void Next_reference_is_deterministic_and_unique_per_claim_and_payment()
    {
        var simulator = new BankTransferSimulator();
        var other = ClaimNumber.Normalize("UK-MOT-000124");

        Assert.Equal(simulator.NextReference(Number, 2), simulator.NextReference(Number, 2));
        Assert.NotEqual(simulator.NextReference(Number, 2), simulator.NextReference(Number, 3));
        Assert.NotEqual(simulator.NextReference(Number, 2), simulator.NextReference(other, 2));
    }

    [Fact]
    public void Next_reference_is_a_valid_audit_code()
    {
        var reference = new BankTransferSimulator().NextReference(Number, 3);

        Assert.StartsWith(BankTransferSimulator.Prefix, reference, StringComparison.Ordinal);
        var summary = new AuditSummaryBuilder(new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }))
            .Code(AuditFields.Reference, reference)
            .Build();
        Assert.Equal(reference, summary.Facts[AuditFields.Reference]);
    }

    [Fact]
    public void Next_reference_refuses_a_null_claim_number() =>
        Assert.Throws<ArgumentNullException>(() => new BankTransferSimulator().NextReference(null!, 1));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Next_reference_refuses_a_payment_number_below_one(int paymentNumber) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new BankTransferSimulator().NextReference(Number, paymentNumber));
}
