using ProtectYou.Domain.Claims;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>Unit tests for <see cref="ClaimNumber.Normalize"/> (T2.02; LD-01, FR-11, DOM-107): trim and upper case.</summary>
public sealed class ClaimNumberTests
{
    [Theory]
    [InlineData("UK-MOT-000123", "UK-MOT-000123")]
    [InlineData("uk-mot-000123", "UK-MOT-000123")]
    [InlineData("  Uk-Mot-000123\t", "UK-MOT-000123")]
    public void Normalize_trims_and_upper_cases(string raw, string expected)
    {
        Assert.Equal(expected, ClaimNumber.Normalize(raw).Value);
    }

    [Fact]
    public void Normalized_numbers_that_differ_only_in_case_and_spaces_are_equal()
    {
        Assert.Equal(ClaimNumber.Normalize("in-prp-000042"), ClaimNumber.Normalize(" IN-PRP-000042 "));
    }

    [Fact]
    public void Normalize_is_culture_invariant()
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal("IE-MOT-000001", ClaimNumber.Normalize("ie-mot-000001").Value);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Normalize_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => ClaimNumber.Normalize(null!));
    }
}
