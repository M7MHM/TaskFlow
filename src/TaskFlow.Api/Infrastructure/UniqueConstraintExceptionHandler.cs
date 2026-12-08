using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TaskFlow.Api.Infrastructure;

internal sealed class UniqueConstraintExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{

    private const string UniqueViolationSqlState = "23505";

    public const string ErrorCode = "Database.UniqueViolation";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {

        if (exception is not DbUpdateException { InnerException: DbException { SqlState: UniqueViolationSqlState } })
        {
            return false;
        }

        var problem = new ProblemDetails
        {
            Title = "Conflict",
            Detail = "A record with the same unique value already exists.",
            Status = StatusCodes.Status409Conflict,
        };
        // Same "code" extension ResultExtensions writes, so clients branch on one field for every 4xx.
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
