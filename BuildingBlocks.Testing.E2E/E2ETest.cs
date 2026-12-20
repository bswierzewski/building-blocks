using System.Text;
using BuildingBlocks.Testing.E2E.Clerk;
using Microsoft.Playwright;
using Xunit;

namespace BuildingBlocks.Testing.E2E;

/// <summary>
/// One scenario in its own browser context. A failed scenario leaves a trace (open it with
/// <c>pwsh bin/.../playwright.ps1 show-trace</c>), a screenshot and the errors of the browser console in
/// <c>e2e-artifacts</c> next to the test assembly.
/// </summary>
public abstract class E2ETest(E2ESystem system) : IAsyncLifetime
{
    private readonly List<string> _browserErrors = [];
    private IBrowserContext? _context;
    private string? _userId;

    protected IPage Page { get; private set; } = null!;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipWhen(system.NotConfigured is not null, system.NotConfigured ?? "");

        _context = await system.NewContextAsync();
        await _context.Tracing.StartAsync(new TracingStartOptions { Screenshots = true, Snapshots = true });

        Page = await _context.NewPageAsync();
        Page.Console += (_, message) =>
        {
            if (message.Type == "error")
                _browserErrors.Add(message.Text);
        };
        Page.PageError += (_, error) => _browserErrors.Add(error);
    }

    /// <summary>Creates a Clerk user, signs the page in as that user and returns the user's id. The user is deleted afterwards.</summary>
    protected async Task<string> SignInNewUserAsync()
    {
        _userId = await system.Clerk.CreateUserAsync(Ct);
        await Page.SignInAsync(system.Clerk, _userId, Ct);

        return _userId;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_context is not null)
                await CloseContextAsync();
        }
        finally
        {
            if (_userId is not null)
                await system.Clerk.DeleteUserAsync(_userId, CancellationToken.None);
        }
    }

    private async Task CloseContextAsync()
    {
        var failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        if (!failed)
        {
            await _context!.Tracing.StopAsync();
            await _context.CloseAsync();
            return;
        }

        var directory = Path.Combine(AppContext.BaseDirectory, "e2e-artifacts");
        Directory.CreateDirectory(directory);
        var name = string.Concat((TestContext.Current.Test?.TestDisplayName ?? "test")
            .Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        name = name[..Math.Min(name.Length, 120)];

        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}.png"), FullPage = true });
        await File.WriteAllTextAsync(
            Path.Combine(directory, $"{name}.console.txt"),
            new StringBuilder().AppendJoin(Environment.NewLine, _browserErrors).ToString());
        await _context!.Tracing.StopAsync(new TracingStopOptions { Path = Path.Combine(directory, $"{name}.zip") });
        await _context.CloseAsync();
    }
}
