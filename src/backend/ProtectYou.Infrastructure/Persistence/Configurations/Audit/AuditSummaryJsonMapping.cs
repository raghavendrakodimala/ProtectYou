using System.Buffers;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ProtectYou.Domain.Audit;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Audit;

/// <summary>
/// The <c>jsonb</c> mapping of <c>audit_events.summary</c> (design.md "Mapping rules" M-12; LLD-2.10 "Stored
/// <c>jsonb</c> shape", H55-1). It is the only place that knows the stored shape
/// <c>{"changes":[{"field":…,"before":…,"after":…}],"facts":{…}}</c> and the only place that touches the internal
/// constructors of <see cref="AuditChange"/> and <see cref="AuditSummary"/> (R1-4, LD-15: no Domain change for
/// persistence). Only <see cref="AuditEventConfiguration"/> uses it.
/// </summary>
/// <remarks>
/// Both constructors are bound once, here, by exact parameter types. A missing constructor makes this type's
/// initializer throw <see cref="InvalidOperationException"/>, so the first model build fails (wrapped in a
/// <see cref="TypeInitializationException"/>) before any row is read or written. A stored document of any other
/// shape throws <see cref="InvalidOperationException"/>: a corrupt row is a defect, never silently repaired.
/// </remarks>
internal static class AuditSummaryJsonMapping
{
    private const string ChangesMember = "changes";
    private const string FactsMember = "facts";
    private const string FieldMember = "field";
    private const string BeforeMember = "before";
    private const string AfterMember = "after";

    private static readonly ConstructorInfo ChangeConstructor =
        BindConstructor(typeof(AuditChange), typeof(string), typeof(string), typeof(string));

    private static readonly ConstructorInfo SummaryConstructor =
        BindConstructor(typeof(AuditSummary), typeof(IReadOnlyList<AuditChange>), typeof(IReadOnlyDictionary<string, string>));

    /// <summary>Writes a summary as its stored document and reads it back.</summary>
    public static ValueConverter<AuditSummary, string> Converter { get; } = new(
        summary => Serialize(summary),
        json => Deserialize(json));

    /// <summary>
    /// Compares and hashes by the serialized document (ordinal) and snapshots by a serialize/deserialize round trip,
    /// so the entity and its snapshot never share the Domain object's list or dictionary.
    /// </summary>
    public static ValueComparer<AuditSummary> Comparer { get; } = new(
        (left, right) => AreEqual(left, right),
        summary => HashOf(summary),
        summary => Snapshot(summary));

    /// <summary>
    /// Finds the non-public instance constructor of <paramref name="type"/> with exactly
    /// <paramref name="parameterTypes"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The type has no such constructor.</exception>
    internal static ConstructorInfo BindConstructor(Type type, params Type[] parameterTypes)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(parameterTypes);

        return type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, parameterTypes)
            ?? throw new InvalidOperationException(
                $"The audit summary mapping needs the internal constructor {type.FullName}("
                + string.Join(", ", parameterTypes.Select(static p => p.FullName))
                + "), which was not found.");
    }

    /// <summary>Writes the stored document of <paramref name="summary"/> (LLD-2.10).</summary>
    internal static string Serialize(AuditSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();

            writer.WriteStartArray(ChangesMember);
            foreach (var change in summary.Changes)
            {
                writer.WriteStartObject();
                writer.WriteString(FieldMember, change.Field);
                WriteNullableString(writer, BeforeMember, change.Before);
                WriteNullableString(writer, AfterMember, change.After);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteStartObject(FactsMember);
            foreach (var fact in summary.Facts)
            {
                writer.WriteString(fact.Key, fact.Value);
            }

            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Reads a stored document back into the Domain summary.</summary>
    /// <exception cref="InvalidOperationException">The document does not have the stored shape.</exception>
    internal static AuditSummary Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("The stored audit summary is not valid JSON.", exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Corrupt("the document is not a JSON object");
            }

            var changes = root.TryGetProperty(ChangesMember, out var changesElement)
                ? ReadChanges(changesElement)
                : [];
            var facts = root.TryGetProperty(FactsMember, out var factsElement)
                ? ReadFacts(factsElement)
                : new Dictionary<string, string>(StringComparer.Ordinal);

            return (AuditSummary)SummaryConstructor.Invoke(
                [Array.AsReadOnly(changes), new ReadOnlyDictionary<string, string>(facts)]);
        }
    }

    private static AuditChange[] ReadChanges(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw Corrupt($"'{ChangesMember}' is not an array");
        }

        var changes = new AuditChange[element.GetArrayLength()];
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw Corrupt("a change is not an object");
            }

            if (!item.TryGetProperty(FieldMember, out var field) || field.ValueKind != JsonValueKind.String)
            {
                throw Corrupt($"a change has no string '{FieldMember}'");
            }

            changes[index++] = (AuditChange)ChangeConstructor.Invoke(
                [field.GetString(), ReadNullableString(item, BeforeMember), ReadNullableString(item, AfterMember)]);
        }

        return changes;
    }

    private static Dictionary<string, string> ReadFacts(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Corrupt($"'{FactsMember}' is not an object");
        }

        var facts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var fact in element.EnumerateObject())
        {
            if (fact.Value.ValueKind != JsonValueKind.String)
            {
                throw Corrupt($"the fact '{fact.Name}' is not a string");
            }

            if (!facts.TryAdd(fact.Name, fact.Value.GetString()!))
            {
                throw Corrupt($"the fact '{fact.Name}' appears twice");
            }
        }

        return facts;
    }

    private static string? ReadNullableString(JsonElement change, string member)
    {
        if (!change.TryGetProperty(member, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => value.GetString(),
            _ => throw Corrupt($"a change's '{member}' is neither a string nor null"),
        };
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string member, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(member);
        }
        else
        {
            writer.WriteString(member, value);
        }
    }

    private static InvalidOperationException Corrupt(string detail) =>
        new($"The stored audit summary does not have the designed shape: {detail}.");

    private static bool AreEqual(AuditSummary? left, AuditSummary? right) =>
        left is null || right is null
            ? ReferenceEquals(left, right)
            : string.Equals(Serialize(left), Serialize(right), StringComparison.Ordinal);

    private static int HashOf(AuditSummary summary) => StringComparer.Ordinal.GetHashCode(Serialize(summary));

    private static AuditSummary Snapshot(AuditSummary summary) => Deserialize(Serialize(summary));
}
