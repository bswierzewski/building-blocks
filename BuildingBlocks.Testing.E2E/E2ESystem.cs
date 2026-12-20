using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using BuildingBlocks.Testing.E2E.Clerk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using Xunit;

namespace BuildingBlocks.Testing.E2E;

/// <summary>
/// The whole application and a browser, started once for a test run: the Aspire host of the application with
/// <c>E2E=true</c>, Chromium, and the keys of a Clerk development instance. Register a subclass as an assembly fixture.
/// </summary>
/// <param name="appHost">A type of the Aspire host project, for example its generated <c>Program</c>.</param>
public abstract class E2ESystem(Type appHost) : IAsyncLifetime
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);

    private DistributedApplication? _app;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private ClerkTestClient? _clerk;
    private IConfiguration? _configuration;

    /// <summary>The user secrets of the test project, then the environment: the keys of a developer, the keys of a build agent.</summary>
    protected IConfiguration Configuration => _configuration ??= new ConfigurationBuilder()
        .AddUserSecrets(GetType().Assembly, optional: true)
        .AddEnvironmentVariables()
        .Build();

    /// <summary>The resource that serves the application to the browser.</summary>
    protected virtual string GatewayResource => "gateway";

    public ClerkTestClient Clerk => _clerk ?? throw new InvalidOperationException(NotConfigured);

    public Uri Address { get; private set; } = null!;

    /// <summary>Set when the machine has no Clerk keys; the tests are then skipped.</summary>
    public string? NotConfigured { get; private set; }

    /// <summary>Gives resources what only the test knows, such as keys, before the host is built.</summary>
    protected virtual void ConfigureAppHost(IDistributedApplicationTestingBuilder builder)
    {
    }

    public async ValueTask InitializeAsync()
    {
        var secretKey = Configuration["Clerk:SecretKey"];
        if (string.IsNullOrWhiteSpace(secretKey))
        {
            NotConfigured = "Set Clerk:SecretKey of a development instance (user secrets or Clerk__SecretKey).";
            return;
        }

        _clerk = new ClerkTestClient(secretKey);

        using var timeout = new CancellationTokenSource(StartTimeout);
        await _clerk.DeleteLeftoversAsync(timeout.Token);

        if (Microsoft.Playwright.Program.Main(["install", "chromium"]) != 0)
            throw new InvalidOperationException("Playwright could not install Chromium.");

        var builder = await DistributedApplicationTestingBuilder.CreateAsync(appHost, ["E2E=true"], timeout.Token);
        builder.Services.AddLogging(logging => logging
            .SetMinimumLevel(LogLevel.Information)
            .AddFilter("Aspire.Hosting.Dcp", LogLevel.Warning)
            .AddSimpleConsole());
        ConfigureAppHost(builder);

        _app = await builder.BuildAsync(timeout.Token);
        await _app.StartAsync(timeout.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync(
            GatewayResource, WaitBehavior.StopOnResourceUnavailable, timeout.Token);

        Address = _app.GetEndpoint(GatewayResource, "http");

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = Environment.GetEnvironmentVariable("HEADED") is not "1"
        });
    }

    /// <summary>A browser with no cookies of any other test, whose addresses are relative to the application.</summary>
    public Task<IBrowserContext> NewContextAsync()
        => _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Address.ToString(),
            Locale = "pl-PL",
            TimezoneId = "Europe/Warsaw"
        });

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
            await _browser.DisposeAsync();

        _playwright?.Dispose();

        if (_app is not null)
            await _app.DisposeAsync();

        _clerk?.Dispose();
    }
}
