using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Extensions;
using TaskFlow.Infrastructure.Persistence.Errors;

namespace TaskFlow.Api.Infrastructure;

internal sealed class UniqueConstraintExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IUniqueConstraintMapper constraintMapper) : IExceptionHandler
{
    public const string ErrorCode = "Database.UniqueViolation";

    private const string UniqueViolationSqlState = "23505";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateException { InnerException: DbException { SqlState: UniqueViolationSqlState } dbException })
        {
            return false;
        }

        var error = constraintMapper.TryMap(dbException);

        var problem = new ProblemDetails
        {
            Title = ResultExtensions.Titles.Conflict,
            Detail = error?.Description ?? "A record with the same unique value already exists.",
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["code"] = error?.Code ?? ErrorCode;

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
