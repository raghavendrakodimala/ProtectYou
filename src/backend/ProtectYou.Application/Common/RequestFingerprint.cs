using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProtectYou.Application.Common;

/// <summary>
/// The request fingerprint of CP-3 (HLD-6.3, ADR-0003; "T3.09 blocker ruling" item 4): a SHA-256 hash of the method,
/// the endpoint's route pattern, the route values and the canonical JSON body. A pure function of its arguments (Q-07);
/// the Api computes it from the bound request record and hands it to the pipeline in the command envelope.
/// </summary>
/// <remarks>
/// Segments, in order, each written as a 4-byte big-endian length followed by its UTF-8 bytes: the method upper-cased
/// invariantly; the route pattern text; the number of route values as invariant decimal text; each route value as a key
/// segment and a value segment, keys in ordinal order; the canonical body (an empty segment when there is no body).
/// Canonical JSON: object members sorted by ordinal name (stable for repeated names), arrays in order, strings written
/// from their decoded value, numbers from their original token text, no white space. The multipart variant
/// (<see cref="ComputeMultipart"/>, T7.03) replaces only the body segment.
/// </remarks>
public static class RequestFingerprint
{
    /// <summary>Computes the fingerprint of a JSON (or bodiless) request.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="routePattern">The endpoint's route pattern text, for example <c>/api/claims/{claimNumber}/pick-up</c>.</param>
    /// <param name="routeValues">The bound route values (claim number normalized, numbers as invariant text).</param>
    /// <param name="jsonBody">The UTF-8 JSON body; empty when the command has no body.</param>
    /// <returns>The SHA-256 hash as 64 lowercase hexadecimal characters.</returns>
    /// <exception cref="ArgumentNullException">An argument or a route key or value is null.</exception>
    /// <exception cref="JsonException">The body is not one JSON value.</exception>
    public static string Compute(
        string method,
        string routePattern,
        IReadOnlyDictionary<string, string> routeValues,
        ReadOnlySpan<byte> jsonBody)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(routePattern);
        ArgumentNullException.ThrowIfNull(routeValues);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendHead(hash, method, routePattern, routeValues);
        Append(hash, Canonicalize(jsonBody).WrittenSpan);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// Computes the fingerprint of a multipart upload (CP-3 for E38, E39, E40; SQ-09 "Multipart fingerprint"): the same
    /// head as <see cref="Compute"/> (method, route pattern, route values) and a body segment built from the form fields
    /// in canonical order (sorted by name, ordinal, stable for repeated names; UTF-8) and the SHA-256 of each file in
    /// submitted order. The body segment is the field count as invariant decimal text, each field as a name segment and
    /// a value segment, the file count as text, and each file hash as a segment, every segment length-prefixed as in
    /// <see cref="Compute"/>. A pure function of its arguments (Q-07).
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="routePattern">The endpoint's route pattern text.</param>
    /// <param name="routeValues">The bound route values (claim number normalized).</param>
    /// <param name="fields">The text form fields as received (name, value), in any order.</param>
    /// <param name="fileHashes">The SHA-256 of each file (lowercase hex), in submitted order.</param>
    /// <returns>The SHA-256 hash as 64 lowercase hexadecimal characters.</returns>
    /// <exception cref="ArgumentNullException">An argument, a route key or value, a field name or value, or a hash is null.</exception>
    public static string ComputeMultipart(
        string method,
        string routePattern,
        IReadOnlyDictionary<string, string> routeValues,
        IReadOnlyList<KeyValuePair<string, string>> fields,
        IReadOnlyList<string> fileHashes)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(routePattern);
        ArgumentNullException.ThrowIfNull(routeValues);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(fileHashes);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendHead(hash, method, routePattern, routeValues);

        using var body = new MemoryStream();
        AppendText(body, fields.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var (name, value) in fields.OrderBy(field => field.Key, StringComparer.Ordinal))
        {
            ArgumentNullException.ThrowIfNull(name, nameof(fields));
            ArgumentNullException.ThrowIfNull(value, nameof(fields));
            AppendText(body, name);
            AppendText(body, value);
        }

        AppendText(body, fileHashes.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var fileHash in fileHashes)
        {
            ArgumentNullException.ThrowIfNull(fileHash, nameof(fileHashes));
            AppendText(body, fileHash);
        }

        Append(hash, body.ToArray());
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static void AppendHead(
        IncrementalHash hash,
        string method,
        string routePattern,
        IReadOnlyDictionary<string, string> routeValues)
    {
        AppendText(hash, method.ToUpperInvariant());
        AppendText(hash, routePattern);
        AppendText(hash, routeValues.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var (key, value) in routeValues.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            ArgumentNullException.ThrowIfNull(key, nameof(routeValues));
            ArgumentNullException.ThrowIfNull(value, nameof(routeValues));
            AppendText(hash, key);
            AppendText(hash, value);
        }
    }

    private static ArrayBufferWriter<byte> Canonicalize(ReadOnlySpan<byte> jsonBody)
    {
        var buffer = new ArrayBufferWriter<byte>();
        if (jsonBody.IsEmpty)
        {
            return buffer;
        }

        var reader = new Utf8JsonReader(jsonBody);
        using var document = JsonDocument.ParseValue(ref reader);

        // One value only: anything after it (other than white space) is not a JSON body.
        if (reader.Read())
        {
            throw new JsonException("The request body holds more than one JSON value.");
        }

        using var writer = new Utf8JsonWriter(buffer);
        WriteCanonical(writer, document.RootElement);
        writer.Flush();
        return buffer;
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in element.EnumerateObject().OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    WriteCanonical(writer, member.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                throw new JsonException("The request body holds an unsupported JSON value.");
        }
    }

    private static void AppendText(IncrementalHash hash, string text) => Append(hash, Encoding.UTF8.GetBytes(text));

    private static void Append(IncrementalHash hash, ReadOnlySpan<byte> bytes)
    {
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }

    private static void AppendText(MemoryStream body, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        body.Write(length);
        body.Write(bytes);
    }
}
