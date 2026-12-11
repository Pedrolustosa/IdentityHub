namespace IdentityHub.Application.Common;

public enum ErrorKind
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict
}

public readonly record struct Unit
{
    public static readonly Unit Value = new();
}

public class Result
{
    protected Result(bool isSuccess, ErrorKind? kind, string? error)
    {
        IsSuccess = isSuccess;
        Kind = kind;
        Error = error;
    }

    public bool IsSuccess { get; }
    public ErrorKind? Kind { get; }
    public string? Error { get; }

    public static Result Success() => new(true, null, null);

    public static Result Failure(ErrorKind kind, string error) => new(false, kind, error);
}

public class Result<T> : Result
{
    private Result(T value) : base(true, null, null)
    {
        Value = value;
    }

    private Result(ErrorKind kind, string error) : base(false, kind, error)
    {
    }

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value);

    public new static Result<T> Failure(ErrorKind kind, string error) => new(kind, error);
}
