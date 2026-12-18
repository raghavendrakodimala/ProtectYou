using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.05 (A-T2.09 P-4): <c>EfReferenceData.FindPartnerAsync</c>. A repairer is found, a vendor is found, a vendor id
/// passed as a repairer (or the reverse) is null, and a claimant or an undefined payee type is a programming error.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PaymentRequestPartnerLookupTests(TestDatabase database) : IAsyncLifetime
{
    private readonly CommandWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task A_repairer_is_found_with_its_market_and_no_vendor_type()
    {
        var id = await factory.RepairerIdAsync("Northside Motors");
        await using var scope = factory.Services.CreateAsyncScope();

        var partner = await scope.ServiceProvider.GetRequiredService<IReferenceData>().FindPartnerAsync(PayeeType.Repairer, id, Cancellation);

        Assert.Equal(new PartnerRecord(id, "Northside Motors", new MarketCode("UK"), null), partner);
    }

    [Fact]
    public async Task A_vendor_is_found_with_its_vendor_type()
    {
        var id = await factory.VendorIdAsync("Fenwick Lane Surveyors");
        await using var scope = factory.Services.CreateAsyncScope();

        var partner = await scope.ServiceProvider.GetRequiredService<IReferenceData>().FindPartnerAsync(PayeeType.Vendor, id, Cancellation);

        Assert.Equal(new PartnerRecord(id, "Fenwick Lane Surveyors", new MarketCode("UK"), "Surveyor"), partner);
    }

    [Fact]
    public async Task A_wrong_kind_or_unknown_id_is_null()
    {
        var repairer = await factory.RepairerIdAsync("Northside Motors");
        var vendor = await factory.VendorIdAsync("Fenwick Lane Surveyors");
        await using var scope = factory.Services.CreateAsyncScope();
        var reference = scope.ServiceProvider.GetRequiredService<IReferenceData>();

        Assert.Null(await reference.FindPartnerAsync(PayeeType.Vendor, repairer, Cancellation));
        Assert.Null(await reference.FindPartnerAsync(PayeeType.Repairer, vendor, Cancellation));
        Assert.Null(await reference.FindPartnerAsync(PayeeType.Repairer, Guid.NewGuid(), Cancellation));
    }

    [Theory]
    [InlineData(PayeeType.Claimant)]
    [InlineData((PayeeType)7)]
    public async Task A_claimant_or_an_undefined_type_throws_ArgumentOutOfRangeException(PayeeType type)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var reference = scope.ServiceProvider.GetRequiredService<IReferenceData>();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reference.FindPartnerAsync(type, Guid.NewGuid(), Cancellation));
    }
}
