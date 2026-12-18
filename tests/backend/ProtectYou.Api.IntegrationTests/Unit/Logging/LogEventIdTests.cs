using System.Reflection;
using Microsoft.Extensions.Logging;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Unit.Logging;

/// <summary>
/// LOG-1 (Task T3.03; HLD-6.16 item 3; LLD-H54 H54-5 "Log classes", H54-7, R8-9): every <c>[LoggerMessage]</c> method of
/// each <c>src</c> assembly has an event id inside its class's range, per assembly, and ids are unique across all
/// assemblies. Pure reflection, no host and no database. It covers whatever log classes exist when it runs, so a later
/// task's new class or event is checked on its merge; a log class with no range here fails the test.
/// </summary>
public sealed class LogEventIdTests
{
    private const BindingFlags AllDeclared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    /// <summary>The ranges of H54-5, per assembly and log class.</summary>
    private static readonly Dictionary<string, Dictionary<string, (int Min, int Max)>> Ranges = new(StringComparer.Ordinal)
    {
        ["ProtectYou.Api"] = new(StringComparer.Ordinal)
        {
            ["LoopbackBindingCheck"] = (1, 999),
            ["HostLog"] = (1, 999),
            ["PipelineLog"] = (1000, 1999),
            ["CommandLog"] = (2000, 2999),
            // T3.05 blocker ruling 1: the sign-in outcome is logged by the Api from the SignIn result.
            ["IdentityLog"] = (7000, 7999),
        },
        ["ProtectYou.Infrastructure"] = new(StringComparer.Ordinal)
        {
            ["DocumentLog"] = (4000, 4999),
            ["LetterLog"] = (5000, 5999),
            ["ConfigurationLog"] = (8000, 8999),
            ["PersistenceLog"] = (9000, 9999),
        },
        ["ProtectYou.Application"] = new(StringComparer.Ordinal),
        ["ProtectYou.Domain"] = new(StringComparer.Ordinal),
    };

    private static readonly Assembly[] SourceAssemblies =
    [
        typeof(Program).Assembly,
        typeof(WorkbenchDbContext).Assembly,
        typeof(IBusinessDefaults).Assembly,
        typeof(ClaimStatus).Assembly,
    ];

    [Fact]
    public void Every_LoggerMessage_id_lies_in_its_class_range_per_assembly()
    {
        var violations = new List<string>();
        foreach (var (assembly, type, method, id) in LogMethods())
        {
            var assemblyName = assembly.GetName().Name!;
            if (!Ranges[assemblyName].TryGetValue(type.Name, out var range))
            {
                violations.Add($"{assemblyName}: {type.FullName}.{method.Name} ({id}) is in a class with no event-id range");
            }
            else if (id < range.Min || id > range.Max)
            {
                violations.Add($"{assemblyName}: {type.FullName}.{method.Name} ({id}) is outside {range.Min}-{range.Max}");
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void LoggerMessage_ids_are_unique_across_all_assemblies()
    {
        var duplicates = LogMethods()
            .GroupBy(m => m.Id)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(m => $"{m.Type.FullName}.{m.Method.Name}"))}")
            .ToList();

        Assert.True(duplicates.Count == 0, string.Join(Environment.NewLine, duplicates));
    }

    [Fact]
    public void The_scan_sees_the_known_events_and_none_in_Domain_or_Application()
    {
        var methods = LogMethods().ToList();

        Assert.Contains(methods, m => m.Type.Name == "PipelineLog" && m.Method.Name == "RequestCompleted" && m.Id == 1000);
        Assert.Contains(methods, m => m.Type.Name == "LoopbackBindingCheck" && m.Id == 1);
        Assert.Contains(methods, m => m.Type.Name == "IdentityLog" && m.Assembly == typeof(Program).Assembly && m.Id == 7000);
        Assert.Contains(methods, m => m.Type.Name == "IdentityLog" && m.Assembly == typeof(Program).Assembly && m.Id == 7001);
        Assert.DoesNotContain(methods, m => m.Assembly == typeof(ClaimStatus).Assembly || m.Assembly == typeof(IBusinessDefaults).Assembly);
    }

    private static IEnumerable<(Assembly Assembly, Type Type, MethodInfo Method, int Id)> LogMethods() =>
        from assembly in SourceAssemblies
        from type in assembly.GetTypes()
        from method in type.GetMethods(AllDeclared)
        let attribute = method.GetCustomAttribute<LoggerMessageAttribute>()
        where attribute is not null
        select (assembly, type, method, attribute.EventId);
}
