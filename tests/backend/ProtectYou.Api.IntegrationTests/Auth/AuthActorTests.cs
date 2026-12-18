using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-ACTOR (Task T8.02; design.md "Required authorization tests", US-03, DOM-40, AC-03.2): a body field named like an
/// actor (<c>actorId</c>, <c>assigneeId</c>) on a command is ignored, and the audit event, the note author and the claim's
/// assignee come from the token's user. Adjuster A (the assignee of UK-MOT-000124) sends adjuster B's id in both fields.
/// A fresh seed per test.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AuthActorTests(TestDatabase database) : IAsyncLifetime
{
    private const string ClaimNumber = "UK-MOT-000124";
    private readonly AuthSession session = new(database);

    public ValueTask InitializeAsync() => session.InitializeAsync();

    public ValueTask DisposeAsync() => session.DisposeAsync();

    [Fact]
    public async Task Forged_actor_and_assignee_fields_on_a_command_are_ignored_and_the_audit_event_names_the_token_user()
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var b = await session.SignInAsync(AuthSession.AdjusterB);
        var followUp = await session.FollowUpDateAsync(a);

        using var response = await session.PostJsonAsync(
            $"/api/claims/{ClaimNumber}/follow-up-date",
            a,
            new { followUpDate = followUp, actorId = b.Id, assigneeId = b.Id },
            await session.ETagAsync(a, ClaimNumber));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await AuthSession.ReadAsync(response);
        Assert.Equal(a.Id.ToString(), (string?)summary["assignee"]?["id"]);
        Assert.Equal(a.Id.ToString(), (string?)summary["lastChange"]?["by"]?["id"]);

        using var history = await session.GetAsync($"/api/claims/{ClaimNumber}/history?order=newest&limit=1", a);
        history.EnsureSuccessStatusCode();
        var newest = (await AuthSession.ReadAsync(history))["items"]!.AsArray()[0]!;
        Assert.Equal(a.Id.ToString(), (string?)newest["actor"]?["id"]);
    }

    [Fact]
    public async Task Forged_actor_field_on_an_append_is_ignored_and_the_note_names_the_token_user()
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var b = await session.SignInAsync(AuthSession.AdjusterB);

        using var response = await session.PostJsonAsync(
            $"/api/claims/{ClaimNumber}/notes",
            a,
            new { text = "A note with a forged author.", actorId = b.Id, authorId = b.Id });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var note = (await AuthSession.ReadAsync(response))["item"]!;
        Assert.Equal(a.Id.ToString(), (string?)note["author"]?["id"]);
    }
}
