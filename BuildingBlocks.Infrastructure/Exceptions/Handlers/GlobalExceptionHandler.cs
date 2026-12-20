using BuildingBlocks.Core.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildingBlocks.Infrastructure.Exceptions.Handlers;

/// <summary>
/// Gives our exceptions their status in a ProblemDetails (RFC 9457) response. Every other exception is left to the
/// framework, which logs it and answers with its default problem.
/// </summary>
/// <remarks>
/// Only <c>errors</c> is written for the user. A broken business rule is therefore reported like a failed validation,
/// under the empty key, which stands for the request as a whole (as in ASP.NET's model state).
/// </remarks>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            DomainException => new HttpValidationProblemDetails(
                new Dictionary<string, string[]> { [string.Empty] = [exception.Message] })
            {
                Status = StatusCodes.Status400BadRequest
            },
            NotFoundException => new ProblemDetails { Status = StatusCodes.Status404NotFound, Detail = exception.Message },
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } }
                => new ProblemDetails { Status = StatusCodes.Status409Conflict },
            _ => null
        };

        if (problem is null)
            return false;

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }
}
