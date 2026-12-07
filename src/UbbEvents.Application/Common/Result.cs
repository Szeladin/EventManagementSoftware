using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Common;

public readonly record struct Result(string? Error)
{
    public bool Succeeded => Error is null;

    public static Result Success => new(null);

    public static Result Fail(string error) => new(error);

    public static Result<T> Ok<T>(T value) => new(value, null);

    public static Result<T> Fail<T>(string error) => new(default, error);

    public static Result Try(Action change)
    {
        try
        {
            change();
            return Success;
        }
        catch (DomainException ex)
        {
            return Fail(ex.Code);
        }
    }

    public static Result<T> Try<T>(Func<T> create)
    {
        try
        {
            return Ok(create());
        }
        catch (DomainException ex)
        {
            return Fail<T>(ex.Code);
        }
    }
}

public readonly record struct Result<T>(T? Value, string? Error)
{
    public bool Succeeded => Error is null;
}