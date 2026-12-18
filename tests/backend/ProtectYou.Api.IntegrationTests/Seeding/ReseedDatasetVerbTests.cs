using ProtectYou.Api.Common.Text;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T8.10 (TA-H16): <c>reseed --dataset &lt;value&gt;</c> with a value other than <c>d2</c> exits 1 with
/// <c>Verb.UnknownDataset</c> on standard error before anything is touched. Runs as a child process with the dummy
/// connection (no database is reached).
/// </summary>
public sealed class ReseedDatasetVerbTests
{
    [Fact]
    public async Task An_unknown_dataset_is_refused_with_exit_code_1_and_the_allowed_value()
    {
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { Arguments = ["reseed", "--dataset", "d9"] });

        Assert.Equal(Program.UnknownVerbExitCode, result.ExitCode);
        Assert.Equal(
            StartupText.Format(StartupMessageKeys.VerbUnknownDataset, ("dataset", "d9"), ("allowedDatasets", "d2")),
            result.StandardError.Trim());
    }
}
