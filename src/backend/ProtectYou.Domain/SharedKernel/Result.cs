namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The outcome of a Domain operation that can be refused (LLD-2.1): either a value or a <see cref="DomainError"/>.
/// Reading the side that is not there is a programming error and throws <see cref="InvalidOperationException"/>.
/// </summary>
/// <typeparam name="T">The type of the value on success.</typeparam>
public sealed class Result<T>
{
    private readonly T _value;
    private readonly DomainError? _error;

    private Result(T value, DomainError? error)
    {
        _value = value;
        _error = error;
    }

    /// <summary>Whether the operation succeeded.</summary>
    public bool IsSuccess => _error is null;

    /// <summary>The value of a successful outcome.</summary>
    /// <exception cref="InvalidOperationException">The outcome is a refusal.</exception>
    public T Value => _error is null
        ? _value
        : throw new InvalidOperationException("A refused result has no value.");

    /// <summary>The refusal of a failed outcome.</summary>
    /// <exception cref="InvalidOperationException">The outcome is a success.</exception>
    public DomainError Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    /// <summary>A successful outcome.</summary>
    public static Result<T> Success(T value) => new(value, null);

    /// <summary>A refused outcome.</summary>
    public static Result<T> Failure(DomainError error) =>
        new(default!, error ?? throw new ArgumentNullException(nameof(error)));
}
