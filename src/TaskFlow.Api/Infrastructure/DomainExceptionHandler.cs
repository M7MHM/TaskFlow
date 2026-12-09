using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Api.Extensions;
using TaskFlow.Domain.Common;

namespace TaskFlow.Api.Infrastructure;

/// <summary>
/// A <see cref="DomainException"/> means a domain invariant was about to be broken: expected failures are returned as
/// Results, so reaching here is a bug (500), not a client error. Logged as an error; the client gets a generic detail.
/// </summary>
internal sealed class DomainExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public const string ErrorCode = "Domain.Invariant";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not DomainException)
        {
            return false;
        }

        logger.LogError(exception, "Domain invariant violated while processing {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        // Generic message only: the invariant's text is for the logs, never for the client.
        var problem = new ProblemDetails
        {
            Title = ResultExtensions.Titles.ServerError,
            Detail = "An unexpected error occurred.",
            Status = StatusCodes.Status500InternalServerError,
        };
        problem.Extensions["code"] = ErrorCode;

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
