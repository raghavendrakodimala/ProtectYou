using System.Reflection;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.SharedKernel;

/// <summary>
/// The catalogue test (T2.02; LLD-2.1 note, LLD-2.7 "Resource keys and arguments", LD-23, H52). Calls every factory of
/// <see cref="DomainErrors"/> and checks that its code, variant and argument names match its
/// <see cref="ErrorDescriptor"/>, that no catalogue entry that is not display-only lacks a factory, that a display-only
/// entry has none, and that the catalogue equals the MVP
/// producer-D rows of LLD-2.7 (argument names and kinds, detail members). The English wording is not asserted here: it
/// lives in the Api resources (T3.01d) and the endpoint tests (T-WORD).
/// </summary>
public sealed class DomainErrorsTests
{
    private static readonly Currency Gbp = new("GBP");
    private static readonly Actor Assignee = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch), "Priya Fernsby", Role.Adjuster);

    /// <summary>
    /// The MVP rows of LLD-2.7 whose producer is the Domain: code, variant, arguments (name: kind) and detail members.
    /// </summary>
    private static readonly Expected[] Design =
    [
        new("SIGN_IN_FAILED", null, [], []),
        new("ROLE_NOT_PERMITTED", null, [], []),
        new("NOT_ASSIGNEE", null, [("assignee", MessageArgKind.Text)], ["assignee"]),
        new("CLAIM_NOT_FOUND", null, [("claimNumber", MessageArgKind.Text)], []),
        new("PAYMENT_NOT_FOUND", null, [("paymentNumber", MessageArgKind.Number)], []),
        new("DOCUMENT_NOT_FOUND", null, [], []),
        new("LETTER_NOT_FOUND", null, [], []),
        new("INVALID_TRANSITION", null, [("status", MessageArgKind.Enum)], ["status", "allowedActions"]),
        new("CLAIM_CLOSED", null, [], []),
        new("PAYMENT_PENDING", null, [], []),
        new("INDEMNITY_BEFORE_APPROVAL", null, [], []),
        new("TAKE_OVER_NOT_ALLOWED", null, [], []),
        new("PAYMENT_INVALID_TRANSITION", null, [("paymentStatus", MessageArgKind.Enum)], ["paymentStatus"]),
        new("PAYMENT_INVALID_TRANSITION", "Final", [("paymentStatus", MessageArgKind.Enum)], ["paymentStatus"]),
        new("STALE_VERSION", null, [("displayName", MessageArgKind.Text), ("changedAt", MessageArgKind.Instant)], ["currentVersion", "changedBy", "changedAt"]),
        new("STALE_VERSION", "OwnSend", [("sentAt", MessageArgKind.Instant)], ["currentVersion", "changedBy", "changedAt", "paymentNumber"]),
        new("DOCUMENT_TOO_LARGE", null, [], []),
        new("DOCUMENT_TYPE_NOT_ALLOWED", null, [], []),
        new("COVERAGE_OVERRIDE_REQUIRED", null, [], []),
        new("INDEMNITY_OUTSTANDING_REQUIRED", null, [], []),
        new(
            "PAYMENT_EXCEEDS_OUTSTANDING",
            null,
            [("gross", MessageArgKind.Amount), ("excess", MessageArgKind.Amount), ("net", MessageArgKind.Amount), ("available", MessageArgKind.Amount)],
            ["gross", "excessApplied", "net", "availableToPay"]),
        new("PAYMENT_AMOUNT_NOT_POSITIVE", null, [], []),
        new("PAYMENT_WITHIN_EXCESS", null, [], []),
        new("PAYEE_NOT_ALLOWED", null, [("market", MessageArgKind.Code)], []),
        new("AMOUNT_INVALID", null, [("currency", MessageArgKind.Code), ("minorUnits", MessageArgKind.Number)], []),
        new("RESERVE_BELOW_FLOOR", null, [("floor", MessageArgKind.Amount)], ["floor"]),
        new("OUTSIDE_POLICY_PERIOD_NOT_ALLOWED", null, [], []),
        new("DECLINE_REASON_NOT_ALLOWED_IN_MARKET", null, [], []),
        new("DECLINE_DETAILS_REQUIRED", null, [], []),
        new("OUTCOME_MISMATCH", null, [], []),
        new("DUPLICATE_ORIGINAL_INVALID", null, [], []),
        new("REASON_LENGTH_INVALID", null, [("min", MessageArgKind.Number), ("max", MessageArgKind.Number)], ["field"]),
        new("FOLLOW_UP_DATE_IN_PAST", null, [], []),
        new("TEXT_LENGTH_INVALID", null, [("min", MessageArgKind.Number), ("max", MessageArgKind.Number)], ["field"]),
        new("RECIPIENT_NOT_ALLOWED", null, [("market", MessageArgKind.Code)], []),
        new("RECIPIENT_NOT_ALLOWED", "Vendor", [("market", MessageArgKind.Code)], []),
        new("MESSAGE_DOCUMENT_LIMIT_EXCEEDED", null, [("maxDocuments", MessageArgKind.Number)], ["maxDocuments"]),
        new("RETRY_TARGET_INVALID", null, [], []),
        new("CLAIM_NUMBER_CONFIRMATION_REQUIRED", null, [], []),
        new("NOT_PERMITTED_TO_APPROVE", null, [], []),
        new("APPROVAL_REQUIRED", null, [], []),
        new("PAYMENT_NOT_AWAITING_APPROVAL", null, [], []),
        new("REJECT_REASON_REQUIRED", null, [("min", MessageArgKind.Number), ("max", MessageArgKind.Number)], ["field"]),
        new("RETRY_INDEMNITY_NOT_APPROVED", null, [], [], DisplayOnly: true),
    ];

    [Fact]
    public void Every_factory_matches_its_catalogue_entry()
    {
        var catalogue = DomainErrors.Catalogue.ToDictionary(d => Key(d.Code, d.Variant));
        var failures = new List<string>();

        foreach (var (factory, error) in AllFactoryResults())
        {
            if (!catalogue.TryGetValue(Key(error.Code, error.Variant), out var descriptor))
            {
                failures.Add($"{factory}: {Key(error.Code, error.Variant)} is not in the catalogue");
                continue;
            }

            var names = error.Args.Select(a => a.Name).ToArray();
            if (!names.SequenceEqual(descriptor.ArgNames))
            {
                failures.Add($"{factory}: args [{string.Join(", ", names)}] but catalogue [{string.Join(", ", descriptor.ArgNames)}]");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void No_catalogue_entry_that_is_not_display_only_lacks_a_factory()
    {
        var produced = AllFactoryResults().Select(r => Key(r.Error.Code, r.Error.Variant)).ToHashSet(StringComparer.Ordinal);

        var orphans = DomainErrors.Catalogue
            .Where(d => !d.DisplayOnly)
            .Select(d => Key(d.Code, d.Variant))
            .Where(k => !produced.Contains(k))
            .ToList();

        Assert.True(orphans.Count == 0, "Catalogue entries without a factory: " + string.Join(", ", orphans));
    }

    [Fact]
    public void A_display_only_entry_has_no_factory_and_no_arguments()
    {
        var produced = AllFactoryResults().Select(r => Key(r.Error.Code, r.Error.Variant)).ToHashSet(StringComparer.Ordinal);
        var displayOnly = DomainErrors.Catalogue.Where(d => d.DisplayOnly).ToList();

        Assert.NotEmpty(displayOnly);
        Assert.All(displayOnly, d => Assert.DoesNotContain(Key(d.Code, d.Variant), produced));
        Assert.All(displayOnly, d => Assert.Empty(d.ArgNames));
    }

    [Fact]
    public void Display_only_is_set_exactly_on_the_entries_LLD_2_7_marks_as_display_text()
    {
        var actual = DomainErrors.Catalogue.Where(d => d.DisplayOnly).Select(d => Key(d.Code, d.Variant)).Order(StringComparer.Ordinal);
        var expected = Design.Where(e => e.DisplayOnly).Select(e => Key(e.Code, e.Variant)).Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);
        Assert.Equal(["RETRY_INDEMNITY_NOT_APPROVED"], expected);
    }

    [Fact]
    public void The_retry_unavailable_code_constant_is_the_display_only_catalogue_code()
    {
        var entry = Assert.Single(DomainErrors.Catalogue, d => d.Code == DomainErrors.RetryIndemnityNotApprovedCode);

        Assert.True(entry.DisplayOnly);
        Assert.Null(entry.Variant);
    }

    [Fact]
    public void Catalogue_entries_are_unique()
    {
        var keys = DomainErrors.Catalogue.Select(d => Key(d.Code, d.Variant)).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Catalogue_equals_the_MVP_domain_rows_of_LLD_2_7()
    {
        var actual = DomainErrors.Catalogue.Select(d => $"{Key(d.Code, d.Variant)}({string.Join(",", d.ArgNames)})").Order(StringComparer.Ordinal);
        var expected = Design.Select(e => $"{Key(e.Code, e.Variant)}({string.Join(",", e.Args.Select(a => a.Name))})").Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Every_factory_supplies_the_argument_kinds_and_detail_members_of_LLD_2_7()
    {
        var design = Design.ToDictionary(e => Key(e.Code, e.Variant));
        var failures = new List<string>();

        foreach (var (factory, error) in AllFactoryResults())
        {
            var expected = design[Key(error.Code, error.Variant)];
            var args = error.Args.Select(a => (a.Name, a.Kind)).ToArray();
            if (!args.SequenceEqual(expected.Args))
            {
                failures.Add($"{factory}: args [{string.Join(", ", args)}], expected [{string.Join(", ", expected.Args)}]");
            }

            if (!error.Details.Keys.Order(StringComparer.Ordinal).SequenceEqual(expected.Details.Order(StringComparer.Ordinal)))
            {
                failures.Add($"{factory}: details [{string.Join(", ", error.Details.Keys)}], expected [{string.Join(", ", expected.Details)}]");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void No_factory_takes_or_returns_text()
    {
        var factories = Factories().ToList();

        Assert.NotEmpty(factories);
        Assert.All(factories, f => Assert.Equal(typeof(DomainError), f.ReturnType));

        // The only string parameter is the wire field name of the length errors (a detail value, not text).
        var stringParameters = factories
            .SelectMany(f => f.GetParameters().Select(p => (Factory: f.Name, Parameter: p)))
            .Where(x => x.Parameter.ParameterType == typeof(string))
            .Select(x => $"{x.Factory}.{x.Parameter.Name}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(["ReasonLengthInvalid.field", "RejectReasonRequired.field", "TextLengthInvalid.field"], stringParameters);

        // DomainError exposes no message, title or detail text.
        var properties = typeof(DomainError).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal);
        Assert.Equal(["Args", "Code", "Details", "Variant"], properties);
    }

    [Fact]
    public void Details_carry_the_structured_extension_values()
    {
        var allowed = new HashSet<ClaimAction> { ClaimAction.TakeOver, ClaimAction.AddFileNote };
        var at = new DateTimeOffset(2026, 12, 15, 10, 42, 0, TimeSpan.Zero);
        var gross = new Money(1500m, Gbp);
        var excess = new Money(250m, Gbp);
        var net = new Money(1250m, Gbp);
        var available = new Money(1000m, Gbp);

        var notAssignee = DomainErrors.NotAssignee(Assignee);
        Assert.Same(Assignee, notAssignee.Details["assignee"]);
        Assert.Equal(Assignee.DisplayName, notAssignee.Args.Single().Value);

        var transition = DomainErrors.InvalidTransition(ClaimStatus.InAssessment, allowed);
        Assert.Equal(ClaimStatus.InAssessment, transition.Details["status"]);
        Assert.Same(allowed, transition.Details["allowedActions"]);
        Assert.Equal(ClaimStatus.InAssessment, transition.Args.Single().Value);

        var stale = DomainErrors.StaleVersion(8, Assignee, at);
        Assert.Equal(8, stale.Details["currentVersion"]);
        Assert.Same(Assignee, stale.Details["changedBy"]);
        Assert.Equal(at, stale.Details["changedAt"]);

        var ownSend = DomainErrors.StaleVersionOwnSend(9, Assignee, at, 2);
        Assert.Equal(9, ownSend.Details["currentVersion"]);
        Assert.Equal(at, ownSend.Details["changedAt"]);
        Assert.Equal(2, ownSend.Details["paymentNumber"]);
        Assert.Equal(at, ownSend.Args.Single().Value);

        var exceeds = DomainErrors.PaymentExceedsOutstanding(gross, excess, net, available);
        Assert.Equal([gross, excess, net, available], exceeds.Args.Select(a => a.Value));
        Assert.Equal(gross, exceeds.Details["gross"]);
        Assert.Equal(excess, exceeds.Details["excessApplied"]);
        Assert.Equal(net, exceeds.Details["net"]);
        Assert.Equal(available, exceeds.Details["availableToPay"]);

        Assert.Equal(available, DomainErrors.ReserveBelowFloor(available).Details["floor"]);
        Assert.Equal(3, DomainErrors.MessageDocumentLimitExceeded(3).Details["maxDocuments"]);
        Assert.Equal("customerExplanation", DomainErrors.ReasonLengthInvalid(new LengthRule(10, 1000), "customerExplanation").Details["field"]);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested, null)]
    [InlineData(PaymentStatus.Confirmed, "Final")]
    [InlineData(PaymentStatus.Failed, "Final")]
    [InlineData(PaymentStatus.Cancelled, "Final")]
    public void Payment_invalid_transition_picks_the_Final_variant_for_a_final_status(PaymentStatus status, string? variant)
    {
        var error = DomainErrors.PaymentInvalidTransition(status);

        Assert.Equal(variant, error.Variant);
        Assert.Equal(status, error.Details["paymentStatus"]);
        Assert.Equal(status, error.Args.Single().Value);
    }

    [Fact]
    public void Recipient_not_allowed_has_a_vendor_variant()
    {
        var market = new MarketCode("UK");

        Assert.Null(DomainErrors.RecipientNotAllowed(market).Variant);
        Assert.Equal("Vendor", DomainErrors.RecipientNotAllowedVendor(market).Variant);
        Assert.Equal("UK", DomainErrors.RecipientNotAllowedVendor(market).Args.Single().Value);
    }

    [Fact]
    public void Claim_not_found_carries_the_normalised_number()
    {
        var error = DomainErrors.ClaimNotFound(ClaimNumber.Normalize(" uk-mot-000123 "));

        Assert.Equal("UK-MOT-000123", error.Args.Single().Value);
    }

    [Fact]
    public void Message_arguments_accept_only_placeholder_names()
    {
        Assert.Throws<ArgumentException>(() => MessageArg.Number("", 1));
        Assert.Throws<ArgumentException>(() => MessageArg.Number("1st", 1));
        Assert.Throws<ArgumentException>(() => MessageArg.Number("min-value", 1));
        Assert.Equal("minorUnits", MessageArg.Number("minorUnits", 2).Name);
    }

    [Fact]
    public void A_label_argument_carries_its_kind_and_code()
    {
        var arg = MessageArg.Label("declineReason", ReferenceLabelKind.DeclineReason, "Excluded");

        Assert.Equal(MessageArgKind.Label, arg.Kind);
        Assert.Equal(ReferenceLabelKind.DeclineReason, arg.LabelKind);
        Assert.Equal("Excluded", Assert.IsType<string>(arg.Value));
    }

    [Fact]
    public void Every_other_argument_kind_has_no_label_kind()
    {
        MessageArg[] others =
        [
            MessageArg.Text("a", "x"),
            MessageArg.Code("b", "UK"),
            MessageArg.Number("c", 1),
            MessageArg.Amount("d", new Money(1m, Gbp)),
            MessageArg.Date("e", new DateOnly(2026, 12, 14)),
            MessageArg.Instant("f", DateTimeOffset.UnixEpoch),
            MessageArg.Enum("g", ClaimStatus.Approved),
        ];

        Assert.Equal(Enum.GetValues<MessageArgKind>().Except([MessageArgKind.Label]), others.Select(a => a.Kind));
        Assert.All(others, a => Assert.Null(a.LabelKind));
    }

    [Fact]
    public void A_result_exposes_only_the_side_it_has()
    {
        var success = Result<int>.Success(5);
        var failure = Result<int>.Failure(DomainErrors.ClaimClosed());

        Assert.True(success.IsSuccess);
        Assert.Equal(5, success.Value);
        Assert.Throws<InvalidOperationException>(() => success.Error);
        Assert.False(failure.IsSuccess);
        Assert.Equal("CLAIM_CLOSED", failure.Error.Code);
        Assert.Throws<InvalidOperationException>(() => failure.Value);
    }

    private static string Key(string code, string? variant) => variant is null ? code : $"{code}.{variant}";

    private static IEnumerable<MethodInfo> Factories() =>
        typeof(DomainErrors).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => !m.IsSpecialName);

    /// <summary>Calls every public factory; <c>PaymentInvalidTransition</c> once per status, so both variants appear.</summary>
    private static IEnumerable<(string Factory, DomainError Error)> AllFactoryResults()
    {
        foreach (var factory in Factories())
        {
            if (factory.Name == nameof(DomainErrors.PaymentInvalidTransition))
            {
                foreach (var status in Enum.GetValues<PaymentStatus>())
                {
                    yield return ($"{factory.Name}({status})", DomainErrors.PaymentInvalidTransition(status));
                }

                continue;
            }

            var arguments = factory.GetParameters().Select(p => SampleFor(p.ParameterType)).ToArray();
            yield return (factory.Name, (DomainError)factory.Invoke(null, arguments)!);
        }
    }

    private static object SampleFor(Type type) => type switch
    {
        _ when type == typeof(int) => 2,
        _ when type == typeof(string) => "reason",
        _ when type == typeof(Actor) => Assignee,
        _ when type == typeof(DateTimeOffset) => new DateTimeOffset(2026, 12, 15, 10, 42, 0, TimeSpan.Zero),
        _ when type == typeof(Money) => new Money(100m, Gbp),
        _ when type == typeof(Currency) => Gbp,
        _ when type == typeof(MarketCode) => new MarketCode("UK"),
        _ when type == typeof(ClaimNumber) => ClaimNumber.Normalize("UK-MOT-000123"),
        _ when type == typeof(ClaimStatus) => ClaimStatus.Lodged,
        _ when type == typeof(LengthRule) => new LengthRule(10, 1000),
        _ when type == typeof(IReadOnlySet<ClaimAction>) => new HashSet<ClaimAction> { ClaimAction.PickUp },
        _ => throw new InvalidOperationException($"No sample value for {type}; add one to the test."),
    };

    private sealed record Expected(
        string Code,
        string? Variant,
        (string Name, MessageArgKind Kind)[] Args,
        string[] Details,
        bool DisplayOnly = false);
}
