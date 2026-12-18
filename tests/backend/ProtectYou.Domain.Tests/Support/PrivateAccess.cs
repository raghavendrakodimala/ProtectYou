using System.Reflection;

namespace ProtectYou.Domain.Tests.Support;

/// <summary>
/// Reflection helpers for the Domain test builders (T2.02a; LLD-2.2 r7.5 note "Domain test support", LD-15).
/// They reach only the EF Core accommodations the Domain already has (private parameterless constructors,
/// private setters, private backing lists), so the Domain gains no member, attribute or
/// <c>InternalsVisibleTo</c> for tests. Each lookup is by member name and throws
/// <see cref="InvalidOperationException"/> naming the type and member when it is missing, so a rename fails clearly.
/// </summary>
internal static class PrivateAccess
{
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// Creates an instance through the type's private parameterless constructor, so field initializers (such as the
    /// backing lists) run. Never uses an uninitialized object.
    /// </summary>
    /// <typeparam name="T">The Domain type.</typeparam>
    /// <returns>The new instance.</returns>
    public static T Create<T>()
        where T : class
    {
        var constructor = typeof(T).GetConstructor(InstanceMembers, Type.EmptyTypes)
            ?? throw Missing(typeof(T), ".ctor()");
        return (T)constructor.Invoke(null);
    }

    /// <summary>Sets a property through its (private) setter.</summary>
    /// <typeparam name="T">The Domain type.</typeparam>
    /// <param name="target">The instance.</param>
    /// <param name="property">The property name.</param>
    /// <param name="value">The value.</param>
    /// <returns><paramref name="target"/>, for chaining.</returns>
    public static T Set<T>(T target, string property, object? value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(target);
        Setter(typeof(T), property).Invoke(target, [value]);
        return target;
    }

    /// <summary>Appends an item to a private backing list.</summary>
    /// <typeparam name="TItem">The list's item type.</typeparam>
    /// <param name="target">The instance that owns the list.</param>
    /// <param name="field">The backing field name.</param>
    /// <param name="item">The item to append.</param>
    public static void Append<TItem>(object target, string field, TItem item)
    {
        ArgumentNullException.ThrowIfNull(target);
        var list = (List<TItem>)BackingList(target.GetType(), field, typeof(TItem)).GetValue(target)!;
        list.Add(item);
    }

    /// <summary>
    /// Calls a non-public static factory of a Domain type (T2.07a, T2.09 batch P; for example
    /// <c>ReserveMovement.Create</c> and <c>PaymentStateChange.Create</c>, which are internal). An exception the
    /// factory throws reaches the caller unwrapped, so tests assert on it directly.
    /// </summary>
    /// <typeparam name="TResult">The factory's return type.</typeparam>
    /// <param name="type">The declaring type.</param>
    /// <param name="method">The method name (it must not be overloaded).</param>
    /// <param name="args">The arguments, in order.</param>
    /// <returns>What the factory returned.</returns>
    public static TResult InvokeStatic<TResult>(Type type, string method, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(type);
        var found = type.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw Missing(type, method);
        return (TResult)found.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null)!;
    }

    /// <summary>Finds the setter (public or private) of a property, or throws.</summary>
    /// <param name="type">The declaring type.</param>
    /// <param name="property">The property name.</param>
    /// <returns>The setter.</returns>
    public static MethodInfo Setter(Type type, string property)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.GetProperty(property, InstanceMembers)?.GetSetMethod(nonPublic: true)
            ?? throw Missing(type, property);
    }

    /// <summary>Finds a private backing field of type <c>List&lt;itemType&gt;</c>, or throws.</summary>
    /// <param name="type">The declaring type.</param>
    /// <param name="field">The field name.</param>
    /// <param name="itemType">The list's item type.</param>
    /// <returns>The field.</returns>
    public static FieldInfo BackingList(Type type, string field, Type itemType)
    {
        ArgumentNullException.ThrowIfNull(type);
        var found = type.GetField(field, InstanceMembers);
        return found is not null && found.FieldType == typeof(List<>).MakeGenericType(itemType)
            ? found
            : throw Missing(type, field);
    }

    private static InvalidOperationException Missing(Type type, string member) =>
        new($"{type.FullName} has no member '{member}' that the Domain test builders can reach.");
}
