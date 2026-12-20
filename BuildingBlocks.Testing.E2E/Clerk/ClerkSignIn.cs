using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace BuildingBlocks.Testing.E2E.Clerk;

/// <summary>Signs a page in through the Clerk that the application itself loaded.</summary>
public static partial class ClerkSignIn
{
    public static async Task SignInAsync(this IPage page, ClerkTestClient clerk, string userId, CancellationToken ct)
    {
        var testingToken = await clerk.CreateTestingTokenAsync(ct);
        await page.Context.RouteAsync(FrontendApi(), route =>
        {
            var url = route.Request.Url;
            var separator = url.Contains('?') ? '&' : '?';

            return route.ContinueAsync(new RouteContinueOptions
            {
                Url = $"{url}{separator}__clerk_testing_token={Uri.EscapeDataString(testingToken)}"
            });
        });

        var ticket = await clerk.CreateSignInTokenAsync(userId, ct);
        await page.GotoAsync("/");
        await page.WaitForFunctionAsync("() => window.Clerk?.loaded === true");
        await page.EvaluateAsync(
            """
            async ticket => {
                const attempt = await window.Clerk.client.signIn.create({ strategy: "ticket", ticket });
                await window.Clerk.setActive({ session: attempt.createdSessionId });
            }
            """,
            ticket);
    }

    // The Frontend API of a development instance.
    [GeneratedRegex(@"^https://[^/]+\.clerk\.accounts\.dev/v1/")]
    private static partial Regex FrontendApi();
}
