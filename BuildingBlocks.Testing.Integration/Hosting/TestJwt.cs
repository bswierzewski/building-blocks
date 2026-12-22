using System.Text;
using BuildingBlocks.Infrastructure.Identity;
using BuildingBlocks.Infrastructure.Identity.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BuildingBlocks.Testing.Integration.Hosting;

/// <summary>
/// Tokens that the API accepts in tests. They go through the same JWT bearer validation as in production; only the key
/// is the test's own, given to the host as <c>Authentication:Identity:SigningKey</c>.
/// </summary>
public static class TestJwt
{
    private const string Issuer = "https://tests.invalid";
    private const string SigningKey = "building-blocks-test-signing-key-not-a-secret";

    /// <summary>The identity settings of a host that accepts these tokens.</summary>
    public static IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
    {
        [$"{IdentityOptions.SectionName}:{nameof(IdentityOptions.Authority)}"] = "",
        [$"{IdentityOptions.SectionName}:{nameof(IdentityOptions.Issuer)}"] = Issuer,
        [$"{IdentityOptions.SectionName}:{nameof(IdentityOptions.Audience)}"] = "",
        [$"{IdentityOptions.SectionName}:{nameof(IdentityOptions.SigningKey)}"] = SigningKey
    };

    /// <summary>A token of the given user, with the claim an identity provider puts it in ('sub').</summary>
    public static string Create(string userId) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Claims = new Dictionary<string, object> { [CustomClaimTypes.Sub] = userId },
        Expires = DateTime.UtcNow.AddHours(1),
        SigningCredentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256)
    });
}
