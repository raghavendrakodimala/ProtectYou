using System.Text.RegularExpressions;

namespace ProtectYou.Api.IntegrationTests.Unit.Architecture;

/// <summary>
/// Lodge callers (Task T2.11a; INV-42, R3-2; LLD-2.2 "Lodge construction"): a claim is created only by the public
/// <c>Claim.Lodge</c>, and only the seeder calls it (there is no intake). Every <c>.cs</c> file under
/// <c>src/backend/</c> is scanned for the word <c>Lodge</c> (<c>\bLodge\b</c>, so calls, method groups,
/// <c>nameof</c> and <c>using static</c> are all caught, and <c>Lodged</c> or <c>LodgeFacts</c> are not). A match fails
/// the test unless it is the declaration in <c>ProtectYou.Domain/Claims/Claim.cs</c> or in a file under
/// <c>ProtectYou.Infrastructure/Seeding/</c>. Tests are outside <c>src/backend/</c>.
/// </summary>
public sealed partial class LodgeCallersTests
{
    private const string ClaimFile = "ProtectYou.Domain/Claims/Claim.cs";
    private const string SeedingFolder = "ProtectYou.Infrastructure/Seeding/";

    [Fact]
    public void Only_the_declaration_and_the_seeder_name_Lodge_in_backend_src()
    {
        var source = Path.Combine(TestSupport.RepositoryRoot(), "src", "backend");
        var files = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(source, path).Replace('\\', '/')))
            .Where(file => !IsBuildOutput(file.Relative))
            .ToList();
        Assert.Contains(files, file => file.Relative == ClaimFile);

        var declarations = 0;
        var violations = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file.Path);
            for (var index = 0; index < lines.Length; index++)
            {
                switch (Classify(file.Relative, lines[index]))
                {
                    case Use.Declaration:
                        declarations++;
                        break;
                    case Use.Forbidden:
                        violations.Add($"{file.Relative}:{index + 1}: {lines[index].Trim()}");
                        break;
                }
            }
        }

        Assert.Equal(1, declarations);
        Assert.True(
            violations.Count == 0,
            $"Only the seeder may name Claim.Lodge (INV-42):{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", violations)}");
    }

    [Theory]
    [InlineData("ProtectYou.Application/Claims/X.cs", "var r = Claim.Lodge(facts, terms, ctx);")]
    [InlineData("ProtectYou.Application/Claims/X.cs", "Func<LodgeFacts, PolicyTerms, CommandContext, Result<Claim>> f = Claim.Lodge;")]
    [InlineData("ProtectYou.Application/Claims/X.cs", "var name = nameof(Claim.Lodge);")]
    [InlineData("ProtectYou.Api/Endpoints/X.cs", "using static ProtectYou.Domain.Claims.Claim; var r = Lodge(f, t, c);")]
    [InlineData("ProtectYou.Domain/Claims/Claim.cs", "        var copy = Lodge(facts, terms, ctx);")]
    [InlineData("ProtectYou.Domain/Claims/LodgeFacts.cs", "/// <see cref=\"Claim.Lodge\"/>")]
    [InlineData("ProtectYou.Infrastructure/Persistence/X.cs", "Claim.Lodge(facts, terms, ctx)")]
    public void A_use_outside_the_declaration_and_the_seeder_is_forbidden(string file, string line) =>
        Assert.Equal(Use.Forbidden, Classify(file, line));

    [Theory]
    [InlineData("ProtectYou.Infrastructure/Seeding/DemoSeeder.cs", "var claim = Claim.Lodge(facts, terms, ctx).Value;")]
    [InlineData("ProtectYou.Infrastructure/Seeding/Stress/StressSeeder.cs", "Claim.Lodge(facts, terms, ctx)")]
    [InlineData("ProtectYou.Api/Endpoints/X.cs", "if (claim.Status == ClaimStatus.Lodged) { }")]
    [InlineData("ProtectYou.Api/Endpoints/X.cs", "LodgeFacts facts = Build();")]
    [InlineData("ProtectYou.Api/Endpoints/X.cs", "var lodgement = 1;")]
    public void Seeder_uses_and_other_words_are_allowed(string file, string line) =>
        Assert.Equal(Use.None, Classify(file, line));

    [Fact]
    public void The_declaration_in_Claim_cs_is_recognised() =>
        Assert.Equal(
            Use.Declaration,
            Classify(ClaimFile, "    public static Result<Claim> Lodge(LodgeFacts facts, PolicyTerms terms, CommandContext ctx)"));

    private enum Use
    {
        None,
        Declaration,
        Forbidden,
    }

    private static Use Classify(string relativePath, string line)
    {
        if (!LodgeWord().IsMatch(line) || relativePath.StartsWith(SeedingFolder, StringComparison.Ordinal))
        {
            return Use.None;
        }

        return relativePath == ClaimFile && Declaration().IsMatch(line) ? Use.Declaration : Use.Forbidden;
    }

    private static bool IsBuildOutput(string relativePath) =>
        relativePath.Split('/') is var segments && segments.Any(segment => segment is "bin" or "obj");

    [GeneratedRegex(@"\bLodge\b", RegexOptions.CultureInvariant)]
    private static partial Regex LodgeWord();

    [GeneratedRegex(@"^\s*public static Result<Claim> Lodge\(LodgeFacts facts, PolicyTerms terms, CommandContext ctx\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Declaration();
}
