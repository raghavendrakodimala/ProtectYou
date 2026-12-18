using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Communications;

/// <summary>
/// Task T7.05, E38 send a message and E39 log a reply, with attachments (design.md SQ-09 note; LLD-7 "Streaming upload";
/// US-46, US-47; FR-79…FR-83; INV-37, INV-38, INV-46). Runs against the seeded database on the in-memory host.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class RepairerMessageTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private string Adjuster => Token(factory, SeedScenarioCatalogue.AdjusterA);

    private async Task<Guid> RepairerAsync(string market)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await context.Set<Repairer>().AsNoTracking().Where(r => r.Market == new MarketCode(market)).Select(r => r.Id).FirstAsync(Cancellation);
    }

    private async Task<Guid> VendorAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await context.Set<Vendor>().AsNoTracking().Where(v => v.Market == new MarketCode("UK")).Select(v => v.Id).FirstAsync(Cancellation);
    }

    private async Task<int> MessageCountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await context.Set<Message>().CountAsync(Cancellation);
    }

    private static MultipartFormDataContent Form(Guid repairerId, string text, string? confirmed, params (string Type, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(repairerId.ToString("D")), "repairerId" },
            { new StringContent(text), "text" },
        };
        if (confirmed is not null)
        {
            form.Add(new StringContent(confirmed), "confirmedClaimNumber");
        }

        foreach (var (type, _) in files)
        {
            form.Add(new StringContent(type), "documentTypes[]");
        }

        for (var i = 0; i < files.Length; i++)
        {
            form.Add(new ByteArrayContent(files[i].Bytes), "files[]", $"file{i}.pdf");
        }

        return form;
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> PostAsync(
        string direction, MultipartFormDataContent form, string? bearer = null, string? key = null, bool withBearer = true)
    {
        using var content = form;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{OpenClaim}/messages/{direction}", UriKind.Relative))
        {
            Content = content,
        };
        if (withBearer)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? Adjuster);
        }

        request.Headers.Add("Idempotency-Key", key ?? NewKey());
        using var client = factory.CreateClient();
        using var response = await client.SendAsync(request, Cancellation);
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        return (response.StatusCode, text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject());
    }

    [Theory]
    [InlineData("outbound", "Outbound")]
    [InlineData("inbound", "Inbound")]
    public async Task A_text_only_message_is_recorded_with_201_and_no_attachments(string direction, string expected)
    {
        var (status, body) = await PostAsync(direction, Form(await RepairerAsync("UK"), "Please send the estimate.", confirmed: null));

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(expected, (string?)body["item"]!["direction"]);
        Assert.Empty(body["item"]!["attachments"]!.AsArray());
        Assert.IsType<JsonArray>(body["flags"]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task A_message_with_files_attaches_every_document_in_one_message(int count)
    {
        var files = Enumerable.Range(0, count).Select(i => ("Photo", Pdf(500 + i))).ToArray();

        var (status, body) = await PostAsync("outbound", Form(await RepairerAsync("UK"), "See attached.", OpenClaim, files));

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(count, body["item"]!["attachments"]!.AsArray().Count);
        Assert.Equal(count, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task Four_files_are_refused_with_422_before_anything_is_written()
    {
        var files = Enumerable.Range(0, 4).Select(i => ("Photo", Pdf(100 + i))).ToArray();
        var before = await MessageCountAsync();

        var (status, body) = await PostAsync("outbound", Form(await RepairerAsync("UK"), "Too many.", OpenClaim, files));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("MESSAGE_DOCUMENT_LIMIT_EXCEEDED", (string?)body["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
        Assert.Equal(before, await MessageCountAsync());
    }

    [Fact]
    public async Task A_vendor_id_is_refused_with_422_and_leaves_no_file_and_no_row()
    {
        var before = await MessageCountAsync();

        var (status, body) = await PostAsync("outbound", Form(await VendorAsync(), "Hello", OpenClaim, ("Photo", Pdf(300))));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("RECIPIENT_NOT_ALLOWED", (string?)body["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
        Assert.Equal(before, await MessageCountAsync());
    }

    [Fact]
    public async Task A_repairer_of_another_market_is_refused_with_422()
    {
        var (status, body) = await PostAsync("inbound", Form(await RepairerAsync("IE"), "Hello", confirmed: null));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("RECIPIENT_NOT_ALLOWED", (string?)body["code"]);
    }

    [Fact]
    public async Task An_empty_text_is_refused_with_422_TEXT_LENGTH_INVALID_before_any_file_is_written()
    {
        var (status, body) = await PostAsync("outbound", Form(await RepairerAsync("UK"), string.Empty, OpenClaim, ("Photo", Pdf(300))));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("TEXT_LENGTH_INVALID", (string?)body["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task A_wrong_confirmation_is_refused_with_422_before_any_file_is_written()
    {
        var (status, body) = await PostAsync("outbound", Form(await RepairerAsync("UK"), "Hello", "UK-MOT-999999", ("Photo", Pdf(300))));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("CLAIM_NUMBER_CONFIRMATION_REQUIRED", (string?)body["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task A_documentTypes_count_that_differs_from_the_file_count_is_400_and_leaves_no_file()
    {
        var form = Form(await RepairerAsync("UK"), "Hello", OpenClaim, ("Photo", Pdf(300)));
        form.Add(new StringContent("Photo"), "documentTypes[]");

        var (status, body) = await PostAsync("outbound", form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task A_file_without_confirmedClaimNumber_is_400()
    {
        var (status, body) = await PostAsync(
            "outbound", Form(await RepairerAsync("UK"), "Hello", confirmed: null, ("Photo", Pdf(300))));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
    }

    [Fact]
    public async Task A_field_after_a_file_is_400_and_leaves_no_file()
    {
        var repairer = await RepairerAsync("UK");
        var form = Form(repairer, "Hello", OpenClaim, ("Photo", Pdf(300)));
        form.Add(new StringContent("late"), "text");

        var (status, body) = await PostAsync("inbound", form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task The_same_key_replays_the_committed_message_and_stores_nothing_new()
    {
        var repairer = await RepairerAsync("UK");
        var bytes = Pdf(700);
        var key = NewKey();

        var (first, firstBody) = await PostAsync("outbound", Form(repairer, "Once.", OpenClaim, ("Photo", bytes)), key: key);
        var (second, secondBody) = await PostAsync("outbound", Form(repairer, "Once.", OpenClaim, ("Photo", bytes)), key: key);

        Assert.Equal(HttpStatusCode.Created, first);
        Assert.Equal(HttpStatusCode.Created, second);
        Assert.Equal((string?)firstBody["item"]!["id"], (string?)secondBody["item"]!["id"]);
        Assert.Single(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task The_same_key_with_a_different_message_is_422_IDEMPOTENCY_KEY_REUSED()
    {
        var repairer = await RepairerAsync("UK");
        var key = NewKey();
        await PostAsync("outbound", Form(repairer, "One.", confirmed: null), key: key);

        var (status, body) = await PostAsync("outbound", Form(repairer, "Two.", confirmed: null), key: key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (string?)body["code"]);
    }

    [Theory]
    [InlineData("outbound")]
    [InlineData("inbound")]
    public async Task Without_a_token_the_answer_is_401(string direction)
    {
        var (status, _) = await PostAsync(direction, Form(Guid.NewGuid(), "Hello", confirmed: null), withBearer: false);

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Theory]
    [InlineData("outbound")]
    [InlineData("inbound")]
    public async Task A_manager_gets_403(string direction)
    {
        var (status, body) = await PostAsync(
            direction, Form(await RepairerAsync("UK"), "Hello", confirmed: null), bearer: Token(factory, SeedScenarioCatalogue.Manager));

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
    }
}
