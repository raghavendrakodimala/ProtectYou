using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Unit.Text;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// T3.10 F1 (code audit): CP-9 writes event 2000 once per command with the outcome and version of the amendment
/// "what CP-9 logs", 2001 for the CP-8 stale result, 2002 for a replay, and never sends a 201 without a <c>Location</c>.
/// Pure: no host, no database.
/// </summary>
public sealed class CommandResultsTests
{
    private static readonly ClaimNumber Number = ClaimNumber.Normalize("UK-MOT-000123");
    private static readonly Actor Changer = new(Guid.Parse("11111111-2222-3333-4444-555555555555"), "Adjuster A", Role.Adjuster);

    private readonly CapturingLogger<CommandResultsTests> logger = new();

    private static CommandEnvelope Envelope(int? expected = 4) => new(Number, "key-1", "hash-1", expected);

    private static DomainError Stale(int current) => DomainErrors.StaleVersion(current, Changer, DateTimeOffset.UnixEpoch);

    private (IResult Result, HttpContext Context) Map<T>(
        CommandOutcome<T> outcome, CommandEnvelope? envelope = null, Func<CreatedResource, string>? locationFor = null)
    {
        var context = new DefaultHttpContext();
        var result = CommandResults.Map(
            outcome, context, ProblemDetailsMapperTests.Mapper(), logger, "ApprovePayment", envelope ?? Envelope(), locationFor);
        return (result, context);
    }

    private static string Outcome(CommandResultsTests t) =>
        Assert.Single(t.logger.Entries, e => e.EventId.Id == 2000).Message;

    [Theory]
    [InlineData(CommandCompletion.Committed, "Committed")]
    [InlineData(CommandCompletion.NoChange, "NoChange")]
    [InlineData(CommandCompletion.Replayed, "Replayed")]
    public void Completed_logs_2000_with_its_completion_and_version_and_sets_the_headers(CommandCompletion completion, string text)
    {
        var (result, context) = Map(new CommandOutcome<string>.Completed("body", 200, 9, null, completion));

        Assert.Equal($"Command ApprovePayment on claim UK-MOT-000123 ended {text} (code , version 9)", Outcome(this));
        Assert.Equal(LogLevel.Information, logger.Entries.Single(e => e.EventId.Id == 2000).Level);
        Assert.Equal("\"9\"", context.Response.Headers.ETag.ToString());
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        Assert.IsType<JsonHttpResult<string>>(result);
    }

    [Fact]
    public void Replayed_also_logs_2002_at_debug_with_the_status_and_other_completions_do_not()
    {
        Map(new CommandOutcome<string>.Completed("body", 200, 9, null, CommandCompletion.Replayed));
        var replay = Assert.Single(logger.Entries, e => e.EventId.Id == 2002);
        Assert.Equal(LogLevel.Debug, replay.Level);
        Assert.Contains("status 200", replay.Message, StringComparison.Ordinal);

        var other = new CapturingLogger<CommandResultsTests>();
        CommandResults.Map(
            new CommandOutcome<string>.Completed("body", 200, 9, null, CommandCompletion.Committed),
            new DefaultHttpContext(),
            ProblemDetailsMapperTests.Mapper(),
            other,
            "ApprovePayment",
            Envelope());
        Assert.DoesNotContain(other.Entries, e => e.EventId.Id == 2002);
    }

    [Fact]
    public void A_created_resource_goes_out_as_201_with_its_location()
    {
        var resource = new CreatedResource(IdempotencyResourceType.Payment, "3");

        var (result, _) = Map(
            new CommandOutcome<string>.Completed("body", 201, 5, resource, CommandCompletion.Committed),
            locationFor: r => $"/claims/x/payments/{r.Reference}");

        var created = Assert.IsType<Created<string>>(result);
        Assert.Equal("/claims/x/payments/3", created.Location);
    }

    [Fact]
    public void A_201_with_a_resource_and_no_locationFor_throws()
    {
        var outcome = new CommandOutcome<string>.Completed(
            "body", 201, 5, new CreatedResource(IdempotencyResourceType.Payment, "3"), CommandCompletion.Committed);

        Assert.Throws<InvalidOperationException>(() => Map(outcome));
    }

    [Fact]
    public void A_stale_refusal_logs_Conflict_with_the_rechecked_version_and_writes_2001_at_warning()
    {
        var (result, _) = Map(new CommandOutcome<string>.Refused(Stale(7), 7));

        Assert.Equal("Command ApprovePayment on claim UK-MOT-000123 ended Conflict (code STALE_VERSION, version 7)", Outcome(this));
        var recheck = Assert.Single(logger.Entries, e => e.EventId.Id == 2001);
        Assert.Equal(LogLevel.Warning, recheck.Level);
        Assert.Contains("expected version 4, current 7", recheck.Message, StringComparison.Ordinal);
        Assert.IsType<ProblemHttpResult>(result);
    }

    [Fact]
    public void A_CP5_stale_refusal_takes_the_version_from_the_error_and_writes_no_2001()
    {
        Map(new CommandOutcome<string>.Refused(Stale(6)));

        Assert.Contains("ended Conflict (code STALE_VERSION, version 6)", Outcome(this), StringComparison.Ordinal);
        Assert.DoesNotContain(logger.Entries, e => e.EventId.Id == 2001);
    }

    [Fact]
    public void Another_refusal_logs_Refused_with_the_expected_version_or_zero()
    {
        var error = DomainErrors.ClaimNotFound(Number);

        Map(new CommandOutcome<string>.Refused(error));
        Assert.Contains("ended Refused (code CLAIM_NOT_FOUND, version 4)", Outcome(this), StringComparison.Ordinal);

        var append = new CapturingLogger<CommandResultsTests>();
        CommandResults.Map(
            new CommandOutcome<string>.Refused(error),
            new DefaultHttpContext(),
            ProblemDetailsMapperTests.Mapper(),
            append,
            "AddNote",
            Envelope(null));
        Assert.Contains("ended Refused (code CLAIM_NOT_FOUND, version 0)", append.Entries.Single(e => e.EventId.Id == 2000).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(append.Entries, e => e.EventId.Id is 2001 or 2002);
    }

    [Fact]
    public void KeyReused_logs_Refused_with_its_code_and_the_expected_version()
    {
        var (result, _) = Map(new CommandOutcome<string>.KeyReused());

        Assert.Contains("ended Refused (code IDEMPOTENCY_KEY_REUSED, version 4)", Outcome(this), StringComparison.Ordinal);
        Assert.IsType<ProblemHttpResult>(result);
    }
}
