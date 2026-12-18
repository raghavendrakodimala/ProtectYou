using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using ProtectYou.Api.Common.Text;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Unit.Architecture;

/// <summary>
/// T-LINK (Task T0.06a; LLD-2.11 "Tests", LD-25, HLD-5.3, R7.1-1, R7.1-2): the linked-file condition and the Api
/// boundary, checked on the built assemblies with <c>System.Reflection.Metadata</c> (type references, member
/// references, signatures, custom attributes and IL operand tokens). It covers every file later added to
/// <c>Infrastructure/Text/Formatting</c>.
/// <list type="number">
/// <item>Every type in <c>ProtectYou.Infrastructure.Text.Formatting</c> (Infrastructure's copy) references only BCL
/// assemblies and public <c>ProtectYou.Domain</c> types, no I/O, network, data, threading (other than
/// <c>CancellationToken</c>) or <c>Microsoft.*</c> type, and has no mutable static field.</item>
/// <item>The Api defines no <c>ProtectYou.Infrastructure.*</c> type other than the names of that linked set.</item>
/// <item>In the Api, references to the Infrastructure assembly occur only in <c>Program</c> and its nested types.</item>
/// </list>
/// </summary>
public sealed class LinkedFormatterTests
{
    private const string LinkedNamespace = "ProtectYou.Infrastructure.Text.Formatting";
    private const string InfrastructureAssembly = "ProtectYou.Infrastructure";
    private const string DomainAssembly = "ProtectYou.Domain";

    private static readonly string[] ForbiddenNamespaces = ["System.IO", "System.Net", "System.Data", "System.Threading", "Microsoft"];

    [Fact]
    public void Linked_set_uses_only_the_BCL_and_public_Domain_types()
    {
        using var infrastructure = new MetadataAssembly(typeof(TemplateFormatter).Assembly.Location);
        var linked = infrastructure.TopLevelTypes().Where(t => infrastructure.Namespace(t) == LinkedNamespace).ToList();
        Assert.NotEmpty(linked);

        var bcl = BclAssemblyNames();
        var domain = Assembly.Load(new AssemblyName(DomainAssembly));
        var violations = new List<string>();

        foreach (var type in linked.SelectMany(infrastructure.WithNestedTypes))
        {
            var owner = infrastructure.FullName(type);

            foreach (var referenced in infrastructure.ReferencedTypes(type))
            {
                if (referenced.Definition is { } definition)
                {
                    var outermost = infrastructure.Outermost(definition);
                    if (infrastructure.Namespace(outermost) != LinkedNamespace && !infrastructure.IsCompilerGenerated(outermost))
                    {
                        violations.Add($"{owner} uses Infrastructure type {referenced.FullName}");
                    }

                    continue;
                }

                if (referenced.Assembly == DomainAssembly)
                {
                    if (domain.GetType(referenced.FullName)?.IsVisible != true)
                    {
                        violations.Add($"{owner} uses non-public Domain type {referenced.FullName}");
                    }

                    continue;
                }

                if (referenced.Assembly is null || !bcl.Contains(referenced.Assembly))
                {
                    violations.Add($"{owner} uses {referenced.FullName} from {referenced.Assembly ?? "(unknown scope)"}");
                }
                else if (IsForbidden(referenced))
                {
                    violations.Add($"{owner} uses forbidden type {referenced.FullName}");
                }
            }

            foreach (var field in infrastructure.MutableStaticFields(type))
            {
                violations.Add($"{owner} has mutable static field {field}");
            }
        }

        Assert.True(violations.Count == 0, Report("The linked formatter set breaks the linked-file condition (HLD-5.3)", violations));
    }

    [Fact]
    public void Api_defines_no_Infrastructure_type_other_than_the_linked_set()
    {
        using var infrastructure = new MetadataAssembly(typeof(TemplateFormatter).Assembly.Location);
        using var api = new MetadataAssembly(typeof(StartupText).Assembly.Location);

        var linkedNames = infrastructure.TopLevelTypes()
            .Where(t => infrastructure.Namespace(t) == LinkedNamespace)
            .Select(infrastructure.FullName)
            .ToHashSet(StringComparer.Ordinal);

        var apiInfrastructureTypes = api.TopLevelTypes()
            .Where(t => api.Namespace(t) is var ns && (ns == InfrastructureAssembly || ns.StartsWith(InfrastructureAssembly + ".", StringComparison.Ordinal)))
            .Select(api.FullName)
            .ToList();

        Assert.Contains(typeof(TemplateFormatter).FullName!, apiInfrastructureTypes);
        var others = apiInfrastructureTypes.Where(name => !linkedNames.Contains(name)).Order(StringComparer.Ordinal).ToList();
        Assert.True(others.Count == 0, Report("ProtectYou.Api defines ProtectYou.Infrastructure types outside the linked set", others));
    }

    [Fact]
    public void Only_Program_references_the_Infrastructure_assembly()
    {
        using var api = new MetadataAssembly(typeof(StartupText).Assembly.Location);
        var violations = new List<string>();

        foreach (var topLevel in api.TopLevelTypes())
        {
            if (api.Namespace(topLevel).Length == 0 && api.Name(topLevel) == nameof(Program))
            {
                continue;
            }

            foreach (var type in api.WithNestedTypes(topLevel))
            {
                violations.AddRange(api.ReferencedTypes(type)
                    .Where(r => r.Assembly == InfrastructureAssembly)
                    .Select(r => $"{api.FullName(type)} uses {r.FullName}"));
            }
        }

        violations.AddRange(api.AssemblyAttributeTypes()
            .Where(r => r.Assembly == InfrastructureAssembly)
            .Select(r => $"assembly attribute uses {r.FullName}"));

        Assert.True(violations.Count == 0, Report("An Api type other than Program references ProtectYou.Infrastructure (HLD-5.3)", violations.Distinct().ToList()));
    }

    private static bool IsForbidden(TypeName referenced)
    {
        if (referenced.FullName == typeof(CancellationToken).FullName)
        {
            return false;
        }

        return ForbiddenNamespaces.Any(prefix =>
            referenced.Namespace == prefix || referenced.Namespace.StartsWith(prefix + ".", StringComparison.Ordinal));
    }

    /// <summary>The BCL is the Microsoft.NETCore.App shared framework the tests run on (as in <c>LayerReferenceTests</c>).</summary>
    private static HashSet<string> BclAssemblyNames() =>
        Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

    private static string Report(string title, IReadOnlyCollection<string> violations) =>
        $"{title}:{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", violations)}";

    /// <summary>A referenced type: from another assembly (<see cref="Assembly"/>) or defined here (<see cref="Definition"/>).</summary>
    private sealed record TypeName(string? Assembly, string Namespace, string FullName, TypeDefinitionHandle? Definition);

    /// <summary>A built assembly read with <c>System.Reflection.Metadata</c>, without loading it for execution.</summary>
    private sealed class MetadataAssembly : IDisposable
    {
        private static readonly OpCode[] OneByte = new OpCode[0x100];
        private static readonly OpCode[] TwoByte = new OpCode[0x100];

        private readonly PEReader pe;
        private readonly MetadataReader reader;

        static MetadataAssembly()
        {
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.GetValue(null) is OpCode opCode)
                {
                    var value = unchecked((ushort)opCode.Value);
                    (opCode.Size == 1 ? OneByte : TwoByte)[value & 0xFF] = opCode;
                }
            }
        }

        public MetadataAssembly(string path)
        {
            pe = new PEReader(File.OpenRead(path));
            reader = pe.GetMetadataReader();
        }

        public void Dispose() => pe.Dispose();

        public IEnumerable<TypeDefinitionHandle> TopLevelTypes() =>
            reader.TypeDefinitions.Where(t => reader.GetTypeDefinition(t).GetDeclaringType().IsNil);

        public string Name(TypeDefinitionHandle type) => reader.GetString(reader.GetTypeDefinition(type).Name);

        public string Namespace(TypeDefinitionHandle type) => reader.GetString(reader.GetTypeDefinition(Outermost(type)).Namespace);

        public TypeDefinitionHandle Outermost(TypeDefinitionHandle type)
        {
            while (reader.GetTypeDefinition(type).GetDeclaringType() is { IsNil: false } declaring)
            {
                type = declaring;
            }

            return type;
        }

        public string FullName(TypeDefinitionHandle type)
        {
            var definition = reader.GetTypeDefinition(type);
            var declaring = definition.GetDeclaringType();
            if (!declaring.IsNil)
            {
                return FullName(declaring) + "+" + reader.GetString(definition.Name);
            }

            var ns = reader.GetString(definition.Namespace);
            var name = reader.GetString(definition.Name);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        public IEnumerable<TypeDefinitionHandle> WithNestedTypes(TypeDefinitionHandle type)
        {
            yield return type;
            foreach (var nested in reader.GetTypeDefinition(type).GetNestedTypes())
            {
                foreach (var inner in WithNestedTypes(nested))
                {
                    yield return inner;
                }
            }
        }

        /// <summary>Compiler-generated or compiler-embedded types (<c>&lt;PrivateImplementationDetails&gt;</c>, <c>NullableAttribute</c>, ...).</summary>
        public bool IsCompilerGenerated(TypeDefinitionHandle type)
        {
            var definition = reader.GetTypeDefinition(type);
            if (reader.GetString(definition.Name).StartsWith('<'))
            {
                return true;
            }

            foreach (var attribute in definition.GetCustomAttributes())
            {
                var sink = new List<TypeName>();
                Resolve(AttributeConstructorType(reader.GetCustomAttribute(attribute)), sink);
                if (sink.Any(t => t.FullName is "System.Runtime.CompilerServices.CompilerGeneratedAttribute" or "Microsoft.CodeAnalysis.EmbeddedAttribute"))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Static fields that are neither <c>const</c> nor <c>readonly</c> (compiler lambda caches excepted).</summary>
        public IEnumerable<string> MutableStaticFields(TypeDefinitionHandle type)
        {
            foreach (var handle in reader.GetTypeDefinition(type).GetFields())
            {
                var field = reader.GetFieldDefinition(handle);
                var name = reader.GetString(field.Name);
                var attributes = field.Attributes;
                if ((attributes & FieldAttributes.Static) != 0
                    && (attributes & (FieldAttributes.Literal | FieldAttributes.InitOnly)) == 0
                    && !name.StartsWith("<>9__", StringComparison.Ordinal))
                {
                    yield return name;
                }
            }
        }

        public IReadOnlyList<TypeName> AssemblyAttributeTypes()
        {
            var sink = new List<TypeName>();
            foreach (var attribute in reader.GetAssemblyDefinition().GetCustomAttributes())
            {
                Resolve(AttributeConstructorType(reader.GetCustomAttribute(attribute)), sink);
            }

            return sink;
        }

        /// <summary>Every type the type definition itself uses: base, interfaces, constraints, attributes, member signatures and IL.</summary>
        public IReadOnlyList<TypeName> ReferencedTypes(TypeDefinitionHandle handle)
        {
            var sink = new List<TypeName>();
            var type = reader.GetTypeDefinition(handle);

            Resolve(type.BaseType, sink);
            foreach (var implementation in type.GetInterfaceImplementations())
            {
                Resolve(reader.GetInterfaceImplementation(implementation).Interface, sink);
            }

            AddGenericConstraints(type.GetGenericParameters(), sink);
            AddAttributes(type.GetCustomAttributes(), sink);

            foreach (var fieldHandle in type.GetFields())
            {
                var field = reader.GetFieldDefinition(fieldHandle);
                field.DecodeSignature(new Collector(this, sink), null);
                AddAttributes(field.GetCustomAttributes(), sink);
            }

            foreach (var propertyHandle in type.GetProperties())
            {
                var property = reader.GetPropertyDefinition(propertyHandle);
                property.DecodeSignature(new Collector(this, sink), null);
                AddAttributes(property.GetCustomAttributes(), sink);
            }

            foreach (var eventHandle in type.GetEvents())
            {
                var @event = reader.GetEventDefinition(eventHandle);
                Resolve(@event.Type, sink);
                AddAttributes(@event.GetCustomAttributes(), sink);
            }

            foreach (var methodHandle in type.GetMethods())
            {
                var method = reader.GetMethodDefinition(methodHandle);
                method.DecodeSignature(new Collector(this, sink), null);
                AddAttributes(method.GetCustomAttributes(), sink);
                AddGenericConstraints(method.GetGenericParameters(), sink);
                foreach (var parameter in method.GetParameters())
                {
                    AddAttributes(reader.GetParameter(parameter).GetCustomAttributes(), sink);
                }

                if (method.RelativeVirtualAddress != 0)
                {
                    AddBody(pe.GetMethodBody(method.RelativeVirtualAddress), sink);
                }
            }

            return sink;
        }

        private void AddBody(MethodBodyBlock body, List<TypeName> sink)
        {
            if (!body.LocalSignature.IsNil)
            {
                Resolve(body.LocalSignature, sink);
            }

            foreach (var region in body.ExceptionRegions)
            {
                Resolve(region.CatchType, sink);
            }

            var il = body.GetILReader();
            while (il.RemainingBytes > 0)
            {
                var code = il.ReadByte();
                var opCode = code == 0xFE ? TwoByte[il.ReadByte()] : OneByte[code];

                switch (opCode.OperandType)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        il.Offset += 1;
                        break;
                    case OperandType.InlineVar:
                        il.Offset += 2;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        il.Offset += 8;
                        break;
                    case OperandType.InlineSwitch:
                        il.Offset += 4 * il.ReadInt32();
                        break;
                    case OperandType.InlineMethod:
                    case OperandType.InlineField:
                    case OperandType.InlineType:
                    case OperandType.InlineTok:
                    case OperandType.InlineSig:
                        Resolve(MetadataTokens.EntityHandle(il.ReadInt32()), sink);
                        break;
                    default:
                        // InlineBrTarget, InlineI, ShortInlineR, InlineString: 4-byte operands.
                        il.Offset += 4;
                        break;
                }
            }
        }

        private void AddAttributes(CustomAttributeHandleCollection attributes, List<TypeName> sink)
        {
            foreach (var attribute in attributes)
            {
                Resolve(reader.GetCustomAttribute(attribute).Constructor, sink);
            }
        }

        private void AddGenericConstraints(GenericParameterHandleCollection parameters, List<TypeName> sink)
        {
            foreach (var parameter in parameters)
            {
                foreach (var constraint in reader.GetGenericParameter(parameter).GetConstraints())
                {
                    Resolve(reader.GetGenericParameterConstraint(constraint).Type, sink);
                }
            }
        }

        private EntityHandle AttributeConstructorType(CustomAttribute attribute) =>
            attribute.Constructor.Kind == HandleKind.MemberReference
                ? reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent
                : reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();

        private void Resolve(EntityHandle handle, List<TypeName> sink)
        {
            if (handle.IsNil)
            {
                return;
            }

            var collector = new Collector(this, sink);
            switch (handle.Kind)
            {
                case HandleKind.TypeDefinition:
                    sink.Add(Definition((TypeDefinitionHandle)handle));
                    break;
                case HandleKind.TypeReference:
                    sink.Add(Reference((TypeReferenceHandle)handle));
                    break;
                case HandleKind.TypeSpecification:
                    reader.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(collector, null);
                    break;
                case HandleKind.MemberReference:
                    var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                    Resolve(member.Parent, sink);
                    if (member.GetKind() == MemberReferenceKind.Method)
                    {
                        member.DecodeMethodSignature(collector, null);
                    }
                    else
                    {
                        member.DecodeFieldSignature(collector, null);
                    }

                    break;
                case HandleKind.MethodDefinition:
                    var method = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
                    sink.Add(Definition(method.GetDeclaringType()));
                    method.DecodeSignature(collector, null);
                    break;
                case HandleKind.FieldDefinition:
                    sink.Add(Definition(reader.GetFieldDefinition((FieldDefinitionHandle)handle).GetDeclaringType()));
                    break;
                case HandleKind.MethodSpecification:
                    var specification = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                    Resolve(specification.Method, sink);
                    specification.DecodeSignature(collector, null);
                    break;
                case HandleKind.StandaloneSignature:
                    var signature = reader.GetStandaloneSignature((StandaloneSignatureHandle)handle);
                    if (signature.GetKind() == StandaloneSignatureKind.LocalVariables)
                    {
                        signature.DecodeLocalSignature(collector, null);
                    }
                    else
                    {
                        signature.DecodeMethodSignature(collector, null);
                    }

                    break;
                default:
                    break;
            }
        }

        private TypeName Definition(TypeDefinitionHandle handle) => new(null, Namespace(handle), FullName(handle), handle);

        private TypeName Reference(TypeReferenceHandle handle)
        {
            var reference = reader.GetTypeReference(handle);
            var name = reader.GetString(reference.Name);
            var scope = reference.ResolutionScope;

            if (scope.Kind == HandleKind.TypeReference)
            {
                var outer = Reference((TypeReferenceHandle)scope);
                return outer with { FullName = outer.FullName + "+" + name };
            }

            var ns = reader.GetString(reference.Namespace);
            var assembly = scope.Kind == HandleKind.AssemblyReference
                ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name)
                : null;
            return new TypeName(assembly, ns, ns.Length == 0 ? name : ns + "." + name, null);
        }

        /// <summary>Records every type a signature names.</summary>
        private sealed class Collector(MetadataAssembly owner, List<TypeName> sink) : ISignatureTypeProvider<int, object?>
        {
            public int GetPrimitiveType(PrimitiveTypeCode typeCode) => 0;

            public int GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
            {
                sink.Add(owner.Definition(handle));
                return 0;
            }

            public int GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            {
                sink.Add(owner.Reference(handle));
                return 0;
            }

            public int GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
            {
                reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
                return 0;
            }

            public int GetSZArrayType(int elementType) => 0;

            public int GetArrayType(int elementType, ArrayShape shape) => 0;

            public int GetByReferenceType(int elementType) => 0;

            public int GetPointerType(int elementType) => 0;

            public int GetPinnedType(int elementType) => 0;

            public int GetGenericInstantiation(int genericType, ImmutableArray<int> typeArguments) => 0;

            public int GetGenericTypeParameter(object? genericContext, int index) => 0;

            public int GetGenericMethodParameter(object? genericContext, int index) => 0;

            public int GetFunctionPointerType(MethodSignature<int> signature) => 0;

            public int GetModifiedType(int modifier, int unmodifiedType, bool isRequired) => 0;
        }
    }
}
