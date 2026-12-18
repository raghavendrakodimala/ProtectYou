using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Tests.Audit;

/// <summary>
/// Unit tests for the <see cref="LinkedEntity"/> constructor (T2.14 audit, decided by lead-engineer, 2026-12-16;
/// LLD-2.3 r7.3, LLD-2.10 Link column).
/// </summary>
public sealed class LinkedEntityTests
{
    private static readonly Guid Id = Guid.Parse("0197a000-0000-7000-8000-0000000000bb");

    [Theory]
    [InlineData(LinkedEntityType.Claim)]
    [InlineData(LinkedEntityType.ReserveMovement)]
    [InlineData(LinkedEntityType.Payment)]
    [InlineData(LinkedEntityType.FileNote)]
    [InlineData(LinkedEntityType.Message)]
    [InlineData(LinkedEntityType.Document)]
    public void Constructor_sets_both_members(LinkedEntityType type)
    {
        var link = new LinkedEntity(type, Id);

        Assert.Equal(type, link.EntityType);
        Assert.Equal(Id, link.EntityId);
    }

    [Fact]
    public void Constructor_rejects_an_undefined_type()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new LinkedEntity((LinkedEntityType)99, Id));
        Assert.Equal("type", ex.ParamName);
    }

    [Fact]
    public void Constructor_rejects_an_empty_id()
    {
        var ex = Assert.Throws<ArgumentException>(() => new LinkedEntity(LinkedEntityType.Payment, Guid.Empty));
        Assert.Equal("id", ex.ParamName);
    }

    [Fact]
    public void Links_with_the_same_type_and_id_are_equal()
    {
        Assert.Equal(new LinkedEntity(LinkedEntityType.Claim, Id), new LinkedEntity(LinkedEntityType.Claim, Id));
        Assert.NotEqual(new LinkedEntity(LinkedEntityType.Claim, Id), new LinkedEntity(LinkedEntityType.Payment, Id));
    }
}
