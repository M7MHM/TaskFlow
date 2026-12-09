using Microsoft.AspNetCore.Mvc;
using TaskFlow.Domain.Common;

namespace TaskFlow.Api.Extensions;

public static class ResultExtensions
{
    public static IActionResult ToActionResult(this Result result) =>
        result.IsSuccess ? new NoContentResult() : result.ToProblem();

    public static IActionResult ToActionResult<TValue>(this Result<TValue> result) =>
        result.IsSuccess ? new OkObjectResult(result.Value) : result.ToProblem();

    public static IActionResult ToProblem(this Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("A successful result cannot be converted to a problem.");
        }

        var error = result.Error;
        var statusCode = ToStatusCode(error.Type);

        // Title: a short human summary of the KIND of problem (stable per status). The machine-readable code lives in
        // extensions["code"] and the specific explanation in Detail.
        var problem = new ProblemDetails
        {
            Title = ToTitle(error.Type),
            Detail = error.Description,
            Status = statusCode,
        };
        problem.Extensions["code"] = error.Code;

        return new ProblemActionResult(problem);
    }

    public static string ToTitle(ErrorType type) => type switch
    {
        ErrorType.Validation => Titles.Validation,
        ErrorType.NotFound => Titles.NotFound,
        ErrorType.Conflict => Titles.Conflict,
        ErrorType.Unauthorized => Titles.Unauthorized,
        ErrorType.Forbidden => Titles.Forbidden,
        _ => Titles.ServerError,
    };

    private static int ToStatusCode(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>
    /// Writes the problem through <see cref="IProblemDetailsService"/> (via <see cref="Results.Problem(ProblemDetails)"/>)
    /// rather than as a plain ObjectResult, so it gets the same customization as every other problem (traceId).
    /// </summary>
    private sealed class ProblemActionResult(ProblemDetails problem) : IActionResult
    {
        public Task ExecuteResultAsync(ActionContext context) =>
            Results.Problem(problem).ExecuteAsync(context.HttpContext);
    }

    /// <summary>ProblemDetails titles, shared by results and exception handlers so each status reads the same.</summary>
    public static class Titles
    {
        public const string Validation = "Validation failed";
        public const string NotFound = "Not found";
        public const string Conflict = "Conflict";
        public const string Unauthorized = "Unauthorized";
        public const string Forbidden = "Forbidden";
        public const string ServerError = "Server error";
    }
}
