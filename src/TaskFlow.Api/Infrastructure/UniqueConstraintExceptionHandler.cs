using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Extensions;
using TaskFlow.Infrastructure.Persistence.Errors;

namespace TaskFlow.Api.Infrastructure;

/// <summary>
/// Turns a unique-constraint violation (the losing side of a race that passed the handler's pre-check) into a 409.
/// </summary>
/// <remarks>
/// Known constraints become the same domain error the pre-check returns (e.g. Tenant.SlugAlreadyTaken), so the client
/// sees one code per conflict whichever path caught it. Unknown ones fall back to <see cref="ErrorCode"/>. The SQLSTATE
/// check is provider-neutral and the provider-specific part lives behind <see cref="IUniqueConstraintMapper"/>, so the
/// API needs no Npgsql reference.
/// </remarks>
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
        // Same "code" extension ResultExtensions writes, so clients branch on one field for every 4xx.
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
