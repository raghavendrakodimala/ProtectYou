using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// The walkthrough command set run by the T8.06 privacy and log-capture tests and the T8.07 one-event-per-command test:
/// one claim (the seeded unassigned <c>UK-MOT-000150</c>) taken from pick-up to close through the command endpoints
/// E21 to E40 of design.md "Endpoint catalogue", including a file note, a repairer message with a file and a document
/// upload. Written against the design's contracts only (JSON in and out, camelCase), so it compiles before the command
/// endpoints exist. The caller supplies a client that is already signed in as adjuster A (see
/// <see cref="WorkbenchApiSession"/>); every free text and file name that is sent is recorded in <see cref="SentText"/>.
/// </summary>
internal sealed class CommandWalkthrough
{
    /// <summary>The seeded Lodged, unassigned claim (Seed outline).</summary>
    public const string ClaimNumber = "UK-MOT-000150";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient client;
    private readonly CancellationToken ct;
    private readonly Guid claimantId;
    private readonly Guid repairerId;
    private int version;

    private CommandWalkthrough(HttpClient client, CancellationToken ct, int version, Guid claimantId, Guid repairerId)
    {
        this.client = client;
        this.ct = ct;
        this.version = version;
        this.claimantId = claimantId;
        this.repairerId = repairerId;
    }

    /// <summary>Every free text and file name the walkthrough sent (reasons, note, message, close text, file names).</summary>
    public List<string> SentText { get; } = [];

    /// <summary>The requests that can be sent again with their key (the replay cases).</summary>
    public List<ReplayableStep> Replayable { get; } = [];

    /// <summary>Reads E11 and E04 and prepares the walkthrough.</summary>
    /// <param name="client">A client signed in as adjuster A.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The walkthrough.</returns>
    public static async Task<CommandWalkthrough> StartAsync(HttpClient client, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);

        using var summary = await client.GetAsync(new Uri("/api/claims/" + ClaimNumber, UriKind.Relative), ct);
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        var etag = summary.Headers.ETag?.Tag ?? throw new InvalidOperationException("E11 sent no ETag.");
        using var body = JsonDocument.Parse(await summary.Content.ReadAsStringAsync(ct));
        var claimant = body.RootElement.GetProperty("claimant").GetProperty("id").GetGuid();

        using var repairers = await client.GetAsync(new Uri("/api/reference/repairers?market=UK", UriKind.Relative), ct);
        Assert.Equal(HttpStatusCode.OK, repairers.StatusCode);
        using var list = JsonDocument.Parse(await repairers.Content.ReadAsStringAsync(ct));
        var repairer = list.RootElement.EnumerateArray()
            .First(r => r.GetProperty("type").GetString() == "MotorRepairer").GetProperty("id").GetGuid();

        return new CommandWalkthrough(client, ct, int.Parse(etag.Trim('"'), CultureInfo.InvariantCulture), claimant, repairer);
    }

    /// <summary>The claim version the next versioned command will send in <c>If-Match</c>.</summary>
    public int Version => version;

    /// <summary>Runs every step in order; <paramref name="afterStep"/> runs after each one (also the previews and the refusal).</summary>
    /// <param name="afterStep">Called with each step's result, or null.</param>
    /// <returns>A task that completes when the last step is done.</returns>
    public async Task RunAsync(Func<StepResult, Task>? afterStep = null)
    {
        var noteText = Text("note");
        var plan = new (string Name, HttpStatusCode Expected, int Events, Func<HttpRequestMessage> Build, bool Versioned)[]
        {
            ("pick-up", HttpStatusCode.OK, 1, () => Post("pick-up", null, version), true),
            ("ask-for-information", HttpStatusCode.OK, 1, () => Post("ask-for-information", new { reason = Text("ask"), followUpDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7) }, version), true),
            ("information-received", HttpStatusCode.OK, 1, () => Post("information-received", null, version), true),
            ("reserve-preview", HttpStatusCode.OK, 0, () => Post("reserves/preview", new { costType = "Indemnity", newTotal = "3000.00" }, null, withKey: false), false),
            ("set-reserve", HttpStatusCode.OK, 1, () => Post("reserves", new { costType = "Indemnity", newTotal = "3000.00", reason = Text("reserve") }, version), true),
            ("approve", HttpStatusCode.OK, 1, () => Post("approve", new { coverageOverrideReason = (string?)null }, version), true),
            ("payment-preview", HttpStatusCode.OK, 0, () => Post("payments/preview", PaymentBody(), null, withKey: false), false),
            ("payment", HttpStatusCode.Created, 1, () => Post("payments", PaymentBody(), version), true),
            ("file-note", HttpStatusCode.Created, 1, () => Post("notes", new { text = noteText }, null), false),
            ("message", HttpStatusCode.Created, 1, () => Message("messages/outbound"), false),
            ("document", HttpStatusCode.Created, 1, Document, false),
            ("refused-ask-for-information", HttpStatusCode.Conflict, 0, () => Post("ask-for-information", new { reason = Text("refused"), followUpDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7) }, version), true),
            ("send-payment", HttpStatusCode.OK, 1, () => Post("payments/1/send", null, version), true),
            ("close", HttpStatusCode.OK, 1, () => Post("close", new { outcome = "Settled", declineReason = (string?)null, customerExplanation = (string?)null, text = Text("close"), originalClaimNumber = (string?)null }, version), true),
        };

        foreach (var (name, expected, events, build, versioned) in plan)
        {
            var sentVersion = versioned ? version : (int?)null;
            var request = build();
            using var response = await client.SendAsync(request, ct);
            var answer = await ApiResponse.ReadAsync(response, ct);
            Assert.True(answer.Status == expected, $"Walkthrough step '{name}': expected {(int)expected} but the API answered {(int)answer.Status}.");
            if (answer.ETag is not null)
            {
                version = answer.Version;
            }

            if (name is "payment" or "file-note" or "message")
            {
                Replayable.Add(new ReplayableStep(name, expected, request.Headers.GetValues("Idempotency-Key").Single(), build, sentVersion));
            }

            if (afterStep is not null)
            {
                await afterStep(new StepResult(name, answer, events));
            }
        }
    }

    /// <summary>
    /// Sends every replayable step again with its original key and the same content (a replay must give the stored
    /// outcome's status and write nothing).
    /// </summary>
    /// <returns>Each replayed step with the status it got.</returns>
    public async Task<IReadOnlyList<(ReplayableStep Step, HttpStatusCode Status)>> ReplayAsync()
    {
        var results = new List<(ReplayableStep, HttpStatusCode)>();
        foreach (var step in Replayable)
        {
            var request = step.Build();
            request.Headers.Remove("Idempotency-Key");
            request.Headers.TryAddWithoutValidation("Idempotency-Key", step.Key);
            if (step.VersionSent is { } sent)
            {
                request.Headers.Remove("If-Match");
                request.Headers.TryAddWithoutValidation("If-Match", "\"" + sent.ToString(CultureInfo.InvariantCulture) + "\"");
            }

            using var response = await client.SendAsync(request, ct);
            results.Add((step, response.StatusCode));
        }

        return results;
    }

    private string Text(string purpose)
    {
        var text = "Walkthrough " + purpose + " text " + Guid.NewGuid().ToString("N");
        SentText.Add(text);
        return text;
    }

    private object PaymentBody() => new
    {
        costType = "Indemnity",
        payeeType = "Claimant",
        payeeId = claimantId,
        expenseLabel = (string?)null,
        grossAmount = "1500.00",
        retryOfPaymentNumber = (int?)null,
    };

    private HttpRequestMessage Post(string suffix, object? body, int? ifMatch, bool withKey = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{ClaimNumber}/{suffix}", UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (ifMatch is { } v)
        {
            request.Headers.TryAddWithoutValidation("If-Match", "\"" + v.ToString(CultureInfo.InvariantCulture) + "\"");
        }

        if (withKey)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        }

        return request;
    }

    private HttpRequestMessage Message(string suffix)
    {
        var request = Post(suffix, null, null);
        request.Content = new MultipartFormDataContent
        {
            { new StringContent(repairerId.ToString("D")), "repairerId" },
            { new StringContent(MessageText), "text" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
            { new StringContent("Correspondence"), "documentTypes[]" },
            { Pdf(MessageFileName), "files[]", MessageFileName },
        };
        return request;
    }

    private HttpRequestMessage Document()
    {
        var request = Post("documents", null, null);
        request.Content = new MultipartFormDataContent
        {
            { new StringContent("Invoice"), "documentType" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
            { Pdf(DocumentFileName), "file", DocumentFileName },
        };
        return request;
    }

    private static ByteArrayContent Pdf(string name)
    {
        var content = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4\n% " + name + "\n%%EOF\n"));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        return content;
    }

    private string? messageText;
    private string? messageFileName;
    private string? documentFileName;

    private string MessageText => messageText ??= Text("message");

    private string MessageFileName => messageFileName ??= FileName("message");

    private string DocumentFileName => documentFileName ??= FileName("document");

    private string FileName(string purpose)
    {
        var name = "walkthrough-" + purpose + "-" + Guid.NewGuid().ToString("N") + ".pdf";
        SentText.Add(name);
        return name;
    }
}

/// <summary>One walkthrough step's answer.</summary>
/// <param name="Name">The step name.</param>
/// <param name="Response">The API's answer.</param>
/// <param name="ExpectedPrimaryEvents">The audit events this step must have written (0 for a preview or a refusal).</param>
internal sealed record StepResult(string Name, ApiResponse Response, int ExpectedPrimaryEvents);

/// <summary>A request that the walkthrough can send again with its original key.</summary>
/// <param name="Name">The step name.</param>
/// <param name="Status">The status of the original answer.</param>
/// <param name="Key">The original <c>Idempotency-Key</c>.</param>
/// <param name="Build">Builds an identical request (a new instance with the same content).</param>
/// <param name="VersionSent">The <c>If-Match</c> version of the original request, or null.</param>
internal sealed record ReplayableStep(string Name, HttpStatusCode Status, string Key, Func<HttpRequestMessage> Build, int? VersionSent);
