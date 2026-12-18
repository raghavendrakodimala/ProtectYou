using System.Reflection;

namespace ProtectYou.Domain.Tests.Architecture;

/// <summary>
/// Module boundaries inside a layer (HLD-5.3, HLD-8.3 "Architecture", HLD-9 constraint 1, ADR-0001, LLD-1):
/// a module is the namespace segment after the layer (ProtectYou.&lt;Layer&gt;.&lt;Module&gt;), and module A may use
/// module B only through B's public types. Checked over signatures, attributes and method bodies (IL). Reflection only.
/// </summary>
public sealed class ModuleBoundaryTests
{
    [Theory]
    [InlineData(LayerAssemblies.DomainName)]
    [InlineData(LayerAssemblies.ApplicationName)]
    public void Module_types_use_other_modules_only_through_public_types(string assemblyName)
    {
        var assembly = LayerAssemblies.ByName(assemblyName);
        var violations = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var type in assembly.GetTypes())
        {
            var sourceModule = ModuleOf(type);
            if (sourceModule is null)
            {
                continue;
            }

            foreach (var target in DirectDependencies(type).SelectMany(Expand))
            {
                var targetModule = ModuleOf(target);
                if (targetModule is not null
                    && targetModule != sourceModule
                    && LayerAssemblies.IsLayerAssembly(target.Assembly)
                    && !target.IsVisible)
                {
                    violations.Add($"{type.FullName} ({sourceModule}) depends on non-public {target.FullName} ({targetModule})");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            $"{assemblyName}: a module depends on a non-public type of another module:{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", violations)}");
    }

    /// <summary>The module of a layer type: the namespace segment after ProtectYou.&lt;Layer&gt;; null for types outside a module folder.</summary>
    private static string? ModuleOf(Type type)
    {
        var layerPrefix = type.Assembly.GetName().Name + ".";
        var ns = type.Namespace;
        if (ns is null || !ns.StartsWith(layerPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        return ns[layerPrefix.Length..].Split('.')[0];
    }

    private static IEnumerable<Type> DirectDependencies(Type type)
    {
        if (type.BaseType is { } baseType)
        {
            yield return baseType;
        }

        foreach (var contract in type.GetInterfaces())
        {
            yield return contract;
        }

        foreach (var attribute in AttributeTypes(type.CustomAttributes))
        {
            yield return attribute;
        }

        foreach (var field in type.GetFields(LayerAssemblies.Declared))
        {
            yield return field.FieldType;
            foreach (var attribute in AttributeTypes(field.CustomAttributes))
            {
                yield return attribute;
            }
        }

        foreach (var property in type.GetProperties(LayerAssemblies.Declared))
        {
            yield return property.PropertyType;
        }

        foreach (var declaredEvent in type.GetEvents(LayerAssemblies.Declared))
        {
            if (declaredEvent.EventHandlerType is { } handler)
            {
                yield return handler;
            }
        }

        foreach (var method in LayerAssemblies.DeclaredMethodBodies(type))
        {
            if (method is MethodInfo info)
            {
                yield return info.ReturnType;
            }

            foreach (var parameter in method.GetParameters())
            {
                yield return parameter.ParameterType;
            }

            foreach (var attribute in AttributeTypes(method.CustomAttributes))
            {
                yield return attribute;
            }

            foreach (var local in method.GetMethodBody()?.LocalVariables ?? [])
            {
                yield return local.LocalType;
            }

            foreach (var member in IlReader.ReferencedMembers(method))
            {
                foreach (var referenced in TypesOf(member))
                {
                    yield return referenced;
                }
            }
        }
    }

    private static IEnumerable<Type> AttributeTypes(IEnumerable<CustomAttributeData> attributes) =>
        attributes.Select(attribute => attribute.AttributeType);

    private static IEnumerable<Type> TypesOf(MemberInfo member)
    {
        switch (member)
        {
            case Type type:
                yield return type;
                break;
            case FieldInfo field:
                yield return field.DeclaringType!;
                yield return field.FieldType;
                break;
            case MethodBase method:
                if (method.DeclaringType is { } declaring)
                {
                    yield return declaring;
                }

                if (method.IsGenericMethod)
                {
                    foreach (var argument in method.GetGenericArguments())
                    {
                        yield return argument;
                    }
                }

                break;
        }
    }

    /// <summary>Unwraps arrays, by-refs, pointers and generic instantiations into the named types they use.</summary>
    private static IEnumerable<Type> Expand(Type type)
    {
        if (type.IsGenericParameter)
        {
            yield break;
        }

        if (type.HasElementType)
        {
            foreach (var inner in Expand(type.GetElementType()!))
            {
                yield return inner;
            }

            yield break;
        }

        if (type.IsConstructedGenericType)
        {
            yield return type.GetGenericTypeDefinition();
            foreach (var argument in type.GetGenericArguments().SelectMany(Expand))
            {
                yield return argument;
            }

            yield break;
        }

        yield return type;
    }
}
