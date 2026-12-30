using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Extensions;

namespace TaskFlow.Api.Infrastructure;

internal sealed class ConcurrencyExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public const string ErrorCode = "Database.ConcurrencyConflict";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateConcurrencyException)
        {
            return false;
        }

        var problem = new ProblemDetails
        {
            Title = ResultExtensions.Titles.Conflict,
            Detail = "The data was changed by another request. Reload it and try again.",
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["code"] = ErrorCode;

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
