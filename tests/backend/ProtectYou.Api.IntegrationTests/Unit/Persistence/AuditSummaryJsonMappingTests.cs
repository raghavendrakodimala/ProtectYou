using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence.Configurations.Audit;

namespace ProtectYou.Api.IntegrationTests.Unit.Persistence;

/// <summary>
/// The <c>audit_events.summary</c> converter writes and reads exactly the LLD-2.10 stored <c>jsonb</c> shape and binds
/// the Domain's internal constructors fail-fast (design.md "Mapping rules" M-12, H55-1). Pure, no database.
/// </summary>
public sealed class AuditSummaryJsonMappingTests
{
    private const string ApprovedDocument =
        """{"changes":[{"field":"status","before":"InAssessment","after":"Approved"}],"facts":{"coverageAlert":"true"}}""";

    private static readonly CurrencyTable Currencies =
        new(new Dictionary<string, int> { ["GBP"] = 2, ["EUR"] = 2, ["INR"] = 2, ["JPY"] = 0 });

    [Fact]
    public void The_lld_example_round_trips_as_text_and_equals_the_builder_output()
    {
        var read = AuditSummaryJsonMapping.Deserialize(ApprovedDocument);

        Assert.Equal(ApprovedDocument, AuditSummaryJsonMapping.Serialize(read));

        var change = Assert.Single(read.Changes);
        Assert.Equal(("status", "InAssessment", "Approved"), (change.Field, change.Before, change.After));
        Assert.Equal("true", Assert.Single(read.Facts, f => f.Key == AuditFields.CoverageAlert).Value);

        var built = new AuditSummaryBuilder(Currencies)
            .Status(ClaimStatus.InAssessment, ClaimStatus.Approved)
            .Code(AuditFields.CoverageAlert, true)
            .Build();
        Assert.Equal(ApprovedDocument, AuditSummaryJsonMapping.Serialize(built));
    }

    [Fact]
    public void The_empty_summary_is_stored_as_empty_changes_and_facts()
    {
        const string empty = """{"changes":[],"facts":{}}""";

        Assert.Equal(empty, AuditSummaryJsonMapping.Serialize(new AuditSummaryBuilder(Currencies).Build()));

        var read = AuditSummaryJsonMapping.Deserialize(empty);
        Assert.Empty(read.Changes);
        Assert.Empty(read.Facts);
        Assert.Equal(empty, AuditSummaryJsonMapping.Serialize(read));
    }

    [Fact]
    public void A_null_before_is_written_and_read_as_json_null()
    {
        var assignee = Guid.Parse("0190a000-0000-7000-8000-000000000001");
        var built = new AuditSummaryBuilder(Currencies).Assignee(null, assignee).Build();

        var json = AuditSummaryJsonMapping.Serialize(built);

        Assert.Equal(
            $$$"""{"changes":[{"field":"assignee","before":null,"after":"{{{assignee:D}}}"}],"facts":{}}""",
            json);
        var change = Assert.Single(AuditSummaryJsonMapping.Deserialize(json).Changes);
        Assert.Null(change.Before);
        Assert.Equal(assignee.ToString("D"), change.After);
    }

    [Fact]
    public void A_document_reordered_and_spaced_by_jsonb_reads_back_the_same()
    {
        const string stored =
            """{"facts": {"coverageAlert": "true"}, "changes": [{"after": "Approved", "field": "status", "before": "InAssessment"}]}""";

        Assert.Equal(ApprovedDocument, AuditSummaryJsonMapping.Serialize(AuditSummaryJsonMapping.Deserialize(stored)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"changes":{},"facts":{}}""")]
    [InlineData("""{"changes":[],"facts":{"coverageAlert":true}}""")]
    [InlineData("""{"changes":[{"before":null,"after":"Approved"}],"facts":{}}""")]
    [InlineData("""{"changes":[{"field":"status","before":1,"after":"Approved"}],"facts":{}}""")]
    [InlineData("not json")]
    public void A_corrupt_document_throws_invalid_operation(string stored)
    {
        Assert.Throws<InvalidOperationException>(() => AuditSummaryJsonMapping.Deserialize(stored));
    }

    [Fact]
    public void Binding_a_missing_constructor_names_the_type_and_signature()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => AuditSummaryJsonMapping.BindConstructor(typeof(LinkedEntity), typeof(string), typeof(int)));

        Assert.Contains(typeof(LinkedEntity).FullName!, exception.Message, StringComparison.Ordinal);
        Assert.Contains("System.String, System.Int32", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_comparer_compares_by_document_and_snapshots_a_separate_copy()
    {
        var summary = AuditSummaryJsonMapping.Deserialize(ApprovedDocument);
        var same = AuditSummaryJsonMapping.Deserialize(ApprovedDocument);
        var comparer = AuditSummaryJsonMapping.Comparer;

        Assert.True(comparer.Equals(summary, same));
        Assert.Equal(comparer.GetHashCode(summary), comparer.GetHashCode(same));
        Assert.False(comparer.Equals(summary, AuditSummaryJsonMapping.Deserialize("""{"changes":[],"facts":{}}""")));

        var snapshot = comparer.Snapshot(summary);
        Assert.NotSame(summary.Changes, snapshot.Changes);
        Assert.NotSame(summary.Facts, snapshot.Facts);
        Assert.True(comparer.Equals(summary, snapshot));
    }
}
