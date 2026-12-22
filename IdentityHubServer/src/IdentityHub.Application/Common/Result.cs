namespace IdentityHub.Application.Common;

public enum ErrorKind
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    Unavailable,
    BadGateway,
    TooManyRequests
}

public readonly record struct Unit
{
    public static readonly Unit Value = new();
}

public class Result
{
    protected Result(bool isSuccess, ErrorKind? kind, string? error, string? code, TimeSpan? retryAfter = null)
    {
        IsSuccess = isSuccess;
        Kind = kind;
        Error = error;
        Code = code;
        RetryAfter = retryAfter;
    }

    public bool IsSuccess { get; }
    public ErrorKind? Kind { get; }
    public string? Error { get; }
    public string? Code { get; }
    public TimeSpan? RetryAfter { get; }

    public static Result Success() => new(true, null, null, null);

    public static Result Failure(ErrorKind kind, string error, string? code = null) => new(false, kind, error, code);

    public static Result Throttled(TimeSpan retryAfter, string error, string code) =>
        new(false, ErrorKind.TooManyRequests, error, code, retryAfter);
}

public class Result<T> : Result
{
    private Result(T value) : base(true, null, null, null)
    {
        Value = value;
    }

    private Result(ErrorKind kind, string error, string? code, TimeSpan? retryAfter = null)
        : base(false, kind, error, code, retryAfter)
    {
    }

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value);

    public new static Result<T> Failure(ErrorKind kind, string error, string? code = null) => new(kind, error, code);

    public new static Result<T> Throttled(TimeSpan retryAfter, string error, string code) =>
        new(ErrorKind.TooManyRequests, error, code, retryAfter);

    public static Result<T> FailureFrom(Result failure) =>
        new(failure.Kind!.Value, failure.Error!, failure.Code, failure.RetryAfter);
}
