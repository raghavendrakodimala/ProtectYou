using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Caseload;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Unit.Persistence;

/// <summary>
/// Task TS1.01 (design.md LLD-6 "S1 dashboard (E41)": one statement per tile group, a fixed number): builds every dashboard
/// statement against the PostgreSQL provider without a connection and turns each into SQL, so a construct EF Core cannot
/// translate fails here, without a database. The DB-backed behaviour is in <c>Dashboard.DashboardTests</c>.
/// </summary>
public sealed class DashboardTranslationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Every_dashboard_statement_translates_to_SQL()
    {
        var statements = Statements(new DashboardFilter(null, null, null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));

        var all = statements.All().ToList();

        Assert.Equal(13, all.Count);
        foreach (var (name, query) in all)
        {
            var sql = query.ToQueryString();
            Assert.False(string.IsNullOrWhiteSpace(sql), name);
        }
    }

    [Fact]
    public void The_ageing_statement_is_one_CASE_over_the_configured_buckets()
    {
        var statements = Statements(new DashboardFilter(null, null, null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));

        var sql = statements.Buckets.ToQueryString();

        Assert.Contains("CASE", sql, StringComparison.Ordinal);
        Assert.Contains("GROUP BY", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_market_filter_other_than_IN_leaves_out_the_IN_statement_and_keeps_the_others_fixed()
    {
        var statements = Statements(new DashboardFilter(new MarketCode("UK"), LineOfBusiness.Motor, Guid.NewGuid(), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));

        var all = statements.All().ToList();

        Assert.Null(statements.InSettlement);
        Assert.Equal(12, all.Count);
        Assert.All(all, s => Assert.False(string.IsNullOrWhiteSpace(s.Query.ToQueryString()), s.Name));
    }

    private static EfDashboardQueries.DashboardStatements Statements(DashboardFilter filter)
    {
        var options = new DbContextOptionsBuilder<WorkbenchDbContext>().UseNpgsql().Options;
        var context = new WorkbenchDbContext(options);
        var queries = new EfDashboardQueries(context, new EfFlagFactsQuery(context), new FixedDefaults(), TimeProvider.System);
        return queries.Build(filter, Now);
    }

    private sealed class FixedDefaults : IBusinessDefaults
    {
        public BusinessDefaultsSnapshot Current { get; } = Snapshot();

        private static BusinessDefaultsSnapshot Snapshot()
        {
            var currencies = new Dictionary<string, string>
            {
                ["UK"] = "GBP", ["IE"] = "EUR", ["FR"] = "EUR", ["AU"] = "AUD", ["US"] = "USD", ["IN"] = "INR",
            };
            return new BusinessDefaultsSnapshot(
                new CurrencyTable(currencies.Values.Distinct().ToDictionary(c => c, _ => 2)),
                currencies.ToDictionary(
                    m => new MarketCode(m.Key),
                    m => new MarketDefaults(new MarketCode(m.Key), new Currency(m.Value), BusinessCalendar.UtcRule, 48, 48)),
                new LengthRule(10, 1000),
                new LengthRule(1, 4000),
                new LengthRule(1, 4000),
                [],
                [],
                ["Pdf", "Jpeg", "Png"],
                10_485_760,
                3,
                new HashSet<string>(),
                30,
                ageingBuckets: [new AgeingBucket(0, 7), new AgeingBucket(8, 30), new AgeingBucket(31, 90), new AgeingBucket(91, null)]);
        }
    }
}
