using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace ProtectYou.Application.Caseload;

/// <summary>
/// The order of the claim history (E12 <c>order</c>). The Api maps <c>newest</c> to <see cref="Newest"/> and
/// <c>oldest</c> to <see cref="Oldest"/>; any other value is a 400 <c>VALIDATION_FAILED</c> (<c>order</c>, <c>Invalid</c>;
/// SAR-4-02); no value means <see cref="Newest"/>.
/// </summary>
public enum HistoryOrder
{
    /// <summary><c>occurred_at</c> descending, then <c>sequence</c> descending (LD-16).</summary>
    Newest,

    /// <summary><c>occurred_at</c> ascending, then <c>sequence</c> ascending.</summary>
    Oldest,
}

/// <summary>
/// The keyset position of an E12 page: the last row returned, in the chosen order (LLD-6 History, SAR-4-02, R8-8). The
/// wire form is the base64url of <c>{order}|{occurredAt}|{sequence}</c> and encodes the order, so a cursor issued for the
/// other order is refused. BCL only.
/// </summary>
/// <param name="Order">The order the cursor continues in.</param>
/// <param name="OccurredAt">The <c>occurred_at</c> of the last row (UTC).</param>
/// <param name="Sequence">The <c>sequence</c> of the last row.</param>
public readonly record struct HistoryCursor(HistoryOrder Order, DateTimeOffset OccurredAt, long Sequence)
{
    private const char Separator = '|';
    private const string InstantFormat = "O";
    private const string NewestName = "newest";
    private const string OldestName = "oldest";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Reads a cursor. False for bad base64url, a wrong part count, an unparsable instant or sequence, or an order that
    /// differs from <paramref name="order"/>. Never throws.
    /// </summary>
    /// <param name="text">The wire text.</param>
    /// <param name="order">The order of the request.</param>
    /// <param name="cursor">The cursor, or <see langword="default"/> when this returns false.</param>
    /// <returns>True when <paramref name="text"/> is a cursor issued for <paramref name="order"/>.</returns>
    public static bool TryParse(string? text, HistoryOrder order, out HistoryCursor cursor)
    {
        cursor = default;
        if (string.IsNullOrEmpty(text) || !Base64Url.IsValid(text))
        {
            return false;
        }

        string decoded;
        try
        {
            decoded = StrictUtf8.GetString(Base64Url.DecodeFromChars(text));
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            return false;
        }

        var parts = decoded.Split(Separator);
        if (parts.Length != 3 || !TryParseOrder(parts[0], out var parsedOrder) || parsedOrder != order)
        {
            return false;
        }

        if (!DateTimeOffset.TryParseExact(parts[1], InstantFormat, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var occurredAt)
            || occurredAt.Offset != TimeSpan.Zero
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
        {
            return false;
        }

        cursor = new HistoryCursor(parsedOrder, occurredAt, sequence);
        return true;
    }

    /// <summary>The wire text: base64url of <c>{order}|{occurredAt}|{sequence}</c>.</summary>
    /// <returns>The cursor text.</returns>
    public string Format()
    {
        var name = Order == HistoryOrder.Newest ? NewestName : OldestName;
        var raw = string.Create(
            CultureInfo.InvariantCulture,
            $"{name}{Separator}{OccurredAt.ToUniversalTime().ToString(InstantFormat, CultureInfo.InvariantCulture)}{Separator}{Sequence}");
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(raw));
    }

    private static bool TryParseOrder(string name, out HistoryOrder order)
    {
        switch (name)
        {
            case NewestName:
                order = HistoryOrder.Newest;
                return true;
            case OldestName:
                order = HistoryOrder.Oldest;
                return true;
            default:
                order = default;
                return false;
        }
    }
}
