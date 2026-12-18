using System.Runtime.CompilerServices;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Domain.Tests.Communications;

/// <summary>
/// Letter trigger names: one source of truth (T2.13a; R2-4, R3-1; LLD-2.3 <see cref="LetterFacts.Trigger"/>, LLD-4
/// <c>NotificationTriggers</c>; FR-86…FR-92): by reflection over the concrete <see cref="LetterFacts"/> subtypes in the
/// Domain assembly, every subtype's trigger is in <see cref="LetterTriggers.All"/>, and <c>All</c> has exactly as many
/// names as there are subtypes, so a new letter cannot be added without its trigger name.
/// </summary>
public sealed class LetterTriggersTests
{
    /// <summary>The concrete <see cref="LetterFacts"/> subtypes declared in the Domain assembly.</summary>
    private static readonly Type[] ConcreteSubtypes =
        [.. typeof(LetterFacts).Assembly.GetTypes().Where(static t => t is { IsAbstract: false, IsClass: true } && t.IsSubclassOf(typeof(LetterFacts)))];

    [Fact]
    public void Every_concrete_LetterFacts_subtype_returns_a_trigger_in_All()
    {
        Assert.NotEmpty(ConcreteSubtypes);
        foreach (var type in ConcreteSubtypes)
        {
            Assert.Contains(TriggerOf(type), (IReadOnlySet<string>)LetterTriggers.All);
        }
    }

    [Fact]
    public void All_has_exactly_as_many_names_as_there_are_concrete_LetterFacts_subtypes()
    {
        Assert.Equal(ConcreteSubtypes.Length, LetterTriggers.All.Count);
    }

    [Fact]
    public void Each_concrete_LetterFacts_subtype_has_its_own_trigger()
    {
        var triggers = ConcreteSubtypes.Select(TriggerOf).ToArray();

        Assert.Equal(triggers.Length, triggers.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void All_holds_the_three_constants_and_compares_ordinally()
    {
        Assert.Equal(
            new[] { LetterTriggers.Approved, LetterTriggers.Declined, LetterTriggers.PaymentConfirmed }.Order(StringComparer.Ordinal),
            LetterTriggers.All.Order(StringComparer.Ordinal));
        Assert.Same(StringComparer.Ordinal, LetterTriggers.All.Comparer);
    }

    /// <summary>
    /// Reads <see cref="LetterFacts.Trigger"/> of a subtype without its constructor arguments: the trigger is a fixed
    /// constant per subtype, so an uninitialised instance returns it.
    /// </summary>
    private static string TriggerOf(Type type) =>
        ((LetterFacts)RuntimeHelpers.GetUninitializedObject(type)).Trigger;
}
