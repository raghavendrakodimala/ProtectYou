namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Clean-up of the temporary folders that the integration tests create (Task T3.01g; design.md T3.01f "As built,
/// accepted", "Test-folder clean-up race, ruled", code audit T3.02 item 10).
/// </summary>
internal static class TestFolders
{
    private const int MaxAttempts = 10;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Deletes <paramref name="folder"/> recursively, tolerating a deletion that overlaps another one.
    /// </summary>
    /// <remarks>
    /// Up to 10 attempts, 100 ms apart. Each attempt returns at once if the folder does not exist, else deletes it.
    /// <see cref="DirectoryNotFoundException"/> counts as done, because the folder being gone is the goal;
    /// <see cref="IOException"/> and <see cref="UnauthorizedAccessException"/> wait and retry. If the folder is still
    /// there after the last attempt it is left under the temporary folder and nothing is thrown: it is never the
    /// profile documents root that code audit T3.01 (5) protects.
    /// </remarks>
    /// <param name="folder">The folder to delete.</param>
    internal static void DeleteTolerantly(string folder)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt < MaxAttempts)
                {
                    Thread.Sleep(RetryDelay);
                }
            }
        }
    }
}
