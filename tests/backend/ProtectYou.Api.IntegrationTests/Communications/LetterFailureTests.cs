using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Commands;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Api.IntegrationTests.Communications;

/// <summary>
/// Task T6.03, T-LETTER integration part (LLD-2.9 step 2 failure rules, LLD-2.11 T-LETTER; R7.1-8, R7.2-2; DOM-78,
/// FR-93): a letter that cannot be written never fails the command. A test <see cref="ILetterRenderer"/> and a test
/// <see cref="ILetterComposer"/> that throw are put in through DI.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class LetterFailureTests(TestDatabase database) : IAsyncLifetime
{
    private const string Claim = "UK-MOT-000124";

    private readonly WorkbenchFactory root = new(database);

    public async ValueTask InitializeAsync() => await root.ReseedAsync();

    public async ValueTask DisposeAsync() => await root.DisposeAsync();

    [Fact]
    public async Task A_renderer_that_throws_gives_200_no_letter_and_one_linked_NotificationFailed()
    {
        await using var factory = root.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<ILetterRenderer, ThrowingRenderer>()));
        var host = new ClaimCommandHost(factory, database);
        var version = await host.VersionAsync(Claim);

        using var response = await Send(factory, host, version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0L, await host.CountAsync(
            "select count(*) from communications.letters l join claims.claims c on c.id = l.claim_id where c.claim_number = @n", ("n", Claim)));
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from audit.audit_events f join audit.audit_events t on t.id = f.related_event_id "
            + "join claims.claims c on c.id = f.claim_id where c.claim_number = @n and f.event_type = 'NotificationFailed' and t.event_type = 'Approved' "
            + "and f.actor_id is null and f.claim_version is null "
            + "and f.summary->'facts'->>'triggerEventType' = 'Approved' and f.summary->'facts'->>'letterTemplateKey' = 'Approved' "
            + "and f.summary->'facts'->>'recipientType' = 'Claimant'",
            ("n", Claim)));
    }

    [Fact]
    public async Task A_composer_that_throws_gives_200_and_exactly_one_NotificationFailed_with_the_trigger_only()
    {
        await using var factory = root.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<ILetterComposer, ThrowingComposer>()));
        var host = new ClaimCommandHost(factory, database);
        var version = await host.VersionAsync(Claim);

        using var response = await Send(factory, host, version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0L, await host.CountAsync(
            "select count(*) from communications.letters l join claims.claims c on c.id = l.claim_id where c.claim_number = @n", ("n", Claim)));
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from audit.audit_events f join audit.audit_events t on t.id = f.related_event_id "
            + "join claims.claims c on c.id = f.claim_id where c.claim_number = @n and f.event_type = 'NotificationFailed' and t.event_type = 'Approved' "
            + "and f.summary->'facts'->>'triggerEventType' = 'Approved' and not (f.summary->'facts' ? 'letterTemplateKey')",
            ("n", Claim)));
    }

    private static async Task<HttpResponseMessage> Send(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, ClaimCommandHost host, int version)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{Claim}/approve", UriKind.Relative))
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", host.AdjusterA);
        request.Headers.Add("Idempotency-Key", ClaimCommandHost.NewKey());
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private sealed class ThrowingRenderer : ILetterRenderer
    {
        public RenderedLetter Render(LetterDraft draft) => throw new InvalidOperationException("test renderer failure");
    }

    private sealed class ThrowingComposer : ILetterComposer
    {
        public IReadOnlyList<LetterDraft> Compose(LetterFacts facts) => throw new InvalidOperationException("test composer failure");
    }
}
