using System.Net.Http.Headers;
using System.Text.Json;

namespace BuildingBlocks.Testing.E2E.Clerk;

/// <summary>
/// The part of the Clerk Backend API that only tests need. It refuses to work with anything but a development instance.
/// </summary>
public sealed class ClerkTestClient : IDisposable
{
    // Marks the accounts the tests own. Only such accounts are ever deleted: the instance is shared with the developer.
    private const string EmailPrefix = "e2e-";
    private const string EmailSuffix = "+clerk_test@example.com";

    private readonly HttpClient _client = new() { BaseAddress = new Uri("https://api.clerk.com/v1/") };

    public ClerkTestClient(string secretKey)
    {
        if (!secretKey.StartsWith("sk_test_", StringComparison.Ordinal))
            throw new InvalidOperationException("The end-to-end tests run only against a Clerk development instance.");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
    }

    public void Dispose() => _client.Dispose();

    public async Task<string> CreateUserAsync(CancellationToken ct)
    {
        var user = await SendAsync(HttpMethod.Post, "users", new
        {
            email_address = new[] { $"{EmailPrefix}{Guid.NewGuid():N}{EmailSuffix}" },
            first_name = "Test",
            last_name = "E2E",
            skip_password_requirement = true
        }, ct);

        return user.GetProperty("id").GetString()!;
    }

    public async Task DeleteUserAsync(string userId, CancellationToken ct)
        => await SendAsync(HttpMethod.Delete, $"users/{userId}", body: null, ct);

    /// <summary>A one-time ticket that signs the user in without a password or a code.</summary>
    public async Task<string> CreateSignInTokenAsync(string userId, CancellationToken ct)
        => (await SendAsync(HttpMethod.Post, "sign_in_tokens", new { user_id = userId, expires_in_seconds = 300 }, ct))
            .GetProperty("token").GetString()!;

    /// <summary>A short-lived token that lets the Frontend API requests of a test through the bot detection.</summary>
    public async Task<string> CreateTestingTokenAsync(CancellationToken ct)
        => (await SendAsync(HttpMethod.Post, "testing_tokens", body: null, ct)).GetProperty("token").GetString()!;

    /// <summary>Deletes the accounts that an interrupted run left behind, an hour or more ago.</summary>
    public async Task DeleteLeftoversAsync(CancellationToken ct)
    {
        var users = await SendAsync(HttpMethod.Get, $"users?limit=100&query={EmailPrefix}", body: null, ct);
        var before = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds();

        foreach (var user in users.EnumerateArray())
        {
            var emails = user.GetProperty("email_addresses").EnumerateArray()
                .Select(x => x.GetProperty("email_address").GetString()!)
                .ToList();
            var ours = emails.Count > 0 && emails.All(x =>
                x.StartsWith(EmailPrefix, StringComparison.Ordinal) && x.EndsWith(EmailSuffix, StringComparison.Ordinal));

            if (ours && user.GetProperty("created_at").GetInt64() < before)
                await DeleteUserAsync(user.GetProperty("id").GetString()!, ct);
        }
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        using var response = await _client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Clerk answered {(int)response.StatusCode} to {method} {url.Split('?')[0]}: {text}");

        return JsonSerializer.Deserialize<JsonElement>(text);
    }
}
