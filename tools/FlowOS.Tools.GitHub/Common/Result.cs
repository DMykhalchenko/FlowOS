namespace FlowOS.Tools.GitHub.Common;

public class Result
{
    public bool IsSuccess { get; }
    public IReadOnlyList<string> Errors { get; }
    public bool IsFailure => !IsSuccess;

    protected Result(bool isSuccess, IReadOnlyList<string> errors)
    {
        IsSuccess = isSuccess;
        Errors = errors;
    }

    public static Result Success() => new(true, Array.Empty<string>());
    public static Result Failure(string error) => new(false, new[] { error });
    public static Result Failure(IEnumerable<string> errors) => new(false, errors.ToArray());
    public static Result Combine(params Result[] results)
    {
        var failures = results.Where(r => r.IsFailure).SelectMany(r => r.Errors).ToArray();
        return failures.Any() ? Failure(failures) : Success();
    }
}

public sealed class Result<T> : Result
{
    public T? Value { get; }

    private Result(bool isSuccess, T? value, IReadOnlyList<string> errors)
        : base(isSuccess, errors)
    {
        Value = value;
    }

    // CA1000 suppressed: shadowing Result.Failure/Success is intentional to preserve the
    // fluent factory pattern Result<T>.Failure(...) without losing the typed return.
#pragma warning disable CA1000
    public static Result<T> Success(T value) => new(true, value, Array.Empty<string>());
    public static new Result<T> Failure(string error) => new(false, default, new[] { error });
    public static new Result<T> Failure(IEnumerable<string> errors) => new(false, default, errors.ToArray());
#pragma warning restore CA1000
}
