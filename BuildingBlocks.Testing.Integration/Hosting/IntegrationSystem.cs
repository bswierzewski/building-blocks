using Alba;
using BuildingBlocks.Infrastructure.Modules.Extensions;
using BuildingBlocks.Testing.Integration.Http;
using Microsoft.Extensions.Configuration;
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
    /// <summary>
    /// Settings file the test project copies to its output directory; loaded after every other source, so that whatever
    /// the developer's machine provides (user secrets, local files) does not reach the tests.
    /// </summary>
    public const string SettingsFile = "appsettings.Testing.json";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:19-alpine").Build();
    private IAlbaHost? _host;

    public IAlbaHost Host => _host ?? throw new InvalidOperationException("The host has not been started.");

    public IServiceProvider Services => Host.Services;

    /// <summary>A client without a token.</summary>
    public ApiClient Anonymous => new(Host, token: null);

    /// <summary>A client signed in as the given user.</summary>
    public ApiClient As(string userId) => new(Host, TestJwt.Create(userId));

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();

        _host = await AlbaHost.For<TEntryPoint>(builder =>
        {
            // Host settings reach the entry point as its arguments, so they are there when Program reads them.
            builder.UseSetting("ConnectionStrings:Default", _database.GetConnectionString());

            foreach (var (key, value) in TestJwt.Settings)
                builder.UseSetting(key, value);

            builder.ConfigureAppConfiguration((_, config) =>
                config.AddJsonFile(Path.Combine(AppContext.BaseDirectory, SettingsFile), optional: true));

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
