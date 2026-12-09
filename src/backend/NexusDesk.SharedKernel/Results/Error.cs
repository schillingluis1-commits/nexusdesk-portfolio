namespace NexusDesk.SharedKernel.Results;

/// <summary>Category of an expected failure. The API layer maps it to an HTTP status code.</summary>
public enum ErrorType
{
    Validation,
    Unauthorized,
    NotFound,
    Conflict,
    Forbidden,

    /// <summary>The client's copy is outdated (optimistic concurrency): someone else changed the data meanwhile.</summary>
    PreconditionFailed,
}

/// <summary>
/// An expected business failure, e.g. "invoice already issued".
/// Code is stable and machine-readable (e.g. "Billing.Invoice.AlreadyIssued"); Message is for humans.
/// </summary>
public sealed record Error(string Code, string Message, ErrorType Type)
{
    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);

    public static Error PreconditionFailed(string code, string message) => new(code, message, ErrorType.PreconditionFailed);
}
