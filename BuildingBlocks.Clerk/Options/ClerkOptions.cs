namespace BuildingBlocks.Clerk.Options;

/// <summary>
/// Configures access to the Clerk Backend API.
/// </summary>
public sealed class ClerkOptions
{
    public const string SectionName = "Clerk";

    // @env-hosts: api
    // @env: Clerk__ApiBaseUrl=https://api.clerk.com
    public string ApiBaseUrl { get; set; } = "https://api.clerk.com";

    // @env-doc: Secret key of the Clerk instance (Clerk dashboard > API keys), sk_test_... for a developer.
    // @env: Clerk__SecretKey=
    public string? SecretKey { get; set; }
}
