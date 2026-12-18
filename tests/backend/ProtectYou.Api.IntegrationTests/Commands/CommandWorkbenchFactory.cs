using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// The <see cref="TestDatabase"/> host of the command tests (T6.05 and the T6.x tasks after it): helpers that sign in,
/// read the seeded claim facts a request needs (version, claimant id, repairer and vendor ids) and send a command with its
/// headers. <see cref="PartnerLookupHook"/> lets a test hold both requests of a race at the same point after CP-5 (a test
/// decorator of <see cref="IReferenceData"/>, which <c>RequestPayment</c> calls in its "load" step).
/// </summary>
/// <param name="database">The collection's database.</param>
internal sealed class CommandWorkbenchFactory(TestDatabase database) : WorkbenchFactory(database)
{
    /// <summary>The route of a claim's payments (E33); the preview (E22) appends <c>/preview</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <returns>The path.</returns>
    public static string PaymentsPath(string claimNumber) => $"/api/claims/{claimNumber}/payments";

    /// <summary>The test demo password (configuration only; never printed).</summary>
    public string DemoPassword =>
        Services.GetRequiredService<IConfiguration>()["Demo:Password"]
        ?? throw new InvalidOperationException("Demo:Password is not set for the test host.");

    /// <summary>Awaited by the decorated <c>FindPartnerAsync</c> before the lookup, when set.</summary>
    public Func<Task>? PartnerLookupHook { get; set; }

    /// <summary>Signs in a seeded user and returns a client carrying its bearer token.</summary>
    /// <param name="username">The seeded user name.</param>
    /// <returns>The client.</returns>
    public async Task<HttpClient> ClientForAsync(string username)
    {
        var client = CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, username, DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Reads the claim as the store loads it (version, claimant id, payments).</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <returns>The claim.</returns>
    public async Task<Claim> ClaimAsync(string claimNumber)
    {
        await using var scope = Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>()
            .LoadAsync(ClaimNumber.Normalize(claimNumber), TestContext.Current.CancellationToken);
        return (loaded ?? throw new InvalidOperationException("The claim is not seeded.")).Claim;
    }

    /// <summary>The id of the seeded repairer with that name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The id.</returns>
    public async Task<Guid> RepairerIdAsync(string name)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Repairers
            .Where(r => r.Name == name).Select(r => r.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The id of the seeded vendor with that name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The id.</returns>
    public async Task<Guid> VendorIdAsync(string name)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Vendors
            .Where(v => v.Name == name).Select(v => v.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Sends a JSON command with optional <c>Idempotency-Key</c> and <c>If-Match</c> headers.</summary>
    /// <param name="client">The client.</param>
    /// <param name="path">The path.</param>
    /// <param name="body">The body as JSON text, or null for none.</param>
    /// <param name="key">The idempotency key, or null for none.</param>
    /// <param name="version">The expected version, or null for none.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? body, string? key, int? version)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        if (version is { } v)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Builds the E22 and E33 body.</summary>
    /// <param name="costType">The cost type name.</param>
    /// <param name="payeeType">The payee type name.</param>
    /// <param name="payeeId">The payee id.</param>
    /// <param name="gross">The gross amount text.</param>
    /// <param name="expenseLabel">The expense label name, or null.</param>
    /// <param name="retryOf">The payment number retried, or null.</param>
    /// <returns>The JSON text.</returns>
    public static string PaymentBody(string costType, string payeeType, Guid payeeId, string gross, string? expenseLabel = null, int? retryOf = null)
    {
        var body = new JsonObject
        {
            ["costType"] = costType,
            ["payeeType"] = payeeType,
            ["payeeId"] = payeeId,
            ["grossAmount"] = gross,
        };
        if (expenseLabel is not null)
        {
            body["expenseLabel"] = expenseLabel;
        }

        if (retryOf is { } n)
        {
            body["retryOfPaymentNumber"] = n;
        }

        return body.ToJsonString();
    }

    /// <summary>Parses a response body.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The JSON object.</returns>
    public static async Task<JsonObject> JsonAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddScoped<IReferenceData>(provider =>
                new HookedReferenceData(ActivatorUtilities.CreateInstance<EfReferenceData>(provider), this)));
    }

    private sealed class HookedReferenceData(IReferenceData inner, CommandWorkbenchFactory factory) : IReferenceData
    {
        public Task<ReferenceData> GetAsync(System.Globalization.CultureInfo culture, CancellationToken ct) => inner.GetAsync(culture, ct);

        public Task<IReadOnlyList<RepairerRecord>> ListRepairersAsync(string market, CancellationToken ct) => inner.ListRepairersAsync(market, ct);

        public Task<IReadOnlyList<VendorRecord>> ListVendorsAsync(string market, CancellationToken ct) => inner.ListVendorsAsync(market, ct);

        public async Task<PartnerRecord?> FindPartnerAsync(PayeeType type, Guid id, CancellationToken ct)
        {
            if (factory.PartnerLookupHook is { } hook)
            {
                await hook();
            }

            return await inner.FindPartnerAsync(type, id, ct);
        }
    }
}

/// <summary>Reads of the rows a command leaves behind (audit events, idempotency records).</summary>
internal static class CommandRows
{
    /// <summary>The audit events of a claim of one type.</summary>
    /// <param name="factory">The host.</param>
    /// <param name="claimId">The claim id.</param>
    /// <param name="type">The event type.</param>
    /// <returns>The events.</returns>
    public static async Task<IReadOnlyList<ProtectYou.Domain.Audit.AuditEvent>> EventsAsync(
        CommandWorkbenchFactory factory, Guid claimId, ProtectYou.Domain.Audit.AuditEventType type)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<ProtectYou.Domain.Audit.AuditEvent>()
            .AsNoTracking().Where(e => e.ClaimId == claimId && e.Type == type).OrderBy(e => e.ClaimVersion)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The number of audit events of a claim, all types.</summary>
    /// <param name="factory">The host.</param>
    /// <param name="claimId">The claim id.</param>
    /// <returns>The count.</returns>
    public static async Task<int> EventCountAsync(CommandWorkbenchFactory factory, Guid claimId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<ProtectYou.Domain.Audit.AuditEvent>()
            .AsNoTracking().CountAsync(e => e.ClaimId == claimId, TestContext.Current.CancellationToken);
    }

    /// <summary>The number of idempotency records of a claim, optionally of one key.</summary>
    /// <param name="factory">The host.</param>
    /// <param name="claimId">The claim id.</param>
    /// <param name="key">The idempotency key, or null for every key.</param>
    /// <returns>The count.</returns>
    public static async Task<int> RecordCountAsync(CommandWorkbenchFactory factory, Guid claimId, string? key = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<ProtectYou.Infrastructure.Persistence.IdempotencyRecord>()
            .AsNoTracking().CountAsync(r => r.ClaimId == claimId && (key == null || r.IdempotencyKey == key), TestContext.Current.CancellationToken);
    }
}
