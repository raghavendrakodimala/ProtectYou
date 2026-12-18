using System.Text.Json.Nodes;

namespace ProtectYou.Api.IntegrationTests;

/// <summary>Helpers the integration tests share.</summary>
internal static class TestSupport
{
    /// <summary>A fresh idempotency key.</summary>
    /// <returns>A new key.</returns>
    internal static string NewKey() => Guid.NewGuid().ToString("N");

    /// <summary>The response body as a JSON object.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The parsed body.</returns>
    internal static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();

    /// <summary>The repository root: the first folder above the test output that holds a <c>.git</c> entry.</summary>
    /// <returns>The folder.</returns>
    /// <exception cref="InvalidOperationException">No such folder.</exception>
    internal static string RepositoryRoot()
    {
        for (var folder = AppContext.BaseDirectory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            var git = Path.Combine(folder, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                return folder;
            }
        }

        throw new InvalidOperationException("The repository root was not found above the test output folder.");
    }
}
