using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T3.04: the seed-if-empty switch is off in every test host (design.md Security step 4b, "Proofs of the switch",
/// R1-1). (1) The parameterless factory starts on its unreachable <c>Port=1</c> connection and serves a request, so no
/// start-up step contacts the database. (2) A <see cref="TestDatabase"/> factory leaves <c>protectyou_test</c> empty.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SeedSwitchTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_parameterless_factory_starts_on_its_unreachable_connection_and_serves_a_request()
    {
        await using var root = new WorkbenchFactory();
        await using var factory = root.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = ApiProcessRunner.DummyConnection,
                ["Demo:Password"] = ApiProcessRunner.DummyDemoPassword,
            })));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Cancellation);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("ROUTE_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task A_test_database_factory_leaves_the_database_empty()
    {
        // Emptied first, so the order of the classes in the collection cannot affect the result.
        await using (var connection = await database.OpenConnectionAsync())
        {
            await TestDatabase.ExecuteAsync(connection, null, "TRUNCATE identity.users CASCADE");
        }

        await using (var factory = new WorkbenchFactory(database))
        {
            using var client = factory.CreateClient();
            using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Cancellation);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        await using var check = await database.OpenConnectionAsync();
        Assert.Equal(0L, await TestDatabase.ScalarAsync(check, null, "select count(*) from identity.users"));
    }
}
