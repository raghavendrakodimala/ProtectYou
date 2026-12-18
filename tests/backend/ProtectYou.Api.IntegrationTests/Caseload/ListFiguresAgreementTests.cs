using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Task T8.05: list figures equal the Domain's figures for every seeded claim (HLD-5.5 "List figures are SQL aggregates;
/// an integration test asserts that list figures equal the domain's figures for every seeded claim"). Each claim is
/// loaded through <see cref="IClaimStore"/> and its <see cref="ClaimFinancials"/> compared with the figures E08
/// (open rows), E10 (closed rows), E06 and E07 (caseload outstanding) and E09 (per-currency exposure) return, and with
/// the claim summary of E11. Money is compared as the wire string with the currency's minor units. Needs the list
/// endpoints (T5.03 to T5.05) and E11 (T5.02).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ListFiguresAgreementTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Open_and_closed_list_figures_equal_the_domain_figures_for_every_seeded_claim()
    {
        var api = await SignInAsync("manager");
        var domain = await DomainFiguresAsync();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in await AllRowsAsync(api, "/api/caseload/open"))
        {
            var number = row.GetProperty("claimNumber").GetString()!;
            var figures = domain[number];
            Assert.False(figures.Closed, $"{number} is closed but is in the open list.");
            Assert.Equal(figures.IndemnityOutstanding, Amount(row.GetProperty("indemnityOutstanding")));
            Assert.Equal(figures.ExpenseOutstanding, Amount(row.GetProperty("expenseOutstanding")));
            seen.Add(number);
        }

        foreach (var row in await AllRowsAsync(api, "/api/caseload/closed"))
        {
            var number = row.GetProperty("claimNumber").GetString()!;
            var figures = domain[number];
            Assert.True(figures.Closed, $"{number} is open but is in the closed list.");
            Assert.Equal(figures.IndemnityPaid, Amount(row.GetProperty("indemnityPaid")));
            Assert.Equal(figures.ExpensePaid, Amount(row.GetProperty("expensePaid")));
            seen.Add(number);
        }

        // Every seeded claim is in exactly one of the two lists.
        Assert.Equal(domain.Keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Caseload_outstanding_equals_the_domain_total_outstanding_for_each_adjusters_claims_and_the_unassigned_claims()
    {
        var domain = await DomainFiguresAsync();

        foreach (var user in new[] { "adjuster.a", "adjuster.b" })
        {
            var api = await SignInAsync(user);
            var rows = await AllRowsAsync(api, "/api/caseload/mine");
            Assert.NotEmpty(rows);
            foreach (var row in rows)
            {
                var number = row.GetProperty("claimNumber").GetString()!;
                Assert.Equal(domain[number].TotalOutstanding, Amount(row.GetProperty("outstanding")));
            }
        }

        var unassigned = await AllRowsAsync(await SignInAsync("adjuster.a"), "/api/caseload/unassigned");
        Assert.NotEmpty(unassigned);
        foreach (var row in unassigned)
        {
            var number = row.GetProperty("claimNumber").GetString()!;
            Assert.Equal(domain[number].TotalOutstanding, Amount(row.GetProperty("outstanding")));
        }
    }

    [Fact]
    public async Task The_open_summary_exposure_per_currency_equals_the_sum_of_the_domain_figures_of_the_open_claims()
    {
        var api = await SignInAsync("manager");
        var domain = await DomainFiguresAsync();

        var response = await api.GetAsync("/api/caseload/open/summary", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.Status);

        var open = domain.Values.Where(f => !f.Closed).ToList();
        var byCurrency = open.GroupBy(f => f.Currency).ToDictionary(g => g.Key, g => g.ToList());
        var exposure = response.Body.GetProperty("exposure").EnumerateArray().ToList();
        Assert.Equal(byCurrency.Keys.Order(StringComparer.Ordinal), exposure.Select(e => e.GetProperty("currency").GetString()!).Order(StringComparer.Ordinal));

        foreach (var entry in exposure)
        {
            var currency = entry.GetProperty("currency").GetString()!;
            var claims = byCurrency[currency];
            Assert.Equal(Sum(claims, f => f.IndemnityOutstandingValue, currency), Amount(entry.GetProperty("indemnityOutstanding")));
            Assert.Equal(Sum(claims, f => f.ExpenseOutstandingValue, currency), Amount(entry.GetProperty("expenseOutstanding")));
            Assert.Equal(Sum(claims, f => f.IndemnityOutstandingValue + f.ExpenseOutstandingValue, currency), Amount(entry.GetProperty("totalOutstanding")));
            Assert.Equal(Sum(claims, f => f.IndemnityIncurredValue, currency), Amount(entry.GetProperty("indemnityIncurred")));
            Assert.Equal(Sum(claims, f => f.ExpenseIncurredValue, currency), Amount(entry.GetProperty("expenseIncurred")));
        }

        Assert.Equal(open.Count, response.Body.GetProperty("openCount").GetInt32());
    }

    [Fact]
    public async Task The_claim_summary_financials_equal_the_domain_figures_for_every_seeded_claim()
    {
        var api = await SignInAsync("manager");
        var domain = await DomainFiguresAsync();

        foreach (var (number, figures) in domain)
        {
            var response = await api.GetAsync($"/api/claims/{number}", Cancellation);
            Assert.Equal(HttpStatusCode.OK, response.Status);
            var financials = response.Body.GetProperty("financials");
            Assert.Equal(figures.IndemnityOutstanding, Amount(financials.GetProperty("indemnity").GetProperty("outstanding")));
            Assert.Equal(figures.ExpenseOutstanding, Amount(financials.GetProperty("expense").GetProperty("outstanding")));
            Assert.Equal(figures.IndemnityPaid, Amount(financials.GetProperty("indemnity").GetProperty("paid")));
            Assert.Equal(figures.ExpensePaid, Amount(financials.GetProperty("expense").GetProperty("paid")));
            Assert.Equal(figures.TotalOutstanding, Amount(financials.GetProperty("total").GetProperty("outstanding")));
        }
    }

    private static string Amount(JsonElement money) => money.GetProperty("amount").GetString()!;

    private static string Sum(IEnumerable<Figures> claims, Func<Figures, decimal> selector, string currency) =>
        Format(claims.Sum(selector), currency);

    private static string Format(decimal amount, string currency) =>
        amount.ToString("F" + MinorUnits(currency).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    // The seeded markets use two-decimal currencies only (GBP, EUR, AUD, USD, INR).
    private static int MinorUnits(string currency) => currency.Length == 3 ? 2 : throw new ArgumentException("Not a currency code.", nameof(currency));

    private async Task<WorkbenchApiSession> SignInAsync(string user)
    {
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        return await WorkbenchApiSession.SignInAsync(factory.CreateClient(), user, password, Cancellation);
    }

    private static async Task<List<JsonElement>> AllRowsAsync(WorkbenchApiSession api, string path)
    {
        var rows = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var response = await api.GetAsync($"{path}?page={page.ToString(CultureInfo.InvariantCulture)}&pageSize=50", Cancellation);
            Assert.Equal(HttpStatusCode.OK, response.Status);
            rows.AddRange(response.Body.GetProperty("items").EnumerateArray());
            if (rows.Count >= response.Body.GetProperty("totalCount").GetInt32() || response.Body.GetProperty("items").GetArrayLength() == 0)
            {
                return rows;
            }
        }
    }

    /// <summary>The Domain's figures of every seeded claim, loaded through the claim store.</summary>
    private async Task<Dictionary<string, Figures>> DomainFiguresAsync()
    {
        await using var connection = await database.OpenConnectionAsync();
        var numbers = new List<string>();
        await using (var command = new NpgsqlCommand("select claim_number from claims.claims order by 1", connection))
        await using (var reader = await command.ExecuteReaderAsync(Cancellation))
        {
            while (await reader.ReadAsync(Cancellation))
            {
                numbers.Add(reader.GetString(0));
            }
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IClaimStore>();
        var result = new Dictionary<string, Figures>(StringComparer.Ordinal);
        foreach (var number in numbers)
        {
            var loaded = await store.LoadAsync(ClaimNumber.Normalize(number), Cancellation);
            Assert.NotNull(loaded);
            var financials = loaded.Claim.Financials(loaded.Terms);
            var currency = loaded.Claim.Currency.Code;
            result[number] = new Figures(
                loaded.Claim.Status == ClaimStatus.Closed,
                currency,
                financials.Indemnity.Outstanding.Amount,
                financials.Expense.Outstanding.Amount,
                financials.Indemnity.Incurred.Amount,
                financials.Expense.Incurred.Amount,
                Format(financials.Indemnity.Outstanding.Amount, currency),
                Format(financials.Expense.Outstanding.Amount, currency),
                Format(financials.Total.Outstanding.Amount, currency),
                Format(financials.Indemnity.Paid.Amount, currency),
                Format(financials.Expense.Paid.Amount, currency));
        }

        return result;
    }

    private sealed record Figures(
        bool Closed,
        string Currency,
        decimal IndemnityOutstandingValue,
        decimal ExpenseOutstandingValue,
        decimal IndemnityIncurredValue,
        decimal ExpenseIncurredValue,
        string IndemnityOutstanding,
        string ExpenseOutstanding,
        string TotalOutstanding,
        string IndemnityPaid,
        string ExpensePaid);
}
