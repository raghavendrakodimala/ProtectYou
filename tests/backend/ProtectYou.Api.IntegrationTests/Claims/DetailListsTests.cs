using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T5.07, the claim detail lists E15, E17, E18, E19 and E20 (LLD-6 "Claim detail lists", R4-3, LD-13, LD-28): each order
/// asserted with two rows that share one instant, threads grouped per repairer with attachments and the reply-owed state,
/// the stored letter text and codes, a letter of another claim is 404 <c>LETTER_NOT_FOUND</c>, and 401 and 404 per endpoint.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class DetailListsTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Path(ClaimNumber number, string section) => $"/api/claims/{number.Value}/{section}";

    private static string[] Ids(JsonArray items) => [.. items.Select(i => i!["id"]!.GetValue<Guid>().ToString("D"))];

    private static DocumentRecord NewDocument(HistoryTestKit kit, Guid claimId, ClaimNumber number, DateTimeOffset at, string fileName) =>
        PersistenceScenarioOk(DocumentRecord.Create(
            claimId,
            number,
            number.Value,
            DocumentType.Photo,
            new FileFacts(fileName, 1234, DetectedFileKind.Jpeg, "keys/" + Guid.NewGuid().ToString("N")),
            kit.Scenario.Adjuster,
            new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), kit.Scenario.Defaults)));

    private static T PersistenceScenarioOk<T>(Result<T> result) => ProtectYou.Api.IntegrationTests.Persistence.PersistenceScenario.Ok(result);

    private static async Task SaveAsync(HistoryTestKit kit, params object[] entities)
    {
        await using var scope = kit.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        context.AddRange(entities);
        await context.SaveChangesAsync(Cancellation);
    }

    private static async Task<Repairer> NewRepairerAsync(HistoryTestKit kit, string name)
    {
        var repairer = Repairer.Create(Guid.CreateVersion7(), name, RepairerType.MotorRepairer, new MarketCode("IN"));
        await SaveAsync(kit, repairer);
        return repairer;
    }

    [Fact]
    public async Task Documents_come_newest_first_and_two_at_one_instant_by_id_descending()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimId = await kit.ClaimIdAsync(number);
        var same = DateTimeOffset.UtcNow.AddMinutes(-5);
        await SaveAsync(
            kit,
            NewDocument(kit, claimId, number, same.AddMinutes(-1), "old.jpg"),
            NewDocument(kit, claimId, number, same, "tie-a.jpg"),
            NewDocument(kit, claimId, number, same, "tie-b.jpg"));

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var response = await kit.GetAsync(Path(number, "documents"), token);
            var items = (await HistoryTestKit.BodyAsync(response)).AsArray();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(3, items.Count);
            var tied = Ids(items)[..2];
            Assert.Equal(tied.OrderByDescending(id => id, StringComparer.Ordinal), tied);
            Assert.Equal("old.jpg", (string?)items[2]!["originalFileName"]);
            Assert.Equal("Photo", (string?)items[2]!["documentType"]);
            Assert.Equal("image/jpeg", (string?)items[2]!["contentType"]);
            Assert.Equal(1234, items[2]!["sizeBytes"]!.GetValue<long>());
            Assert.Equal("Persistence Adjuster", (string?)items[2]!["uploadedBy"]!["displayName"]);
        }
    }

    [Fact]
    public async Task Notes_come_newest_first_and_two_at_one_instant_by_id_descending()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimId = await kit.ClaimIdAsync(number);
        var same = DateTimeOffset.UtcNow.AddMinutes(-5);
        FileNote Note(DateTimeOffset at, string text) => PersistenceScenarioOk(FileNote.Create(
            claimId, kit.Scenario.Adjuster, text, new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), kit.Scenario.Defaults)));
        await SaveAsync(kit, Note(same.AddMinutes(-1), "Oldest note."), Note(same, "Tie note one."), Note(same, "Tie note two."));

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var response = await kit.GetAsync(Path(number, "notes"), token);
            var items = (await HistoryTestKit.BodyAsync(response)).AsArray();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(3, items.Count);
            var tied = Ids(items)[..2];
            Assert.Equal(tied.OrderByDescending(id => id, StringComparer.Ordinal), tied);
            Assert.Equal("Oldest note.", (string?)items[2]!["text"]);
            Assert.Equal("Persistence Adjuster", (string?)items[2]!["author"]!["displayName"]);
        }
    }

    [Fact]
    public async Task Letters_come_newest_first_and_E20_returns_the_stored_text_and_codes()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimId = await kit.ClaimIdAsync(number);
        Guid trigger;
        await using (var scope = kit.Factory.Services.CreateAsyncScope())
        {
            trigger = await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<AuditEvent>().AsNoTracking()
                .Where(a => a.ClaimId == claimId).Select(a => a.Id).FirstAsync(Cancellation);
        }

        var same = DateTimeOffset.UtcNow.AddMinutes(-5);
        Letter NewLetter(DateTimeOffset at, string name, string subject, string body) => Letter.Create(
            claimId,
            trigger,
            new LetterDraft(RecipientType.Claimant, Guid.CreateVersion7(), name, LetterTemplateKey.Approved, []),
            subject,
            body,
            new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), kit.Scenario.Defaults));
        var oldest = NewLetter(same.AddMinutes(-1), "Oldest Recipient", "Oldest subject", "Oldest body");
        await SaveAsync(kit, oldest, NewLetter(same, "Tie One", "Subject one", "Body one"), NewLetter(same, "Tie Two", "Subject two", "Body two"));

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var list = await kit.GetAsync(Path(number, "letters"), token);
            var items = (await HistoryTestKit.BodyAsync(list)).AsArray();

            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            Assert.Equal(3, items.Count);
            var tied = Ids(items)[..2];
            Assert.Equal(tied.OrderByDescending(id => id, StringComparer.Ordinal), tied);
            Assert.Equal(oldest.Id, items[2]!["id"]!.GetValue<Guid>());
            Assert.Equal("Approved", (string?)items[2]!["templateKey"]);
            Assert.Equal("Claimant", (string?)items[2]!["recipientType"]);
            Assert.Equal("Oldest subject", (string?)items[2]!["subject"]);
            Assert.Equal(trigger, items[2]!["triggerAuditEventId"]!.GetValue<Guid>());

            using var one = await kit.GetAsync(Path(number, "letters/" + oldest.Id.ToString("D")), token);
            var letter = await HistoryTestKit.BodyAsync(one);

            Assert.Equal(HttpStatusCode.OK, one.StatusCode);
            Assert.Equal("EmailSimulated", (string?)letter["channel"]);
            Assert.Equal("SentSimulated", (string?)letter["status"]);
            Assert.Equal("Oldest subject", (string?)letter["subject"]);
            Assert.Equal("Oldest body", (string?)letter["body"]);
            Assert.Equal("Oldest Recipient", (string?)letter["recipientName"]);
        }
    }

    [Fact]
    public async Task A_letter_of_claim_B_through_claim_A_is_404_LETTER_NOT_FOUND()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var claimA = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimB = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimBId = await kit.ClaimIdAsync(claimB);
        Guid trigger;
        await using (var scope = kit.Factory.Services.CreateAsyncScope())
        {
            trigger = await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<AuditEvent>().AsNoTracking()
                .Where(a => a.ClaimId == claimBId).Select(a => a.Id).FirstAsync(Cancellation);
        }

        var now = DateTimeOffset.UtcNow;
        var letter = Letter.Create(
            claimBId,
            trigger,
            new LetterDraft(RecipientType.Claimant, Guid.CreateVersion7(), "Claim B Recipient", LetterTemplateKey.Declined, []),
            "Subject",
            "Body",
            new CommandContext(now, DateOnly.FromDateTime(now.UtcDateTime), kit.Scenario.Defaults));
        await SaveAsync(kit, letter);

        using var viaA = await kit.GetAsync(Path(claimA, "letters/" + letter.Id.ToString("D")), kit.AdjusterToken);
        using var viaB = await kit.GetAsync(Path(claimB, "letters/" + letter.Id.ToString("D")), kit.AdjusterToken);

        Assert.Equal(HttpStatusCode.NotFound, viaA.StatusCode);
        Assert.Equal("LETTER_NOT_FOUND", (string?)(await HistoryTestKit.BodyAsync(viaA))["code"]);
        Assert.Equal(HttpStatusCode.OK, viaB.StatusCode);
    }

    [Fact]
    public async Task Threads_are_grouped_per_repairer_with_attachments_order_and_reply_owed()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimId = await kit.ClaimIdAsync(number);
        var claim = new MarketCode("IN");
        var quick = await NewRepairerAsync(kit, "Quick Repairs");
        var steady = await NewRepairerAsync(kit, "Steady Repairs");
        var tied = DateTimeOffset.UtcNow.AddMinutes(-30);

        Message Make(Repairer to, MessageDirection direction, DateTimeOffset at, string text)
        {
            var ctx = new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), kit.Scenario.Defaults);
            return PersistenceScenarioOk(direction == MessageDirection.Inbound
                ? Message.LogInbound(claimId, claim, to, text, kit.Scenario.Adjuster, ctx)
                : Message.CreateOutbound(claimId, claim, to, text, kit.Scenario.Adjuster, ctx));
        }

        // Quick: outbound then inbound at the same instant (inserted in that order, so the inbound has the later sequence):
        // the thread is awaiting a reply and is the newest thread. Steady: inbound, then a later outbound: not awaiting.
        var attachment = NewDocument(kit, claimId, number, tied, "estimate.jpg");
        var first = Make(quick, MessageDirection.Outbound, tied.AddMinutes(5), "Quick first.");
        first.AttachDocuments([attachment], kit.Scenario.Defaults);
        await SaveAsync(kit, attachment, first);
        await SaveAsync(kit, Make(steady, MessageDirection.Inbound, tied, "Steady inbound."));
        await SaveAsync(kit, Make(steady, MessageDirection.Outbound, tied.AddMinutes(1), "Steady outbound."));
        await SaveAsync(kit, Make(quick, MessageDirection.Inbound, tied.AddMinutes(5), "Quick reply."));

        // S3 (LD-32): one claimant thread, ordered with the repairer threads by its latest message; never awaiting a reply.
        var emailAt = tied.AddMinutes(10);
        await SaveAsync(kit, PersistenceScenarioOk(Message.CreateClaimantEmail(
            claimId, "Your complaint", "Claimant email.", kit.Scenario.Adjuster,
            new CommandContext(emailAt, DateOnly.FromDateTime(emailAt.UtcDateTime), kit.Scenario.Defaults))));

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var response = await kit.GetAsync(Path(number, "messages"), token);
            var threads = (await HistoryTestKit.BodyAsync(response)).AsArray();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(3, threads.Count);
            Assert.Equal("Claimant", (string?)threads[0]!["recipientType"]);
            Assert.Null(threads[0]!["repairer"]);
            Assert.False(threads[0]!["awaitingReply"]!.GetValue<bool>());
            var email = Assert.Single(threads[0]!["messages"]!.AsArray())!;
            Assert.Equal("Claimant email.", (string?)email["text"]);
            Assert.Equal("Your complaint", (string?)email["subject"]);
            Assert.Equal("Outbound", (string?)email["direction"]);
            Assert.Equal("Repairer", (string?)threads[1]!["recipientType"]);
            Assert.Equal("Quick Repairs", (string?)threads[1]!["repairer"]!["name"]);
            Assert.True(threads[1]!["awaitingReply"]!.GetValue<bool>());
            Assert.Equal("Steady Repairs", (string?)threads[2]!["repairer"]!["name"]);
            Assert.False(threads[2]!["awaitingReply"]!.GetValue<bool>());

            var quickMessages = threads[1]!["messages"]!.AsArray();
            Assert.Null(quickMessages[0]!["subject"]);
            Assert.Equal(["Quick first.", "Quick reply."], quickMessages.Select(m => (string?)m!["text"]));
            Assert.Equal(["Outbound", "Inbound"], quickMessages.Select(m => (string?)m!["direction"]));
            Assert.Equal("estimate.jpg", (string?)quickMessages[0]!["attachments"]![0]!["originalFileName"]);
            Assert.Empty(quickMessages[1]!["attachments"]!.AsArray());
            Assert.Equal("Persistence Adjuster", (string?)quickMessages[0]!["recordedBy"]!["displayName"]);
            Assert.Equal(["Steady inbound.", "Steady outbound."], threads[2]!["messages"]!.AsArray().Select(m => (string?)m!["text"]));
        }
    }

    [Fact]
    public async Task Two_threads_whose_latest_messages_share_one_instant_come_by_sequence_descending()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimId = await kit.ClaimIdAsync(number);
        var one = await NewRepairerAsync(kit, "Tie Repairs One");
        var two = await NewRepairerAsync(kit, "Tie Repairs Two");
        var same = DateTimeOffset.UtcNow.AddMinutes(-10);
        var ctx = new CommandContext(same, DateOnly.FromDateTime(same.UtcDateTime), kit.Scenario.Defaults);
        await SaveAsync(kit, PersistenceScenarioOk(Message.CreateOutbound(claimId, new MarketCode("IN"), one, "First inserted.", kit.Scenario.Adjuster, ctx)));
        await SaveAsync(kit, PersistenceScenarioOk(Message.CreateOutbound(claimId, new MarketCode("IN"), two, "Second inserted.", kit.Scenario.Adjuster, ctx)));

        using var response = await kit.GetAsync(Path(number, "messages"), kit.AdjusterToken);
        var threads = (await HistoryTestKit.BodyAsync(response)).AsArray();

        Assert.Equal(["Tie Repairs Two", "Tie Repairs One"], threads.Select(t => (string?)t!["repairer"]!["name"]));
    }

    [Theory]
    [InlineData("documents")]
    [InlineData("messages")]
    [InlineData("notes")]
    [InlineData("letters")]
    [InlineData("letters/00000000-0000-7000-8000-000000000001")]
    public async Task An_unknown_claim_is_404_CLAIM_NOT_FOUND_and_no_token_is_401(string section)
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = ClaimNumber.Normalize("IN-MOT-999996");

        using var missing = await kit.GetAsync(Path(number, section), kit.AdjusterToken);
        using var anonymous = await kit.GetAsync(Path(number, section), bearer: null);

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)(await HistoryTestKit.BodyAsync(missing))["code"]);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task A_claim_with_no_rows_answers_empty_lists_to_both_roles()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            foreach (var section in new[] { "documents", "messages", "notes", "letters" })
            {
                using var response = await kit.GetAsync(Path(number, section), token);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Empty((await HistoryTestKit.BodyAsync(response)).AsArray());
            }
        }
    }
}
