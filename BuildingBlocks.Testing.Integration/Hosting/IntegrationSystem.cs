using Alba;
using BuildingBlocks.Infrastructure.Modules.Extensions;
using BuildingBlocks.Testing.Integration.Http;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace BuildingBlocks.Testing.Integration.Hosting;

/// <summary>
/// The application under test: one PostgreSQL container and one host for the whole test run. Register the derived class
/// with <c>[assembly: AssemblyFixture]</c>.
/// </summary>
/// <remarks>
/// The database is never cleared, so tests run in parallel. Each test makes its own data (its own tenant) and looks only
/// at that.
/// </remarks>
/// <typeparam name="TEntryPoint">The <c>Program</c> class of the API.</typeparam>
public abstract class IntegrationSystem<TEntryPoint> : IAsyncLifetime
    where TEntryPoint : class
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:19-alpine").Build();
    private IAlbaHost? _host;

    public IAlbaHost Host => _host ?? throw new InvalidOperationException("The host has not been started.");

    public IServiceProvider Services => Host.Services;

    /// <summary>A client without a token.</summary>
    public ApiClient Anonymous => new(Host, token: null);

    /// <summary>A client signed in as the given user.</summary>
    public ApiClient As(string userId) => new(Host, TestJwt.Create(userId));

    /// <summary>
    /// Settings of the host that only the application knows, such as placeholders for the services it would reach outside
    /// but the options still check. They are given to the host as arguments, so they are the same on every machine.
    /// </summary>
    protected virtual IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>();

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();

        _host = await AlbaHost.For<TEntryPoint>(builder =>
        {
            // Host settings reach the entry point as its arguments, so they are there when Program reads them.
            builder.UseSetting("ConnectionStrings:Default", _database.GetConnectionString());

            foreach (var (key, value) in TestJwt.Settings)
                builder.UseSetting(key, value);

            foreach (var (key, value) in Settings)
                builder.UseSetting(key, value);

            builder.ConfigureServices((_, services) => ConfigureServices(services));
        });

        await MigrateAsync(Services);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
            await _host.DisposeAsync();

        await _database.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>Replaces the services that reach outside, such as the client of an identity provider.</summary>
    protected virtual void ConfigureServices(IServiceCollection services) { }

    /// <summary>Creates the schema; by default the migrations of all modules.</summary>
    protected virtual Task MigrateAsync(IServiceProvider services) => services.ApplyModuleMigrationsAsync();
}
