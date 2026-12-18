using ProtectYou.Application.Caseload;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

// Shared list wire records (API contracts "DTOs", "Common"): the page and its per-currency totals. MoneyDto is in
// MoneyDtoMapping.cs and UserRefDto in Claims/Dtos.cs (T5.02).

/// <summary>One page of a list on the wire.</summary>
/// <typeparam name="T">The wire row type.</typeparam>
/// <param name="Items">The rows.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size.</param>
/// <param name="TotalCount">The size of the whole filtered set.</param>
/// <param name="AsOf">The instant the query ran.</param>
/// <param name="Totals">Per-currency totals over the whole filtered set; null for a list without totals.</param>
public sealed record PageDto<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    DateTimeOffset AsOf,
    IReadOnlyList<CurrencyTotalDto>? Totals)
{
    /// <summary>Maps a read page, mapping each row with <paramref name="mapRow"/>.</summary>
    /// <typeparam name="TRow">The read row type.</typeparam>
    /// <param name="page">The read page.</param>
    /// <param name="mapRow">The row's own <c>From(...)</c>.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire page.</returns>
    public static PageDto<T> From<TRow>(Page<TRow> page, Func<TRow, T> mapRow, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(mapRow);

        return new PageDto<T>(
            [.. page.Items.Select(mapRow)],
            page.PageNumber,
            page.PageSize,
            page.TotalCount,
            page.AsOf,
            page.Totals is null ? null : [.. page.Totals.Select(t => CurrencyTotalDto.From(t, currencies))]);
    }
}

/// <summary>One currency's outstanding total on the wire.</summary>
/// <param name="Currency">The currency code.</param>
/// <param name="Outstanding">Indemnity plus Expense outstanding.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding, where the list gives the split.</param>
/// <param name="ExpenseOutstanding">Expense outstanding, where the list gives the split.</param>
public sealed record CurrencyTotalDto(
    string Currency,
    MoneyDto Outstanding,
    MoneyDto? IndemnityOutstanding,
    MoneyDto? ExpenseOutstanding)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="total">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static CurrencyTotalDto From(CurrencyTotal total, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(total);

        return new CurrencyTotalDto(
            total.Currency.Code,
            MoneyDto.From(total.Outstanding, currencies),
            total.IndemnityOutstanding is null ? null : MoneyDto.From(total.IndemnityOutstanding, currencies),
            total.ExpenseOutstanding is null ? null : MoneyDto.From(total.ExpenseOutstanding, currencies));
    }
}
