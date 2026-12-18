using ProtectYou.Application.Caseload;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>Task T5.06: the E12 cursor (<see cref="HistoryCursor"/>; LLD-6 History, SAR-4-02, R8-8). BCL only, no database.</summary>
public sealed class HistoryCursorTests
{
    private static readonly DateTimeOffset Instant = new(2026, 12, 17, 9, 30, 15, TimeSpan.Zero);

    [Theory]
    [InlineData(HistoryOrder.Newest)]
    [InlineData(HistoryOrder.Oldest)]
    public void A_formatted_cursor_parses_back_for_its_own_order(HistoryOrder order)
    {
        var cursor = new HistoryCursor(order, Instant.AddTicks(1234567), 42);

        Assert.True(HistoryCursor.TryParse(cursor.Format(), order, out var parsed));
        Assert.Equal(cursor, parsed);
    }

    [Fact]
    public void A_cursor_issued_for_the_other_order_is_refused()
    {
        var newest = new HistoryCursor(HistoryOrder.Newest, Instant, 7).Format();

        Assert.False(HistoryCursor.TryParse(newest, HistoryOrder.Oldest, out var parsed));
        Assert.Equal(default, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64url!")]
    [InlineData("bmV3ZXN0")]
    [InlineData("bmV3ZXN0fG5vdC1hLWRhdGV8MQ")]
    [InlineData("bmV3ZXN0fDIwMjYtMTItMTdUMDk6MzA6MTUuMDAwMDAwMFp8LTE")]
    [InlineData("bmV3ZXN0fDIwMjYtMTItMTdUMDk6MzA6MTUuMDAwMDAwMFp8MXx4")]
    [InlineData("/w")]
    public void Bad_text_is_refused_without_throwing(string? text)
    {
        Assert.False(HistoryCursor.TryParse(text, HistoryOrder.Newest, out _));
    }

    [Fact]
    public void An_unknown_order_name_is_refused()
    {
        var raw = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("0|2026-12-17T09:30:15.0000000Z|1"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Assert.False(HistoryCursor.TryParse(raw, HistoryOrder.Newest, out _));
    }
}
