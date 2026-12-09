using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Http;

/// <summary>Maps expected business failures to RFC 9457 Problem Details responses.</summary>
public static class ErrorHttpExtensions
{
    public static ProblemHttpResult ToProblem(this Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var (status, title) = error.Type switch
        {
            ErrorType.Validation => (StatusCodes.Status400BadRequest, "The request is invalid."),
            ErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "Authentication failed."),
            ErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Access denied."),
            ErrorType.NotFound => (StatusCodes.Status404NotFound, "The resource was not found."),
            ErrorType.Conflict => (StatusCodes.Status409Conflict, "The request conflicts with the current state."),
            ErrorType.PreconditionFailed => (StatusCodes.Status412PreconditionFailed, "The resource was changed in the meantime."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred."),
        };

        // "code" is stable and machine-readable; clients should branch on it, not on the text.
        return TypedResults.Problem(
            statusCode: status,
            title: title,
            detail: error.Message,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
