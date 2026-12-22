using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Infrastructure.Identity.Options;

/// <summary>
/// Configures JWT bearer authentication for the API.
/// The issuer is required; an omitted audience is not checked.
/// </summary>
public sealed class IdentityOptions
{
    public const string SectionName = "Authentication:Identity";

    // Address of the Clerk instance that issues the tokens, e.g. https://your-name.clerk.accounts.dev.
    // @env: Authentication__Identity__Authority
    public string? Authority { get; set; }

    // Issuer of the tokens; for Clerk the same address as the authority.
    // @env: Authentication__Identity__Issuer
    [Required]
    public string Issuer { get; set; } = null!;

    // @env: Authentication__Identity__Audience
    public string? Audience { get; set; }

    // @env: Authentication__Identity__SigningKey
    public string? SigningKey { get; set; }
}
