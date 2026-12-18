using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>The session of AUTH-ALLOW: a claim that has a document and a letter, found once after the reseed.</summary>
public sealed class AuthAllowSession(TestDatabase database) : AuthSession(database)
{
    /// <summary>A claim with letters (seeded, closed), so E15 to E20 have something to read.</summary>
    public const string ClaimNumber = "UK-MOT-000101";

    /// <summary>A document id on <see cref="ClaimNumber"/>.</summary>
    public Guid DocumentId { get; private set; }

    /// <summary>A letter id on <see cref="ClaimNumber"/>.</summary>
    public Guid LetterId { get; private set; }

    /// <inheritdoc />
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var a = await SignInAsync(AdjusterA);

        using var documents = await GetAsync($"/api/claims/{ClaimNumber}/documents", a);
        documents.EnsureSuccessStatusCode();
        var list = (await ReadAsync(documents)).AsArray();
        if (list.Count == 0)
        {
            using var upload = await UploadDocumentAsync(a, ClaimNumber);
            Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
            DocumentId = Guid.Parse((string)(await ReadAsync(upload))["item"]!["id"]!);
        }
        else
        {
            DocumentId = Guid.Parse((string)list[0]!["id"]!);
        }

        using var letters = await GetAsync($"/api/claims/{ClaimNumber}/letters", a);
        letters.EnsureSuccessStatusCode();
        LetterId = Guid.Parse((string)(await ReadAsync(letters)).AsArray()[0]!["id"]!);
    }
}

/// <summary>
/// AUTH-ALLOW (Task T8.02; design.md "Required authorization tests", Role x endpoint matrix, AC-04.1): both roles receive
/// 200 on every shared read, E02 to E05 and E08 to E20 (2 x 17). Read-only: one reseed per class.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AuthAllowTests(AuthAllowSession session) : IClassFixture<AuthAllowSession>
{
    public static TheoryData<string, string> UsersAndReads
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var user in new[] { AuthSession.AdjusterA, AuthSession.Manager })
            {
                foreach (var row in EndpointTable.SharedReadRows)
                {
                    data.Add(user, row.Id);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(UsersAndReads))]
    public async Task Both_roles_get_200_on_a_shared_read(string username, string id)
    {
        var user = await session.SignInAsync(username);
        var row = EndpointTable.ById(id);
        var path = EndpointTable.PathOf(row, AuthAllowSession.ClaimNumber, session.DocumentId, session.LetterId);

        using var response = await session.GetAsync(path, user);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
