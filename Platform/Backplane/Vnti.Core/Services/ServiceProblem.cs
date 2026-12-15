namespace Vnti.Core.Services;

public enum ProblemKind
{
    Invalid,
    NotFound,
    Conflict,
    Forbidden,
    Unavailable,
}

/// <summary>
/// A business rule refused the request. The API maps the kind to an HTTP status and the transaction
/// rolls back. Messages are safe to show to the caller: no personal data, no internals.
/// </summary>
public sealed class ServiceProblemException : Exception
{
    public ServiceProblemException(ProblemKind kind, string code, string message)
        : base(message)
    {
        Kind = kind;
        Code = code;
    }

    public ServiceProblemException()
    {
    }

    public ServiceProblemException(string message)
        : base(message)
    {
    }

    public ServiceProblemException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ProblemKind Kind { get; }

    public string Code { get; } = "problem";

    public static ServiceProblemException NotFound(string what) => new(ProblemKind.NotFound, "not-found", $"{what} not found");

    public static ServiceProblemException Invalid(string code, string message) => new(ProblemKind.Invalid, code, message);

    public static ServiceProblemException Conflict(string code, string message) => new(ProblemKind.Conflict, code, message);

    public static ServiceProblemException Forbidden(string code, string message) => new(ProblemKind.Forbidden, code, message);
}
