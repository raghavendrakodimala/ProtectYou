using System.CodeDom.Compiler;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ProtectYou.Domain.Tests.Architecture;

/// <summary>
/// Layer reference rules (HLD-5.3, HLD-8.3 "Architecture", HLD-9 constraints 1 and 11, ADR-0001):
/// Domain and Application reference nothing outside the BCL; Application references Domain only;
/// the Domain never reads the system clock. Reflection only, no package.
/// T-ARCH (T2.02; LLD-2.11, LD-23, H52): Domain and Application hold no resources and name no resource or
/// localization type, so no user-displayed text can live there.
/// </summary>
public sealed class LayerReferenceTests
{
    /// <summary>Framework families that are never allowed in Domain or Application, even where the .NET 11 shared framework ships them.</summary>
    private static readonly string[] ForbiddenPrefixes =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Npgsql",
        "Microsoft.Extensions.",
    ];

    [Fact]
    public void Domain_references_only_the_BCL()
    {
        var violations = DisallowedReferences(LayerAssemblies.Domain, allowedProjectAssemblies: []);

        Assert.True(violations.Count == 0, Report("ProtectYou.Domain references assemblies outside the BCL", violations));
    }

    [Fact]
    public void Application_references_only_the_BCL_and_Domain()
    {
        var violations = DisallowedReferences(LayerAssemblies.Application, allowedProjectAssemblies: [LayerAssemblies.DomainName]);

        Assert.True(violations.Count == 0, Report("ProtectYou.Application references assemblies outside the BCL and ProtectYou.Domain", violations));
    }

    [Fact]
    public void Domain_never_reads_the_system_clock()
    {
        var violations = new List<string>();

        foreach (var method in LayerAssemblies.DeclaredMethodBodies(LayerAssemblies.Domain))
        {
            foreach (var member in IlReader.ReferencedMembers(method))
            {
                if (member is MethodInfo called && IsClockRead(called))
                {
                    violations.Add($"{method.DeclaringType?.FullName}.{method.Name} calls {called.DeclaringType!.Name}.{called.Name["get_".Length..]}");
                }
            }
        }

        Assert.True(violations.Count == 0, Report("ProtectYou.Domain reads the system clock (use the 'now' passed in by Application)", violations));
    }

    [Theory]
    [InlineData(LayerAssemblies.DomainName)]
    [InlineData(LayerAssemblies.ApplicationName)]
    public void Layer_has_no_manifest_resources(string assemblyName)
    {
        var resources = LayerAssemblies.ByName(assemblyName).GetManifestResourceNames();

        Assert.True(resources.Length == 0, Report($"{assemblyName} embeds resources (text belongs in Api or Infrastructure, LLD-2.11)", resources));
    }

    [Theory]
    [InlineData(LayerAssemblies.DomainName)]
    [InlineData(LayerAssemblies.ApplicationName)]
    public void Layer_names_no_resource_or_localization_type(string assemblyName)
    {
        var violations = MetadataTypeNames(LayerAssemblies.ByName(assemblyName))
            .Where(IsResourceOrLocalizationType)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(violations.Count == 0, Report($"{assemblyName} names resource or localization types (LLD-2.11, T-ARCH)", violations));
    }

    /// <summary>
    /// H54-6 "No shared mutable state" (T0.04a, HLD-6.16 item 4): no non-<c>readonly</c> static field in Domain or
    /// Application. Constants are not fields with state; compiler-generated types and fields are excluded, except the
    /// backing field of a static auto-property, which stands for the property itself.
    /// </summary>
    [Theory]
    [InlineData(LayerAssemblies.DomainName)]
    [InlineData(LayerAssemblies.ApplicationName)]
    public void Layer_has_no_non_readonly_static_field(string assemblyName)
    {
        var violations = StaticStateFields(LayerAssemblies.ByName(assemblyName))
            .Where(field => !field.IsInitOnly)
            .Select(Describe)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(violations.Count == 0, Report($"{assemblyName} declares non-readonly static fields (H54-6: no shared mutable state)", violations));
    }

    /// <summary>
    /// H54-6 (T0.04a): no <c>static readonly</c> field whose declared type is a mutable collection (<c>List&lt;&gt;</c>,
    /// <c>Dictionary&lt;,&gt;</c>, <c>HashSet&lt;&gt;</c> or an array) in Domain or Application; frozen and
    /// <c>IReadOnly…</c> types pass. Compiler-generated members are excluded.
    /// </summary>
    [Theory]
    [InlineData(LayerAssemblies.DomainName)]
    [InlineData(LayerAssemblies.ApplicationName)]
    public void Layer_has_no_static_readonly_mutable_collection_field(string assemblyName)
    {
        var violations = StaticStateFields(LayerAssemblies.ByName(assemblyName))
            .Where(field => field.IsInitOnly && IsMutableCollection(field.FieldType))
            .Select(Describe)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(violations.Count == 0, Report($"{assemblyName} declares static readonly mutable collections (H54-6: use a frozen or read-only type)", violations));
    }

    /// <summary>
    /// H54-2 <c>TimeProvider</c> row (T0.04a): the Domain never references <c>System.TimeProvider</c> (field, property,
    /// parameter, return value, local or call); Application reads the clock and passes 'now' in.
    /// </summary>
    [Fact]
    public void Domain_never_references_TimeProvider()
    {
        var violations = new List<string>();

        foreach (var type in LayerAssemblies.Domain.GetTypes())
        {
            foreach (var field in type.GetFields(LayerAssemblies.Declared).Where(field => MentionsTimeProvider(field.FieldType)))
            {
                violations.Add($"field {type.FullName}.{field.Name}");
            }

            foreach (var property in type.GetProperties(LayerAssemblies.Declared).Where(property => MentionsTimeProvider(property.PropertyType)))
            {
                violations.Add($"property {type.FullName}.{property.Name}");
            }

            foreach (var method in LayerAssemblies.DeclaredMethodBodies(type))
            {
                var where = $"{type.FullName}.{method.Name}";

                if (method is MethodInfo { ReturnType: var returnType } && MentionsTimeProvider(returnType))
                {
                    violations.Add($"return value of {where}");
                }

                violations.AddRange(method.GetParameters()
                    .Where(parameter => MentionsTimeProvider(parameter.ParameterType))
                    .Select(parameter => $"parameter {parameter.Name} of {where}"));

                violations.AddRange((method.GetMethodBody()?.LocalVariables ?? [])
                    .Where(local => MentionsTimeProvider(local.LocalType))
                    .Select(local => $"local #{local.LocalIndex} in {where}"));

                violations.AddRange(IlReader.ReferencedMembers(method)
                    .Where(member => MentionsTimeProvider(member as Type ?? member.DeclaringType))
                    .Select(member => member is Type referenced
                        ? $"{where} uses type {referenced.Name}"
                        : $"{where} uses {member.DeclaringType!.Name}.{member.Name}"));
            }
        }

        // Catch-all over the metadata (attribute arguments, signatures reflection does not surface).
        if (MetadataTypeNames(LayerAssemblies.Domain).Contains(typeof(TimeProvider).FullName, StringComparer.Ordinal))
        {
            violations.Add($"metadata type reference {typeof(TimeProvider).FullName}");
        }

        Assert.True(violations.Count == 0, Report("ProtectYou.Domain references TimeProvider (H54-2: use the 'now' passed in by Application)", violations.Distinct(StringComparer.Ordinal).ToList()));
    }

    private static readonly Type[] MutableCollectionDefinitions = [typeof(List<>), typeof(Dictionary<,>), typeof(HashSet<>)];

    private static bool IsMutableCollection(Type type) =>
        type.IsArray || (type.IsGenericType && MutableCollectionDefinitions.Contains(type.GetGenericTypeDefinition()));

    /// <summary>
    /// Static fields that can hold state: declared static, not constants, outside compiler-generated (or
    /// source-generated) types, and not compiler-generated themselves unless they back a static auto-property.
    /// </summary>
    private static IEnumerable<FieldInfo> StaticStateFields(Assembly assembly) =>
        assembly.GetTypes()
            .Where(type => !IsGeneratedType(type))
            .SelectMany(type => type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(field => !field.IsLiteral)
            .Where(field => !field.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) || IsAutoPropertyBackingField(field));

    private static bool IsGeneratedType(Type type)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (current.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
                || current.IsDefined(typeof(GeneratedCodeAttribute), inherit: false))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAutoPropertyBackingField(FieldInfo field) =>
        field.Name.StartsWith('<') && field.Name.EndsWith(">k__BackingField", StringComparison.Ordinal);

    private static string Describe(FieldInfo field) => $"{field.DeclaringType?.FullName}.{field.Name} ({field.FieldType.Name})";

    private static bool MentionsTimeProvider(Type? type)
    {
        if (type is null)
        {
            return false;
        }

        if (type.HasElementType)
        {
            return MentionsTimeProvider(type.GetElementType());
        }

        return typeof(TimeProvider).IsAssignableFrom(type)
            || (type.IsGenericType && !type.IsGenericTypeDefinition && type.GetGenericArguments().Any(MentionsTimeProvider));
    }

    private static readonly string[] TextNamespaces = ["System.Resources", "Microsoft.Extensions.Localization"];

    private static bool IsResourceOrLocalizationType(string fullName) =>
        TextNamespaces.Any(ns => fullName.StartsWith(ns + ".", StringComparison.Ordinal));

    /// <summary>
    /// Full names of every type the assembly's metadata references or defines (type references, nested ones resolved
    /// to their outermost namespace, type definitions and exported types), read with <c>System.Reflection.Metadata</c>.
    /// </summary>
    private static IEnumerable<string> MetadataTypeNames(Assembly assembly)
    {
        using var stream = File.OpenRead(assembly.Location);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        var names = new List<string>();

        foreach (var handle in reader.TypeReferences)
        {
            names.Add(FullName(reader, handle));
        }

        foreach (var handle in reader.TypeDefinitions)
        {
            var definition = reader.GetTypeDefinition(handle);
            names.Add($"{reader.GetString(definition.Namespace)}.{reader.GetString(definition.Name)}");
        }

        foreach (var handle in reader.ExportedTypes)
        {
            var exported = reader.GetExportedType(handle);
            names.Add($"{reader.GetString(exported.Namespace)}.{reader.GetString(exported.Name)}");
        }

        return names;
    }

    private static string FullName(MetadataReader reader, TypeReferenceHandle handle)
    {
        var reference = reader.GetTypeReference(handle);
        var name = reader.GetString(reference.Name);
        return reference.ResolutionScope.Kind == HandleKind.TypeReference
            ? $"{FullName(reader, (TypeReferenceHandle)reference.ResolutionScope)}+{name}"
            : $"{reader.GetString(reference.Namespace)}.{name}";
    }

    private static bool IsClockRead(MethodInfo method) =>
        (method.DeclaringType == typeof(DateTime) || method.DeclaringType == typeof(DateTimeOffset))
        && method.Name is "get_Now" or "get_UtcNow";

    private static List<string> DisallowedReferences(Assembly assembly, string[] allowedProjectAssemblies)
    {
        var bcl = BclAssemblyNames();

        return assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !allowedProjectAssemblies.Contains(name, StringComparer.Ordinal))
            .Where(name => !bcl.Contains(name) || ForbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The BCL is the Microsoft.NETCore.App shared framework the tests run on.</summary>
    private static HashSet<string> BclAssemblyNames() =>
        Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

    private static string Report(string title, IReadOnlyCollection<string> violations) =>
        $"{title}:{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", violations)}";
}

/// <summary>Loads the layer assemblies by name; they have no marker types (T0.04).</summary>
internal static class LayerAssemblies
{
    public const string DomainName = "ProtectYou.Domain";
    public const string ApplicationName = "ProtectYou.Application";

    private static readonly string[] LayerNames = [DomainName, ApplicationName, "ProtectYou.Infrastructure", "ProtectYou.Api"];

    public static Assembly Domain { get; } = Assembly.Load(new AssemblyName(DomainName));

    public static Assembly Application { get; } = Assembly.Load(new AssemblyName(ApplicationName));

    public static Assembly ByName(string name) => name switch
    {
        DomainName => Domain,
        ApplicationName => Application,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Only Domain and Application are loaded by Domain.Tests."),
    };

    public static bool IsLayerAssembly(Assembly assembly) => LayerNames.Contains(assembly.GetName().Name, StringComparer.Ordinal);

    public const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>Every method and constructor (including type initializers and compiler-generated ones) declared in the assembly.</summary>
    public static IEnumerable<MethodBase> DeclaredMethodBodies(Assembly assembly) =>
        assembly.GetTypes().SelectMany(DeclaredMethodBodies);

    /// <summary>Every method and constructor (including the type initializer) declared by the type itself.</summary>
    public static IEnumerable<MethodBase> DeclaredMethodBodies(Type type) =>
        type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared));
}

/// <summary>Minimal IL reader: yields the members and types a method body references (call, newobj, ldfld, ldtoken, ...).</summary>
internal static class IlReader
{
    private static readonly OpCode[] OneByte = new OpCode[0x100];
    private static readonly OpCode[] TwoByte = new OpCode[0x100];

    static IlReader()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode opCode)
            {
                var value = unchecked((ushort)opCode.Value);
                if (opCode.Size == 1)
                {
                    OneByte[value] = opCode;
                }
                else
                {
                    TwoByte[value & 0xFF] = opCode;
                }
            }
        }
    }

    public static IEnumerable<MemberInfo> ReferencedMembers(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }

        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        var position = 0;

        while (position < il.Length)
        {
            var code = il[position++];
            var opCode = code == 0xFE ? TwoByte[il[position++]] : OneByte[code];

            switch (opCode.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    position += 1;
                    break;
                case OperandType.InlineVar:
                    position += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    position += 8;
                    break;
                case OperandType.InlineSwitch:
                    position += 4 + (4 * BitConverter.ToInt32(il, position));
                    break;
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    var token = BitConverter.ToInt32(il, position);
                    position += 4;
                    if (method.Module.ResolveMember(token, typeArguments, methodArguments) is { } member)
                    {
                        yield return member;
                    }

                    break;
                default:
                    // InlineBrTarget, InlineI, ShortInlineR, InlineString, InlineSig: 4-byte operands.
                    position += 4;
                    break;
            }
        }
    }
}
