using BuildingBlocks.Infrastructure.Exceptions.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace BuildingBlocks.Unit.Tests.Infrastructure;

public sealed class GlobalExceptionHandlerTests : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection()
        .AddLogging()
        .AddProblemDetails()
        .BuildServiceProvider();

    private GlobalExceptionHandler Handler => new(_services.GetRequiredService<IProblemDetailsService>());

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task A_duplicate_refused_by_the_database_is_a_conflict()
    {
        var context = new DefaultHttpContext { RequestServices = _services };
        var duplicate = new DbUpdateException("x", new PostgresException("", "", "", PostgresErrorCodes.UniqueViolation));

        Assert.True(await Handler.TryHandleAsync(context, duplicate, TestContext.Current.CancellationToken));
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
    }

    [Fact]
    public async Task Other_exceptions_are_left_to_the_framework()
        => Assert.False(await Handler.TryHandleAsync(
            new DefaultHttpContext(), new InvalidOperationException(), TestContext.Current.CancellationToken));
}
