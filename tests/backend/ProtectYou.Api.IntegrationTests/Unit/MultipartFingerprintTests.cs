using ProtectYou.Application.Common;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// The multipart variant of the request fingerprint (T7.03; design.md SQ-09 "Multipart fingerprint", "Application-layer
/// tests (Q-07)"): a pure function, tested without the database. The method, route pattern and route values are hashed as
/// for <see cref="RequestFingerprint.Compute"/>; the body segment is the form fields in canonical (name-sorted) order and
/// the SHA-256 of each file in submitted order.
/// </summary>
public sealed class MultipartFingerprintTests
{
    private const string Pattern = "/api/claims/{claimNumber}/documents";
    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    private static readonly Dictionary<string, string> Route = new(StringComparer.Ordinal) { ["claimNumber"] = "UK-MOT-000123" };

    private static List<KeyValuePair<string, string>> Fields(string type = "Photo", string confirmed = "UK-MOT-000123") =>
    [
        new("documentType", type),
        new("confirmedClaimNumber", confirmed),
    ];

    private static string Compute(
        IReadOnlyList<KeyValuePair<string, string>>? fields = null,
        IReadOnlyList<string>? hashes = null,
        string method = "POST",
        string pattern = Pattern,
        IReadOnlyDictionary<string, string>? route = null) =>
        RequestFingerprint.ComputeMultipart(method, pattern, route ?? Route, fields ?? Fields(), hashes ?? [HashA]);

    [Fact]
    public void The_fingerprint_is_64_lowercase_hex_characters_and_stable()
    {
        var first = Compute();

        Assert.Matches("^[0-9a-f]{64}$", first);
        Assert.Equal(first, Compute());
    }

    [Fact]
    public void The_order_the_fields_arrived_in_does_not_matter()
    {
        List<KeyValuePair<string, string>> reversed = [.. Fields().AsEnumerable().Reverse()];

        Assert.Equal(Compute(), Compute(reversed));
    }

    [Fact]
    public void The_method_is_upper_cased_invariantly()
    {
        Assert.Equal(Compute(method: "POST"), Compute(method: "post"));
    }

    [Fact]
    public void A_different_file_hash_gives_another_fingerprint()
    {
        Assert.NotEqual(Compute(hashes: [HashA]), Compute(hashes: [HashB]));
    }

    [Fact]
    public void The_order_of_the_files_matters()
    {
        Assert.NotEqual(Compute(hashes: [HashA, HashB]), Compute(hashes: [HashB, HashA]));
    }

    [Fact]
    public void The_number_of_files_matters()
    {
        Assert.NotEqual(Compute(hashes: [HashA]), Compute(hashes: [HashA, HashA]));
    }

    [Fact]
    public void A_different_field_value_gives_another_fingerprint()
    {
        Assert.NotEqual(Compute(Fields(type: "Photo")), Compute(Fields(type: "Invoice")));
        Assert.NotEqual(Compute(Fields(confirmed: "UK-MOT-000123")), Compute(Fields(confirmed: "")));
    }

    [Fact]
    public void A_field_moved_to_another_name_gives_another_fingerprint()
    {
        List<KeyValuePair<string, string>> swapped = [new("documentType", "UK-MOT-000123"), new("confirmedClaimNumber", "Photo")];

        Assert.NotEqual(Compute(), Compute(swapped));
    }

    [Fact]
    public void A_different_route_pattern_or_route_value_gives_another_fingerprint()
    {
        Assert.NotEqual(Compute(), Compute(pattern: "/api/claims/{claimNumber}/messages/outbound"));
        Assert.NotEqual(
            Compute(),
            Compute(route: new Dictionary<string, string>(StringComparer.Ordinal) { ["claimNumber"] = "UK-MOT-000124" }));
    }

    [Fact]
    public void A_file_hash_cannot_be_mistaken_for_a_field_value()
    {
        // Same text segments in total, split differently between the field list and the hash list.
        Assert.NotEqual(
            RequestFingerprint.ComputeMultipart("POST", Pattern, Route, [new("a", "b")], [HashA]),
            RequestFingerprint.ComputeMultipart("POST", Pattern, Route, [new("a", "b"), new(HashA, "x")], []));
    }

    [Fact]
    public void It_differs_from_the_JSON_fingerprint_of_the_same_head()
    {
        var json = RequestFingerprint.Compute("POST", Pattern, Route, ReadOnlySpan<byte>.Empty);

        Assert.NotEqual(json, Compute(fields: [], hashes: []));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.ComputeMultipart(null!, Pattern, Route, Fields(), [HashA]));
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.ComputeMultipart("POST", null!, Route, Fields(), [HashA]));
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.ComputeMultipart("POST", Pattern, null!, Fields(), [HashA]));
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.ComputeMultipart("POST", Pattern, Route, null!, [HashA]));
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.ComputeMultipart("POST", Pattern, Route, Fields(), null!));
    }
}
