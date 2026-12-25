namespace Scorecard.Application.Common;

public enum ErrorKind
{
    Validation = 1,
    Unauthorized = 2,
    Forbidden = 3,
    NotFound = 4,
    Conflict = 5,

    /// <summary>Too many requests; the error carries <see cref="AppError.RetryAfterSeconds"/> (spec 0009).</summary>
    RateLimited = 6,
}

/// <summary>An expected failure (docs/conventions.md, Error handling). Never carries internals.</summary>
public sealed record AppError(ErrorKind Kind, string Code, string Message, IReadOnlyDictionary<string, string[]>? Fields = null, int? RetryAfterSeconds = null);

/// <summary>Lets pipeline behaviors return a failure without knowing the response's value type.</summary>
public interface IFailable<out TSelf>
{
    static abstract TSelf Fail(AppError failure);
}

public sealed class Result<T> : IFailable<Result<T>>
{
    private Result(T? value, AppError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public AppError? Error { get; }

    public bool IsSuccess => Error is null;

    public static Result<T> Ok(T value) => new(value, null);

    public static Result<T> Fail(AppError failure) => new(default, failure);
}
