namespace IdentityHub.Application.Common;

public enum ErrorKind
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    Unavailable,
    BadGateway
}

public readonly record struct Unit
{
    public static readonly Unit Value = new();
}

public class Result
{
    protected Result(bool isSuccess, ErrorKind? kind, string? error, string? code)
    {
        IsSuccess = isSuccess;
        Kind = kind;
        Error = error;
        Code = code;
    }

    public bool IsSuccess { get; }
    public ErrorKind? Kind { get; }
    public string? Error { get; }
    public string? Code { get; }

    public static Result Success() => new(true, null, null, null);

    public static Result Failure(ErrorKind kind, string error, string? code = null) => new(false, kind, error, code);
}

public class Result<T> : Result
{
    private Result(T value) : base(true, null, null, null)
    {
        Value = value;
    }

    private Result(ErrorKind kind, string error, string? code) : base(false, kind, error, code)
    {
    }

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value);

    public new static Result<T> Failure(ErrorKind kind, string error, string? code = null) => new(kind, error, code);
}
